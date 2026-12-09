using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RNAssistant.Office.Domains.Excel
{
    public sealed class ExcelSheetService
    {
        private readonly IExcelSheetBackend _backend;

        public ExcelSheetService(IExcelSheetBackend backend)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        public DomainOutcome Add(
            ExcelAddSheetRequest request,
            Action markDispatchPossible,
            CancellationToken cancellationToken)
        {
            request = request ?? new ExcelAddSheetRequest();
            if (markDispatchPossible == null)
                throw new ArgumentNullException(nameof(markDispatchPossible));
            var name = request.Name ?? string.Empty;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var before = ReadSnapshot();
                var nameError = ValidateName(before.SheetNames, name, null);
                if (nameError != null) return nameError;
                var expected = before.SheetNames.Concat(new[] { name }).ToArray();
                var change = new ExcelAddSheetApplyRequest { Name = name, ExpectedSheetNames = before.SheetNames.ToArray() };
                return ApplyAndVerify(mark => _backend.Add(change, mark), markDispatchPossible, cancellationToken,
                    null, name, names => SameNamesIgnoringOrder(expected, names), "Added sheet: " + name);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ExcelSheetBackendException ex)
            {
                return Failure(ex.Message, ex.ErrorCode, ex.Retryable, ex.DetailsJson);
            }
            catch (Exception ex)
            {
                return Failure(ex.Message, "office_tool_error", true);
            }
        }

        public DomainOutcome Rename(
            ExcelRenameSheetRequest request,
            Action markDispatchPossible,
            CancellationToken cancellationToken)
        {
            request = request ?? new ExcelRenameSheetRequest();
            if (markDispatchPossible == null)
                throw new ArgumentNullException(nameof(markDispatchPossible));
            if (string.IsNullOrWhiteSpace(request.NewName))
                return Failure("newName is required.", "invalid_arguments", false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var before = ReadSnapshot();
                var source = ResolveSource(before, request.Sheet);
                if (source == null)
                    return Failure(
                        string.IsNullOrWhiteSpace(request.Sheet)
                            ? "Workbook has no worksheets."
                            : "Worksheet not found: " + request.Sheet,
                        "excel_sheet_not_found", false);
                var nameError = ValidateName(before.SheetNames, request.NewName, source);
                if (nameError != null) return nameError;
                if (string.Equals(source, request.NewName, StringComparison.Ordinal))
                    return DomainOutcome.Verified(
                        "Renamed sheet " + source + " to " + request.NewName,
                        null,
                        DomainEffect.VerifiedNoChange);

                var change = new ExcelRenameSheetApplyRequest
                {
                    Sheet = source,
                    NewName = request.NewName,
                    ExpectedSheetNames = before.SheetNames.ToArray()
                };
                var expected = before.SheetNames.Select(item =>
                    string.Equals(item, source, StringComparison.OrdinalIgnoreCase)
                        ? request.NewName : item).ToArray();
                return ApplyAndVerify(mark => _backend.Rename(change, mark), markDispatchPossible, cancellationToken,
                    source, request.NewName, names => SameSequence(expected, names),
                    "Renamed sheet " + source + " to " + request.NewName);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ExcelSheetBackendException ex)
            {
                return Failure(ex.Message, ex.ErrorCode, ex.Retryable, ex.DetailsJson);
            }
            catch (Exception ex)
            {
                return Failure(ex.Message, "office_tool_error", true);
            }
        }

        private DomainOutcome ApplyAndVerify(Action<Action> apply, Action markDispatchPossible,
            CancellationToken cancellationToken, string source, string target,
            Func<IReadOnlyList<string>, bool> matches, string success)
        {
            var dispatched = false;
            Exception failure = null;
            try
            {
                apply(() =>
                {
                    markDispatchPossible();
                    dispatched = true;
                });
            }
            catch (Exception ex) when (dispatched && !(ex is OperationCanceledException))
            {
                failure = ex;
            }

            // A failed dispatch can still change the workbook. Observe the names once under the same gate.
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var names = ReadSnapshot().SheetNames;
                if (failure == null && matches(names))
                    return DomainOutcome.Verified(success, null, DomainEffect.VerifiedChange);

                var observation = NameObservation(names, target);
                if (source != null) observation += " " + NameObservation(names, source);
                return Unknown((failure?.Message ?? "Worksheet names diverged after the change.") + " " + observation,
                    failure == null ? "excel_sheet_verification_failed" : "excel_sheet_effect_unknown",
                    (failure as ExcelSheetBackendException)?.DetailsJson);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                var cause = failure == null ? string.Empty : failure.Message + " ";
                return Unknown(cause + "Could not inspect worksheet names: " + ex.Message,
                    "excel_sheet_effect_unknown", ((failure ?? ex) as ExcelSheetBackendException)?.DetailsJson);
            }
        }

        private static string NameObservation(IReadOnlyList<string> names, string name)
        {
            return "Exact worksheet name " + JsonConvert.SerializeObject(name) +
                (names.Contains(name, StringComparer.Ordinal) ? " is present." : " is absent.");
        }

        private ExcelSheetCollectionSnapshot ReadSnapshot()
        {
            var snapshot = _backend.Read();
            if (snapshot == null || snapshot.SheetNames == null)
                throw new ExcelSheetBackendException(
                    "Excel sheet snapshot is unavailable.",
                    "excel_sheet_snapshot_invalid", false);
            var names = snapshot.SheetNames.ToArray();
            if (names.Any(string.IsNullOrWhiteSpace) ||
                names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
                throw new ExcelSheetBackendException(
                    "Excel sheet snapshot is invalid.",
                    "excel_sheet_snapshot_invalid", false);
            return new ExcelSheetCollectionSnapshot
            {
                ActiveSheet = snapshot.ActiveSheet ?? string.Empty,
                SheetNames = names
            };
        }

        private static DomainOutcome ValidateName(
            IReadOnlyList<string> names, string name, string currentName)
        {
            if (!ExcelWorksheetNameRules.IsValid(name))
                return Failure(
                    "Invalid Excel worksheet name: " + (name ?? string.Empty),
                    "excel_sheet_name_invalid", false);
            var existing = names.FirstOrDefault(item =>
                string.Equals(item, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null && !string.Equals(
                name, currentName, StringComparison.OrdinalIgnoreCase))
                return Failure(
                    "Worksheet already exists: " + name,
                    "excel_sheet_already_exists", false);
            return null;
        }

        private static string ResolveSource(
            ExcelSheetCollectionSnapshot snapshot, string requested)
        {
            if (!string.IsNullOrWhiteSpace(requested))
                return snapshot.SheetNames.FirstOrDefault(item =>
                    string.Equals(item, requested, StringComparison.OrdinalIgnoreCase));
            var active = snapshot.SheetNames.FirstOrDefault(item =>
                string.Equals(item, snapshot.ActiveSheet, StringComparison.OrdinalIgnoreCase));
            return active ?? snapshot.SheetNames.FirstOrDefault();
        }

        private static bool SameSequence(
            IReadOnlyList<string> expected, IReadOnlyList<string> actual)
        {
            if (expected == null || actual == null || expected.Count != actual.Count)
                return false;
            for (var index = 0; index < expected.Count; index++)
                if (!string.Equals(expected[index], actual[index], StringComparison.Ordinal))
                    return false;
            return true;
        }

        private static bool SameNamesIgnoringOrder(
            IReadOnlyList<string> expected, IReadOnlyList<string> actual)
        {
            if (expected == null || actual == null || expected.Count != actual.Count)
                return false;
            var remaining = new List<string>(actual);
            foreach (var name in expected)
            {
                var index = remaining.FindIndex(item =>
                    string.Equals(item, name, StringComparison.Ordinal));
                if (index < 0) return false;
                remaining.RemoveAt(index);
            }
            return remaining.Count == 0;
        }

        private static DomainOutcome Failure(
            string message, string code, bool retryable, string detailsJson = null)
        {
            return DomainOutcome.Error(message,
                ErrorData(code, retryable, detailsJson).ToString(Formatting.None),
                code, retryable);
        }

        private static DomainOutcome Unknown(
            string message, string code, string detailsJson = null)
        {
            return DomainOutcome.Unknown(message + " Verify the worksheet change manually. Do not repeat it automatically.",
                ErrorData(code, false, detailsJson).ToString(Formatting.None), code);
        }

        private static JObject ErrorData(
            string code, bool retryable, string detailsJson)
        {
            var data = new JObject
            {
                ["code"] = code,
                ["retryable"] = retryable
            };
            if (!string.IsNullOrWhiteSpace(detailsJson))
            {
                try { data["details"] = JToken.Parse(detailsJson); }
                catch (JsonException) { data["details"] = detailsJson; }
            }
            return data;
        }
    }
}
