using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Runtime
{
    public sealed partial class WorkspaceConversationService
    {
        private static WorkspaceFileActivity FileActivity(string toolId, WorkspaceFileTarget target,
            ToolExecutionOutcome? outcome, ResourceEffect effect, ToolResult result = null)
        {
            if (!ResourceMutationToolCatalog.Owns(toolId)) return null;
            if (toolId == ResourceMutationToolCatalog.Patch && result != null)
            {
                PatchBatchResult batch = null;
                try { batch = JsonConvert.DeserializeObject<PatchBatchResult>(result.DataJson ?? "null"); }
                catch (JsonException) { }
                if (batch?.Type == "rnassistant.patch")
                    return new WorkspaceFileActivity { ToolId = toolId,
                        Effect = effect?.Outcome ?? (outcome == ToolExecutionOutcome.Unknown ? ResourceEffectOutcome.UnknownAfterDispatch : ResourceEffectOutcome.FailedNoEffect),
                        Diagnostic = batch.Diagnostic?.Bounded(),
                        Targets = (batch.Targets ?? new List<PatchTargetResult>()).Take(ResourcePatch.MaximumTargets).Select((t, i) => new PatchTargetResult {
                            Target = t.Target, Status = effect?.Targets?.ElementAtOrDefault(i)?.Status ?? t.Status,
                            WriteStarted = effect?.Targets?.ElementAtOrDefault(i)?.WriteStarted ?? t.WriteStarted,
                            Diagnostic = t.Diagnostic?.Bounded() }).ToArray() };
            }
            var state = effect?.Outcome;
            if (outcome == ToolExecutionOutcome.Unknown) state = ResourceEffectOutcome.UnknownAfterDispatch;
            if (state != ResourceEffectOutcome.VerifiedChanged && state != ResourceEffectOutcome.Restored &&
                state != ResourceEffectOutcome.UnknownAfterDispatch) return null;
            if (toolId == ResourceMutationToolCatalog.Patch && effect?.Targets != null)
                return new WorkspaceFileActivity { ToolId = toolId, Effect = state.Value,
                    Targets = effect.Targets.Take(ResourcePatch.MaximumTargets).Select(t => new PatchTargetResult {
                        Target = t.Target, Status = t.Status, WriteStarted = t.WriteStarted }).ToArray() };
            if (target?.Target?.Contains(": ") == true) return null;
            return new WorkspaceFileActivity { ToolId = toolId, Path = PresentationText(target?.Target, 1024),
                TargetPath = PresentationText(target?.Destination, 1024),
                PathsTruncated = target?.Target?.Length > 1024 || target?.Destination?.Length > 1024,
                Effect = state.Value };
        }

        private static string PresentationText(string value, int maximum)
        { return value != null && value.Length > maximum ? value.Substring(0, maximum) + " [truncated]" : value; }

        private static WorkspaceVerificationSummary VerificationSummary(WorkspaceWebSnapshotStore snapshots,
            WorkspaceDescriptor workspace, string sessionId, string runId, string callId,
            IReadOnlyList<ResourceRef> references)
        {
            if (references == null || references.Count != 1)
                return new WorkspaceVerificationSummary { Unavailable = true };
            try
            {
                var record = snapshots.ReadVerification(workspace, references[0]);
                if (record.Origin?.SessionId != sessionId || record.Origin.RunId != runId ||
                    record.Origin.ToolCallId != callId)
                    return new WorkspaceVerificationSummary { Unavailable = true };
                return new WorkspaceVerificationSummary
                {
                    VerificationId = record.Id, SnapshotId = record.SnapshotId, EntryPath = PresentationText(record.EntryPath, 1024),
                    EntryPathTruncated = record.EntryPath?.Length > 1024,
                    State = record.State, Historical = record.Historical, CheckedFiles = record.CheckedFiles.Count,
                    PassedChecks = record.CheckResults.Count(item => item.Status == WebCheckStatus.Passed),
                    FailedChecks = record.CheckResults.Count(item => item.Status == WebCheckStatus.Failed),
                    NotRunChecks = record.CheckResults.Count(item => item.Status == WebCheckStatus.NotRun)
                };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is InvalidOperationException || ex is ArgumentException || ex is JsonException)
            { return new WorkspaceVerificationSummary { Unavailable = true }; }
        }

        private WorkspaceFileTarget ReadFileTarget(ChatMessage call)
        {
            if (call.ArgumentPayload != null)
                return WorkspaceFileTarget.Read(call.ToolName, _storage.Payloads.ReadText(call.ArgumentPayload.ToBlobReference()));

            var accepted = ConversationResponseHistoryReader.Read(call);
            return accepted.Success && accepted.Response.ToolCalls.Count == 1
                ? WorkspaceFileTarget.Read(call.ToolName, accepted.Response.ToolCalls[0].ArgumentsJson)
                : null;
        }

        private WorkspaceRunPresentation Presentation(WorkspaceDescriptor workspace, ChatSession session)
        {
            var presentation = new WorkspaceRunPresentation();
            var run = session.LastRun;
            if (run == null) return presentation;
            var runs = new HashSet<string>(run.WorkspaceAcceptance?.PriorQuestionRunIds ?? new List<string>(),
                StringComparer.Ordinal) { run.RunId };
            // Retain at most 32 operations while scanning the existing projection;
            // do not materialize a second unbounded task history for presentation.
            var kept = new List<ChatMessage>(32);
            var pending = new HashSet<(string Run, string Call, string Tool)>();
            var targets = new Dictionary<(string Run, string Call, string Tool), WorkspaceFileTarget>();
            ChatMessage verification = null;
            for (var i = session.Messages.Count - 1; i >= 0; i--)
            {
                var item = session.Messages[i];
                if (presentation.FilesTruncated && verification != null && pending.Count == 0) break;
                if (!runs.Contains(item.RunId)) continue;
                var key = (item.RunId, item.ToolCallId, item.ToolName);
                if (item.AcceptedCallOrigin != null && pending.Remove(key))
                    targets.Add(key, ReadFileTarget(item));
                if (!ToolProtocolMessages.IsResult(item)) continue;
                if (verification == null && item.ToolName == "web.verify") verification = item;
                if (ResourceMutationToolCatalog.Owns(item.ToolName) &&
                    (item.ResourceEffect?.Outcome == ResourceEffectOutcome.VerifiedChanged ||
                     item.ResourceEffect?.Outcome == ResourceEffectOutcome.Restored ||
                     item.ResourceEffect?.Outcome == ResourceEffectOutcome.UnknownAfterDispatch ||
                     item.ExecutionProgress?.Outcome == ToolExecutionOutcome.Unknown ||
                     item.ToolName == ResourceMutationToolCatalog.Patch))
                {
                    if (kept.Count == 32) { presentation.FilesTruncated = true; continue; }
                    kept.Add(item);
                    if (item.ToolName != ResourceMutationToolCatalog.Patch) pending.Add(key);
                }
            }
            kept.Reverse();
            presentation.Files = kept.Select(item => {
                ToolResultWireReadResult wire; string error;
                var result = ToolResultHistoryReader.TryRead(item, out wire, out error) ? wire.Result : null;
                targets.TryGetValue((item.RunId, item.ToolCallId, item.ToolName), out var target);
                return FileActivity(item.ToolName, target, item.ExecutionProgress?.Outcome, item.ResourceEffect, result);
            }).Where(item => item != null).ToArray();
            if (verification != null)
                presentation.LatestVerification = VerificationSummary(_storage.WebSnapshots, workspace, session.Id,
                    verification.RunId, verification.ToolCallId, verification.ResourceRefs);
            return presentation;
        }
    }
}
