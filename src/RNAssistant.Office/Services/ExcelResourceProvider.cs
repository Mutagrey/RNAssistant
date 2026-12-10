using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Domains.Excel;

namespace RNAssistant.Office.Services
{
    internal sealed partial class ExcelResourceProvider : ILiveOfficeResourceProvider
    {
        internal const string ProviderName = "excel";
        internal const string RangeKind = "excel-range";
        private readonly ExcelReadService _reader;
        private readonly LiveOfficeResourceScope _scope;
        private readonly IOfficeApplicationAdapter _powerQueryAdapter;
        private readonly RNAssistant.Core.Storage.ChatBlobStore _payloads;
        internal IExcelPowerQueryBackend PowerQueryBackend { get; private set; }
        public string Id { get { return ProviderName; } }
        internal ExcelResourceProvider(IOfficeApplicationAdapter adapter, IExcelReadBackend backend,
            RNAssistant.Core.Storage.ChatBlobStore payloads)
        { _reader = new ExcelReadService(backend); _scope = new LiveOfficeResourceScope(adapter); _payloads = payloads;
            _powerQueryAdapter = adapter;
            _searchBackend = (adapter as IExcelBackendProvider)?.ExcelFindReplaceBackend;
            PowerQueryBackend = (adapter as IExcelPowerQueryBackendProvider)?.ExcelPowerQueryBackend; }

        internal ResourceDescriptor ResolveRange(ChatSession session, string target)
        {
            return _scope.Read(session, () =>
            {
                var match = Regex.Match(target ?? "", @"\A(?:Excel range: )?(?<sheet>'(?:[^']|''){1,256}'|[^!]{1,128})!(?<address>\$?[A-Za-z]{1,3}\$?[1-9][0-9]{0,6}(?::\$?[A-Za-z]{1,3}\$?[1-9][0-9]{0,6})?)\z");
                if (!match.Success) throw Error("RESOURCE_TARGET_INVALID", "Use an explicit sheet!A1:B10 range.");
                var sheet = NormalizeSheetName(match.Groups["sheet"].Value);
                var address = NormalizeAddress(match.Groups["address"].Value);
                return Describe(session, sheet, address);
            });
        }

        public ResourceListPage List(ChatSession session, string kind, string cursor, int limit)
        {
            return _scope.Read(session, () =>
            {
                if (kind == TableKind) return ListTables(session, cursor, limit);
                if (kind == NameKind) return ListNames(session, cursor, limit);
                if (kind == QueryKind) return ListQueries(session, cursor, limit);
                var structure = _reader.CaptureStructure(kind == SearchKind ? "sheets" : "workbook");
                List<ResourceDescriptor> items;
                if (kind == SearchKind)
                {
                    items = new List<ResourceDescriptor> { DescribeSearch(session, new ExcelCellScopeRequest { Scope = "workbook" }),
                        DescribeSearch(session, new ExcelCellScopeRequest { Scope = "selection" }) };
                    items.AddRange(structure.Sheets.Select(item =>
                        DescribeSearch(session, new ExcelCellScopeRequest { Scope = "sheet", Sheet = item.Name })));
                }
                else
                {
                    items = structure.Workbook.Sheets.Select(item =>
                        Describe(session, item.Name, NormalizeAddress(item.UsedRange))).ToList();
                }
                return PageNamedResources(items, kind, cursor, limit, structure.Truncated);
            });
        }

        public ResourceDescriptor Resolve(ChatSession session, string uri)
        {
            if (IsQueryStatusUri(uri)) return ResolveQueryStatus(session, uri);
            return _scope.Read(session, () => {
                var address = Parse(session, uri);
                if (address.Segments[1] == "search") return DescribeSearch(session, SearchRequest(address));
                if (address.Segments[1] == "table") return FindTable(session, address.Segments[2]);
                if (address.Segments[1] == "name") return DescribeName(session, FindName(address.Segments[2]));
                if (address.Segments[1] == "query") return DescribeQuery(session, ReadQuerySnapshot(address.Segments[2]));
                return Describe(session, address.Segments[2], address.Segments[3]);
            });
        }

        public ResourceSearchResult Search(ChatSession session, string query, string kind, int limit, int maxCharsPerMatch)
        {
            var page = List(session, kind, null, 50);
            var items = page.Items.Where(item => item.Title.IndexOf(query ?? "", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            var maximum = Math.Max(1, Math.Min(20, limit));
            return new ResourceSearchResult { Query = query, ScanTruncated = page.Truncated || items.Count > maximum,
                UnavailableResources = page.UnavailableResources,
                Matches = items.Take(maximum)
                .Select(item => new ResourceSearchMatch { Reference = item.Reference, Title = item.Title, Kind = item.Kind, Representation = "metadata" }).ToList() };
        }

        public ResourceReadSelection Read(ChatSession session, ResourceReadRequest request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsQueryStatusUri(request.Reference.Uri))
                throw Error("RESOURCE_VIEW_UNSUPPORTED", "Read the session-owned Power Query status through the shared resource gateway.");
            return _scope.Read(session, () =>
            {
                var parsed = Parse(session, request.Reference.Uri);
                if (parsed.Segments[1] == "search") return ReadSearch(session, request, parsed, cancellationToken);
                if (parsed.Segments[1] == "table") return ReadTable(session, request, parsed.Segments[2]);
                if (parsed.Segments[1] == "name") return ReadName(session, request, parsed.Segments[2]);
                if (parsed.Segments[1] == "query") return ReadQuery(session, request, parsed.Segments[2]);
                var view = string.IsNullOrWhiteSpace(request.Representation) || request.Representation == "auto" ? "text" : request.Representation;
                if (view != "text" && view != "formulas" && view != "structure") throw Error("RESOURCE_VIEW_UNSUPPORTED", "This range supports text, formulas, structure (profile), table and records views.");
                var range = parsed.Segments[3];
                if (CellCount(range) > ExcelReadService.MaxReadCells)
                {
                    if (view == "structure") return ReadRangeOverview(session, request, parsed.Segments[2], range);
                    throw Error("RESOURCE_SNAPSHOT_TOO_LARGE", "Read structure for a compact range overview and sample targets, or choose a smaller explicit range (at most 100000 cells).");
                }
                var snapshot = _reader.CaptureRange(parsed.Segments[2], range, view == "structure" ? "profile" : view == "formulas" ? "formulas" : "values");
                var text = view == "structure" ? ExcelReadService.ProfileOutput(snapshot).ToString(Formatting.None) :
                    JsonConvert.SerializeObject(view == "formulas" ? snapshot.Formulas : snapshot.Values);
                if (text.Length > ChatArtifactLimits.MaximumTextCharacters) throw Error("RESOURCE_SNAPSHOT_TOO_LARGE", "Choose a narrower range for this view.");
                return SelectCapture(request, Describe(session, parsed.Segments[2], range), text, view);
            });
        }

        private ResourceReadSelection SelectCapture(ResourceReadRequest request, ResourceDescriptor descriptor, string text, string view,
            string mimeType = "application/json")
        {
            var hash = TextPatternEngine.Sha256(text);
            var binding = ResourceReadCursor.ReadBinding(request.Reference.Uri, view);
            var position = ResourceReadCursor.ParseRevisionBound(request, binding);
            ResourceReadCursor.ValidateContinuation(position, hash);
            if (request.Reference.IsExact && request.Reference.Revision != hash)
                throw Error("RESOURCE_REVISION_CHANGED", "The live range differs from the expected exact snapshot.");
            if (position.Offset > text.Length) throw Error("RESOURCE_CURSOR_INVALID", "The cursor exceeds this exact range view.");
            var count = Math.Min(text.Length - position.Offset, Math.Max(1, Math.Min(32000, request.MaxChars <= 0 ? 32000 : request.MaxChars)));
            var next = position.Offset + count;
            descriptor.Reference = new ResourceRef(request.Reference.Uri, hash);
            return new ResourceReadSelection { Result = new ResourceReadResult { Resource = descriptor, Representation = view,
                Text = text.Substring(position.Offset, count), ContentSha256 = hash, Offset = position.Offset,
                RawContentIncluded = view == ResourceRepresentations.Text || view == "formulas",
                CompleteViewPayload = _payloads == null ? null : PayloadRef.FromBlob(_payloads.StoreText(text, mimeType)),
                ReturnedCharacters = count, TotalCharacters = text.Length, Complete = next == text.Length, Truncated = next < text.Length,
                NextCursor = next < text.Length ? ResourceReadCursor.CreateRevisionBound(next, hash, binding) : null },
                ResourceRefs = new[] { descriptor.Reference.Copy() } };
        }

        internal static ToolRecoveryContract ClearInspection(string document, string operation, IDictionary<string, object> arguments)
        {
            if (operation != Tools.ExcelRangeMutationToolIds.ClearRange || string.IsNullOrWhiteSpace(document)) return null;
            var clearWhat = (ResourceMutationDomains.Argument(arguments, "clearWhat") ?? "values").Trim();
            if (!string.Equals(clearWhat, "values", StringComparison.OrdinalIgnoreCase)) return null;
            var sheet = ResourceMutationDomains.Argument(arguments, "sheet");
            var address = ResourceMutationDomains.Argument(arguments, "address");
            if (string.IsNullOrWhiteSpace(sheet) || string.IsNullOrWhiteSpace(address)) return null;
            string range;
            try { range = NormalizeAddress(address.Trim()); }
            catch (ResourceRequestException) { return null; } // Only literal A1 rectangles have a matching core.read target.
            return new ToolRecoveryContract(ToolFailureKind.UnconfirmedEffect, ToolRetryPolicy.None,
                RangeIdentity(document, sheet, range), ResourceRepresentations.Text,
                "Excel range: " + ExcelWorksheetNameRules.FormatRangeReference(sheet, range), readScope: ToolRecoveryReadScope.Whole);
        }

        private static ResourceIdentity RangeIdentity(string document, string sheet, string address)
        {
            return new ResourceIdentity(ResourceUri.Create(ProviderName, document, "range", sheet, address));
        }

        private ResourceDescriptor Describe(ChatSession session, string sheet, string range)
        {
            if (string.IsNullOrWhiteSpace(sheet) || sheet.Length > 128 || sheet.Any(char.IsControl))
                throw Error("RESOURCE_TARGET_INVALID", "The worksheet name is invalid.");
            var descriptor = new ResourceDescriptor { Reference = new ResourceRef(RangeIdentity(_scope.DocumentToken(session), sheet, range).Uri),
                Provider = Id, Kind = RangeKind, Title = ExcelWorksheetNameRules.FormatRangeReference(sheet, range), MimeType = "application/json", Mutable = true,
                Tracking = "externally-observed" };
            descriptor.Representations.AddRange(new[] { "text", "formulas", "structure", "table", "records" });
            descriptor.Capabilities.Add("read");
            descriptor.Metadata["sheet"] = sheet; descriptor.Metadata["address"] = range;
            descriptor.Metadata["recordsPath"] = "$";
            descriptor.Metadata["maximumSnapshotCells"] = ExcelReadService.MaxReadCells.ToString();
            return descriptor;
        }

        private ResourceAddress Parse(ChatSession session, string uri)
        {
            var address = ResourceUri.Parse(uri);
            if (address.Provider == Id && address.Segments.Count == 3 && address.Segments[1] == "query" &&
                _scope.MatchesDocumentToken(session, address.Segments[0]) && ValidateQueryName(address.Segments[2]) == address.Segments[2])
                return address;
            if (address.Provider == Id && address.Segments.Count == 3 && address.Segments[1] == "name" &&
                _scope.MatchesDocumentToken(session, address.Segments[0]) && NormalizeName(address.Segments[2]) == address.Segments[2])
                return address;
            if (address.Provider == Id && address.Segments.Count == 3 && address.Segments[1] == "table" &&
                _scope.MatchesDocumentToken(session, address.Segments[0]) && NormalizeTableName(address.Segments[2]) == address.Segments[2])
                return address;
            if (address.Provider == Id && address.Segments.Count == 5 && address.Segments[1] == "search" &&
                _scope.MatchesDocumentToken(session, address.Segments[0]))
            { SearchRequest(address); return address; }
            if (address.Provider != Id || address.Segments.Count != 4 || address.Segments[1] != "range" ||
                !_scope.MatchesDocumentToken(session, address.Segments[0]) || NormalizeAddress(address.Segments[3]) != address.Segments[3])
                throw Error("RESOURCE_ACCESS_DENIED", "The range does not belong to this exact document scope.");
            return address;
        }

        private static string NormalizeAddress(string value)
        {
            value = (value ?? "").Replace("$", "").ToUpperInvariant();
            if (!Regex.IsMatch(value, @"\A[A-Z]{1,3}[1-9][0-9]{0,6}(?::[A-Z]{1,3}[1-9][0-9]{0,6})?\z"))
                throw Error("RESOURCE_TARGET_INVALID", "A bounded A1 rectangle is required.");
            CellCount(value);
            return value;
        }

        private static string NormalizeSheetName(string value)
        {
            value = (value ?? string.Empty).Trim();
            if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'')
            {
                if (value.Substring(1, value.Length - 2).Replace("''", "").IndexOf('\'') >= 0)
                    throw Error("RESOURCE_TARGET_INVALID", "Double apostrophes inside a quoted worksheet name.");
                value = value.Substring(1, value.Length - 2).Replace("''", "'");
            }
            else if (value.IndexOf('!') >= 0 || value.StartsWith("'", StringComparison.Ordinal) || value.EndsWith("'", StringComparison.Ordinal))
                throw Error("RESOURCE_TARGET_INVALID", "Use single quotes around the worksheet name in an Excel reference.");
            if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.Any(char.IsControl))
                throw Error("RESOURCE_TARGET_INVALID", "Use an explicit sheet!A1:B10 range.");
            return value;
        }

        private static long CellCount(string value)
        {
            var cells = RangeCorners(value);
            var first = cells[0]; var last = cells[cells.Length - 1];
            return (long)(last[0] - first[0] + 1) * (last[1] - first[1] + 1);
        }

        private static int[][] RangeCorners(string value)
        {
            var parts = value.Split(':');
            var cells = parts.Select(part => {
                var match = Regex.Match(part, @"\A(?<column>[A-Z]+)(?<row>[0-9]+)\z");
                var column = 0;
                foreach (var character in match.Groups["column"].Value) column = column * 26 + character - 'A' + 1;
                var row = int.Parse(match.Groups["row"].Value);
                if (column < 1 || column > 16384 || row < 1 || row > 1048576) throw Error("RESOURCE_TARGET_INVALID", "A1 rectangle exceeds Excel bounds.");
                return new[] { column, row };
            }).ToArray();
            var first = cells[0]; var last = cells[cells.Length - 1];
            if (last[0] < first[0] || last[1] < first[1]) throw Error("RESOURCE_TARGET_INVALID", "Reversed A1 rectangles are not supported.");
            return cells;
        }
        private static ResourceRequestException Error(string code, string message) { return new ResourceRequestException(message, code, false); }
    }
}
