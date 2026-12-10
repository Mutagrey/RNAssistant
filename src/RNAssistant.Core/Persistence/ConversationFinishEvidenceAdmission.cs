using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;

namespace RNAssistant.Core.Persistence
{
    internal sealed class FinishReplyReceipt
    {
        internal (string Chat, string Run, string Call)? RequestedBy { get; }
        internal bool Assignment { get; }
        internal AgentAssignmentOutcome? Outcome { get; }

        internal FinishReplyReceipt(string chat, string run, string call, bool expectReply, bool assignment,
            AgentAssignmentOutcome? outcome)
        {
            Assignment = assignment;
            Outcome = outcome;
            // Only a terminal report answers an assignment. Progress may arrive
            // earlier, and several requests may share the same pair of chats.
            if (assignment ? outcome.HasValue : expectReply) RequestedBy = (chat, run, call);
        }
    }

    public sealed class FinishEvidenceSnapshot
    {
        public SessionEventPosition Head { get; private set; }
        public IReadOnlyList<string> RetainedMessageIds { get; private set; }
        internal IReadOnlyList<ConversationFinishEvidenceAdmission.Fact> Facts { get; private set; }
        internal IReadOnlyDictionary<string, FinishReplyReceipt> Replies { get; private set; }
        internal FinishEvidenceSnapshot(SessionEventPosition head, IReadOnlyList<ConversationFinishEvidenceAdmission.Fact> facts,
            IReadOnlyList<string> retainedMessageIds, IReadOnlyDictionary<string, FinishReplyReceipt> replies = null)
        {
            Head = head;
            Facts = facts;
            RetainedMessageIds = retainedMessageIds;
            Replies = replies ?? new Dictionary<string, FinishReplyReceipt>();
        }
    }

    // The store validates the stream and selects canonical events through its
    // existing disposable index. Only cited calls hydrate their accepted bodies.
    // A delivered alias or an index row alone never establishes a terminal fact.
    public static class ConversationFinishEvidenceAdmission
    {
        public static FinishAdmission Evaluate(IEventStore store, ChatSession session,
            string runId, string turnId, IReadOnlyList<string> acceptedCallIds,
            IReadOnlyList<ConversationResultClaim> results, ChatBlobStore payloads, IReadOnlyList<string> deliveredReferences)
        {
            if (store == null || session == null || !session.UsesCurrentProtocol || string.IsNullOrWhiteSpace(runId) ||
                string.IsNullOrWhiteSpace(turnId) || acceptedCallIds == null || results == null || deliveredReferences == null)
                throw new ArgumentException("Current run/session and canonical evidence reader are required.");
            if (results.Any(item => item == null) || acceptedCallIds.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException("Invalid finish proposal or accepted call identity.");
            var expected = new HashSet<string>(acceptedCallIds, StringComparer.Ordinal);
            if (expected.Count != acceptedCallIds.Count) throw new InvalidOperationException("Current accepted calls are ambiguous.");
            var references = results.SelectMany(item => item.Evidence).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var delivered = new HashSet<string>(deliveredReferences, StringComparer.OrdinalIgnoreCase);
            // The hint limit must never hide a delivered reply from admission.
            var selection = references.Concat(deliveredReferences.Take(16))
                .Concat(delivered.Where(id => id.StartsWith("m-", StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var snapshot = store.ReadFinishEvidence(session, runId, selection);
            if (snapshot?.Head == null || snapshot.Head.SessionId != session.Id || snapshot.Head.Sequence != session.Revision ||
                snapshot.Head.Hash != session.StorageHeadHash)
                throw new InvalidOperationException("Canonical finish evidence is not current.");
            var retained = new HashSet<string>(snapshot.RetainedMessageIds, StringComparer.Ordinal);
            var facts = snapshot.Facts;
            var calls = facts.Where(fact => fact.Kind == SessionOperationTypes.ToolCallRecorded)
                .GroupBy(fact => fact.CallId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
            var terminals = facts.Where(fact => fact.Kind == SessionOperationTypes.ToolExecutionFinished)
                .GroupBy(fact => fact.CallId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
            var byAlias = terminals.Values.Where(fact => fact.Reference != null)
                .ToDictionary(fact => fact.Reference, fact => fact, StringComparer.OrdinalIgnoreCase);
            var current = calls.Values.Where(fact => fact.RunId == runId).ToArray();
            if (current.Length != expected.Count || current.Any(fact => fact.TurnId != turnId || !expected.Contains(fact.CallId)))
                throw new InvalidOperationException("Durable current-run accepted calls differ from kernel state.");
            var replies = snapshot.Replies.Where(pair => delivered.Contains(pair.Key)).ToArray();
            var answers = replies.Where(pair => pair.Value.RequestedBy.HasValue)
                .ToLookup(pair => pair.Value.RequestedBy.Value, pair => pair.Key);
            var available = string.Join(", ", replies
                .Select(pair => pair.Key + (pair.Value.Outcome.HasValue ? " (assignment report: " + pair.Value.Outcome + ")" : " (reply received)"))
                .Concat(byAlias.Values.Where(fact => delivered.Contains(fact.Reference) && retained.Contains(fact.Message.Id))
                    .Select(fact => fact.Reference + " (" + fact.Message.Activity.ToolId + ": " + fact.Message.ExecutionProgress.Outcome + ")"))
                .Take(16));
            var hint = available.Length == 0 ? " No terminal references are available in this request." :
                " Available terminal references: " + available + ". Correct the citation without repeating tools.";
            foreach (var reference in references)
            {
                var claimIndex = Enumerable.Range(0, results.Count).First(index =>
                    results[index].Evidence.Contains(reference, StringComparer.OrdinalIgnoreCase));
                if (!byAlias.TryGetValue(reference, out var terminal) && !snapshot.Replies.ContainsKey(reference))
                    return FinishAdmission.Reject("unknown_evidence", "results[" + claimIndex + "].evidence: " + reference +
                        " is not a retained eligible tool result or correlated reply of this chat. T/R are not evidence." + hint, claimIndex);
                if (!delivered.Contains(reference))
                    return FinishAdmission.Reject("undelivered_evidence", "results[" + claimIndex + "].evidence: " + reference +
                        " was not delivered in this request." + hint, claimIndex);
                if (terminal == null) continue;
                Fact call;
                if (!calls.TryGetValue(terminal.CallId, out call) || !retained.Contains(call.Message.Id) || !retained.Contains(terminal.Message.Id))
                    return FinishAdmission.Reject("unknown_evidence", "results[" + claimIndex + "].evidence: " + reference +
                        " no longer belongs to the retained chat history." + hint, claimIndex);
                ValidateSelected(call, terminal, facts, payloads);
            }
            // Missing current terminals cannot turn a damaged/incomplete index
            // into evidence-free success. Service-only completed work stays valid.
            if (expected.Any(id => !terminals.ContainsKey(id)))
                return FinishAdmission.Reject("nonterminal_evidence", "An accepted call has no canonical terminal result.");
            var currentEligible = terminals.Values.Any(fact => fact.RunId == runId && fact.Reference != null);
            if (currentEligible && results.Count == 0)
                return FinishAdmission.Reject("missing_finish_results", "Report the outcomes of the accepted calls." + hint);
            if (currentEligible && !references.Any(byAlias.ContainsKey))
                return FinishAdmission.Reject("missing_finish_evidence", "Cite at least one delivered eligible tool result (E1, E2)." + hint);
            for (var index = 0; index < results.Count; index++)
            {
                var claim = results[index];
                if (claim.Assessment != ConversationAssessment.Satisfied) continue;
                foreach (var id in claim.Evidence)
                {
                    if (!snapshot.Replies.TryGetValue(id, out var reply) || !reply.Assignment ||
                        reply.Outcome == AgentAssignmentOutcome.Completed) continue;
                    var status = reply.Outcome.HasValue ? "reported as " + reply.Outcome : "answered without a completion report";
                    return FinishAdmission.Reject("contradictory_assessment", "results[" + index + "] cites an assignment " +
                        status + ". Describe the limitation or cite the successful result that fulfilled the requirement.", index);
                }
                var tools = claim.Evidence.Where(byAlias.ContainsKey).ToArray();
                if (tools.Length > 0 && tools.All(id => byAlias[id].Message.ExecutionProgress.ObservedAfterInput))
                    return FinishAdmission.Reject("contradictory_assessment", "This evidence confirms completed Browser input and an observation. " +
                        "Cite a result that verifies the requested condition, or report the observed limitation.", index);
                var invalid = tools.FirstOrDefault(id => byAlias[id].Message.ExecutionProgress.Outcome != ToolExecutionOutcome.Ok);
                if (invalid != null)
                {
                    var progress = byAlias[invalid].Message.ExecutionProgress;
                    var guidance = progress.OpaqueActionCompleted
                        ? "A normal opaque return proves invocation only. Report the effect as unverified or partially_satisfied, or cite an observation that verifies it."
                        : "Only successful results can support satisfied. Describe earlier failures in message. " +
                          "If a required initial check reproduced a defect, report that observation in message. Group it with the repair and cite the later successful verification for the fix. " +
                          "If work remains, continue or report the limitation.";
                    return FinishAdmission.Reject("contradictory_assessment", "results[" + index + "].assessment=satisfied cites " +
                        invalid + " (" + progress.Outcome + "). " + guidance +
                        " Do not repeat an accepted operation merely to change its citation.", index);
                }
                foreach (var id in tools)
                {
                    var dispatch = byAlias[id];
                    var candidates = answers[(dispatch.ChatId, dispatch.RunId, dispatch.CallId)];
                    if (!candidates.Any() || candidates.Any(reply => references.Contains(reply, StringComparer.OrdinalIgnoreCase))) continue;
                    return FinishAdmission.Reject("missing_finish_evidence", "results[" + index + "] cites " + id +
                        " for dispatch. Also account for the delivered response in results and cite its incoming message_id (" +
                        string.Join(", ", candidates.Take(4)) +
                        "). Check its outcome. Keep external effects separate. Do not resend or wait for an already delivered reply.", index);
                }
            }
            return FinishAdmission.Allow();
        }

        private static void ValidateSelected(Fact call, Fact terminal, IReadOnlyList<Fact> facts, ChatBlobStore payloads)
        {
            var message = call.Message;
            var origin = message.AcceptedCallOrigin;
            var activity = terminal.Message.Activity;
            var progress = terminal.Message.ExecutionProgress;
            if (origin == null || !message.ProtocolMessage || message.ResponseProtocolVersion != ConversationResponse.ProtocolVersion ||
                string.IsNullOrWhiteSpace(origin.StepId) || string.IsNullOrWhiteSpace(origin.ModelAttemptId) || origin.CallIndex < 0 ||
                message.ToolCallReference?.Kind != ModelReferenceKind.ToolCall || message.EvidenceReference != null ||
                string.IsNullOrWhiteSpace(message.ToolName) || message.RunId != call.RunId ||
                terminal.RunId != call.RunId || terminal.TurnId != call.TurnId ||
                terminal.Message.RunId != terminal.RunId || activity?.RunId != call.RunId ||
                activity.ToolCallId != call.CallId || activity.ToolId != message.ToolName || activity.StepId != origin.StepId ||
                terminal.Message.ToolCallReference?.Kind != ModelReferenceKind.ToolCall ||
                terminal.Message.ToolCallReference?.Alias != message.ToolCallReference.Alias ||
                terminal.Message.EvidenceReference?.Kind != ModelReferenceKind.Evidence || progress == null ||
                progress.EvidenceEligibility != EvidenceEligibility.Eligible ||
                !Enum.IsDefined(typeof(ToolExecutionOutcome), progress.Outcome) || progress.Outcome == ToolExecutionOutcome.AwaitingConfirmation)
                throw new InvalidOperationException("Selected evidence disagrees with its canonical call/terminal identity.");
            var full = AcceptedCallPayloadService.Hydrate(message, payloads);
            var parsed = ConversationResponseHistoryReader.Read(full);
            if (!parsed.Success || parsed.Response.ToolCalls.Count != 1 || parsed.Response.ToolCalls[0].Id != call.CallId ||
                parsed.Response.ToolCalls[0].Name != message.ToolName)
                throw new InvalidOperationException("Selected accepted call body disagrees with its metadata.");
            if (call.Seed && terminal.Seed && call.Sequence == terminal.Sequence && call.Position < terminal.Position) return;
            if (call.Seed || terminal.Seed || call.Sequence > terminal.Sequence ||
                call.Sequence == terminal.Sequence && call.Position >= terminal.Position)
                throw new InvalidOperationException("Selected terminal precedes its accepted call.");
            if (progress.Outcome != ToolExecutionOutcome.NotDispatched && !facts.Any(start =>
                start.Kind == SessionOperationTypes.ToolExecutionStarted && start.CallId == call.CallId &&
                start.RunId == call.RunId && start.TurnId == call.TurnId && start.Message.Activity?.RunId == call.RunId &&
                start.Message.Activity?.ToolId == message.ToolName && start.Message.Activity?.StepId == origin.StepId &&
                (start.Sequence > call.Sequence || start.Sequence == call.Sequence && start.Position > call.Position) &&
                (start.Sequence < terminal.Sequence || start.Sequence == terminal.Sequence && start.Position < terminal.Position)))
                throw new InvalidOperationException("Selected terminal has no canonical dispatch boundary.");
        }

        internal sealed class Fact
        {
            internal string Kind, ChatId, RunId, TurnId;
            internal ChatMessage Message;
            internal bool Seed;
            internal int Position;
            internal long Sequence;
            internal string CallId { get { return Message.ToolCallId ?? Message.Activity?.ToolCallId; } }
            internal string Reference { get { return Kind == SessionOperationTypes.ToolExecutionFinished ? Message.EvidenceReference?.Alias : null; } }
        }

        internal static IEnumerable<Fact> Facts(SessionEvent item, ISet<int> positions = null)
        {
            if (item.Type == SessionEventTypes.SessionCreated || item.Type == SessionEventTypes.SessionForked)
            {
                if ((int?)item.Data?["ReferenceContractVersion"] != ConversationResponse.ReferenceContractVersion) yield break;
                var messages = item.Data?["Messages"] as JArray ?? new JArray();
                foreach (var index in positions == null ? Enumerable.Range(0, messages.Count) : positions.OrderBy(value => value))
                {
                    if (index < 0 || index >= messages.Count) continue;
                    var message = messages[index].ToObject<ChatMessage>();
                    var kind = message.AcceptedCallOrigin != null ? SessionOperationTypes.ToolCallRecorded :
                        message.Activity != null && message.ExecutionProgress != null && message.ExecutionProgress.Outcome != ToolExecutionOutcome.AwaitingConfirmation
                            ? SessionOperationTypes.ToolExecutionFinished : null;
                    if (kind == null) continue;
                    // The canonical fork seed owns copied bindings. It neither
                    // invents a new dispatch nor reallocates T/E references.
                    yield return new Fact { Kind = kind, Message = message, Seed = true, Position = index,
                        Sequence = item.Sequence, RunId = message.RunId,
                        TurnId = (string)item.Data?["LastRun"]?["RunId"] == message.RunId ? (string)item.Data?["LastRun"]?["TurnId"] : null };
                }
                yield break;
            }
            if (!item.IsConversationCommit) yield break;
            var operations = item.CommitOperations;
            if (operations == null) throw new InvalidOperationException("Run commit has no typed operations.");
            foreach (var index in positions == null ? Enumerable.Range(0, operations.Count) : positions.OrderBy(value => value))
            {
                if (index < 0 || index >= operations.Count) continue;
                var operation = operations[index];
                var kind = (string)operation["Type"];
                if (kind != SessionOperationTypes.ToolCallRecorded && kind != SessionOperationTypes.ToolExecutionStarted &&
                    kind != SessionOperationTypes.ToolExecutionFinished) continue;
                var message = operation["Data"]?["Value"]?.ToObject<ChatMessage>();
                if (message == null) throw new InvalidOperationException("Tool fact lacks its canonical message.");
                if (kind == SessionOperationTypes.ToolExecutionFinished && message.ExecutionProgress?.Outcome == ToolExecutionOutcome.AwaitingConfirmation) continue;
                yield return new Fact { Kind = kind, Message = message, Position = index,
                    Sequence = item.Sequence, RunId = item.RunId, TurnId = item.TurnId };
            }
        }
    }
}
