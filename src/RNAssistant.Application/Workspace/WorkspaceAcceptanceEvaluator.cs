using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        internal WorkspaceAcceptanceEvaluator(WorkspaceFileService files, WorkspaceWebSnapshotStore snapshots,
            WorkspaceDescriptor workspace, ChatSession session)
        {
            _files = files;
            _snapshots = snapshots;
            _workspace = workspace;
            _session = session;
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
            acceptance.AcceptedCompleteFileReads = 0;
            acceptance.VerifiedWebSnapshot = false;
            var completeReads = CompleteFileReads(runId);
            var writeRuns = new HashSet<string>(acceptance.PriorQuestionRunIds ?? new List<string>(), StringComparer.Ordinal)
            { runId };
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
                acceptance.AcceptedCompleteFileReads = CurrentCompleteFileReads(completeReads, frozen).Count;
                acceptance.VerifiedWebSnapshot = acceptance.RequireWebVerification && AssessWebVerification(runId, acceptance, null);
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
            if (acceptance.MissingFiles.Count > 0)
                unmet.Add("Missing required files: " + JsonConvert.SerializeObject(acceptance.MissingFiles));
            if (acceptance.AcceptedCompleteFileReads < acceptance.MinimumVerifiedReads)
                unmet.Add("Current complete file reads: " + acceptance.AcceptedCompleteFileReads + "/" + acceptance.MinimumVerifiedReads);
            if (acceptance.VerifiedFileChanges < acceptance.MinimumVerifiedWrites)
                unmet.Add("Verified file changes: " + acceptance.VerifiedFileChanges + "/" + acceptance.MinimumVerifiedWrites);
            if (acceptance.RequireWebVerification && !acceptance.VerifiedWebSnapshot)
                unmet.Add("Required browser checks have no passing verification on the current files; repair as needed and run web.verify");
            return unmet.Count == 0 ? null : string.Join(". ", unmet) + ".";
        }

        private static ToolResultWireReadResult ReadResult(ChatMessage fact)
        {
            return ToolResultHistoryReader.TryRead(fact, out var wire, out _) ? wire : null;
        }

        private static int VerifiedWorkspaceFileChanges(ChatMessage fact)
        {
            var effect = fact.ResourceEffect;
            if (effect == null || !ResourceMutationToolCatalog.Owns(fact.ToolName)) return 0;
            var wire = ReadResult(fact);
            if (wire == null) return 0;
            // A partial patch can change individual files even when the overall call failed.
            if (fact.ToolName == ResourceMutationToolCatalog.Patch && effect.Targets != null)
                return effect.Targets.Count(target => target.Status == ResourceTargetStatus.Changed &&
                    (target.Source?.Uri.StartsWith("rna://file/", StringComparison.Ordinal) == true ||
                     target.After?.Uri.StartsWith("rna://file/", StringComparison.Ordinal) == true));
            if (wire.Result.Status != ToolResultStatus.Ok ||
                (effect.Outcome != ResourceEffectOutcome.VerifiedChanged && effect.Outcome != ResourceEffectOutcome.Restored))
                return 0;
            return effect.Impacts.Any(impact => impact.Identity.Uri.StartsWith("rna://file/", StringComparison.Ordinal)) ? 1 : 0;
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
            if (acceptance == null || acceptance.MinimumVerifiedReads <= 0) return null;
            var reads = CurrentCompleteFileReads(CompleteFileReads(runId), frozen);
            return new WorkspaceReadAcceptance
            {
                CurrentCompleteFileReads = reads.Count,
                MinimumCompleteFileReads = acceptance.MinimumVerifiedReads,
                RemainingCompleteFileReads = Math.Max(0, acceptance.MinimumVerifiedReads - reads.Count),
                ExpectedFilesWithoutCurrentRead = acceptance.ExpectedFiles.Except(
                    reads.Select(read => read.Target), StringComparer.Ordinal).ToArray()
            };
        }

        private sealed class CompleteFileRead
        {
            public string Target { get; set; }
            public ResourceEvidence Evidence { get; set; }
        }

        // The final assessment and model projection use the same accepted read
        // facts and pure currency predicate. Neither grants model write authority.
        private IReadOnlyList<CompleteFileRead> CompleteFileReads(string runId)
        {
            var reads = new List<CompleteFileRead>();
            foreach (var fact in _session.Messages.Where(item => item.RunId == runId && item.ProtocolMessage &&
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
                        reads.Add(new CompleteFileRead { Target = data.Target, Evidence = evidence });
            }
            return reads;
        }

        private static IReadOnlyList<CompleteFileRead> CurrentCompleteFileReads(
            IEnumerable<CompleteFileRead> reads, ResourceAuthoritySnapshotSet frozen)
        {
            var reducer = new EvidenceStateReducer();
            return reads.Where(read => reducer.IsCurrentExactText(read.Evidence, read.Evidence.Resource, frozen))
                .GroupBy(read => read.Evidence.Resource.Uri, StringComparer.Ordinal).Select(group => group.Last()).ToArray();
        }

        internal WorkspaceWebAcceptance ProjectWeb(string runId, WorkspaceRunAcceptance acceptance,
            ResourceAuthoritySnapshotSet frozen)
        {
            if (acceptance?.RequireWebVerification != true) return null;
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
            if (wire.Result.Resources.Count != 1) return false;
            var record = _snapshots.ReadVerification(_workspace, wire.Result.Resources.Single());
            if (record.State != WebVerificationState.Passed || record.Historical ||
                record.Origin?.SessionId != _session.Id || record.Origin.RunId != runId ||
                record.Origin.ToolCallId != fact.ToolCallId || record.Checks?.Sha256 != acceptance.WebChecks?.Sha256 ||
                record.CheckedFiles.Count != (fact.ResourceEvidence?.Count ?? 0) ||
                acceptance.ExpectedFiles.Any(path => !record.CheckedFiles.Contains(path, StringComparer.Ordinal))) return false;
            var snapshot = _snapshots.ReadSnapshot(_workspace, record.SnapshotId);
            if (snapshot.Files.Any(file => !fact.ResourceEvidence.Any(evidence =>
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
        [JsonProperty("currentCompleteFileReads")] public int CurrentCompleteFileReads { get; set; }
        [JsonProperty("minimumCompleteFileReads")] public int MinimumCompleteFileReads { get; set; }
        [JsonProperty("remainingCompleteFileReads")] public int RemainingCompleteFileReads { get; set; }
        [JsonProperty("expectedFilesWithoutCurrentRead")] public IReadOnlyList<string> ExpectedFilesWithoutCurrentRead { get; set; }
    }

    internal sealed class WorkspaceWebAcceptance
    {
        [JsonProperty("currentSnapshotVerified")] public bool CurrentSnapshotVerified { get; set; }
    }
}
