using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using RNAssistant.Application;
using Newtonsoft.Json;
using RNAssistant.Core.Agent;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;

namespace RNAssistant.Runtime
{
    internal sealed class WorkspaceAcceptanceEvaluator
    {
        private readonly WorkspaceFileService _files;
        private readonly WorkspaceWebSnapshotStore _snapshots;
        private readonly WorkspaceDescriptor _workspace;
        private readonly ChatSession _session;
        private readonly WorkspaceStore _workspaces;

        internal WorkspaceAcceptanceEvaluator(WorkspaceFileService files, WorkspaceWebSnapshotStore snapshots,
            WorkspaceDescriptor workspace, ChatSession session, WorkspaceStore workspaces)
        {
            _files = files;
            _snapshots = snapshots;
            _workspace = workspace;
            _session = session;
            _workspaces = workspaces;
        }

        internal static WorkspaceRunAcceptance Prepare(WorkspaceRunAcceptance requested)
        {
            var files = requested?.ExpectedFiles?.ToList() ?? new List<string>();
            if (files.Count > 32 || files.Any(string.IsNullOrWhiteSpace) ||
                files.Distinct(StringComparer.Ordinal).Count() != files.Count ||
                requested != null && (requested.MinimumVerifiedReads < 0 || requested.MinimumVerifiedWrites < 0))
                throw new ArgumentException("Invalid workspace run acceptance criteria.", nameof(requested));
            var result = new WorkspaceRunAcceptance
            {
                ExpectedFiles = files,
                MinimumVerifiedReads = requested?.MinimumVerifiedReads ?? 0,
                MinimumVerifiedWrites = requested?.MinimumVerifiedWrites ?? 0,
                RequireWebVerification = requested?.RequireWebVerification == true || requested?.WebChecks != null,
                WebChecks = requested?.WebChecks
            };
            result.State = result.Requested ? WorkspaceAcceptanceState.Pending : WorkspaceAcceptanceState.NotRequested;
            return result;
        }

        internal void Assess(RunSummary summary, WorkspaceRunAcceptance acceptance)
        {
            var waiting = summary.Lifecycle == RunLifecycle.AwaitingConfirmation || summary.Lifecycle == RunLifecycle.Waiting ||
                summary.Reason == "awaiting_user";
            Refresh(summary.RunId, acceptance, waiting);
            acceptance.State = acceptance.Error != null ? WorkspaceAcceptanceState.Unknown :
                waiting ? WorkspaceAcceptanceState.Pending :
                summary.Reason == "model_finish" && UnmetAcceptance(acceptance) == null
                    ? WorkspaceAcceptanceState.Passed : WorkspaceAcceptanceState.Failed;
        }

        internal string CheckFinish(string runId, WorkspaceRunAcceptance acceptance)
        {
            Refresh(runId, acceptance, false);
            return UnmetAcceptance(acceptance);
        }

        private void Refresh(string runId, WorkspaceRunAcceptance acceptance, bool waiting)
        {
            acceptance.Error = null;
            acceptance.BeforeChangeIssue = BeforeIssue(ProjectBefore(runId, acceptance, null));
            acceptance.AcceptedCompleteFileReads = 0;
            acceptance.VerifiedWebSnapshot = false;
            acceptance.PendingChangedFileReads = null;
            acceptance.NeedsOrderedWebVerification = false;
            var writeRuns = TaskRuns(runId, acceptance);
            var completeReads = CompleteFileReads(runId, acceptance);
            acceptance.VerifiedFileChanges = _session.Messages.Where(item => writeRuns.Contains(item.RunId))
                .Sum(VerifiedWorkspaceFileChanges);
            try
            {
                if (!waiting)
                    acceptance.MissingFiles = acceptance.ExpectedFiles.Where(path => !RefreshFile(path)).ToList();
                // A file can change during the final model wait, including files outside ExpectedFiles.
                foreach (var path in completeReads.Select(read => read.Target).Distinct(StringComparer.Ordinal))
                    RefreshFile(path);
                var frozen = _files.CaptureAuthority(completeReads.Select(read => read.Evidence));
                var reads = AssessReads(runId, acceptance, completeReads, frozen);
                acceptance.AcceptedCompleteFileReads = reads.CurrentCompleteFileReads;
                acceptance.PendingChangedFileReads = reads.PendingChangedFileReads;
                acceptance.VerifiedWebSnapshot = acceptance.NeedsWebVerification && AssessWebVerification(runId, acceptance, null);
                acceptance.NeedsOrderedWebVerification = reads.VerifyAfterReads;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                acceptance.Error = ex.Message;
            }
        }

        // ReadBytes also updates authority when the file has disappeared.
        private bool RefreshFile(string path)
        {
            try { _files.ReadBytes(_workspace, path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static string UnmetAcceptance(WorkspaceRunAcceptance acceptance)
        {
            if (acceptance.Error != null) return "Could not refresh acceptance evidence: " + acceptance.Error;
            var unmet = new List<string>();
            if (acceptance.BeforeChangeIssue != null) unmet.Add(acceptance.BeforeChangeIssue);
            if (acceptance.MissingFiles.Count > 0)
                unmet.Add("Missing required files: " + JsonConvert.SerializeObject(acceptance.MissingFiles));
            if (acceptance.AcceptedCompleteFileReads < acceptance.MinimumVerifiedReads)
                unmet.Add("Current complete file reads: " + acceptance.AcceptedCompleteFileReads + "/" + acceptance.MinimumVerifiedReads);
            if (acceptance.VerifiedFileChanges < acceptance.MinimumVerifiedWrites)
                unmet.Add("Verified file changes: " + acceptance.VerifiedFileChanges + "/" + acceptance.MinimumVerifiedWrites);
            if (acceptance.PendingChangedFileReads?.Count > 0)
                unmet.Add("Use core.read on each complete current file after its last change: " +
                    JsonConvert.SerializeObject(acceptance.PendingChangedFileReads) +
                    (acceptance.AfterChange == ChangedFileCheck.ReadThenVerify ? ". Then run web.verify" : ""));
            else if (acceptance.NeedsOrderedWebVerification && acceptance.VerifiedWebSnapshot)
                unmet.Add("Run web.verify after the required reads on a snapshot covering the changed files");
            else if (acceptance.NeedsWebVerification && !acceptance.VerifiedWebSnapshot)
                unmet.Add("Required browser checks have no passing verification on the current files; repair as needed and run web.verify");
            return unmet.Count == 0 ? null : string.Join(". ", unmet) + ".";
        }

        private static ToolResultWireReadResult ReadResult(ChatMessage fact)
        {
            return ToolResultHistoryReader.TryRead(fact, out var wire, out _) ? wire : null;
        }

        private static int VerifiedWorkspaceFileChanges(ChatMessage fact)
        {
            return FileChanges(fact).Count();
        }

        private static IEnumerable<(string Uri, bool Deleted, string Target)> FileChanges(ChatMessage fact)
        {
            var effect = fact.ResourceEffect;
            if (effect == null || !ResourceMutationToolCatalog.Owns(fact.ToolName)) yield break;
            var wire = ReadResult(fact);
            if (wire == null) yield break;
            // A partial patch can change individual files even when the overall call failed.
            if (fact.ToolName == ResourceMutationToolCatalog.Patch && effect.Targets != null)
            {
                foreach (var target in effect.Targets.Where(item => item.Status == ResourceTargetStatus.Changed))
                {
                    var uri = target.After?.Uri ?? target.Source?.Uri;
                    if (uri?.StartsWith("rna://file/", StringComparison.Ordinal) == true)
                        yield return (uri, false, target.Target);
                }
                yield break;
            }
            if (wire.Result.Status != ToolResultStatus.Ok ||
                (effect.Outcome != ResourceEffectOutcome.VerifiedChanged && effect.Outcome != ResourceEffectOutcome.Restored))
                yield break;
            foreach (var impact in effect.Impacts.Where(item => item.Identity.Uri.StartsWith("rna://file/", StringComparison.Ordinal)))
                yield return (impact.Identity.Uri, impact.After == null, null);
        }

        internal static bool PluginSourceHasUncheckedChanges(ChatSession session, string runId)
        {
            var uncheckedChanges = false;
            foreach (var fact in session.Messages.Where(item => item.RunId == runId))
            {
                if (fact.ToolName == "plugins.check" && ReadResult(fact)?.Result.Status == ToolResultStatus.Ok)
                    uncheckedChanges = false;
                else if (VerifiedWorkspaceFileChanges(fact) > 0)
                    uncheckedChanges = true;
            }
            return uncheckedChanges;
        }

        internal WorkspaceReadAcceptance ProjectReads(string runId, WorkspaceRunAcceptance acceptance,
            ResourceAuthoritySnapshotSet frozen)
        {
            if (acceptance == null || acceptance.MinimumVerifiedReads <= 0 && !acceptance.RequireChangedFileReads) return null;
            return AssessReads(runId, acceptance, CompleteFileReads(runId, acceptance), frozen);
        }

        private static HashSet<string> TaskRuns(string runId, WorkspaceRunAcceptance acceptance)
        {
            return new HashSet<string>(acceptance.PriorQuestionRunIds ?? new List<string>(), StringComparer.Ordinal) { runId };
        }

        private WorkspaceReadAcceptance AssessReads(string runId, WorkspaceRunAcceptance acceptance,
            IReadOnlyList<CompleteFileRead> completeReads, ResourceAuthoritySnapshotSet frozen)
        {
            var reducer = new EvidenceStateReducer();
            var current = completeReads.Where(read => reducer.IsCurrentExactText(read.Evidence, read.Evidence.Resource, frozen)).ToArray();
            var reads = current.Where(read => read.RunId == runId)
                .GroupBy(read => read.Evidence.Resource.Uri, StringComparer.Ordinal).Select(group => group.Last()).ToList();
            var result = new WorkspaceReadAcceptance
            {
                CurrentCompleteFileReads = reads.Count,
                MinimumCompleteFileReads = acceptance.MinimumVerifiedReads,
                RemainingCompleteFileReads = Math.Max(0, acceptance.MinimumVerifiedReads - reads.Count),
                ExpectedFilesWithoutCurrentRead = acceptance.ExpectedFiles.Except(
                    reads.Select(read => read.Target), StringComparer.Ordinal).ToArray()
            };
            if (!acceptance.RequireChangedFileReads) return result;

            // Replay terminal results in chat order. A later write reopens only its
            // own obligation. Extra reads after a valid check cannot undo that check.
            var runs = TaskRuns(runId, acceptance);
            var byMessage = current.ToLookup(read => read.MessageId, StringComparer.Ordinal);
            var changed = new Dictionary<string, string>(StringComparer.Ordinal);
            var readAfterChange = new Dictionary<string, ResourceRef>(StringComparer.Ordinal);
            var checkedAfterRead = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fact in _session.Messages.Where(item => runs.Contains(item.RunId)))
            {
                foreach (var change in FileChanges(fact))
                {
                    readAfterChange.Remove(change.Uri);
                    checkedAfterRead.Remove(change.Uri);
                    if (change.Deleted)
                    {
                        changed.Remove(change.Uri);
                        continue;
                    }
                    var evidence = fact.ResourceEvidence?.FirstOrDefault(item => item.Resource.Uri == change.Uri);
                    changed[change.Uri] = change.Target ?? ModelContextCompiler.CurrentSourceLabel(fact, evidence) ?? fact.ToolName;
                }
                foreach (var read in byMessage[fact.Id])
                    if (changed.ContainsKey(read.Evidence.Resource.Uri))
                        readAfterChange[read.Evidence.Resource.Uri] = read.Evidence.Resource;
                if (fact.RunId != runId || fact.ToolName != "web.verify" || !ToolProtocolMessages.IsResult(fact)) continue;
                checkedAfterRead.Clear();
                if (ReadResult(fact)?.Result.Status != ToolResultStatus.Ok) continue;
                foreach (var item in fact.ResourceEvidence)
                    if (readAfterChange.TryGetValue(item.Resource.Uri, out var read) && read.Revision == item.Resource.Revision)
                        checkedAfterRead.Add(item.Resource.Uri);
            }
            result.PendingChangedFileReads = changed.Where(pair => !readAfterChange.ContainsKey(pair.Key)).Select(pair => pair.Value).ToList();
            result.ReadAfterLastChange = readAfterChange.Keys.Select(uri => changed[uri]).ToArray();
            result.VerifyAfterReads = acceptance.AfterChange == ChangedFileCheck.ReadThenVerify && checkedAfterRead.Count != changed.Count;
            return result;
        }

        private sealed class CompleteFileRead
        {
            public string RunId { get; set; }
            public string MessageId { get; set; }
            public string Target { get; set; }
            public ResourceEvidence Evidence { get; set; }
        }

        // The final assessment and model projection use the same accepted read
        // facts and pure currency predicate. Neither grants model write authority.
        private IReadOnlyList<CompleteFileRead> CompleteFileReads(string runId, WorkspaceRunAcceptance acceptance)
        {
            var runs = acceptance.RequireChangedFileReads ? TaskRuns(runId, acceptance) : new HashSet<string> { runId };
            var reads = new List<CompleteFileRead>();
            foreach (var fact in _session.Messages.Where(item => runs.Contains(item.RunId) && item.ProtocolMessage &&
                item.ToolName == "core.read" && !string.IsNullOrWhiteSpace(item.ToolCallId)))
            {
                var wire = ReadResult(fact);
                if (wire?.Result.Status != ToolResultStatus.Ok) continue;
                var data = wire.Data.ToObject<ResourceReadProjection>();
                if (data?.Type != "file") continue;
                if (string.IsNullOrWhiteSpace(data.Target))
                    throw new InvalidDataException("Accepted file read has no semantic target.");
                foreach (var evidence in fact.ResourceEvidence ?? new List<ResourceEvidence>())
                    if (evidence != null && evidence.Complete && evidence.View == ResourceRepresentations.Text)
                        reads.Add(new CompleteFileRead { RunId = fact.RunId, MessageId = fact.Id, Target = data.Target, Evidence = evidence });
            }
            return reads;
        }

        private static string BeforeIssue(WorkspacePageCheck[] checks)
        {
            var missed = checks?.FirstOrDefault(check => check.State == WorkspacePageState.Missed);
            if (missed != null)
                return "The first edit already occurred without a proven original browser check of " + missed.EntryPath +
                    ". A later check cannot recover that order. Report the gap with an incomplete outcome.";
            var pending = checks?.FirstOrDefault(check => check.State == WorkspacePageState.Pending);
            return pending == null ? null : "Before editing, inspect the current original page " + pending.EntryPath +
                " with web.verify or open and inspect its working Browser source. A recorded page error counts as diagnosis.";
        }

        internal string CheckBeforeEdit(ToolExecutionContext execution, WorkspaceRunAcceptance acceptance,
            bool dispatch, CancellationToken token)
        {
            if (acceptance?.BeforeChange == null) return null;
            var checks = ProjectBefore(execution.RunId, acceptance, null, token);
            var issue = BeforeIssue(checks);
            if (issue != null || !dispatch) return issue;
            // Recheck after confirmation. A refused or no-op edit leaves no terminal
            // change, so the next attempt must independently validate currentness.
            foreach (var check in checks.Where(item => item.State == WorkspacePageState.Observed))
            {
                var page = acceptance.BeforeChange.Single(item => item.EntryPath == check.EntryPath);
                page.ObservationId = check.ObservationId;
                page.EditRunId = execution.RunId;
                page.EditCallId = execution.Call.Id;
            }
            return null;
        }

        private static bool IsEditBoundary(ChatMessage fact)
        {
            if (!ResourceMutationToolCatalog.Owns(fact.ToolName)) return false;
            return FileChanges(fact).Any() || fact.ResourceEffect?.Outcome == ResourceEffectOutcome.UnknownAfterDispatch ||
                ReadResult(fact)?.Result.Status == ToolResultStatus.Unknown;
        }

        internal WorkspacePageCheck[] ProjectBefore(string runId, WorkspaceRunAcceptance acceptance,
            ResourceAuthoritySnapshotSet frozen, CancellationToken token = default(CancellationToken))
        {
            if (acceptance?.BeforeChange == null) return null;
            var runs = TaskRuns(runId, acceptance);
            var observations = new List<ChatMessage>();
            ChatMessage firstEdit = null;
            foreach (var fact in _session.Messages.Where(item => runs.Contains(item.RunId) && ToolProtocolMessages.IsResult(item)))
            {
                if (IsEditBoundary(fact)) { firstEdit = fact; break; }
                if (fact.ToolName == "web.verify" || fact.ToolName == "browser.open") observations.Add(fact);
            }
            observations.Reverse();
            return acceptance.BeforeChange.Select(page => {
                ChatMessage observed = null;
                if (firstEdit == null)
                    observed = observations.FirstOrDefault(fact => CurrentPage(fact, page.EntryPath, frozen, token));
                else if (firstEdit.RunId == page.EditRunId && firstEdit.ToolCallId == page.EditCallId)
                    observed = observations.FirstOrDefault(fact => fact.Id == page.ObservationId);
                if (observed == null)
                    return new WorkspacePageCheck {
                        EntryPath = page.EntryPath,
                        State = firstEdit == null ? WorkspacePageState.Pending : WorkspacePageState.Missed
                    };
                return new WorkspacePageCheck {
                    EntryPath = page.EntryPath,
                    State = firstEdit == null ? WorkspacePageState.Observed : WorkspacePageState.Historical,
                    ObservationId = observed.Id,
                    Evidence = observed.EvidenceReference?.Alias,
                    Result = ReadResult(observed)?.Result.Status == ToolResultStatus.Ok ? "ok" : "page_error"
                };
            }).ToArray();
        }

        private bool CurrentPage(ChatMessage fact, string entryPath, ResourceAuthoritySnapshotSet frozen, CancellationToken token)
        {
            try
            {
                if (fact.ToolName == "browser.open")
                {
                    var page = fact.ResourceEvidence?.FirstOrDefault(item => item.WorkingPage != null)?.WorkingPage;
                    return page?.WorkspaceId == _workspace.WorkspaceId && page.EntryPath == entryPath &&
                        ReadResult(fact)?.Result.Status == ToolResultStatus.Ok &&
                        page.ContentRevision == WorkspaceHtmlVersionService.WorkingFingerprint(_workspaces, _files, _workspace.WorkspaceId, token);
                }
                var wire = ReadResult(fact);
                var record = Verification(fact, wire);
                if (record == null || record.EntryPath != entryPath || string.IsNullOrWhiteSpace(record.Browser)) return false;
                var observed = record.State == WebVerificationState.Passed && wire.Result.Status == ToolResultStatus.Ok ||
                    record.State == WebVerificationState.Failed && wire.Result.Status == ToolResultStatus.Error;
                return observed && CurrentSnapshot(fact, record, frozen);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException)
            {
                // Missing artifacts or a disconnected project cannot authorize the first edit.
                return false;
            }
        }

        internal WorkspaceWebAcceptance ProjectWeb(string runId, WorkspaceRunAcceptance acceptance,
            ResourceAuthoritySnapshotSet frozen)
        {
            if (acceptance?.NeedsWebVerification != true) return null;
            return new WorkspaceWebAcceptance { CurrentSnapshotVerified = AssessWebVerification(runId, acceptance, frozen) };
        }

        private bool AssessWebVerification(string runId, WorkspaceRunAcceptance acceptance,
            ResourceAuthoritySnapshotSet frozen)
        {
            var fact = _session.Messages.LastOrDefault(item => item.RunId == runId &&
                item.ProtocolMessage && item.ToolName == "web.verify" &&
                !string.IsNullOrWhiteSpace(item.ToolCallId));
            if (fact == null) return false;
            var wire = ReadResult(fact);
            if (wire?.Result.Status != ToolResultStatus.Ok) return false;
            var record = Verification(fact, wire);
            return record?.State == WebVerificationState.Passed && record.Checks?.Sha256 == acceptance.WebChecks?.Sha256 &&
                acceptance.ExpectedFiles.All(path => record.CheckedFiles.Contains(path, StringComparer.Ordinal)) &&
                CurrentSnapshot(fact, record, frozen);
        }

        private WebVerificationRecord Verification(ChatMessage fact, ToolResultWireReadResult wire)
        {
            if (wire?.Result.Resources.Count != 1) return null;
            var record = _snapshots.ReadVerification(_workspace, wire.Result.Resources.Single());
            if (record.Historical || record.Origin?.SessionId != _session.Id || record.Origin.RunId != fact.RunId ||
                record.Origin.ToolCallId != fact.ToolCallId || record.SnapshotId == null ||
                record.CheckedFiles.Count != (fact.ResourceEvidence?.Count ?? 0)) return null;
            return record;
        }

        private bool CurrentSnapshot(ChatMessage fact, WebVerificationRecord record, ResourceAuthoritySnapshotSet frozen)
        {
            var snapshot = _snapshots.ReadSnapshot(_workspace, record.SnapshotId);
            if (snapshot.EntryPath != record.EntryPath || snapshot.Files.Count != record.CheckedFiles.Count || snapshot.Files.Any(file => !fact.ResourceEvidence.Any(evidence =>
                evidence?.Resource?.Uri == file.Reference.Uri && evidence.Resource.Revision == file.Reference.Revision &&
                evidence.Payload?.Sha256 == file.Payload.Sha256))) return false;
            // Model projection uses the exact request authority. Final assessment
            // refreshes it after the last model wait, including non-text assets.
            if (frozen == null)
            {
                if (!record.CheckedFiles.All(RefreshFile)) return false;
                frozen = _files.CaptureAuthority(fact.ResourceEvidence);
            }
            var reducer = new EvidenceStateReducer();
            return fact.ResourceEvidence.All(evidence => evidence != null && evidence.Complete &&
                reducer.Reduce(evidence, frozen).State == EvidenceState.Current);
        }
    }

    internal sealed class WorkspaceReadAcceptance
    {
        [JsonProperty("pendingChangedFileReads", NullValueHandling = NullValueHandling.Ignore)]
        public List<string> PendingChangedFileReads { get; set; }
        [JsonProperty("readAfterLastChange", NullValueHandling = NullValueHandling.Ignore)]
        public IReadOnlyList<string> ReadAfterLastChange { get; set; }
        [JsonProperty("verifyAfterReads", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool VerifyAfterReads { get; set; }
        [JsonProperty("currentCompleteFileReads")] public int CurrentCompleteFileReads { get; set; }
        [JsonProperty("minimumCompleteFileReads")] public int MinimumCompleteFileReads { get; set; }
        [JsonProperty("remainingCompleteFileReads")] public int RemainingCompleteFileReads { get; set; }
        [JsonProperty("expectedFilesWithoutCurrentRead")] public IReadOnlyList<string> ExpectedFilesWithoutCurrentRead { get; set; }
    }

    internal enum WorkspacePageState { Pending, Observed, Historical, Missed }

    internal sealed class WorkspacePageCheck
    {
        [JsonProperty("entryPath")] public string EntryPath { get; set; }
        [JsonIgnore] public WorkspacePageState State { get; set; }
        [JsonProperty("state")] public string StateName => State.ToString().ToLowerInvariant();
        [JsonProperty("result", NullValueHandling = NullValueHandling.Ignore)] public string Result { get; set; }
        [JsonProperty("evidence", NullValueHandling = NullValueHandling.Ignore)] public string Evidence { get; set; }
        [JsonIgnore] public string ObservationId { get; set; }
    }

    internal sealed class WorkspaceWebAcceptance
    {
        [JsonProperty("currentSnapshotVerified")] public bool CurrentSnapshotVerified { get; set; }
    }
}
