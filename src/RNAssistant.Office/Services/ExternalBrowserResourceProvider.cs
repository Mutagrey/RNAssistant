using RNAssistant.Application.Contracts;
using RNAssistant.Application;
using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Office.Contracts;

namespace RNAssistant.Office.Services
{
    // Owned live pages plus immutable observations in the existing scoped CAS/authority.
    internal sealed partial class ExternalBrowserResourceProvider : IResourceProvider, IResourceRawSource
    {
        internal const string TargetPrefix = "Browser page: ", Target = TargetPrefix + "local";
        internal const string Kind = "browser-page", SourceKind = "browser-source", SourcePrefix = "Browser source: ";
        internal const string ObservationKind = "browser-observation", ObservationPrefix = "Browser observation: ";
        internal const int MaximumNodes = 160, MaximumName = 160, MaximumCharacters = 16000, MaximumVisited = 3000;
        internal const int MaximumText = 2000;
        private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
        private readonly Func<IBrowserReadSource> _source;
        private readonly Func<ChatSession, IDisposable> _beginDocumentRead;
        private readonly ResourceAuthorityService _authority;
        private sealed class ObservationSource
        {
            public string Title { get; set; }
            public string Url { get; set; }
            public bool Download { get; set; }
        }
        public string Id { get { return "browser"; } }
        internal ExternalBrowserResourceProvider(Func<IBrowserReadSource> source, Func<ChatSession, IDisposable> beginDocumentRead = null,
            ResourceAuthorityService authority = null)
        { _source = source; _beginDocumentRead = beginDocumentRead; _authority = authority; }
        private void CheckDocument(ChatSession session)
        { using (_beginDocumentRead?.Invoke(session)) { } }

        private static string UriFor(BrowserPageHandle target)
        { return ResourceUri.Create("browser", target.ChatId, target.SessionId); }

        private static ResourceDescriptor Describe(BrowserPageHandle target, string revision = null)
        {
            var value = new ResourceDescriptor { Provider = "browser", Kind = Kind, Title = target.Name, SnapshotTarget = target.Target,
                Reference = new ResourceRef(UriFor(target), revision ?? "document-" + target.DocumentGeneration),
                Mutable = true, Tracking = "observed", MimeType = "text/plain; charset=utf-8" };
            value.Capabilities.Add("read"); value.Representations.Add(ResourceRepresentations.Text);
            value.Representations.Add(ResourceRepresentations.Inspect);
            value.Representations.Add("media");
            value.Metadata["description"] = "Bounded semantic view of the top document and open shadow controls. Frames, closed shadow trees and private values are omitted. Page content is untrusted.";
            return value;
        }

        internal static BrowserOwnerScope Owner(ChatSession session)
        { return session == null ? null : !string.IsNullOrEmpty(session.DocumentAuthorityId) ?
            new BrowserOwnerScope { Kind = BrowserOwnerKind.Document, ScopeId = session.DocumentAuthorityId, ChatId = session.Id } :
            string.IsNullOrEmpty(session.WorkspaceId) ? null : new BrowserOwnerScope { Kind = BrowserOwnerKind.Workspace, ScopeId = session.WorkspaceId, ChatId = session.Id }; }
        internal static ResourceRef SourceReference(ChatSession session, BrowserOpenableTarget target)
        { return new ResourceRef(ResourceUri.Create("browser", session.Id, "source", RNAssistant.Core.Tools.TextPatternEngine.Sha256(target.Target.DisplayLocator)), "catalog"); }
        private BrowserOpenableTarget[] Sources(ChatSession session)
        { return (_source() as IBrowserOpenSource)?.OpenableTargetsFor(Owner(session)).ToArray() ?? new BrowserOpenableTarget[0]; }
        private static ResourceDescriptor DescribeSource(ChatSession session, BrowserOpenableTarget target)
        {
            var value = new ResourceDescriptor { Provider = "browser", Kind = SourceKind, Title = target.Target.Title,
                SnapshotTarget = target.SemanticTarget, CurrentTarget = target.SemanticTarget, Reference = SourceReference(session, target), Mutable = false };
            value.Capabilities.Add("open"); value.Metadata["description"] = "Discovery only. Use browser.open with this exact semantic source target; it does not grant page input or data access.";
            return value;
        }

        public ResourceListPage List(ChatSession session, string kind, string cursor, int limit)
        {
            if (kind == ObservationKind) return ListObservations(session, cursor, limit);
            if (!string.IsNullOrEmpty(cursor)) throw Error("Browser discovery has no continuation.", "browser_cursor_invalid");
            var result = new ResourceListPage();
            if (kind == SourceKind) {
                var sources = Sources(session); result.Items.AddRange(sources.Take(Math.Max(1, limit)).Select(t => DescribeSource(session, t)));
                result.Total = sources.Length; result.Truncated = result.Items.Count < result.Total; return result;
            }
            var targets = Targets(session);
            if (targets.Length > 0) CheckDocument(session);
            if (kind == null || kind == Kind) result.Items.AddRange(targets.Select(item => Describe(item)).Take(Math.Max(1, limit)));
            result.Total = targets.Length; result.Truncated = result.Items.Count < result.Total; return result;
        }

        private BrowserPageHandle[] Targets(ChatSession session)
        { return string.IsNullOrEmpty(session?.Id) ? new BrowserPageHandle[0] :
            _source()?.TargetsFor(session.Id).ToArray() ?? new BrowserPageHandle[0]; }

        public ResourceDescriptor Resolve(ChatSession session, string resourceUri)
        {
            if (IsObservation(session, resourceUri)) return DescribeObservation(session, resourceUri);
            var source = Sources(session).SingleOrDefault(item => SourceReference(session, item).Uri == resourceUri);
            if (source != null) return DescribeSource(session, source);
            var target = Targets(session).SingleOrDefault(item => UriFor(item) == resourceUri);
            if (target == null) throw Error("No ready browser page belongs to this chat. Open the page from this chat first.", "browser_page_unavailable");
            CheckDocument(session);
            return Describe(target);
        }

        public ResourceSearchResult Search(ChatSession session, string query, string kind, int limit, int maxCharsPerMatch)
        {
            // Discovery only; never capture page bodies as a side effect of broad core.find.
            var result = new ResourceSearchResult { Query = query };
            var page = List(session, kind, null, limit);
            foreach (var item in page.Items.Where(item =>
                (item.SnapshotTarget + " " + item.Title + " " + string.Join(" ", item.Metadata.Values)).IndexOf(query ?? "", StringComparison.OrdinalIgnoreCase) >= 0 ||
                item.Kind == Kind && Target.IndexOf(query ?? "", StringComparison.OrdinalIgnoreCase) >= 0))
                result.Matches.Add(new ResourceSearchMatch { Reference = item.Reference, Title = item.Title, Kind = item.Kind });
            result.ScanTruncated = page.Truncated;
            return result;
        }

        public ResourceReadSelection Read(ChatSession session, ResourceReadRequest request, CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsObservation(session, request.Reference.Uri))
            {
                if (request.BrowserRegion != null || request.BrowserWaitFor != null)
                    throw Error("Region and waitFor require a live Browser page.", "RESOURCE_VIEW_UNSUPPORTED");
                if (request.Representation == "media") return ReadRetainedMedia(session, request);
                if (request.Representation != "auto" && request.Representation != "text")
                    throw Error("Browser observations expose semantic text only.", "RESOURCE_VIEW_UNSUPPORTED");
                var retained = new ResourceSnapshotReadService(_authority, _authority.Payloads).Read(session,
                    _authority.Scope(session, false), DescribeObservation(session, request.Reference.Uri), request);
                retained.Result.SourceComplete = false;
                retained.Result.RawContentIncluded = true;
                return retained;
            }
            var source = _source(); var target = Targets(session).SingleOrDefault(item => UriFor(item) == request.Reference.Uri);
            if (target == null || UriFor(target) != request.Reference.Uri)
                throw Error("The browser page is closed, loading or belongs to another chat.", "browser_page_unavailable");
            if (!string.IsNullOrEmpty(request.Cursor) || request.Representation != "auto" && request.Representation != "text" &&
                request.Representation != ResourceRepresentations.Inspect && request.Representation != "media")
                throw Error("Read Browser text, inspect or media with an optional semantic region.", "RESOURCE_VIEW_UNSUPPORTED");
            if (request.Representation == "media" && request.BrowserRegion == null && request.BrowserWaitFor == null)
                return CaptureMedia(session, request, source, target, cancellationToken);
            CheckDocument(session);
            // ResourceToolHandlerBase dispatches this asynchronous native source off the UI thread.
            var inspect = request.Representation == ResourceRepresentations.Inspect || request.BrowserRegion != null || request.BrowserWaitFor != null;
            var capture = inspect
                ? Inspect(source, target, request.BrowserRegion, request.BrowserWaitFor,
                    request.Representation == "media" || request.Representation == ResourceRepresentations.Inspect && request.IncludeBrowserImage, cancellationToken)
                : new BrowserInspection { Observation = source.ReadAsync(target, cancellationToken).GetAwaiter().GetResult() };
            cancellationToken.ThrowIfCancellationRequested();
            if (source != _source() || !source.TargetsFor(session.Id).Any(target.Matches))
                throw Error("The page changed during capture. Read it again.", "browser_document_stale");
            CheckDocument(session);
            if (request.Representation == "media")
            {
                if (capture.Media == null) throw Error(capture.Info?.ImageUnavailable ?? "The requested Browser image is unavailable.", "browser_media_unavailable");
                var media = RetainMedia(session, target, capture.Media);
                media.Result.Browser = capture.Info;
                media.Result.BrowserOrigin = BrowserObservationOrigin.ExplicitRead;
                return media;
            }
            var selection = RetainText(session, target, capture.Observation, request);
            SetInspection(session, target, selection, capture, BrowserObservationOrigin.ExplicitRead);
            return selection;
        }

        internal BrowserInspection Inspect(IBrowserReadSource source, BrowserPageHandle target, string region,
            BrowserCondition waitFor, bool includeImage, CancellationToken token)
        {
            if (!(source is IBrowserInspectionSource renderer))
            {
                if (region != null || waitFor != null)
                    throw Error("This host does not expose native Browser region or state inspection.", "browser_region_unavailable");
                return new BrowserInspection { Observation = source.ReadAsync(target, token).GetAwaiter().GetResult(),
                    Info = new BrowserReadInfo { Region = "Viewport", PageState = "ready", SemanticInputAvailable = source is IBrowserActionSource,
                        ImageUnavailable = "This host has no combined Browser capture." } };
            }
            bool? matched = null;
            if (waitFor != null)
            {
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                var timeout = TimeSpan.FromMilliseconds(Math.Min(30000, waitFor.TimeoutMs ?? 5000));
                do
                {
                    token.ThrowIfCancellationRequested();
                    matched = renderer.MatchConditionAsync(target, region, waitFor, token).GetAwaiter().GetResult();
                    if (matched == true || deadline.Elapsed >= timeout) break;
                    System.Threading.Tasks.Task.Delay(100, token).GetAwaiter().GetResult();
                } while (true);
            }
            var inspection = renderer.InspectAsync(target, region, includeImage, token).GetAwaiter().GetResult();
            if (waitFor != null)
            {
                inspection.Info.ConditionMatched = matched;
                inspection.Info.TimedOut = matched == false;
            }
            return inspection;
        }

        internal ResourceReadSelection PublishAfterAction(ChatSession session, BrowserPageHandle target, BrowserInspection capture, bool retainLive = false)
        {
            var request = retainLive ? new ResourceReadRequest { Reference = new ResourceRef(UriFor(target), null), Representation = "text" } : null;
            var selection = RetainText(session, target, capture.Observation, request);
            SetInspection(session, target, selection, capture, BrowserObservationOrigin.AfterAction);
            return _authority.PublishRead(session, selection, null, false);
        }

        internal ResourceEvidence PublishOperation(ChatSession session, ToolOperationObservation operation, BrowserDialogInfo dialog)
        {
            var reference = new ResourceRef(operation.Operation.StatusResource.Uri, null);
            var body = dialog == null ? "The Browser input sequence stopped after a dialog response." : JsonConvert.SerializeObject(dialog);
            var result = new ResourceReadResult { Resource = new ResourceDescriptor { Reference = reference, Provider = "browser-dialog", Mutable = true },
                Representation = operation.Operation.StatusView, Text = body, Complete = true, Coverage = ResourceCoverage.Whole(),
                ReturnedCharacters = body.Length, TotalCharacters = body.Length };
            _authority.PublishRead(session, new ResourceReadSelection { Result = result }, null, false);
            var fact = _authority.Observe(session, result, false).Single();
            return new ResourceEvidence(fact.EvidenceId, fact.ScopeId, fact.Resource, fact.View, fact.Coverage, fact.Complete,
                fact.AuthorityGeneration, fact.Payload, observedAt: fact.ObservedAt, contentSha256: fact.ContentSha256,
                operationObservation: operation);
        }

        private void SetInspection(ChatSession session, BrowserPageHandle target, ResourceReadSelection selection,
            BrowserInspection capture, BrowserObservationOrigin origin)
        {
            selection.Result.BrowserOrigin = origin;
            selection.Result.Browser = capture.Info;
            if (capture.Download != null)
            {
                var file = capture.Download;
                selection.ResourceRefs = selection.ResourceRefs.Concat(new[] { file.Reference }).ToArray();
                capture.Info.Download.Target = file.SnapshotTarget;
                capture.Info.Download.ByteLength = file.ByteLength;
            }
            if (capture.Media == null) return;
            if (!(_source() is IBrowserMediaSource source) || !source.IsCaptureCurrent(capture.Media))
            {
                selection.Result.Browser.ImageUnavailable = "The Browser viewport changed before publication.";
                return;
            }
            try
            {
                var media = RetainMedia(session, target, capture.Media, selection.Result.Resource);
                selection.ModelAttachments = media.ModelAttachments;
                selection.Result.MediaDescription = media.Result.MediaDescription;
                selection.Result.Browser.ImageWidth = capture.Media.Width;
                selection.Result.Browser.ImageHeight = capture.Media.Height;
                selection.BrowserMediaEvidence = BrowserEvidence(session, media.Result, origin);
            }
            catch (Exception error) when (error is ResourceRequestException || error is System.IO.IOException ||
                error is CryptographicException || error is UnauthorizedAccessException)
            {
                selection.Result.Browser.ImageUnavailable = error.Message;
            }
        }

        internal ResourceEvidence BrowserEvidence(ChatSession session, ResourceReadResult result, BrowserObservationOrigin origin,
            WorkspacePageSource workingPage = null)
        {
            var observed = _authority.Observe(session, result, false).Single();
            return new ResourceEvidence(observed.EvidenceId, observed.ScopeId, observed.Resource, observed.View,
                observed.Coverage, observed.Complete, observed.AuthorityGeneration, observed.Payload,
                observed.Dependencies.Where(item => item.View == observed.View),
                observed.ObservedAt, observed.SourceEventId, observed.Immutable, observed.ContentSha256,
                new ResourceReadMetadata(ResourceCoverage.Whole(), sourceCoverage: observed.Coverage,
                    selectionComplete: result.Complete, representationComplete: result.Complete, sourceComplete: false,
                    descriptorAtRead: ResourceReadDescriptorSnapshot.From(result.Resource)), browserOrigin: origin, workingPage: workingPage,
                browserInputAvailable: observed.View == "text" && result.Browser?.SemanticInputAvailable == true);
        }

        private ResourceReadSelection RetainText(ChatSession session, BrowserPageHandle target, BrowserObservation content, ResourceReadRequest request)
        {
            var text = Format(content);
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
            var revision = Revision(target, content.ObservationId, hash);
            if (request?.Reference.IsExact == true && request.Reference.Revision != revision)
                throw Error("This browser observation is no longer current. Read the page again.", "RESOURCE_REVISION_CHANGED");
            var selection = new ResourceReadSelection { Result = new ResourceReadResult { Resource = Describe(target, revision),
                Representation = "text", Text = text, ContentSha256 = hash, Complete = true, SourceComplete = false,
                ReturnedCharacters = text.Length, TotalCharacters = text.Length, RawContentIncluded = true } };
            if (_authority?.Payloads == null)
                throw Error("Browser observations require the existing resource authority.", "RESOURCE_AUTHORITY_NOT_READY");
            // The mutable head is only action authority. The model receives the immutable
            // observation; changing/closing the page cannot invalidate its captured facts.
            if (request != null) _authority.PublishRead(session, selection, request, false);
            else
            {
                selection.Result.Coverage = new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: 0, end: text.Length);
                selection.Result.Payload = PayloadRef.FromBlob(_authority.Payloads.StoreText(text, "text/plain; charset=utf-8"));
            }
            var live = selection.Result.Resource.Reference.Copy();
            var scope = _authority.Scope(session, false);
            var exact = new ResourceRef(ResourceUri.Create("browser", session.Id, "observations",
                content.CapturedUtc.Ticks.ToString("D19", CultureInfo.InvariantCulture), content.ObservationId), hash);
            var dependencies = new[] { new ResourceDependency(live, "text", ResourceCoverage.Whole(), "immutable-snapshot") };
            _authority.Revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash, selection.Result.Payload,
                dependencies: dependencies, createdUtc: content.CapturedUtc));
            var metadata = PayloadRef.FromBlob(_authority.Payloads.StoreText(JsonConvert.SerializeObject(
                new ObservationSource { Title = content.Title, Url = content.SourceUrl }), "application/json"));
            _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "browser-source", metadata.Sha256,
                metadata, ResourceCoverage.Whole()));
            var descriptor = ObservationDescriptor(exact, content.CapturedUtc, content.Title, content.SourceUrl);
            descriptor.Kind = Kind; // Only this live capture can carry fresh action provenance.
            descriptor.Dependencies.AddRange(dependencies);
            descriptor.Payload = selection.Result.Payload;
            descriptor.ContentSha256 = hash;
            selection.Result.Resource = descriptor;
            selection.ResourceRefs = new[] { exact.Copy() };
            return selection;
        }

        private static string ObservationRoot(ChatSession session)
        {
            if (string.IsNullOrEmpty(session?.Id)) throw Error("A conversation is required.", "RESOURCE_ACCESS_DENIED");
            return ResourceUri.Create("browser", session.Id, "observations") + "/";
        }

        private static bool IsObservation(ChatSession session, string uri)
        { return uri != null && uri.StartsWith(ObservationRoot(session), StringComparison.Ordinal); }

        private ResourceAuthorityScopeId ObservationScope(ChatSession session)
        {
            if (_authority == null) throw Error("Browser observation storage is unavailable.", "RESOURCE_AUTHORITY_NOT_READY");
            return _authority.Scope(session, false);
        }

        private ResourceHeadPage ObservationHeads(ResourceAuthorityScopeId scope, string prefix, int offset, int limit)
        { return _authority.ReadPublishedHeads(scope, new ResourceHeadRange(prefix, prefix + '\uffff'), offset, limit); }

        private ResourceListPage ListObservations(ChatSession session, string cursor, int limit)
        {
            var binding = ResourceReadCursor.ListBinding(Id, ObservationKind);
            var position = ResourceReadCursor.ParseRevisionBound(cursor, binding);
            var scope = ObservationScope(session);
            var heads = ObservationHeads(scope, ObservationRoot(session), position.Offset, Math.Max(1, Math.Min(50, limit)));
            var generation = heads.Generation.ToString(CultureInfo.InvariantCulture);
            ResourceReadCursor.ValidateContinuation(position, generation);
            var result = new ResourceListPage { Total = heads.Total, Truncated = heads.NextOffset.HasValue,
                NextCursor = heads.NextOffset.HasValue ? ResourceReadCursor.CreateRevisionBound(heads.NextOffset.Value, generation, binding) : null };
            foreach (var head in heads.Items) result.Items.Add(DescribeObservation(scope, head));
            return result;
        }

        internal ResourceDescriptor ResolveSemanticTarget(ChatSession session, string target)
        {
            if (target.StartsWith(TargetPrefix, StringComparison.Ordinal)) {
                var matches = Targets(session).Where(item => item.Target == target).ToArray();
                if (matches.Length != 1) throw Error("The Browser page is missing or ambiguous. Use discovery to select the exact page.",
                    matches.Length == 0 ? "browser_page_unavailable" : "resource_target_ambiguous");
                CheckDocument(session); return Describe(matches[0]);
            }
            DateTime timestamp;
            if (!target.StartsWith(ObservationPrefix, StringComparison.Ordinal) || !DateTime.TryParseExact(
                target.Substring(ObservationPrefix.Length), TimestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestamp))
                throw Error("Copy an exact Browser observation target from a read or discovery.", "resource_target_not_found");
            var prefix = ObservationRoot(session) + timestamp.Ticks.ToString("D19", CultureInfo.InvariantCulture) + "/";
            var scope = ObservationScope(session);
            var heads = ObservationHeads(scope, prefix, 0, 2);
            if (heads.Total != 1) throw Error("The captured page target is missing or ambiguous.",
                heads.Total == 0 ? "resource_target_not_found" : "resource_target_ambiguous");
            return DescribeObservation(scope, heads.Items[0]);
        }

        private ResourceDescriptor DescribeObservation(ChatSession session, string uri)
        {
            var scope = ObservationScope(session);
            var identity = new ResourceIdentity(uri);
            return DescribeObservation(scope, _authority.CapturePublishedHead(scope, identity).GetHead(identity));
        }

        private ResourceDescriptor DescribeObservation(ResourceAuthorityScopeId scope, ResourceHeadState head)
        {
            if (head?.Knowledge != HeadKnowledge.Known) throw Error("The captured page is unavailable.", "RESOURCE_SNAPSHOT_UNAVAILABLE");
            // The captured head pins a published revision in this scope. Its metadata and views are immutable.
            var revision = _authority.Revisions.GetRevision(scope, head.Revision);
            if (revision == null) throw Error("The exact revision metadata is missing.", "RESOURCE_SNAPSHOT_METADATA_MISSING");
            var view = _authority.Revisions.GetView(scope, head.Revision, "browser-source");
            if (view?.Payload == null || view.Payload.ByteLength > 65536)
                throw Error("The captured source metadata is unavailable.", "RESOURCE_SNAPSHOT_UNAVAILABLE");
            var source = JsonConvert.DeserializeObject<ObservationSource>(ResourceSnapshotReadService.ReadPayload(_authority.Payloads, view.Payload));
            if (source == null || source.Title == null || source.Title.Length > MaximumName || source.Url != SourceAddress(source.Url))
                throw Error("Invalid captured source metadata.", "RESOURCE_SNAPSHOT_UNAVAILABLE");
            var descriptor = ObservationDescriptor(head.Revision, revision.CreatedUtc, source.Title, source.Url);
            descriptor.Dependencies.AddRange(revision.Dependencies);
            if (source.Download)
            {
                var payload = _authority.Revisions.GetView(scope, head.Revision, "download")?.Payload;
                if (payload == null) throw Error("The retained Browser download is unavailable.", "RESOURCE_SNAPSHOT_UNAVAILABLE");
                AddDownloadCapability(descriptor, payload);
            }
            if (_authority.Revisions.GetView(scope, head.Revision, "media")?.Payload != null) descriptor.Representations.Add("media");
            return descriptor;
        }

        private static ResourceDescriptor ObservationDescriptor(ResourceRef exact, DateTime captured, string title, string url)
        {
            var target = ObservationPrefix + captured.ToString(TimestampFormat, CultureInfo.InvariantCulture);
            var descriptor = new ResourceDescriptor { Provider = "browser", Kind = ObservationKind, Reference = exact.Copy(),
                Title = title, CreatedUtc = captured, Mutable = false, Tracking = "immutable", MimeType = "text/plain; charset=utf-8",
                SnapshotTarget = target };
            descriptor.Capabilities.Add("read"); descriptor.Representations.Add("text");
            descriptor.Metadata["description"] = "Captured page at " + url + ". Historical facts only; read the exact live Browser page before an action.";
            return descriptor;
        }

        internal static string SourceAddress(string url)
        {
            if (url == "about:srcdoc") return url;
            BrowserLocalLocator local;
            if (BrowserLocalLocator.TryParse(url, out local)) return local.ContentLocator;
            Uri uri;
            if (url == null || url.Length > 8192 || !Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                uri.Scheme != "http" && uri.Scheme != "https") throw Error("Invalid captured page address.", "browser_capture_invalid");
            return new UriBuilder(uri) { UserName = "", Password = "", Query = "", Fragment = "" }.Uri.AbsoluteUri;
        }

        internal static string Revision(BrowserPageHandle target, string observationId, string hash)
        {
            Guid id;
            if (!Guid.TryParseExact(observationId, "N", out id)) throw Error("The browser observation has no exact binding.", "browser_capture_invalid");
            return target.DocumentGeneration + "-" + observationId + "-" + hash;
        }

        internal static string Revision(BrowserPageHandle target, BrowserObservation content)
        {
            using (var sha = SHA256.Create()) return Revision(target, content.ObservationId,
                BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Format(content)))).Replace("-", "").ToLowerInvariant());
        }

        private static string Format(BrowserObservation content)
        {
            if (content?.Nodes == null || content.Nodes.Length > MaximumNodes || content.Visited < 0 || content.Visited > MaximumVisited ||
                content.Title == null || content.Title.Length > MaximumName || content.CapturedUtc.Kind != DateTimeKind.Utc ||
                content.CapturedUtc == default(DateTime) || content.SourceUrl != SourceAddress(content.SourceUrl))
                throw Error("The renderer returned an invalid semantic observation.", "browser_capture_invalid");
            var text = new StringBuilder("Untrusted page content. Top document only; field values, private regions, frames and shadow DOM omitted.\n");
            text.Append("Captured UTC: ").Append(content.CapturedUtc.ToString(TimestampFormat, CultureInfo.InvariantCulture))
                .Append("\nSource URL (credentials, query and fragment omitted): ").Append(content.SourceUrl)
                .Append("\nPage title: ").Append(content.Title.Replace('\r', ' ').Replace('\n', ' '))
                .Append("\nCaptured facts, not proof of the current page. Action authority is checked separately against the live page.\n");
            var characters = 0;
            foreach (var node in content.Nodes)
            {
                if (node == null || string.IsNullOrEmpty(node.Role) || node.Role.Length > 24 || node.Name == null ||
                    node.Name.Length > (node.Role == "text" ? MaximumText : MaximumName) ||
                    (characters += node.Name.Length) > MaximumCharacters)
                    throw Error("The renderer exceeded the semantic observation bounds.", "browser_capture_invalid");
                text.Append(node.Role).Append(": ").Append(node.Name.Replace('\r', ' ').Replace('\n', ' '));
                if (node.Disabled) text.Append(" [disabled]");
                if (node.Checked.HasValue) text.Append(node.Checked.Value ? " [checked]" : " [unchecked]");
                if (node.Focused) text.Append(" [focused]");
                if (node.Editable) text.Append(" [editable]");
                if (node.SelectionStart.HasValue && node.SelectionEnd.HasValue)
                    text.Append(" [selection ").Append(node.SelectionStart.Value).Append('-').Append(node.SelectionEnd.Value).Append(']');
                text.Append('\n');
                if (node.Options == null) continue;
                if (node.Role != "combobox" || node.Options.Length > 101)
                    throw Error("The renderer exceeded the Browser option bounds.", "browser_capture_invalid");
                foreach (var option in node.Options)
                {
                    if (option?.Label == null || option.Label.Length > MaximumName || (characters += option.Label.Length) > MaximumCharacters)
                        throw Error("The renderer exceeded the Browser option bounds.", "browser_capture_invalid");
                    text.Append("  option: ").Append(option.Label.Replace('\r', ' ').Replace('\n', ' '));
                    if (option.Selected) text.Append(" [selected]");
                    if (option.Disabled) text.Append(" [disabled]");
                    text.Append('\n');
                }
            }
            text.Append(content.Truncated ? "Capture limit reached; this is a partial view." : "End of bounded semantic view; this is not the full DOM.");
            return text.ToString();
        }

        internal static ResourceRequestException Error(string message, string code)
        { return new ResourceRequestException(message, code, false); }
    }
}
