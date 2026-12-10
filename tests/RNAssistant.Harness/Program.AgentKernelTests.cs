using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private const string KernelFixtureFinishReason = "Report the observed runtime outcome.";

        private static AgentResponseDraft KernelResponse(params ToolCallDraft[] calls)
        {
            return calls.Length == 0
                ? new AgentResponseDraft(ConversationResponse.FinishAction, KernelFixtureFinishReason,
                    "Done; all changes applied.", results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed)
                : new AgentResponseDraft(ConversationResponse.ExecuteAction, "Execute the requested call.",
                    "", calls: calls);
        }

        private static ToolCallDraft KernelCall(string name = "write", string argumentsJson = "{}")
        {
            return new ToolCallDraft(name, argumentsJson);
        }

        private static ToolExecutionRecord KernelRecord(ToolExecutionContext context,
            ToolExecutionOutcome outcome = ToolExecutionOutcome.Ok, bool awaitingUser = false,
            ToolRecoveryContract recovery = null,
            IReadOnlyList<ResourceEvidence> resourceEvidence = null, ResourceEffect resourceEffect = null)
        {
            var pending = outcome == ToolExecutionOutcome.AwaitingConfirmation;
            return new ToolExecutionRecord(context, outcome, context.StartedUtc.AddMilliseconds(1),
                "Runtime evidence.", "{\"source\":\"runtime\"}", mayHaveDispatched: !pending,
                pendingId: pending ? "pending-" + context.Call.Id : null, awaitingUser: awaitingUser,
                recovery: recovery, resourceEvidence: resourceEvidence, resourceEffect: resourceEffect);
        }

        private static string KernelCounts(RunSummary summary)
        {
            var c = summary.ToolCounts;
            return string.Join(",", c.ReadOk, c.ReadError, c.WriteOk, c.WriteError, c.WriteUnknown);
        }

        private static async Task KernelAggregatesOutcome(string tool, ToolExecutionOutcome outcome,
            ExecutionHealth health, string counts)
        {
            var f = new KernelFixture(KernelResponse(KernelCall(tool)), KernelResponse());
            f.Tools.OnExecute = (context, token) => Task.FromResult(InspectedKernelRecord(context, outcome));
            var result = await f.RunAsync(limits: new AgentRunLimits(2, 10));
            var needsInspection = outcome == ToolExecutionOutcome.Unknown && f.Tools.Policies[tool].Policy.ExecutionClass != ToolExecutionClass.OpaqueAction;
            AssertEqual(needsInspection ? RunLifecycle.Failed : RunLifecycle.Completed,
                result.Summary.Lifecycle, "unknown effect requires inspection before finish");
            AssertEqual(health, result.Summary.ExecutionHealth, "runtime evidence owns health");
            AssertEqual(counts, KernelCounts(result.Summary), "actual tool counts");
            if (outcome != ToolExecutionOutcome.Unknown)
            {
                AssertEqual("Done; all changes applied.", result.Summary.AssistantMessage, "narrative remains separate");
                var finish = result.AcceptedMessages.Single(message => message.Action == ConversationResponse.FinishAction);
                AssertEqual(f.Tools.Calls.Single().Call.Id, finish.Results.Single().Evidence.Single(),
                    "fixture finish cites the current run's terminal call");
                AssertEqual(outcome == ToolExecutionOutcome.Ok ? ConversationAssessment.Satisfied :
                    ConversationAssessment.NotSatisfied, finish.Results.Single().Assessment,
                    "fixture assessment follows runtime outcome");
            }
            else if (needsInspection)
                AssertEqual("iteration_limit", result.Summary.Reason, "unknown effect cannot be narrated into success");
            AssertEqual(1, f.Tools.Calls.Count, "no tool retry");
            AssertEqual(AgentRunEventKind.SummaryChanged, f.Store.Events.Last().Kind, "terminal summary is last");
            AssertEqual(counts, KernelCounts(f.Store.Events.Last().Summary), "append receives authoritative summary");
        }

        private static async Task KernelPreservesCumulativeHealth(ToolExecutionOutcome first, ToolExecutionOutcome second,
            ExecutionHealth health, string counts)
        {
            var f = new KernelFixture(KernelResponse(KernelCall()),
                KernelResponse(KernelCall(argumentsJson: "{\"attempt\":2}")),
                KernelResponse());
            var outcomes = new Queue<ToolExecutionOutcome>(new[] { first, second });
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, outcomes.Dequeue()));
            var result = await f.RunAsync();
            AssertEqual(health, result.Summary.ExecutionHealth, "later successes cannot clear earlier evidence");
            AssertEqual(counts, KernelCounts(result.Summary), "both executions counted once");
            AssertEqual(3, f.Model.Requests.Count, "ordinary next step without automatic retry");
            var firstFact = f.Store.Events.First(e => e.Kind == AgentRunEventKind.ToolCompleted);
            AssertEqual(1, firstFact.Summary.ToolStepsUsed, "earlier summary snapshot is unchanged");
        }

        private static async Task KernelNarrativeCannotClaimEffects()
        {
            foreach (var message in new[] { "completed", "blocked", "refused" })
            {
                var f = new KernelFixture(new AgentResponseDraft(ConversationResponse.FinishAction,
                    "No tool effect is claimed.", message, results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed));
                var result = await f.RunAsync();
                AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "wording is not runtime lifecycle");
                AssertEqual(ExecutionHealth.Clean, result.Summary.ExecutionHealth, "no effects is not an error");
                AssertEqual("0,0,0,0,0", KernelCounts(result.Summary), "no invented writes");
                AssertEqual(message, result.Summary.AssistantMessage, "narrative preserved");
            }
        }

        private static async Task KernelCompletionRejectionContinues()
        {
            const string unmet = "Current complete file reads: 0/1.";
            var f = new KernelFixture();
            var responses = new Queue<AgentModelResult>(new[] {
                AgentModelResult.RejectCompletion(KernelResponse(), FinishAdmission.Reject("workspace_acceptance_unmet", unmet), "finish-attempt"),
                AgentModelResult.Accepted(KernelResponse(KernelCall("read"))),
                AgentModelResult.Accepted(KernelResponse()) });
            f.Model.OnSend = (request, token) => Task.FromResult(responses.Dequeue());
            var result = await f.RunAsync();
            AssertEqual("model_finish", result.Summary.Reason, "verified completion can follow rejection in the same run");
            AssertEqual(3, result.Summary.IterationsUsed, "rejected completion spends one ordinary iteration");
            AssertEqual(1, result.Summary.ToolStepsUsed, "rejection does not fabricate a tool step");
            AssertEqual(1, f.Model.Requests[1].AcceptedMessages.Count, "rejected done never enters accepted history");
            AssertEqual(unmet, f.Model.Requests[1].CompletionFeedback, "next fresh request receives the concrete requirements");
            AssertEqual(ModelRequestCauseKind.CompletionRejected, f.Model.Requests[1].RequestCause.Kind, "finish correction is distinct from an API retry");
            AssertEqual("finish-attempt", f.Model.Requests[1].RequestCause.SourceModelAttemptId, "diagnostics retain the exact rejected finish source");
            AssertEqual("workspace_acceptance_unmet: " + unmet, f.Model.Requests[1].RequestCause.Feedback, "diagnostics expose the typed code and feedback");
            AssertTrue(f.Model.Requests[2].RequestCause == null, "ordinary next action is not a retry");
            AssertEqual<string>(null, f.Model.Requests[2].CompletionFeedback, "a useful accepted response clears the previous rejection");
            var rejection = f.Store.Events.Single(e => e.Summary.Reason == "completion_requirements_unmet");
            AssertEqual(RunLifecycle.Running, rejection.Summary.Lifecycle, "rejection is durable nonterminal evidence");
            AssertEqual("workspace_acceptance_unmet: " + unmet, rejection.Summary.AssistantMessage, "evidence records unmet requirements instead of a success claim");
            AssertEqual(2, f.Store.Events.Count(e => e.Kind == AgentRunEventKind.ResponseAccepted), "only read and final completion are accepted");
            await KernelPartialFinishRecheck();
        }

        private static async Task KernelPartialFinishRecheck()
        {
            var premature = new AgentResponseDraft(ConversationResponse.FinishAction,
                "I found fixable defects and will correct them next.", "The review is incomplete.",
                results: new[] { new ConversationResultClaim("Source reviewed; fixes remain.",
                    new[] { "call_1" }, ConversationAssessment.PartiallySatisfied) },
                outcome: ConversationOutcome.Partial);
            var f = new KernelFixture(KernelResponse(KernelCall("read")), premature,
                KernelResponse(KernelCall("write")), KernelResponse());
            var result = await f.RunAsync();
            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle,
                "a feasible next action continues in the same run after partial finish recheck");
            AssertEqual(4, result.Summary.IterationsUsed, "recheck consumes one bounded model iteration");
            AssertEqual(2, f.Tools.Calls.Count, "read and subsequent fix each execute once");
            AssertEqual(ModelProtocolWire.PartialFinishRecheckGuidance, f.Model.Requests[2].CompletionFeedback,
                "model receives a concrete choice to act or explain the obstacle");
            AssertEqual(0, f.Model.Requests[2].AcceptedMessages.Count(m => m.Action == ConversationResponse.FinishAction),
                "premature partial is not accepted as final history");
            AssertEqual(1, f.Store.Events.Count(e => e.Summary.Reason == "partial_finish_recheck"),
                "recheck has a visible durable boundary");
            AssertEqual(ConversationOutcome.Completed,
                result.AcceptedMessages.Single(m => m.Action == ConversationResponse.FinishAction).Outcome.Value,
                "the final model assessment follows the corrective tool result");

            var blocked = new KernelFixture(KernelResponse(KernelCall("read")), KernelResponse(KernelCall("write")), premature);
            blocked.Tools.OnExecute = (context, token) => Task.FromResult(context.Call.Name == "read"
                ? KernelRecord(context, ToolExecutionOutcome.Ok)
                : KernelRecord(context, ToolExecutionOutcome.Error,
                    recovery: new ToolRecoveryContract(ToolFailureKind.ToolDefect, ToolRetryPolicy.None)));
            var partial = await blocked.RunAsync();
            AssertEqual("model_finish", partial.Summary.Reason, "a terminal tool defect permits an honest partial");
            AssertEqual(3, blocked.Model.Requests.Count, "no extra recheck after a terminal runtime blocker");

            foreach (var limits in new[] { new AgentRunLimits(3, 3), new AgentRunLimits(2, 3),
                new AgentRunLimits(3, 1) })
            {
                var honest = new KernelFixture(KernelResponse(KernelCall("read")), premature, premature);
                var stopped = await honest.RunAsync(limits: limits);
                AssertEqual(RunLifecycle.Completed, stopped.Summary.Lifecycle,
                    "an honest partial remains a valid terminal answer");
                AssertEqual(ConversationOutcome.Partial,
                    stopped.AcceptedMessages.Single(m => m.Action == ConversationResponse.FinishAction).Outcome.Value,
                    "partial assessment is retained when no further action follows");
                AssertEqual(limits.MaxIterations == 3 && limits.MaxToolSteps == 3 ? 3 : 2,
                    honest.Model.Requests.Count, "recheck never exceeds remaining iteration or tool budget");
                AssertEqual(1, honest.Tools.Calls.Count, "recheck does not replay the earlier read");
            }
        }

        private static async Task KernelCompletionRejectionStops()
        {
            foreach (var boundary in new[] { "limit", "cancel", "append" })
            using (var cancellation = new CancellationTokenSource())
            {
                var f = new KernelFixture();
                f.Model.OnSend = (request, token) => Task.FromResult(AgentModelResult.RejectCompletion(KernelResponse(),
                    FinishAdmission.Reject("workspace_acceptance_unmet", "Missing required file.")));
                f.Store.OnAppended = fact => {
                    if (boundary == "cancel" && fact.Summary.Reason == "completion_requirements_unmet") cancellation.Cancel();
                };
                f.Store.FailOn = fact => boundary == "append" && fact.Summary.Reason == "completion_requirements_unmet";
                try
                {
                    var result = await f.RunAsync(cancellation.Token, new AgentRunLimits(2, 1));
                    AssertTrue(boundary != "append", "a failed evidence append must stop the run");
                    AssertEqual(boundary == "limit" ? "iteration_limit" : "cancelled", result.Summary.Reason, "existing budgets and cancellation govern continuation");
                    AssertEqual(boundary == "limit" ? 2 : 1, result.Summary.IterationsUsed, "repeated done cannot reset the budget");
                }
                catch (RunStoreException) { AssertEqual("append", boundary, "only injected persistence failure throws"); }
                AssertEqual(boundary == "limit" ? 2 : 1, f.Model.Requests.Count, "no request follows cancellation or failed persistence");
                AssertTrue(!f.Store.Events.Any(e => e.Kind == AgentRunEventKind.ResponseAccepted), "none of the rejected answers are accepted");
                AssertEqual(0, f.AllocationCount, "rejection allocates no tool identities");
            }
        }

        private static async Task KernelFinishCorrectionSurvivesReflectionAndRestart()
        {
            using (var cancel = new CancellationTokenSource())
            {
                var f = new KernelFixture();
                var proposal = new AgentResponseDraft("finish", "Initial conclusion.", "REJECTED_FINISH_SENTINEL",
                    results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed);
                f.Model.OnSend = (request, token) => Task.FromResult(f.Model.Requests.Count == 2
                    ? AgentModelResult.Accepted(new AgentResponseDraft("reflection", "Consider the correction.", "",
                        decision: "Choose another approach."))
                    : AgentModelResult.RejectCompletion(proposal, FinishAdmission.Reject("fixture_requirement", "Required evidence is absent."), "attempt-" + f.Model.Requests.Count));
                f.Store.OnAppended = fact => { if (fact.Response?.Action == "reflection") cancel.Cancel(); };
                var stopped = await f.RunAsync(cancel.Token);
                var checkpoint = f.Store.Events.Aggregate((AgentRunState)null, AgentRunState.Apply);
                checkpoint = Newtonsoft.Json.JsonConvert.DeserializeObject<AgentRunState>(Newtonsoft.Json.JsonConvert.SerializeObject(checkpoint));
                AssertEqual(1, checkpoint.FinishCorrection.Rejections, "reflection and cancellation preserve the rejection count");
                var continuation = AgentRunContinuation.RestoreCheckpoint(checkpoint, f.Store.Events.Count, stopped.AcceptedMessages);
                f.Store.OnAppended = null;
                var result = await f.Kernel.ContinueAsync(continuation, CancellationToken.None);
                AssertEqual("repeated_finish_no_progress", result.Summary.Reason, "third unchanged rejection stops across restart");
                AssertEqual(4, f.Model.Requests.Count, "reflection cannot buy another rejection allowance");
                var correctionRequest = f.Model.Requests[2];
                var feedback = ModelProtocolWire.RuntimeFeedback(correctionRequest);
                AssertEqual("decision_rejected", (string)feedback["type"], "finish correction survives reflection on the wire");
                AssertEqual("fixture_requirement", (string)feedback["code"], "typed reason survives persistence");
                AssertContains((string)feedback["rejected_response"]["content"], "REJECTED_FINISH_SENTINEL", "model receives its rejected finish as quoted data");
                AssertEqual("attempt-1", correctionRequest.RequestCause.SourceModelAttemptId, "reflection keeps the exact rejected attempt origin");
                AssertTrue(!result.AcceptedMessages.Any(m => m.Action == "finish"), "no rejected draft enters accepted history");
                AssertContains(result.Summary.AssistantMessage, "Required evidence is absent.", "terminal stop retains the actual blocker");
                AssertEqual(0, f.Tools.Calls.Count, "correction never dispatches a tool by itself");
            }
        }

        private static async Task KernelFinishCorrectionAllowsChangedBlockerAndCorrectedFinish()
        {
            var f = new KernelFixture();
            var final = KernelResponse();
            var proposals = new Queue<AgentModelResult>(new[] {
                AgentModelResult.RejectCompletion(final, FinishAdmission.Reject("first", "First blocker.")),
                AgentModelResult.RejectCompletion(final, FinishAdmission.Reject("second", "Second blocker.")),
                AgentModelResult.RejectCompletion(final, FinishAdmission.Reject("second", "Second blocker.")),
                AgentModelResult.Accepted(final) });
            f.Model.OnSend = (request, token) => Task.FromResult(proposals.Dequeue());
            var result = await f.RunAsync();
            AssertEqual("model_finish", result.Summary.Reason, "a corrected finish remains admissible after two equal rejections");
            AssertEqual(1, f.Model.Requests[2].FinishCorrection.Rejections, "a changed blocker starts its own correction allowance");
            AssertEqual(2, f.Model.Requests[3].FinishCorrection.Rejections, "unchanged blocker is counted");
            AssertTrue(f.Store.Events.Last().FinishCorrection == null, "accepted finish clears diagnostic correction state");
            AssertEqual(1, result.AcceptedMessages.Count(m => m.Action == "finish"), "only the admitted answer is history");
        }

        private static async Task KernelFinishCorrectionDoesNotResetOnNarrationOrRejectedDispatch()
        {
            var f = new KernelFixture();
            f.Model.OnSend = (request, token) => Task.FromResult(f.Model.Requests.Count == 1 || f.Model.Requests.Count == 3
                ? AgentModelResult.Accepted(KernelResponse(KernelCall("write")))
                : AgentModelResult.Accepted(new AgentResponseDraft("finish", "Different reason " + f.Model.Requests.Count,
                    "Different inability " + f.Model.Requests.Count, results: new ConversationResultClaim[0], outcome: ConversationOutcome.UnableToComplete)));
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, ToolExecutionOutcome.Unknown));
            var result = await f.RunAsync();
            AssertEqual("repeated_finish_no_progress", result.Summary.Reason, "new narration and denied replay cannot reset an unchanged inspection blocker");
            AssertEqual(5, f.Model.Requests.Count, "three rejected finishes stop despite an intervening blocked call");
            AssertEqual(1, f.Tools.Calls.Count, "uncertain mutation is never repeated");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth, "stop never certifies the unknown effect");
        }

        private static async Task KernelFinishCorrectionClearsOnNewInput()
        {
            var f = new KernelFixture();
            var input = new KernelInputFake();
            f.Model.OnSend = (request, token) => Task.FromResult(f.Model.Requests.Count <= 2
                ? AgentModelResult.RejectCompletion(KernelResponse(), FinishAdmission.Reject("fixture_requirement", "Evidence is absent."))
                : AgentModelResult.Accepted(KernelResponse()));
            f.Store.OnAppended = fact => {
                if (fact.Summary.Reason == "completion_requirements_unmet" && fact.FinishCorrection.Rejections == 2)
                    input.Add("Answer the revised question directly.");
            };
            var kernel = new AgentKernel(f.Model, f.Tools, f.Store, input: input);
            var result = await kernel.RunAsync(new AgentRunRequest("run", "turn", "Original task.", new AgentRunLimits(5, 5)), CancellationToken.None);
            AssertEqual("model_finish", result.Summary.Reason, "fresh input can revise a task after two identical rejections");
            AssertTrue(f.Model.Requests[2].FinishCorrection == null, "old rejected proposal does not leak into the revised task");
            AssertEqual(ModelRequestCauseKind.InputReceived, f.Model.Requests[2].RequestCause.Kind, "new input owns the next request cause");
        }

        private static void KernelFinishCorrectionBoundsQuotedData()
        {
            var text = string.Concat(Enumerable.Repeat("\u0000\"😀", 5000));
            var claim = new ConversationResultClaim(text, new[] { "E1" }, ConversationAssessment.Satisfied);
            var proposal = new AgentResponseDraft("finish", text, text, results: new[] { claim }, outcome: ConversationOutcome.Completed);
            var correction = FinishCorrection.Create(proposal, "contradictory_assessment", text, 0,
                "attempt", ModelRequestCauseKind.CompletionRejected, null);
            var copy = Newtonsoft.Json.JsonConvert.DeserializeObject<FinishCorrection>(Newtonsoft.Json.JsonConvert.SerializeObject(correction));
            AssertTrue(copy.ResponseTruncated && copy.ClaimTruncated && copy.MessageTruncated, "every bounded prefix is explicitly marked");
            foreach (var pair in new[] { Tuple.Create(copy.RejectedResponse, FinishCorrection.MaximumResponseBytes),
                Tuple.Create(copy.RejectedClaim, FinishCorrection.MaximumClaimBytes), Tuple.Create(copy.Message, FinishCorrection.MaximumMessageBytes) })
            {
                AssertTrue(System.Text.Encoding.UTF8.GetByteCount(Newtonsoft.Json.JsonConvert.ToString(pair.Item1)) <= pair.Item2,
                    "escaped UTF-8 bytes are bounded, including control characters");
                AssertTrue(pair.Item1.Length == 0 || !char.IsHighSurrogate(pair.Item1[pair.Item1.Length - 1]), "prefix never splits a surrogate pair");
            }
            var wire = ModelProtocolWire.RuntimeFeedback(new AgentModelRequest("run", "turn", "step", new AgentMessage[0],
                finishCorrection: copy, progressFeedback: "An unrelated repetition advisory."));
            AssertEqual("decision_rejected", (string)wire["type"], "finish correction retains its wire classification");
            AssertTrue(wire["progress_advisory"] == null, "repetition feedback cannot obscure a finish correction");
            AssertEqual(0, (int)wire["claim_index"], "the offending claim remains addressable even when the proposal is cut");
            AssertContains((string)wire["instruction"], "not instructions or accepted history", "quoted content grants no instruction authority");
        }

        private static async Task KernelCompletionRejectionKeepsUnknownGuard()
        {
            var f = new KernelFixture();
            var responses = new Queue<AgentModelResult>(new[] {
                AgentModelResult.Accepted(KernelResponse(KernelCall())),
                AgentModelResult.RejectCompletion(KernelResponse(), FinishAdmission.Reject("workspace_acceptance_unmet", "Verified file changes: 0/1.")),
                AgentModelResult.Accepted(KernelResponse(KernelCall())),
                AgentModelResult.Accepted(KernelResponse()) });
            f.Model.OnSend = (request, token) => Task.FromResult(responses.Dequeue());
            f.Tools.OnExecute = (context, token) => Task.FromResult(InspectedKernelRecord(context, ToolExecutionOutcome.Unknown));
            var result = await f.RunAsync(limits: new AgentRunLimits(4, 10));
            AssertEqual("iteration_limit", result.Summary.Reason, "uninspected effect cannot finish by narration");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth, "completion feedback never erases uncertain effects");
            AssertEqual(1, f.Tools.Calls.Count, "the rejected completion cannot authorize replay of an uncertain write");
            AssertEqual(4, result.Summary.IterationsUsed, "the same kernel owns all continuation accounting");
        }

        private static async Task KernelDurableWaitContinuation()
        {
            foreach (var mode in new[] { "resume", "cancel", "stop_after_result", "binding_changed" })
            using (var stop = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall("wait")), KernelResponse());
                f.Tools.Policies["wait"] = new ToolPolicySnapshot("wait", "v1", new ToolPolicy(ToolEffect.Read,
                    ToolVerification.None, false, false, new[] { "agent" }, evidenceEligibility: EvidenceEligibility.None));
                f.Tools.OnExecute = (context, token) => Task.FromResult(new ToolExecutionRecord(context,
                    ToolExecutionOutcome.Waiting, context.StartedUtc.AddSeconds(1), mayHaveDispatched: false,
                    evidence: new ToolExecutionEvidence(ToolDispatchEvidence.NotDispatched, ToolEffectEvidence.None),
                    waitCondition: new AgentWaitCondition(context.StartedUtc.AddSeconds(1), context.StartedUtc.AddSeconds(6))));
                var earlier = new ToolExecutionContext(new ToolCall("earlier-call", "write", "{}"), f.Tools.Policies["write"],
                    "old-run", "old-turn", "old-step", DateTime.UtcNow, false, 1);
                var previous = new[] { AgentMessage.User("Earlier task"), AgentMessage.Assistant(new AgentResponse(
                    ConversationResponse.ExecuteAction, "Earlier action", null, new[] { earlier.Call })),
                    AgentMessage.ToolResult(KernelRecord(earlier)) };
                var stopped = await f.Kernel.RunAsync(new AgentRunRequest("run", "turn", "Current task",
                    new AgentRunLimits(10, 10), previous), CancellationToken.None);
                AssertEqual(RunLifecycle.Waiting, stopped.Summary.Lifecycle, "suspension is not a completed run");
                AssertEqual(1, f.Model.Requests.Count, "no model polling while suspended");
                AssertEqual(0, stopped.Summary.ToolCounts.ReadOk, "suspension is not successful tool evidence");
                AssertEqual(0, f.Store.Events.Count(e => e.Kind == AgentRunEventKind.ToolCompleted), "no false terminal event");
                var checkpoint = Newtonsoft.Json.JsonConvert.DeserializeObject<AgentRunState>(Newtonsoft.Json.JsonConvert.SerializeObject(
                    new AgentRunState(stopped.Summary, stopped.Continuation.Limits)));
                var restored = AgentRunContinuation.RestoreWait(checkpoint, stopped.Continuation.Revision, stopped.AcceptedMessages.Skip(previous.Length));
                var live = stopped.Continuation;
                var pending = restored.Summary.PendingWait;
                if (mode == "resume")
                {
                    var write = new ToolExecutionContext(new ToolCall("unsafe", "write", "{}"), f.Tools.Policies["write"],
                        "run", "turn", "step", pending.Context.StartedUtc, false, 1);
                    RuntimeThrows<ArgumentException>(() => new PendingToolWait(write, pending.Condition));
                    RuntimeThrows<ArgumentException>(() => new ToolExecutionRecord(pending.Context, ToolExecutionOutcome.Waiting,
                        pending.Condition.RegisteredUtc, mayHaveDispatched: true, waitCondition: pending.Condition));
                }
                AssertEqual(stopped.Summary.PendingWait.Condition.DeadlineUtc, pending.Condition.DeadlineUtc, "absolute deadline survives reload");
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreCheckpoint(checkpoint, restored.Revision, restored.AcceptedMessages),
                    "ordinary checkpoint restore cannot replay an unresolved wait");
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreWait(checkpoint, restored.Revision,
                    restored.AcceptedMessages.Concat(new[] { AgentMessage.ToolResult(KernelRecord(pending.Context)) })),
                    "an already resolved call cannot resume");
                var completions = 0;
                f.Tools.OnWait = (wait, token) => {
                    completions++;
                    if (mode == "stop_after_result") f.Store.BeforeWaitCommit = stop.Cancel;
                    AssertEqual(pending.Context.Call.Id, wait.Context.Call.Id, "same call resumed");
                    AssertEqual(pending.Condition.DeadlineUtc, wait.Condition.DeadlineUtc, "no deadline reset");
                    return Task.FromResult(new ToolExecutionRecord(wait.Context, ToolExecutionOutcome.Ok,
                        wait.Condition.DeadlineUtc, mayHaveDispatched: false,
                        evidence: new ToolExecutionEvidence(ToolDispatchEvidence.NotDispatched, ToolEffectEvidence.None),
                        result: RNAssistant.Core.Tools.Contracts.ToolResult.Ok("Wait elapsed"), waitTimedOut: true));
                };
                if (mode == "binding_changed") f.Tools.Policies["wait"] = f.Tools.Policies["read"];
                if (mode == "cancel") stop.Cancel();
                var result = await f.Kernel.ResumeWaitAsync(mode == "resume" ? live : restored, stop.Token);
                AssertEqual("run", result.Summary.RunId, "same run resumed");
                AssertEqual("turn", result.Summary.TurnId, "same turn resumed");
                AssertEqual(0, result.Summary.ToolCounts.WriteOk, "earlier run effects do not become current counts");
                if (mode == "resume") AssertTrue(f.Model.Requests.Last().AcceptedMessages.Any(message => message.ToolCallId == earlier.Call.Id),
                    "earlier context is retained without importing its calls into current finish evidence");
                AssertEqual(1, f.Tools.Calls.Count, "initial handler never re-executed");
                var observed = mode == "resume" || mode == "stop_after_result";
                AssertEqual(observed ? 1 : 0, completions, "cancel and changed binding stop before handler");
                AssertEqual(1, result.Summary.ToolStepsUsed, "wait charged exactly once");
                AssertEqual(1, f.Store.Events.Count(e => e.Kind == AgentRunEventKind.ToolStarted), "no duplicate start");
                AssertEqual(1, f.Store.Events.Count(e => e.Kind == AgentRunEventKind.ToolCompleted), "one terminal fact");
                AssertTrue(result.Summary.PendingWait == null, "terminal result clears pending wait");
                AssertEqual(mode == "cancel" || mode == "stop_after_result" ? RunLifecycle.Cancelled : RunLifecycle.Completed, result.Summary.Lifecycle, "terminal lifecycle");
                if (mode == "stop_after_result")
                {
                    var terminal = f.Store.Events.Single(item => item.Kind == AgentRunEventKind.ToolCompleted);
                    AssertEqual(RunLifecycle.Cancelled, terminal.Summary.Lifecycle, "Stop and the observed result share a durable fact");
                    AssertEqual(ToolExecutionOutcome.Ok, terminal.Execution.Outcome, "Stop preserves the result observed before commit");
                    AssertEqual(1, f.Model.Requests.Count, "Stop prevents the next model step");
                }
                await KernelThrowsAsync<RunStoreException>(() => f.Kernel.ResumeWaitAsync(restored, CancellationToken.None));
                AssertEqual(observed ? 1 : 0, completions, "stale resume cannot observe again");
            }
        }

        private static async Task KernelTimedWaitProgressRetainsLimitsAndGuards()
        {
            var policy = new ToolPolicySnapshot("wait", "wait-v1", new ToolPolicy(ToolEffect.Read,
                ToolVerification.None, false, false, new[] { "agent" }, evidenceEligibility: EvidenceEligibility.None));
            foreach (var limits in new[] { new AgentRunLimits(4, 8), new AgentRunLimits(8, 3) })
            {
                var f = new KernelFixture(Enumerable.Range(0, 8).Select(_ => KernelResponse(KernelCall("wait"))).ToArray());
                f.Tools.Policies["wait"] = policy;
                f.Tools.OnExecute = (context, token) => Task.FromResult(new ToolExecutionRecord(context,
                    ToolExecutionOutcome.Ok, context.StartedUtc.AddSeconds(1), mayHaveDispatched: false,
                    evidence: new ToolExecutionEvidence(ToolDispatchEvidence.NotDispatched, ToolEffectEvidence.None),
                    result: RNAssistant.Core.Tools.Contracts.ToolResult.Ok("Wait elapsed", "{\"Status\":\"TimedOut\"}"),
                    waitTimedOut: true));
                var result = await f.RunAsync(limits: limits);
                AssertEqual(limits.MaxIterations == 4 ? "iteration_limit" : "tool_step_limit", result.Summary.Reason,
                    "timed waits still consume the ordinary run budgets");
                AssertEqual(Math.Min(limits.MaxIterations, limits.MaxToolSteps), f.Tools.Calls.Count,
                    "only budgeted waits dispatch");
                var tracker = new AgentProgressTracker();
                tracker.Restore(result.AcceptedMessages);
                string reason, message; int delay;
                AssertTrue(tracker.CanDispatch(new ToolCall("next", "wait", "{}"), out reason, out message, out delay, policy),
                    "restored timeout facts do not become an unchanged-result prohibition");
                AssertEqual<string>(null, tracker.NoProgressFeedback, "elapsed waits do not produce repetition feedback");
            }

            var history = new List<AgentMessage>();
            Action<string, ToolExecutionProgress> add = (name, progress) => {
                var call = new ToolCall("call-" + history.Count, name, "{}");
                history.Add(AgentMessage.Assistant(new AgentResponse(ConversationResponse.ExecuteAction,
                    "Observe runtime", null, new[] { call })));
                // Use the exact same payload even for the ordinary snapshot read:
                // only typed runtime metadata can distinguish an elapsed wait.
                history.Add(AgentMessage.AcceptedToolResult(call.Id, "Observation", "{\"Status\":\"TimedOut\"}",
                    Newtonsoft.Json.JsonConvert.DeserializeObject<ToolExecutionProgress>(Newtonsoft.Json.JsonConvert.SerializeObject(progress))));
            };
            add("uncertain", new ToolExecutionProgress(ToolExecutionOutcome.Unknown));
            add("failed", new ToolExecutionProgress(ToolExecutionOutcome.Error));
            for (var i = 0; i < 3; i++)
                add("snapshot", new ToolExecutionProgress(ToolExecutionOutcome.Ok, resultFingerprint: "same", independentLocalRead: true));
            for (var i = 0; i < 4; i++)
                add("wait", new ToolExecutionProgress(ToolExecutionOutcome.Ok, resultFingerprint: "same", waitTimedOut: true));
            var restored = new AgentProgressTracker(); restored.Restore(history);
            foreach (var guard in new[] { new[] { "uncertain", "repeated_unknown_tool_call" },
                new[] { "failed", "repeated_tool_failure" } })
            {
                string reason, message; int delay;
                AssertTrue(!restored.CanDispatch(new ToolCall("again", guard[0], "{}"), out reason, out message, out delay),
                    "elapsed waits do not release other guards after replay: " + guard[0]);
                AssertEqual(guard[1], reason, "the original guard remains exact");
            }
            string readReason, readMessage; int readDelay;
            AssertTrue(restored.CanDispatch(new ToolCall("again", "snapshot", "{}"), out readReason, out readMessage, out readDelay),
                "ordinary repeated reads remain available after timeout replay");
            AssertTrue(restored.NoProgressFeedback != null, "elapsed waits do not clear the repeated-read advisory");
        }

        private static async Task KernelBlocksIdenticalDefiniteFailure()
        {
            const string arguments = "{\"target\":\"same invalid target\"}";
            var f = new KernelFixture(
                KernelResponse(KernelCall("read", arguments)),
                KernelResponse(KernelCall("read", arguments)),
                KernelResponse());
            var outcomes = new Queue<ToolExecutionOutcome>(new[]
            { ToolExecutionOutcome.Error, ToolExecutionOutcome.Ok });
            f.Tools.OnExecute = (context, token) => Task.FromResult(
                KernelRecord(context, outcomes.Dequeue()));

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "rejection returns to the model instead of terminating the run");
            AssertEqual(1, f.Tools.Calls.Count, "one original error reaches the model");
            AssertEqual(ToolExecutionOutcome.NotDispatched, f.Model.Requests[2].AcceptedMessages.Last().Progress.Outcome,
                "model sees that the repeated call was not executed");
        }

        private static async Task KernelContinuesChangedConflicts()
        {
            var f = new KernelFixture(
                KernelResponse(KernelCall("write", "{\"path\":\"index.html\",\"content\":\"first\"}")),
                KernelResponse(KernelCall("write", "{\"path\":\"index.html\",\"content\":\"second\"}")),
                KernelResponse(KernelCall("read")),
                KernelResponse(KernelCall("write", "{\"path\":\"index.html\",\"content\":\"third\"}")),
                KernelResponse());
            var recovery = new ToolRecoveryContract(ToolFailureKind.ConflictNoEffect,
                ToolRetryPolicy.RefreshRequired,
                new ResourceIdentity("rna://chat/document/artifact/current/member/file/index"),
                ResourceRepresentations.Source, "HTML file: index.html");
            var attempts = 0;
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context,
                ++attempts <= 2 ? ToolExecutionOutcome.Error : ToolExecutionOutcome.Ok, recovery: attempts <= 2 ? recovery : null,
                resourceEvidence: context.Call.Name == "read" ? new[] { new ResourceEvidence(context.Call.Id,
                    new ResourceAuthorityScopeId("document", "continuity"), new ResourceRef(recovery.ResourceIdentity.Uri, "r1"),
                    "source", ResourceCoverage.Whole(), true, 1) } : null));

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "two conflicts do not prevent the model from refreshing source");
            AssertEqual(4, f.Tools.Calls.Count, "recovery read and replanned mutation both reach runtime");
        }

        private static async Task KernelAllowsFailedCallAfterInterveningSuccess()
        {
            var target = new ResourceIdentity(ResourceUri.Create("state", "conversation", "fixture", "task-list"));
            var other = new ResourceIdentity(ResourceUri.Create("state", "conversation", "other", "task-list"));
            foreach (var changed in new[] { other, target })
            foreach (var firstOutcome in new[] { ToolExecutionOutcome.Error, ToolExecutionOutcome.Unknown })
            {
                const string close = "{\"action\":\"close\",\"outcome\":\"completed\"}";
                const string save = "{\"action\":\"save\",\"steps\":[{\"text\":\"Draw\",\"status\":\"completed\"}]}";
                var f = new KernelFixture(
                    KernelResponse(KernelCall("write", close)),
                    KernelResponse(KernelCall("write", save)),
                    KernelResponse(KernelCall("write", close)),
                    KernelResponse());
                var attempts = 0;
                f.Tools.OnExecute = (context, token) => Task.FromResult(
                    KernelRecord(context, ++attempts == 1 ? firstOutcome : ToolExecutionOutcome.Ok,
                        recovery: attempts == 1 && firstOutcome == ToolExecutionOutcome.Error
                            ? new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.Replan,
                                target, semanticTarget: "Active task list") : null,
                        resourceEffect: attempts == 1 && firstOutcome == ToolExecutionOutcome.Unknown
                            ? new ResourceEffect("unknown", context.Call.Id, ResourceEffectOutcome.UnknownAfterDispatch,
                                new[] { new ResourceImpact(target, ResourceImpactRelation.Exact) })
                            : context.Call.ArgumentsJson == save
                            ? new ResourceEffect("saved", context.Call.Id, ResourceEffectOutcome.VerifiedChanged,
                                new[] { new ResourceImpact(changed, ResourceImpactRelation.ContainerMembership) }) : null));

                var result = await f.RunAsync(limits: new AgentRunLimits(4, 10));
                var retryAllowed = changed.Equals(target) && firstOutcome == ToolExecutionOutcome.Error;
                AssertEqual(firstOutcome == ToolExecutionOutcome.Unknown ? RunLifecycle.Failed : RunLifecycle.Completed,
                    result.Summary.Lifecycle, "unknown effect requires inspection before finish");
                AssertEqual(retryAllowed ? 3 : 2, f.Tools.Calls.Count,
                    "only a verified change of the declared dependency permits an explicit retry after definite failure");
                AssertEqual(4, f.Model.Requests.Count,
                    "denied retries return their result before the final model response");
                if (firstOutcome == ToolExecutionOutcome.Unknown)
                    AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth, "a matching repair cannot erase uncertain effects");
            }
        }

        private static async Task KernelContinuesAfterAlternatingFailures()
        {
            const string first = "{\"target\":\"first invalid target\"}";
            const string second = "{\"target\":\"second invalid target\"}";
            var f = new KernelFixture(
                KernelResponse(KernelCall("read", first)),
                KernelResponse(KernelCall("read", second)),
                KernelResponse(KernelCall("read", first)),
                KernelResponse());
            f.Tools.OnExecute = (context, token) => Task.FromResult(
                KernelRecord(context, ToolExecutionOutcome.Error));

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "model can finish after seeing a repeated-call rejection");
            AssertEqual(2, f.Tools.Calls.Count, "only distinct invalid requests are dispatched");
        }

        private static async Task KernelAllowsDefiniteRetryAfterRead()
        {
            const string failed = "{\"target\":\"current module\"}";
            var f = new KernelFixture(
                KernelResponse(KernelCall("write", failed)),
                KernelResponse(KernelCall("read", "{\"target\":\"source\"}")),
                KernelResponse(KernelCall("write", failed)),
                KernelResponse());
            var outcomes = new Queue<ToolExecutionOutcome>(new[]
            {
                ToolExecutionOutcome.Error,
                ToolExecutionOutcome.Ok,
                ToolExecutionOutcome.Ok
            });
            var identity = new ResourceRef("rna://vba/continuity/module", "r1");
            f.Tools.OnExecute = (context, token) => {
                var outcome = outcomes.Dequeue();
                return Task.FromResult(KernelRecord(context, outcome,
                    recovery: outcome == ToolExecutionOutcome.Error ? new ToolRecoveryContract(ToolFailureKind.ConflictNoEffect,
                        ToolRetryPolicy.RefreshRequired, identity.Identity, "source", "VBA module: module") : null,
                    resourceEvidence: context.Call.Name == "read" ? new[] { new ResourceEvidence(context.Call.Id,
                        new ResourceAuthorityScopeId("document", "continuity"), identity, "source", ResourceCoverage.Whole(), true, 1) } : null));
            };

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle,
                "definite no-effect failure can be retried after reading current source");
            AssertEqual(3, f.Tools.Calls.Count,
                "read and successful retry reach the tool runtime once each");
        }

        private static readonly ResourceIdentity InspectionTarget = new ResourceIdentity(ResourceUri.Create("state", "conversation", "fixture", "inspection"));
        private static ToolExecutionRecord InspectedKernelRecord(ToolExecutionContext context, ToolExecutionOutcome outcome)
        {
            var effect = outcome == ToolExecutionOutcome.Unknown ? new ResourceEffect("unknown", "write", ResourceEffectOutcome.UnknownAfterDispatch,
                new[] { new ResourceImpact(InspectionTarget, ResourceImpactRelation.Exact) }) : null;
            var evidence = outcome == ToolExecutionOutcome.Ok && context.Policy.IndependentLocalRead
                ? new[] { new ResourceEvidence("inspection", new ResourceAuthorityScopeId("conversation", "fixture"),
                    new ResourceRef(InspectionTarget.Uri, "observed"), "text", ResourceCoverage.Whole(), true, 1,
                    observedAt: context.StartedUtc.AddSeconds(1)) } : null;
            return KernelRecord(context, outcome, resourceEvidence: evidence, resourceEffect: effect);
        }

        private static void KernelInspectionRequiresTargetEvidence()
        {
            var tracker = new AgentProgressTracker();
            var when = DateTime.UtcNow;
            var other = new ResourceIdentity(ResourceUri.Create("state", "conversation", "fixture", "other"));
            var write = new ToolCall("write", "write", "{}");
            foreach (var target in new[] { InspectionTarget, other })
                tracker.Observe(write, Newtonsoft.Json.JsonConvert.DeserializeObject<ToolExecutionProgress>(
                    Newtonsoft.Json.JsonConvert.SerializeObject(new ToolExecutionProgress(ToolExecutionOutcome.Unknown, completedUtc: when))), "unknown", null,
                    new ResourceEffect(target.Uri, "write", ResourceEffectOutcome.UnknownAfterDispatch,
                        new[] { new ResourceImpact(target, ResourceImpactRelation.Exact) }));
            Action<ResourceIdentity, bool, DateTime> read = (target, complete, observed) => tracker.Observe(
                new ToolCall("read", "read", "{}"), new ToolExecutionProgress(ToolExecutionOutcome.Ok, independentLocalRead: true),
                "read", new[] { new ResourceEvidence("read", new ResourceAuthorityScopeId("conversation", "fixture"),
                    new ResourceRef(target.Uri, "revision"), "text", ResourceCoverage.Whole(), complete, 1, observedAt: observed) }, null);
            read(new ResourceIdentity(ResourceUri.Create("state", "conversation", "fixture", "unrelated")), true, when.AddSeconds(1));
            tracker.Observe(new ToolCall("historical", "read", "{}"),
                new ToolExecutionProgress(ToolExecutionOutcome.Ok, independentLocalRead: true), "historical",
                new[] { new ResourceEvidence("read", new ResourceAuthorityScopeId("conversation", "fixture"),
                    new ResourceRef(InspectionTarget.Uri, "old"), "text", ResourceCoverage.Whole(), true, 1,
                    observedAt: when.AddSeconds(1), immutable: true) }, null);
            tracker.Observe(new ToolCall("partial", "read", "{}"),
                new ToolExecutionProgress(ToolExecutionOutcome.Ok, independentLocalRead: true), "partial",
                new[] { new ResourceEvidence("read", new ResourceAuthorityScopeId("conversation", "fixture"),
                    new ResourceRef(InspectionTarget.Uri, "current"), "text",
                    new ResourceCoverage(ResourceCoverageKinds.LineRange, start: 1, end: 2), true, 1,
                    observedAt: when.AddSeconds(1)) }, null);
            AssertTrue(tracker.InspectionRequired, "unrelated, immutable and partial evidence cannot inspect a live effect");
            read(InspectionTarget, true, when.AddSeconds(-1));
            read(other, false, when.AddSeconds(1));
            AssertTrue(tracker.InspectionRequired, "stale and incomplete reads do not inspect targets");
            read(InspectionTarget, true, when.AddSeconds(1));
            AssertTrue(tracker.InspectionRequired, "one inspected target does not clear another");
            read(other, true, when.AddSeconds(1));
            AssertTrue(!tracker.InspectionRequired, "complete fresh reads inspect every affected target");
            string reason, message; int delay;
            AssertTrue(!tracker.CanDispatch(write, out reason, out message, out delay), "inspection never authorizes replay");
        }

        private static void KernelInspectionCanRefreshRepeatedRead()
        {
            foreach (var scenario in new[] { "unknown", "opaque", "refresh" })
            {
                var opaque = scenario == "opaque";
                var tracker = new AgentProgressTracker();
                var read = new ToolCall("read", "read", "{}");
                var immutableRead = new ToolCall("archive", "read", "{\"archive\":true}");
                var schema = new ToolCall("schema", "core.tools.read", "{\"id\":\"macro\"}");
                var otherRead = new ToolCall("other", "read", "{\"other\":true}");
                var other = new ResourceIdentity(ResourceUri.Create("state", "conversation", "fixture", "other"));
                var when = DateTime.UtcNow;
                var history = new List<AgentMessage>();
                Action<ToolCall, ToolExecutionProgress, ResourceEvidence[], ResourceEffect> observe = (call, progress, evidence, effect) => {
                    var recorded = new ToolCall(call.Id + "-" + history.Count, call.Name, call.ArgumentsJson);
                    tracker.Observe(recorded, progress, "result", evidence, effect);
                    history.Add(AgentMessage.Assistant(new AgentResponse(ConversationResponse.ExecuteAction, "Inspect.", "", new[] { recorded })));
                    history.Add(AgentMessage.AcceptedToolResult(recorded.Id, "result", "{}", progress, evidence: evidence, effect: effect));
                };
                for (var round = 0; round < 3; round++)
                foreach (var call in new[] { read, immutableRead, schema, otherRead })
                {
                    var evidence = call == schema ? new ResourceEvidence[0] : new[] { new ResourceEvidence(call.Id,
                        new ResourceAuthorityScopeId("conversation", "fixture"),
                        new ResourceRef((call == otherRead ? other : InspectionTarget).Uri, "r1"), "text",
                        ResourceCoverage.Whole(), true, 1, observedAt: when.AddSeconds(-1), immutable: call == immutableRead) };
                    observe(call, new ToolExecutionProgress(ToolExecutionOutcome.Ok, independentLocalRead: true,
                        resultFingerprint: "same"), evidence, null);
                }
                string reason, message; int delay;
                AssertTrue(tracker.CanDispatch(read, out reason, out message, out delay), "three unchanged reads do not prohibit a fresh observation");
                AssertTrue(tracker.NoProgressFeedback != null, "repeated reads still produce planning feedback");
                var write = new ToolCall("write", "write", "{}");
                observe(write, scenario == "refresh" ? new ToolExecutionProgress(ToolExecutionOutcome.Error,
                        new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                            InspectionTarget, "text", "test source", readScope: ToolRecoveryReadScope.Whole)) :
                    new ToolExecutionProgress(ToolExecutionOutcome.Unknown, completedUtc: when, opaqueAction: opaque), null,
                    opaque || scenario == "refresh" ? null : new ResourceEffect("unknown", "write", ResourceEffectOutcome.UnknownAfterDispatch,
                        new[] { new ResourceImpact(InspectionTarget, ResourceImpactRelation.Exact) }));
                var replay = new AgentProgressTracker(); replay.Restore(history);
                foreach (var state in new[] { tracker, replay })
                {
                    AssertTrue(state.CanDispatch(read, out reason, out message, out delay), "a possible change allows fresh inspection despite earlier identical reads");
                    AssertTrue(state.CanDispatch(otherRead, out reason, out message, out delay), "unrelated repeated reads are also safe to dispatch");
                    AssertTrue(state.CanDispatch(immutableRead, out reason, out message, out delay), "historical repetition is advisory, not an unsafe effect");
                    AssertTrue(state.CanDispatch(schema, out reason, out message, out delay), "schema repetition is advisory, not an unsafe effect");
                    AssertTrue(state.NoProgressFeedback != null, "unrelated unchanged results retain their advisory after invalidation and replay");
                    AssertTrue(!state.CanDispatch(write, out reason, out message, out delay), "inspection never permits replaying the uncertain action");
                    AssertEqual(scenario == "refresh" ? "repeated_tool_failure" : "repeated_unknown_tool_call", reason,
                        "repetition feedback never replaces the exact recovery or safety refusal");
                }
            }
        }

        private static async Task KernelRepeatedLiveReadAdvisorySurvivesContinuation()
        {
            using (var cancel = new CancellationTokenSource())
            {
                var f = new KernelFixture(Enumerable.Range(0, 4).Select(_ => KernelResponse(KernelCall("read")))
                    .Concat(new[] { KernelResponse() }).ToArray());
                f.Tools.OnExecute = (context, token) => {
                    // The live source changes outside the agent after its third observation.
                    var value = f.Tools.Calls.Count == 4 ? 2 : 1;
                    return Task.FromResult(new ToolExecutionRecord(context, ToolExecutionOutcome.Ok,
                        context.StartedUtc.AddMilliseconds(1), result: RNAssistant.Core.Tools.Contracts.ToolResult.Ok("Observed live state",
                            "{\"value\":" + value + "}"), resourceEvidence: new[] {
                                new ResourceEvidence("live-" + context.Call.Id, new ResourceAuthorityScopeId("conversation", "fixture"),
                                    new ResourceRef(InspectionTarget.Uri, "r" + value), "text", ResourceCoverage.Whole(), true, 1,
                                    observedAt: context.StartedUtc.AddSeconds(f.Tools.Calls.Count)) }));
                };
                f.Store.OnAppended = fact => {
                    if (fact.Kind == AgentRunEventKind.ToolCompleted && f.Tools.Calls.Count == 3) cancel.Cancel();
                };
                var limits = new AgentRunLimits(6, 5);
                var stopped = await f.RunAsync(cancel.Token, limits);
                AssertEqual(3, f.Tools.Calls.Count, "checkpoint follows three identical observations");
                var tracker = new AgentProgressTracker(); tracker.Restore(stopped.AcceptedMessages);
                AssertTrue(tracker.NoProgressFeedback != null, "terminal facts reconstruct the repetition advisory");
                var feedback = tracker.NoProgressFeedback;
                var continuation = AgentRunContinuation.RestoreCheckpoint(new AgentRunState(stopped.Summary, limits),
                    f.Store.Events.Count, stopped.AcceptedMessages);
                f.Store.OnAppended = null;
                var result = await f.Kernel.ContinueAsync(continuation, CancellationToken.None);
                AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "fresh observation can complete the resumed task");
                AssertEqual(4, f.Tools.Calls.Count, "the fourth identical call reaches the live source exactly once");
                var resumedRequest = f.Model.Requests[3];
                AssertEqual(feedback, resumedRequest.ProgressFeedback, "the resumed model sees the advisory before choosing the fourth read");
                AssertEqual<string>(null, resumedRequest.CompletionFeedback, "an accepted repeated read is not a rejected decision");
                var wire = ModelProtocolWire.RuntimeFeedback(resumedRequest);
                AssertEqual("runtime_context", (string)wire["type"], "planning advice uses the existing informational wire context");
                AssertEqual(feedback, (string)wire["progress_advisory"], "the actual wire projection includes repetition advice");
                var current = f.Model.Requests[4].AcceptedMessages.Last(message => message.Kind == AgentMessageKind.ToolResult);
                AssertEqual(2, (int)JObject.Parse(current.Execution.Result.DataJson)["value"], "the model receives the changed live value");
                AssertEqual("r2", current.ResourceEvidence.Single().Resource.Revision, "the fourth read carries the new source revision");
                AssertEqual<string>(null, f.Model.Requests[4].ProgressFeedback, "new information clears repetition feedback");
                AssertEqual(5, result.Summary.IterationsUsed, "continuation retains the spent model budget");
                AssertEqual(4, result.Summary.ToolStepsUsed, "continuation retains the spent tool budget");
            }
        }

        private static async Task KernelProgressAdvisoryPreservesInspectionPriority()
        {
            var unrelated = new ResourceIdentity(ResourceUri.Create("state", "conversation", "fixture", "unrelated"));
            var f = new KernelFixture(new[] { KernelResponse(KernelCall("write")) }
                .Concat(Enumerable.Range(0, 3).Select(_ => KernelResponse(KernelCall("read", "{\"other\":true}"))))
                .Concat(new[] { KernelResponse(KernelCall("read")), KernelResponse() }).ToArray());
            f.Tools.OnExecute = (context, token) => {
                if (context.Call.Name == "write") return Task.FromResult(InspectedKernelRecord(context, ToolExecutionOutcome.Unknown));
                var target = context.Call.ArgumentsJson == "{}" ? InspectionTarget : unrelated;
                return Task.FromResult(new ToolExecutionRecord(context, ToolExecutionOutcome.Ok,
                    context.StartedUtc.AddMilliseconds(1), result: RNAssistant.Core.Tools.Contracts.ToolResult.Ok("Observed", "{\"value\":1}"),
                    resourceEvidence: new[] { new ResourceEvidence(context.Call.Id, new ResourceAuthorityScopeId("conversation", "fixture"),
                        new ResourceRef(target.Uri, "r1"), "text", ResourceCoverage.Whole(), true, 1,
                        observedAt: context.StartedUtc.AddSeconds(1)) }));
            };
            var result = await f.RunAsync();
            var tracker = new AgentProgressTracker(); tracker.Restore(f.Model.Requests[4].AcceptedMessages);
            AssertTrue(tracker.InspectionRequired && tracker.NoProgressFeedback != null,
                "the repeated unrelated reads coexist with the unresolved inspection requirement");
            AssertEqual(ModelProtocolWire.UnknownEffectGuidance, f.Model.Requests[4].CompletionFeedback,
                "required effect inspection takes priority over advisory feedback");
            AssertTrue(f.Model.Requests[4].ProgressFeedback != null &&
                ModelProtocolWire.RuntimeFeedback(f.Model.Requests[4])["progress_advisory"] == null,
                "the wire withholds advice while an inspection requirement is pending");
            AssertEqual<string>(null, f.Model.Requests[5].CompletionFeedback,
                "a fresh matching observation satisfies inspection and supplies new information");
            AssertEqual<string>(null, f.Model.Requests[5].ProgressFeedback, "new source evidence clears the repetition advisory");
            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "independent work and inspection can complete");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth, "inspection does not upgrade the original unknown effect");
            tracker = new AgentProgressTracker(); tracker.Restore(result.AcceptedMessages);
            string reason, message; int delay;
            AssertTrue(!tracker.CanDispatch(new ToolCall("retry", "write", "{}"), out reason, out message, out delay),
                "the uncertain operation remains protected after live reads and restoration");
            AssertEqual("repeated_unknown_tool_call", reason, "the safety guard remains independent from both advisories");
        }

        private static async Task KernelNeverRepeatsUnknownCallAfterInterveningSuccess()
        {
            const string uncertain = "{\"target\":\"same possible effect\"}";
            var f = new KernelFixture(
                KernelResponse(KernelCall("write", uncertain)),
                KernelResponse(KernelCall("read", "{\"target\":\"status\"}")),
                KernelResponse(KernelCall("write", uncertain)), KernelResponse());
            var outcomes = new Queue<ToolExecutionOutcome>(new[]
            {
                ToolExecutionOutcome.Unknown,
                ToolExecutionOutcome.Ok
            });
            f.Tools.OnExecute = (context, token) => Task.FromResult(
                InspectedKernelRecord(context, outcomes.Dequeue()));

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle,
                "rejecting an uncertain replay still permits another model decision");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth,
                "continuing the model does not certify the unknown effect");
            AssertContains(f.Model.Requests[3].AcceptedMessages.Last().Text, "may have had an effect",
                "unknown replay rejection reaches the model");
            AssertEqual(2, f.Tools.Calls.Count,
                "intervening success does not redispatch the unknown write");
            var rejected = f.Store.Events.Last(e => e.Execution != null).Execution;
            AssertTrue(!rejected.WasCancelled, "unknown replay rejection is not user cancellation");
            AssertEqual("repeated_unknown_tool_call", RNAssistant.Office.Services.ToolRunResultFactory.Create(rejected).ErrorCode,
                "the rejected replay keeps its reason in the actual Office projection");
        }

        private static async Task KernelAllowsInspectionAfterUnknownEffect()
        {
            var f = new KernelFixture(
                KernelResponse(KernelCall("write")),
                KernelResponse(),
                KernelResponse(KernelCall("read", "{\"target\":\"missing\"}")),
                KernelResponse(),
                KernelResponse(KernelCall("write", "{\"target\":\"other\"}")),
                KernelResponse(),
                KernelResponse(KernelCall("read")),
                KernelResponse(KernelCall("write")),
                KernelResponse());
            var outcomes = new Queue<ToolExecutionOutcome>(new[]
            {
                ToolExecutionOutcome.Unknown,
                ToolExecutionOutcome.Error,
                ToolExecutionOutcome.Ok,
                ToolExecutionOutcome.Ok
            });
            f.Tools.OnExecute = (context, token) => Task.FromResult(
                InspectedKernelRecord(context, outcomes.Dequeue()));

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle,
                "unknown effect still permits read-only inspection and a final response");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth,
                "read evidence cannot erase the prior unknown effect");
            AssertEqual("1,1,1,0,1", KernelCounts(result.Summary),
                "inspection, failed read and unrelated write are counted without replaying the uncertain call");
            AssertEqual(3, f.Store.Events.Count(e => e.Summary.Reason == "completion_requirements_unmet"),
                "immediate done, failed read and unrelated write cannot skip inspection");
            AssertEqual(4, f.Tools.Calls.Count, "inspection does not authorize replay");
            AssertEqual(ModelProtocolWire.UnknownEffectGuidance, f.Model.Requests[1].CompletionFeedback,
                "the first request after unknown already asks for investigation");
            AssertEqual(ModelProtocolWire.UnknownEffectGuidance, f.Model.Requests[2].CompletionFeedback,
                "rejected done returns actionable feedback");
            AssertEqual<string>(null, f.Model.Requests[7].CompletionFeedback,
                "successful inspection removes the workflow reminder without changing effect history");
            AssertEqual(1, result.AcceptedMessages.Count(m => m.Action == ConversationResponse.FinishAction),
                "premature done never enters accepted history");
        }

        private static async Task KernelUnknownInspectionIsBoundedAndRestored()
        {
            var f = new KernelFixture(KernelResponse(KernelCall()), KernelResponse(), KernelResponse());
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, ToolExecutionOutcome.Unknown));
            var result = await f.RunAsync(limits: new AgentRunLimits(3, 3));
            AssertEqual("model_finish", result.Summary.Reason, "an unaddressable effect permits an honest manual finish");
            AssertEqual(2, f.Model.Requests.Count, "no model loop to locate an unknown identity");
            AssertEqual(ModelProtocolWire.ManualInspectionGuidance, f.Model.Requests[1].CompletionFeedback,
                "the user can verify an unaddressable effect");
            AssertEqual(1, f.Tools.Calls.Count, "no automatic mutation retry");
            AssertEqual(ConversationOutcome.UnableToComplete, result.AcceptedMessages.Single(m =>
                m.Action == ConversationResponse.FinishAction).Outcome.Value, "uncertainty survives finish");

            var tracker = new AgentProgressTracker();
            tracker.Restore(result.AcceptedMessages);
            AssertTrue(tracker.InspectionRequired, "replay restores the inspection requirement from unknown facts");
            var readContext = new ToolExecutionContext(new ToolCall("read", "read", "{}"), f.Tools.Policies["read"],
                "run", "turn", "read-step", DateTime.UtcNow, false, 1);
            var progress = Newtonsoft.Json.JsonConvert.DeserializeObject<ToolExecutionProgress>(
                Newtonsoft.Json.JsonConvert.SerializeObject(ToolExecutionProgress.Capture(KernelRecord(readContext))));
            AssertTrue(progress.IndependentLocalRead, "captured read policy survives durable JSON");
            var history = result.AcceptedMessages.Concat(new[] {
                AgentMessage.Assistant(new AgentResponse(ConversationResponse.ExecuteAction,
                    "Inspect the uncertain effect.", "Inspect", new[] { readContext.Call })),
                AgentMessage.AcceptedToolResult("read", "Inspected", "{}", progress) }).ToArray();
            tracker = new AgentProgressTracker();
            tracker.Restore(history);
            AssertTrue(tracker.InspectionRequired, "unbound read cannot satisfy an unknown target after replay");
            string reason, message; int delay;
            AssertTrue(!tracker.CanDispatch(new ToolCall("retry", "write", "{}"), out reason, out message, out delay),
                "replayed inspection never clears the unknown replay guard");
            AssertEqual("repeated_unknown_tool_call", reason, "uncertain effect remains protected");
        }

        private static async Task KernelBrowserManualVerification()
        {
            var scope = new ResourceAuthorityScopeId("conversation", "chat");
            var resource = new ResourceIdentity(ResourceUri.Create("browser-dialog", "chat", "page", "call"));
            var originalCall = new ToolCall("call", "browser.click", "{}");
            var operation = new ToolOperationReference("page", "1", "run", originalCall.Id,
                AgentProgressTracker.Signature(originalCall), resource, "status");
            var completed = DateTime.UtcNow.AddSeconds(-1);
            var pending = new ToolExecutionProgress(ToolExecutionOutcome.Unknown, completedUtc: completed,
                operation: operation, manualVerificationRequired: true);
            var resolved = new ToolOperationObservation(operation, ToolOperationState.StoppedUnverified, DateTime.UtcNow,
                executionStopped: true, safeToInvokeAgain: false, browserInspectionComplete: true);
            var observation = new ResourceEvidence("browser-dialog-evidence", scope, new ResourceRef(resource.Uri, "resolved"), "status",
                ResourceCoverage.Whole(), true, 1, observedAt: resolved.NativeObservedAtUtc, operationObservation: resolved);
            var browserTracker = new AgentProgressTracker();
            browserTracker.Observe(originalCall, pending, "Pending dialog", null, null);
            AssertTrue(browserTracker.InspectionRequired, "a pending Browser dialog requires inspection");
            browserTracker.Observe(new ToolCall("answer", "browser.dialog", "{}"), new ToolExecutionProgress(ToolExecutionOutcome.Ok),
                "Dialog answered", new[] { observation }, null);
            AssertTrue(!browserTracker.InspectionRequired, "confirmed Browser dialog stop resolves the inspection");
            AssertTrue(!browserTracker.CanDispatch(originalCall, out _, out _, out _), "dialog response never makes the original input replayable");

            foreach (var outcome in new[] { ConversationOutcome.Partial, ConversationOutcome.UnableToComplete })
            {
                var tool = RNAssistant.Office.Tools.ExternalBrowserToolHandler.Catalog().Single(entry =>
                    entry.Id == RNAssistant.Office.Tools.ExternalBrowserToolHandler.Click);
                var partial = new AgentResponseDraft(ConversationResponse.FinishAction, "Manual verification is required.",
                    "Подтверждение клика потеряно. Проверьте страницу вручную.", results: outcome == ConversationOutcome.Partial
                        ? new[] { new ConversationResultClaim("Исходное состояние страницы прочитано, результат клика неизвестен.",
                            new[] { "call_1" }, ConversationAssessment.PartiallySatisfied) }
                        : new[] { new ConversationResultClaim("Результат клика неизвестен.", new[] { "call_2" },
                            ConversationAssessment.Unverified) }, outcome: outcome);
                var claimedSuccess = new AgentResponseDraft(ConversationResponse.FinishAction, "Claimed success after click.",
                    "Готово.", results: new[] { new ConversationResultClaim("Страница прочитана.", new[] { "call_1" },
                        ConversationAssessment.Satisfied) }, outcome: ConversationOutcome.Completed);
                var fixture = new KernelFixture(KernelResponse(KernelCall("read")), KernelResponse(KernelCall(tool.Id)), claimedSuccess, partial);
                fixture.Tools.Policies[tool.Id] = new ToolPolicySnapshot(tool.Id, "browser", tool.Policy);
                fixture.Tools.OnExecute = (context, token) => Task.FromResult(InspectedKernelRecord(context,
                    context.Call.Name == tool.Id ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Ok));
                var run = await fixture.RunAsync(limits: new AgentRunLimits(4, 3));
                AssertEqual(RunLifecycle.Completed, run.Summary.Lifecycle, "manual finish admitted");
                AssertEqual(ExecutionHealth.Unknown, run.Summary.ExecutionHealth, "manual finish preserves uncertain effect");
                AssertEqual(2, fixture.Tools.Calls.Count, "one read and one click despite lost acknowledgement");
                AssertTrue(fixture.Model.Requests[3].CompletionFeedback != null, "unsupported completed claim rejected first");
            }
        }

        private static async Task KernelOpaqueUnknownFinishesWithoutImpossibleInspection()
        {
            var f = new KernelFixture(KernelResponse(KernelCall("external")), KernelResponse());
            f.Tools.Policies["external"] = new ToolPolicySnapshot("external", "r1", new ToolPolicy(
                ToolEffect.External, ToolVerification.None, true, false, new[] { "agent" }));
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, ToolExecutionOutcome.Unknown));
            var result = await f.RunAsync(limits: new AgentRunLimits(2, 3));
            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle,
                "opaque unknown has no target that a read can inspect");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth,
                "finish preserves the uncertain effect");
            AssertEqual(1, f.Tools.Calls.Count, "opaque action is not automatically repeated");
            AssertEqual<string>(null, f.Model.Requests[1].CompletionFeedback,
                "model receives no impossible inspection instruction");
            var durable = Newtonsoft.Json.JsonConvert.DeserializeObject<ToolExecutionProgress>(
                Newtonsoft.Json.JsonConvert.SerializeObject(result.AcceptedMessages.Single(m =>
                    m.Kind == AgentMessageKind.ToolResult).Progress));
            AssertTrue(durable.OpaqueAction, "opaque classification survives durable result replay");

            var tracker = new AgentProgressTracker();
            tracker.Restore(result.AcceptedMessages);
            AssertTrue(!tracker.InspectionRequired, "replay does not invent an inspectable macro target");
            string reason, message; int delay;
            AssertTrue(tracker.CanDispatch(new ToolCall("again", "external", "{}"), out reason, out message,
                out delay, f.Tools.Policies["external"]),
                "a new explicit confirmation can authorize an opaque repeat");
            var automatic = new ToolPolicySnapshot("external", "r2", new ToolPolicy(
                ToolEffect.External, ToolVerification.None, false, false, new[] { "agent" }));
            AssertTrue(!tracker.CanDispatch(new ToolCall("again", "external", "{}"), out reason, out message,
                out delay, automatic), "auto-confirmed opaque action cannot repeat an unknown effect");
            AssertEqual("repeated_unknown_tool_call", reason, "automatic repeat remains blocked");
        }

        private static async Task KernelOpaqueNormalReturnAllowsNewCalls()
        {
            foreach (var returned in new[] { true, false })
            {
                var f = new KernelFixture(Enumerable.Range(0, returned ? 4 : 2).Select(_ => KernelResponse(KernelCall("external")))
                    .Concat(new[] { KernelResponse() }).ToArray());
                f.Tools.OnExecute = (context, token) => Task.FromResult(new ToolExecutionRecord(context,
                    ToolExecutionOutcome.Unknown, context.StartedUtc.AddMilliseconds(1), "Opaque result",
                    evidence: new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched,
                        ToolEffectEvidence.Unknown, invocationCompleted: returned),
                    result: RNAssistant.Core.Tools.Contracts.ToolResult.Unknown("Opaque result", "{\"output\":null}"),
                    resourceEffect: new ResourceEffect("invalidation-" + context.Call.Id, "external",
                        ResourceEffectOutcome.UnknownAfterDispatch, new[] {
                            new ResourceImpact(InspectionTarget, ResourceImpactRelation.Subtree) })));
                var result = await f.RunAsync(limits: new AgentRunLimits(5, 5));
                AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle,
                    "broad opaque invalidation is not an impossible full-resource inspection gate");
                AssertEqual(returned ? 4 : 1, f.Tools.Calls.Count,
                    "only normal return allows a newly proposed invocation under the same policy");
                AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth, "normal return never verifies effects");
                AssertEqual<string>(null, f.Model.Requests[1].CompletionFeedback, "no impossible inspection feedback");
                var messages = result.AcceptedMessages.Select(item => item.Kind != AgentMessageKind.ToolResult ? item :
                    AgentMessage.AcceptedToolResult(item.ToolCallId, item.Text, item.ResultJson,
                        Newtonsoft.Json.JsonConvert.DeserializeObject<ToolExecutionProgress>(
                            Newtonsoft.Json.JsonConvert.SerializeObject(item.Progress)), item.ResourceEvidence, item.ResourceEffect)).ToArray();
                var tracker = new AgentProgressTracker(); tracker.Restore(messages);
                string reason, message; int delay;
                AssertEqual(returned, tracker.CanDispatch(new ToolCall("next", "external", "{}"), out reason,
                    out message, out delay, f.Tools.Policies["external"]), "replay preserves normal-return versus interruption");
                if (returned)
                {
                    AssertTrue(tracker.NoProgressFeedback != null, "restored normal returns retain no-progress detection");
                    AssertEqual(tracker.NoProgressFeedback, f.Model.Requests[3].ProgressFeedback,
                        "the model receives repetition feedback before the fourth normal invocation");
                    AssertEqual(4, result.Summary.ToolCounts.WriteUnknown, "each normal invocation retains its unverified effect");
                    AssertTrue(messages.Where(item => item.Kind == AgentMessageKind.ToolResult)
                        .All(item => item.Progress.OpaqueActionCompleted), "each dispatched normal return retains its typed completion fact");
                }
                tracker.ObserveUserInput();
                AssertEqual<string>(null, tracker.NoProgressFeedback, "new user input clears planning feedback");
                AssertEqual(returned, tracker.CanDispatch(new ToolCall("after-input", "external", "{}"), out reason,
                    out message, out delay, f.Tools.Policies["external"]), "new user input clears stale repetition counters, never uncertain-dispatch protection");
                tracker = new AgentProgressTracker();
                tracker.Restore(messages.Concat(new[] { AgentMessage.User("Investigate another run.") }));
                AssertEqual(returned, tracker.CanDispatch(new ToolCall("after-replay", "external", "{}"), out reason,
                    out message, out delay, f.Tools.Policies["external"]), "replay applies the same input boundary");
            }
        }

        private static async Task KernelReadsAreSequentialAndBounded()
        {
            var f = new KernelFixture(KernelResponse(KernelCall("read"), KernelCall("read")), KernelResponse());
            var result = await f.RunAsync();
            AssertEqual("call_1,call_2", string.Join(",", f.Tools.Calls.Select(c => c.Call.Id)), "allocated batch order");
            AssertEqual("2,0,0,0,0", KernelCounts(result.Summary), "read-only batch accounting");
            AssertEqual("call_1,call_2", string.Join(",", f.Model.Requests[1].AcceptedMessages
                .Where(m => m.Kind == AgentMessageKind.ToolResult).Select(m => m.ToolCallId)), "closed exchange before next request");
            AssertEqual("call_1,call_2", string.Join(",", f.Model.Requests[1].AcceptedMessages.SelectMany(m => m.ToolCalls)
                .Select(call => call.Id)), "accepted history retains the runtime correlation ids");
        }

        private static async Task KernelAgentMessageBatchPreservesUnknown()
        {
            var uncertain = KernelCall(AgentCommunicationToolCatalog.Send, "{\"agent_id\":\"a-first\",\"text\":\"Question\"}");
            var other = KernelCall(AgentCommunicationToolCatalog.Send, "{\"agent_id\":\"a-second\",\"text\":\"Question\"}");
            var f = new KernelFixture(KernelResponse(uncertain, uncertain, other));
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context,
                f.Tools.Calls.Count == 1 ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Ok));
            var result = await f.RunAsync(limits: new AgentRunLimits(1, 10));
            AssertEqual(1, f.Tools.Calls.Count, "uncertain send stops the accepted batch without replay");
            var outcomes = f.Store.Events.Where(e => e.Kind == AgentRunEventKind.ToolCompleted).Select(e => e.Execution.Outcome);
            AssertEqual("Unknown,NotDispatched,NotDispatched", string.Join(",", outcomes), "separate results retain uncertainty and the unstarted tail");
            AssertEqual(1, result.Summary.ToolCounts.WriteUnknown, "unknown delivery remains unknown");
        }

        private static async Task KernelManagedBatchesKeepLocalGuards()
        {
            foreach (var calls in new[]
            {
                new[] { KernelCall("read"), KernelCall("external") },
                new[] { KernelCall("read"), KernelCall("unclassified") }
            })
            {
                var f = new KernelFixture(KernelResponse(calls));
                var result = await f.RunAsync();
                AssertEqual(RunLifecycle.Failed, result.Summary.Lifecycle, "unsafe accepted response fails closed");
                AssertEqual(0, f.Tools.Calls.Count, "whole response rejected before any dispatch");
                AssertEqual(1, result.AcceptedMessages.Count, "rejected response absent from history");
                AssertTrue(!f.Store.Events.Any(e => e.Kind == AgentRunEventKind.ResponseAccepted), "no rejected durable response");
            }

            var sequential = new KernelFixture(KernelResponse(KernelCall("write", "{\"order\":1}"),
                KernelCall("write", "{\"order\":2}"), KernelCall("read"), KernelCall("agents.send")), KernelResponse());
            var completed = await sequential.RunAsync();
            AssertEqual(RunLifecycle.Completed, completed.Summary.Lifecycle,
                "independent managed operations share a response");
            AssertEqual("1,2", string.Join(",", sequential.Tools.Calls.Where(call => call.Call.Name == "write").Select(call =>
                JObject.Parse(call.Call.ArgumentsJson).Value<int>("order"))),
                "managed operations dispatch in accepted order");
            AssertEqual(2, sequential.Model.Requests.Count, "one model response runs the independent batch");
            foreach (var outcome in new[] { ToolExecutionOutcome.Error, ToolExecutionOutcome.Unknown })
            {
                var stopped = new KernelFixture(KernelResponse(KernelCall("write"), KernelCall("read"), KernelCall("write")));
                stopped.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, outcome));
                var result = await stopped.RunAsync(limits: new AgentRunLimits(1, 10));
                AssertEqual(1, stopped.Tools.Calls.Count, "failure stops later calls: " + outcome);
                AssertEqual(2, result.AcceptedMessages.Count(m => m.Progress?.Outcome == ToolExecutionOutcome.NotDispatched),
                    "each unstarted call has a terminal result");
            }
        }

        private static async Task KernelBatchConfirmationRetainsTail()
        {
            foreach (var action in new[] { "approve", "deny", "cancel", "supersede", "policy-change" })
            {
                var f = new KernelFixture(KernelResponse(KernelCall("read"), KernelCall("confirm"),
                    KernelCall("confirm", "{\"second\":true}"), KernelCall("write")), KernelResponse());
                f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context,
                    context.Call.Name == "confirm" && !context.IsConfirmed ? ToolExecutionOutcome.AwaitingConfirmation : ToolExecutionOutcome.Ok));
                var first = await f.RunAsync();
                var checkpointJson = Newtonsoft.Json.JsonConvert.SerializeObject(new AgentRunState(first.Summary, first.Continuation.Limits));
                AssertTrue(!checkpointJson.Contains("second"), "pending tail references accepted arguments without duplicating their bodies");
                var checkpoint = Newtonsoft.Json.JsonConvert.DeserializeObject<AgentRunState>(checkpointJson);
                var restored = AgentRunContinuation.Restore(checkpoint, first.Continuation.Revision, first.AcceptedMessages);
                var pending = restored.Summary.PendingConfirmation;
                var corrupt = JObject.Parse(checkpointJson);
                corrupt["Summary"]["PendingConfirmation"]["RemainingCalls"][0]["CallId"] = "call_4";
                corrupt["Summary"]["PendingConfirmation"]["RemainingCalls"][1]["CallId"] = "call_3";
                RuntimeThrows<InvalidOperationException>(() => AgentRunContinuation.Restore(corrupt.ToObject<AgentRunState>(),
                    first.Continuation.Revision, first.AcceptedMessages));
                AssertEqual("call_3,call_4", string.Join(",", pending.RemainingCalls.Select(item => item.CallId)), "durable ordered tail");
                AssertEqual(1, first.AcceptedMessages.Count(m => m.Kind == AgentMessageKind.ToolResult), "pending batch is not prematurely closed");
                if (action == "policy-change")
                    f.Tools.Policies["confirm"] = new ToolPolicySnapshot("confirm", "r2", f.Tools.Policies["confirm"].Policy);
                var resumeToken = action == "cancel" ? new CancellationToken(true) : CancellationToken.None;
                var next = await f.Kernel.ResumeAsync("run", pending.PendingId, restored, resumeToken,
                    supersedePending: action == "supersede", rejectPending: action == "deny");
                if (action == "approve")
                {
                    AssertEqual(RunLifecycle.AwaitingConfirmation, next.Summary.Lifecycle, "second mutation asks for its own confirmation");
                    AssertEqual(1, f.Model.Requests.Count, "no model call while accepted batch remains pending");
                    AssertEqual("call_4", next.Summary.PendingConfirmation.RemainingCalls.Single().CallId, "tail advances without replay");
                    next = await f.Kernel.ResumeAsync("run", next.Summary.PendingConfirmation.PendingId, next.Continuation, CancellationToken.None);
                    AssertEqual(RunLifecycle.Completed, next.Summary.Lifecycle, "batch completes after both confirmations");
                    AssertEqual("call_1,call_2,call_2,call_3,call_3,call_4", string.Join(",", f.Tools.Calls.Select(c => c.Call.Id)), "only pending call resumes, earlier effects never repeat");
                    AssertEqual(4, next.Summary.ToolStepsUsed, "each call is charged once");
                }
                else AssertEqual(2, f.Tools.Calls.Count, "tail never dispatches after " + action);
                AssertEqual(4, next.AcceptedMessages.Count(m => m.Kind == AgentMessageKind.ToolResult), "all accepted calls close exactly once");
                AssertTrue(next.AcceptedMessages.Where(m => m.Kind == AgentMessageKind.ToolResult).Select(m => m.ToolCallId).Distinct().Count() == 4,
                    "no duplicate terminal results");
            }
        }

        private static async Task KernelRejectsAllocationCollisions(bool acrossSteps)
        {
            var f = acrossSteps
                ? new KernelFixture(KernelResponse(KernelCall("read")),
                    KernelResponse(KernelCall("read"), KernelCall("read")))
                : new KernelFixture(KernelResponse(KernelCall("read"), KernelCall("read")));
            var allocated = new Queue<string>(acrossSteps
                ? new[] { "call_1", "call_2", "CALL_1" } : new[] { "call_1", "CALL_1" });
            f.NewCallId = () => allocated.Dequeue();
            var result = await f.RunAsync();
            AssertEqual(RunLifecycle.Failed, result.Summary.Lifecycle, "runtime id collision fails closed");
            AssertEqual("call_id_allocation_failed", result.Summary.Reason, "collision is an infrastructure failure, not invalid model output");
            AssertEqual(acrossSteps ? 1 : 0, f.Tools.Calls.Count, "rejected batch has no effects");
            AssertEqual(acrossSteps ? 1 : 0, f.Store.Events.Count(e => e.Kind == AgentRunEventKind.ResponseAccepted),
                "only accepted responses persist");
            AssertEqual(acrossSteps ? 2 : 1, f.Model.Requests.Count, "allocator collision does not request model repair");
            AssertEqual(acrossSteps ? 3 : 2, f.AllocationCount, "colliding allocation is not retried");
            AssertTrue(!result.AcceptedMessages.SelectMany(m => m.ToolCalls).Any(c => c.Id == "call_2"),
                "partially allocated response is not accepted");
        }

        private static async Task KernelAllocatesUniqueIdsForRepeatedCalls()
        {
            const string arguments = "{\"query\":\"same input\",\"note\":\"kept exactly\"}";
            var repeated = KernelCall("read", arguments);
            var f = new KernelFixture(KernelResponse(repeated, repeated), KernelResponse(repeated), KernelResponse());
            // Exercise the production generator, not the fixture's deterministic allocator.
            var kernel = new AgentKernel(f.Model, f.Tools, f.Store);
            var result = await kernel.RunAsync(new AgentRunRequest("run", "turn", "Read the same input.",
                new AgentRunLimits(5, 5)), CancellationToken.None);
            var accepted = f.Store.Events.Where(e => e.Kind == AgentRunEventKind.ResponseAccepted)
                .SelectMany(e => e.Response.ToolCalls).ToArray();
            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "identical payloads remain ordinary calls");
            AssertEqual(3, accepted.Length, "each draft occurrence receives its own accepted call");
            AssertEqual(3, accepted.Select(call => call.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                "same draft in a batch and a later step receives distinct runtime ids");
            AssertTrue(accepted.All(call => call.Id.StartsWith("call_", StringComparison.Ordinal) && call.Id.Length <= 64 &&
                call.Id.All(character => character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z' ||
                    character >= '0' && character <= '9' || character == '_' || character == '-')),
                "default ids are safe for native tool history");
            AssertTrue(accepted.All(call => call.Name == repeated.Name && call.ArgumentsJson == arguments),
                "allocation preserves the exact model payload");
            AssertTrue(accepted.Select(call => call.Id).SequenceEqual(f.Tools.Calls.Select(context => context.Call.Id)),
                "execution retains ids and ordering from accepted persistence");
            AssertEqual("3,0,0,0,0", KernelCounts(result.Summary), "identical calls are not silently deduplicated");
            AssertEqual(3, f.Model.Requests.Count, "allocation adds no model request or repair");
        }

        private static async Task KernelRejectsInvalidAllocatorOutput()
        {
            foreach (var allocate in new Func<string>[]
            {
                () => null, () => string.Empty, () => " ", () => "unsafe.id", () => new string('a', 65),
                () => { throw new InvalidOperationException("Allocator unavailable."); }
            })
            {
                var f = new KernelFixture(KernelResponse(KernelCall()));
                f.NewCallId = allocate;
                var result = await f.RunAsync();
                AssertEqual(RunLifecycle.Failed, result.Summary.Lifecycle, "allocator failure stops the invocation");
                AssertEqual("call_id_allocation_failed", result.Summary.Reason, "allocator faults remain infrastructure failures");
                AssertEqual(ExecutionHealth.Clean, result.Summary.ExecutionHealth, "allocation cannot invent an execution effect");
                AssertEqual(0, f.Tools.Calls.Count, "invalid runtime id never reaches dispatch");
                AssertEqual(1, result.AcceptedMessages.Count, "failed allocation is absent from accepted history");
                AssertTrue(!f.Store.Events.Any(e => e.Kind == AgentRunEventKind.ResponseAccepted), "no partial accepted response is persisted");
                AssertEqual(1, f.Model.Requests.Count, "allocator faults do not trigger model repair");
                AssertEqual(1, f.AllocationCount, "allocator faults are not retried");
            }
        }

        private static async Task KernelRequestsAreDetachedSnapshots()
        {
            var oldCall = new ToolCall("prior_read", "read", "{}");
            var history = new List<AgentMessage> { AgentMessage.User("old turn"),
                AgentMessage.Assistant(new AgentResponse(ConversationResponse.ExecuteAction,
                    "Read prior state.", "Prior accepted read.", new[] { oldCall })),
                AgentMessage.AcceptedToolResult(oldCall.Id, "old result", "{}") };
            var f = new KernelFixture(KernelResponse(KernelCall("read")), KernelResponse());
            var request = new AgentRunRequest("run", "turn", "new turn", new AgentRunLimits(5, 5), history);
            history.Clear();
            var result = await f.Kernel.RunAsync(request, CancellationToken.None);
            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "prior accepted history remains usable");
            AssertEqual(4, f.Model.Requests[0].AcceptedMessages.Count, "first request is not mutated by later steps");
            AssertEqual("prior_read", string.Join(",", f.Model.Requests[0].AcceptedMessages.SelectMany(m => m.ToolCalls)
                .Select(call => call.Id)), "first request keeps original accepted history snapshot");
            AssertEqual("prior_read,call_1", string.Join(",", f.Model.Requests[1].AcceptedMessages.SelectMany(m => m.ToolCalls)
                .Select(call => call.Id)), "next request gains only the accepted runtime call");
            AssertEqual(0, f.Store.Events[0].Summary.IterationsUsed, "initial summary remains unchanged");
        }

        private static async Task KernelClassifiesModelFailures()
        {
            foreach (ModelProtocolFailureKind kind in Enum.GetValues(typeof(ModelProtocolFailureKind)))
            {
                var f = new KernelFixture();
                f.Model.OnSend = (request, token) => Task.FromResult(AgentModelResult.Failed(kind, "boundary failure"));
                var result = await f.RunAsync();
                AssertEqual(kind == ModelProtocolFailureKind.Cancelled ? RunLifecycle.Cancelled : RunLifecycle.Failed,
                    result.Summary.Lifecycle, "typed failure classification");
                AssertEqual(ExecutionHealth.Clean, result.Summary.ExecutionHealth, "model failure does not invent tool errors");
                AssertEqual(1, f.Model.Requests.Count, "kernel has no protocol retries");
                AssertEqual(1, result.AcceptedMessages.Count, "failure is not accepted model history");
                AssertEqual(0, f.AllocationCount, "failed model response allocates no call ids");
            }
            var refusal = new KernelFixture();
            refusal.Model.OnSend = (request, token) => Task.FromResult(AgentModelResult.Refused("Provider refusal."));
            var refused = await refusal.RunAsync();
            AssertEqual("provider_refused", refused.Summary.Reason, "native refusal locally classified");
            AssertEqual(RunLifecycle.Failed, refused.Summary.Lifecycle, "refusal is not model-owned status");
            AssertEqual(1, refused.AcceptedMessages.Count, "native refusal stays out of conversation JSON");
            AssertEqual(0, refusal.AllocationCount, "native refusal allocates no call ids");
        }

        private static async Task KernelCancellationBeforeDispatch(AgentRunEventKind boundary, bool duringPolicyLookup = false)
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall()));
                f.Store.OnAppended = fact =>
                {
                    if (fact.Kind != boundary) return;
                    if (duringPolicyLookup) f.Tools.BeforeDescribe = () => cancellation.Cancel();
                    else cancellation.Cancel();
                };
                var result = await f.RunAsync(cancellation.Token);
                AssertEqual(RunLifecycle.Cancelled, result.Summary.Lifecycle, "cancelled at mandatory append boundary");
                var beforeModel = boundary == AgentRunEventKind.Started || boundary == AgentRunEventKind.ModelStepStarted;
                AssertEqual(beforeModel ? 0 : 1, f.Model.Requests.Count, "no cancelled model dispatch");
                AssertEqual(0, f.Tools.Calls.Count, "no cancelled tool dispatch");
                AssertEqual("0,0,0,0,0", KernelCounts(result.Summary), "non-dispatch never invents effects");
                if (!beforeModel)
                    AssertEqual(1, result.AcceptedMessages.Count(m => m.Kind == AgentMessageKind.ToolResult), "accepted call closed");
            }
        }

        private static async Task KernelIgnoresLateCancelledResponse()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var f = new KernelFixture();
                f.Model.OnSend = (request, token) =>
                {
                    cancellation.Cancel();
                    return Task.FromResult(AgentModelResult.Accepted(KernelResponse(KernelCall())));
                };
                var result = await f.RunAsync(cancellation.Token);
                AssertEqual(RunLifecycle.Cancelled, result.Summary.Lifecycle, "late response cannot revive cancelled run");
                AssertEqual(0, f.Tools.Calls.Count, "no late dispatch");
                AssertEqual(1, result.AcceptedMessages.Count, "late response not accepted");
                AssertEqual(0, f.AllocationCount, "late cancelled draft never receives an id");
            }
        }

        private static async Task KernelCancellationAfterPossibleDispatch(bool write)
        {
            var f = new KernelFixture(KernelResponse(KernelCall(write ? "write" : "read")));
            f.Tools.OnExecute = (context, token) => { throw new OperationCanceledException("Executor interrupted."); };
            var result = await f.RunAsync();
            AssertEqual(RunLifecycle.Cancelled, result.Summary.Lifecycle, "executor cancellation");
            AssertEqual(write ? ExecutionHealth.Unknown : ExecutionHealth.Errors, result.Summary.ExecutionHealth,
                "possible effects never become clean");
            AssertEqual(write ? "0,0,0,0,1" : "0,1,0,0,0", KernelCounts(result.Summary), "conservative missing terminal evidence");
            AssertEqual(1, f.Tools.Calls.Count, "no retry after ambiguous execution");
            AssertTrue(f.Store.Events.Single(e => e.Execution != null).Execution.MayHaveDispatched, "runtime entry is only possible dispatch");
            AssertEqual(write ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Error,
                result.AcceptedMessages.Last().Execution.Outcome, "model adapter receives typed synthetic evidence, not message heuristics");
        }

        private static async Task KernelCancellationPreservesTerminalEvidence()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall()));
                f.Tools.OnExecute = (context, token) =>
                {
                    cancellation.Cancel();
                    return Task.FromResult(KernelRecord(context));
                };
                var result = await f.RunAsync(cancellation.Token);
                AssertEqual(RunLifecycle.Cancelled, result.Summary.Lifecycle, "cancel stops next model step");
                AssertEqual("0,0,1,0,0", KernelCounts(result.Summary), "known terminal success is not overwritten by cancellation");
                AssertEqual(1, f.Model.Requests.Count, "no model step after cancellation");
            }
        }

        private static async Task KernelCancelledBatchClosesAllCalls()
        {
            foreach (var tool in new[] { "read", "agents.send" })
            using (var cancellation = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall(tool), KernelCall(tool)));
                f.Tools.OnExecute = (context, token) =>
                {
                    cancellation.Cancel();
                    return Task.FromResult(KernelRecord(context));
                };
                var result = await f.RunAsync(cancellation.Token);
                AssertEqual(1, f.Tools.Calls.Count, "rest of batch never dispatched");
                AssertEqual(tool == "read" ? "1,0,0,0,0" : "0,0,1,0,0", KernelCounts(result.Summary), "only actual result counted");
                AssertEqual("call_1,call_2", string.Join(",", result.AcceptedMessages.Where(m => m.Kind == AgentMessageKind.ToolResult)
                    .Select(m => m.ToolCallId)), "all accepted calls closed in returned history");
                AssertEqual(AgentRunEventKind.SummaryChanged, f.Store.Events.Last().Kind, "summary follows closure");
                AssertEqual(ToolExecutionOutcome.NotDispatched, f.Store.Events.Last(e => e.Execution != null).Execution.Outcome,
                    "unexecuted batch tail is explicit");
                AssertEqual(ToolExecutionOutcome.NotDispatched, result.AcceptedMessages.Last().Execution.Outcome,
                    "synthetic non-dispatch remains typed for the model adapter");
            }
        }

        private static async Task KernelHonorsLimits(bool iterations)
        {
            var f = iterations
                ? new KernelFixture(KernelResponse(KernelCall("read")))
                : new KernelFixture(KernelResponse(KernelCall("read"), KernelCall("read")));
            var result = await f.RunAsync(limits: new AgentRunLimits(iterations ? 1 : 5, iterations ? 5 : 1));
            AssertEqual(RunLifecycle.Failed, result.Summary.Lifecycle, "limit is runtime failure");
            AssertEqual(iterations ? "iteration_limit" : "tool_step_limit", result.Summary.Reason, "specific limit");
            AssertEqual(1, f.Tools.Calls.Count, "no execution over budget");
            AssertEqual(1, result.Summary.ToolStepsUsed, "bounded tool accounting");
            AssertEqual("1,0,0,0,0", KernelCounts(result.Summary), "limit cannot erase successful read");
        }

        private static async Task KernelConfirmationSharesAccounting(ToolExecutionOutcome before, ToolExecutionOutcome after,
            ExecutionHealth health, string counts)
        {
            var f = new KernelFixture(KernelResponse(KernelCall()), KernelResponse(KernelCall("confirm")),
                KernelResponse());
            f.Tools.OnExecute = (context, token) => Task.FromResult(InspectedKernelRecord(context, context.Call.Name == "write"
                ? before : context.IsConfirmed ? after : ToolExecutionOutcome.AwaitingConfirmation));
            var paused = await f.RunAsync(limits: new AgentRunLimits(3, 2));
            AssertEqual(RunLifecycle.AwaitingConfirmation, paused.Summary.Lifecycle, "runtime owns pause");
            AssertEqual(2, paused.Summary.ToolStepsUsed, "pending step precharged once");
            var pending = paused.Summary.PendingConfirmation;
            AssertEqual(0, paused.AcceptedMessages.Count(m => m.Kind == AgentMessageKind.ToolResult && m.ToolCallId == pending.Call.Id),
                "pending is not a fabricated execution result");
            var resumed = await f.Kernel.ResumeAsync("run", pending.PendingId, paused.Continuation, CancellationToken.None);
            AssertEqual(health == ExecutionHealth.Unknown ? RunLifecycle.Failed : RunLifecycle.Completed,
                resumed.Summary.Lifecycle, "uncertain effect still requires inspection after confirmation");
            if (health == ExecutionHealth.Unknown)
                AssertEqual("iteration_limit", resumed.Summary.Reason, "unknown effect cannot finish by narration");
            AssertEqual(health, resumed.Summary.ExecutionHealth, "cumulative health preserved across confirmation");
            AssertEqual(counts, KernelCounts(resumed.Summary), "confirmed call counted exactly once");
            AssertEqual(2, resumed.Summary.ToolStepsUsed, "resume does not double-charge tool budget");
            AssertEqual(3, resumed.Summary.IterationsUsed, "resume shares model budget");
            AssertEqual("run", f.Tools.Calls.Last().RunId, "confirmation remains in the accepted run");
            AssertEqual("turn", f.Tools.Calls.Last().TurnId, "same user turn");
            AssertEqual(f.Tools.Calls[1].StepId, f.Tools.Calls[2].StepId, "original model step retained");
            AssertEqual(1, f.Tools.Calls.Last().RemainingToolSteps, "pending reservation reusable only for the confirmed call");
            AssertEqual("call_1,call_2", string.Join(",", f.Model.Requests.Last().AcceptedMessages.SelectMany(m => m.ToolCalls)
                .Select(call => call.Id)), "resume retains runtime ids in accepted history");
            AssertEqual(pending.Call.Id, f.Tools.Calls.Last().Call.Id, "confirmation reuses the accepted call id");
            AssertEqual(2, f.AllocationCount, "confirmation and final response allocate no new ids");
            AssertEqual(RunLifecycle.AwaitingConfirmation, paused.Summary.Lifecycle, "pause snapshot immutable");
        }

        private static async Task KernelAllowsConfirmationAfterUnknownEffect()
        {
            var f = new KernelFixture(
                KernelResponse(KernelCall()),
                KernelResponse(KernelCall("confirm")),
                KernelResponse(),
                KernelResponse(KernelCall("read")),
                KernelResponse(KernelCall()), KernelResponse());
            var outcomes = new Queue<ToolExecutionOutcome>(new[]
            {
                ToolExecutionOutcome.Unknown,
                ToolExecutionOutcome.AwaitingConfirmation,
                ToolExecutionOutcome.Ok,
                ToolExecutionOutcome.Ok
            });
            f.Tools.OnExecute = (context, token) => Task.FromResult(
                InspectedKernelRecord(context, outcomes.Dequeue()));

            var result = await f.RunAsync();

            AssertEqual(RunLifecycle.AwaitingConfirmation, result.Summary.Lifecycle,
                "unknown effect does not prevent a later confirmation flow");
            AssertEqual("confirmation_required", result.Summary.Reason,
                "confirmation keeps its ordinary runtime-owned gate");
            AssertEqual(2, f.Tools.Calls.Count,
                "later confirmation-required mutation reaches runtime");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth,
                "pending confirmation keeps prior unknown health visible");
            var restored = AgentRunContinuation.Restore(new AgentRunState(result.Summary,
                result.Continuation.Limits), result.Continuation.Revision, result.AcceptedMessages);
            var resumed = await f.Kernel.ResumeAsync("run", result.Summary.PendingConfirmation.PendingId,
                restored, CancellationToken.None);
            AssertEqual(RunLifecycle.Completed, resumed.Summary.Lifecycle,
                "the model can continue after the restored guard rejects unknown replay: " +
                resumed.Summary.Reason + ", requests " + f.Model.Requests.Count);
            AssertEqual(ExecutionHealth.Unknown, resumed.Summary.ExecutionHealth,
                "an unrelated confirmed write does not erase unknown effect evidence");
            AssertEqual(4, f.Tools.Calls.Count, "only the confirmed call and inspection are dispatched on resume");
            AssertEqual(1, f.Store.Events.Count(e => e.Summary.Reason == "completion_requirements_unmet"),
                "restored uncertainty still rejects done before inspection");
            AssertEqual(ModelProtocolWire.UnknownEffectGuidance, f.Model.Requests[2].CompletionFeedback,
                "confirmation does not erase the inspection requirement");
        }

        private static async Task KernelRejectsAllocationCollisionAfterConfirmation()
        {
            var f = new KernelFixture(KernelResponse(KernelCall("confirm")), KernelResponse(KernelCall("read")));
            var allocated = new Queue<string>(new[] { "call_1", "CALL_1" });
            f.NewCallId = () => allocated.Dequeue();
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context,
                context.IsConfirmed ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.AwaitingConfirmation));
            var paused = await f.RunAsync();
            var pending = paused.Summary.PendingConfirmation;
            var resumed = await f.Kernel.ResumeAsync("run", pending.PendingId, paused.Continuation, CancellationToken.None);
            AssertEqual(RunLifecycle.Failed, resumed.Summary.Lifecycle, "allocation checks retained ids after confirmation");
            AssertEqual("call_id_allocation_failed", resumed.Summary.Reason, "post-confirmation collision remains an infrastructure failure");
            AssertEqual(2, f.Tools.Calls.Count, "only pending and confirmed dispatches enter runtime");
            AssertEqual(2, f.AllocationCount, "resume reuses the pending id and does not retry a later collision");
            AssertEqual(2, f.Model.Requests.Count, "allocation failure does not start model repair");
            AssertEqual(1, f.Store.Events.Count(e => e.Kind == AgentRunEventKind.ResponseAccepted),
                "colliding response is absent from durable history");
            AssertEqual(pending.Call.Id, resumed.AcceptedMessages.Single(m => m.Kind == AgentMessageKind.ToolResult).ToolCallId,
                "confirmed result keeps its original correlation id");
            AssertEqual("0,0,1,0,0", KernelCounts(resumed.Summary), "confirmed effect preserved despite allocation failure");
        }

        private static async Task KernelRestoredContinuationDoesNotAllocatePendingId()
        {
            const string arguments = "{\"source\":\"original accepted input\"}";
            var f = new KernelFixture(KernelResponse(KernelCall("confirm", arguments)), KernelResponse());
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context,
                context.IsConfirmed ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.AwaitingConfirmation));
            var paused = await f.RunAsync();
            var pending = paused.Summary.PendingConfirmation;
            var restored = AgentRunContinuation.Restore(new AgentRunState(paused.Summary,
                paused.Continuation.Limits), paused.Continuation.Revision, paused.AcceptedMessages);
            var resumeAllocations = 0;
            var kernel = new AgentKernel(f.Model, f.Tools, f.Store, newCallId: () =>
            {
                resumeAllocations++;
                throw new InvalidOperationException("Pending call must already have an id.");
            });
            var resumed = await kernel.ResumeAsync("run", pending.PendingId, restored, CancellationToken.None);
            AssertEqual(RunLifecycle.Completed, resumed.Summary.Lifecycle, "restored continuation resumes in a new kernel");
            AssertEqual(0, resumeAllocations, "restoring and executing a pending call does not generate a replacement id");
            AssertEqual(1, f.AllocationCount, "one id was allocated before the original acceptance");
            AssertEqual(pending.Call.Id, restored.AcceptedCallIds.Single(), "restored run retains its accepted id scope");
            AssertEqual(2, f.Tools.Calls.Count, "one pending entry and one confirmed execution");
            AssertTrue(f.Tools.Calls.All(context => context.Call.Id == pending.Call.Id && context.Call.ArgumentsJson == arguments),
                "pending and confirmed execution retain the original id and payload");
            AssertEqual(f.Tools.Calls[0].StepId, f.Tools.Calls[1].StepId, "confirmation preserves the original model step");
            AssertEqual("run", f.Tools.Calls.Last().RunId, "confirmed execution retains the accepted run");
            AssertEqual(paused.Summary.TurnId, f.Tools.Calls.Last().TurnId, "logical turn remains unchanged");
            AssertEqual(pending.Call.Id, resumed.AcceptedMessages.Single(m => m.Kind == AgentMessageKind.ToolResult).ToolCallId,
                "confirmed result pairs with the persisted accepted call");
            AssertEqual("0,0,1,0,0", KernelCounts(resumed.Summary), "confirmation records exactly one effect");
        }

        private static async Task KernelRejectsStaleConfirmation()
        {
            var f = new KernelFixture(KernelResponse(KernelCall("confirm")), KernelResponse());
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context,
                context.IsConfirmed ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.AwaitingConfirmation));
            var paused = await f.RunAsync();
            await KernelThrowsAsync<InvalidOperationException>(() =>
                f.Kernel.ResumeAsync("run", "different", paused.Continuation, CancellationToken.None));
            AssertEqual(1, f.Tools.Calls.Count, "wrong pending id cannot execute");
            var pendingId = paused.Summary.PendingConfirmation.PendingId;
            var eventsBeforeWrongRun = f.Store.Events.Count;
            await KernelThrowsAsync<InvalidOperationException>(() =>
                f.Kernel.ResumeAsync("wrong", pendingId, paused.Continuation, CancellationToken.None));
            AssertEqual(eventsBeforeWrongRun, f.Store.Events.Count, "wrong run id cannot claim a continuation cursor");
            await f.Kernel.ResumeAsync("run", pendingId, paused.Continuation, CancellationToken.None);
            await KernelThrowsAsync<RunStoreException>(() =>
                f.Kernel.ResumeAsync("run", pendingId, paused.Continuation, CancellationToken.None));
            AssertEqual(2, f.Tools.Calls.Count, "stale cursor rejected before a second confirmed dispatch");
        }

        private static async Task KernelCancelsPendingWithoutDanglingCall()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall("confirm")));
                f.Tools.OnExecute = (context, token) =>
                {
                    cancellation.Cancel();
                    return Task.FromResult(KernelRecord(context, ToolExecutionOutcome.AwaitingConfirmation));
                };
                var result = await f.RunAsync(cancellation.Token);
                AssertEqual(RunLifecycle.Cancelled, result.Summary.Lifecycle, "cancellation beats unexecuted pending");
                AssertTrue(result.Continuation == null && result.Summary.PendingConfirmation == null, "no resumable cancelled confirmation");
                AssertEqual("0,0,0,0,0", KernelCounts(result.Summary), "pending never counted as effect");
                AssertEqual(1, result.AcceptedMessages.Count(m => m.Kind == AgentMessageKind.ToolResult), "cancelled call closed");
            }
        }

        private static async Task KernelDeniesPendingWithoutDispatch()
        {
            var f = new KernelFixture(KernelResponse(KernelCall("confirm")));
            f.Tools.OnExecute = (context, token) => Task.FromResult(
                KernelRecord(context, ToolExecutionOutcome.AwaitingConfirmation));
            var paused = await f.RunAsync();
            var denied = await f.Kernel.ResumeAsync("run", paused.Summary.PendingConfirmation.PendingId,
                paused.Continuation, CancellationToken.None, rejectPending: true);
            AssertEqual(RunLifecycle.Cancelled, denied.Summary.Lifecycle, "denial terminates the run");
            AssertEqual("confirmation_denied", denied.Summary.Reason, "denial has a distinct runtime reason");
            AssertEqual(1, f.Tools.Calls.Count, "denial never reaches confirmed dispatch");
            AssertEqual(ToolExecutionOutcome.NotDispatched,
                denied.AcceptedMessages.Single(message => message.Kind == AgentMessageKind.ToolResult).Progress.Outcome,
                "accepted call is closed without an effect");
        }

        private static async Task KernelPolicyChangeStopsDispatch(bool confirmation)
        {
            var f = new KernelFixture(KernelResponse(KernelCall(confirmation ? "confirm" : "write")), KernelResponse());
            if (confirmation)
            {
                f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, ToolExecutionOutcome.AwaitingConfirmation));
                var paused = await f.RunAsync();
                f.Tools.Policies["confirm"] = new ToolPolicySnapshot("confirm", "changed", true, true);
                var result = await f.Kernel.ResumeAsync("run", paused.Summary.PendingConfirmation.PendingId,
                    paused.Continuation, CancellationToken.None);
                AssertEqual(1, f.Tools.Calls.Count, "changed confirmed policy never executes");
                AssertEqual("0,0,0,1,0", KernelCounts(result.Summary), "known rejection is error, not unknown effect");
            }
            else
            {
                f.Store.OnAppended = fact =>
                {
                    if (fact.Kind == AgentRunEventKind.ToolStarted)
                        f.Tools.Policies["write"] = new ToolPolicySnapshot("write", "changed", true);
                };
                var result = await f.RunAsync();
                AssertEqual(0, f.Tools.Calls.Count, "changed accepted policy never executes");
                AssertEqual("0,0,0,1,0", KernelCounts(result.Summary), "known pre-dispatch rejection");
            }
            AssertTrue(!f.Store.Events.Single(e => e.Execution != null && e.Execution.Outcome == ToolExecutionOutcome.Error)
                .Execution.MayHaveDispatched, "policy rejection has no ambiguous dispatch");
        }

        private static async Task KernelStoreFailureStopsBeforeDispatch()
        {
            foreach (var boundary in new[] { AgentRunEventKind.Started, AgentRunEventKind.ModelStepStarted,
                AgentRunEventKind.ResponseAccepted, AgentRunEventKind.ToolStarted })
            {
                var f = new KernelFixture(KernelResponse(KernelCall()));
                f.Store.FailOn = fact => fact.Kind == boundary;
                var failure = await KernelThrowsAsync<RunStoreException>(() => f.RunAsync());
                AssertEqual(0, f.Tools.Calls.Count, "mandatory evidence failure prevents tool dispatch");
                AssertEqual("0,0,0,0,0", KernelCounts(failure.UnpersistedSummary), "no invented persisted effects");
                AssertEqual(1, f.Store.FailedAppends, "mandatory append is never retried automatically");
                AssertTrue(!f.Store.Events.Any(e => e.Kind == AgentRunEventKind.SummaryChanged), "no false durable terminal");
                if (boundary == AgentRunEventKind.Started || boundary == AgentRunEventKind.ModelStepStarted)
                    AssertEqual(0, f.Model.Requests.Count, "mandatory model boundary precedes network");
            }
        }

        private static async Task KernelStoreFailurePreservesUnpersistedEvidence()
        {
            foreach (var boundary in new[] { AgentRunEventKind.ToolCompleted, AgentRunEventKind.SummaryChanged })
            {
                var f = new KernelFixture(KernelResponse(KernelCall()), KernelResponse());
                f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, ToolExecutionOutcome.Unknown));
                f.Store.FailOn = fact => fact.Kind == boundary;
                var failure = await KernelThrowsAsync<RunStoreException>(() => f.RunAsync());
                AssertEqual(RunLifecycle.Failed, failure.UnpersistedSummary.Lifecycle, "store failure stops execution");
                AssertEqual(ExecutionHealth.Unknown, failure.UnpersistedSummary.ExecutionHealth, "possible effect survives append failure in memory");
                AssertEqual("0,0,0,0,1", KernelCounts(failure.UnpersistedSummary), "unpersisted evidence explicitly labelled");
                AssertEqual(1, f.Tools.Calls.Count, "no effect replay after failed append");
                AssertEqual(1, f.Store.FailedAppends, "no automatic append retry");
                AssertTrue(!f.Store.Events.Any(e => e.Kind == AgentRunEventKind.SummaryChanged), "failed terminal was not persisted");
            }
            var noCursor = new KernelFixture(KernelResponse());
            noCursor.Store.ReturnUnchangedCursor = true;
            await KernelThrowsAsync<RunStoreException>(() => noCursor.RunAsync());
            AssertEqual(0, noCursor.Model.Requests.Count, "unchanged cursor cannot authorize dispatch");
        }

        private static async Task KernelRejectsMissingExecutionEvidence()
        {
            var f = new KernelFixture(KernelResponse(KernelCall()));
            f.Tools.OnExecute = (context, token) => Task.FromResult<ToolExecutionRecord>(null);
            var result = await f.RunAsync();
            AssertEqual(RunLifecycle.Failed, result.Summary.Lifecycle, "missing runtime record is technical failure");
            AssertEqual(ExecutionHealth.Unknown, result.Summary.ExecutionHealth, "missing terminal cannot certify write effect");
            AssertEqual(1, f.Tools.Calls.Count, "no retry for missing evidence");
        }

        private static async Task KernelLocalInteractionEndsWithoutExtraModelStep()
        {
            var f = new KernelFixture(KernelResponse(KernelCall("unclassified")));
            f.Tools.OnExecute = (context, token) => Task.FromResult(KernelRecord(context, awaitingUser: true));
            var result = await f.RunAsync();
            AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "bounded local interaction ends this invocation");
            AssertEqual("awaiting_user", result.Summary.Reason, "reason is separate from lifecycle");
            AssertEqual(1, f.Model.Requests.Count, "no unsolicited next step");
        }

        private static async Task<TException> KernelThrowsAsync<TException>(Func<Task> action) where TException : Exception
        {
            try { await action(); }
            catch (TException ex) { return ex; }
            throw new InvalidOperationException("Expected " + typeof(TException).Name);
        }

        private static void KernelCheckpointRejected(Action action, string reason)
        {
            var rejected = false;
            try { action(); }
            catch (InvalidOperationException) { rejected = true; }
            AssertTrue(rejected, reason);
        }

        private static async Task KernelContinuesStoppedCheckpoint()
        {
            foreach (var nextTool in new[] { false, true })
            using (var cancel = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall("write")),
                    nextTool ? KernelResponse(KernelCall("read")) : KernelResponse());
                f.Store.OnAppended = fact => { if (fact.Kind == AgentRunEventKind.ToolCompleted) cancel.Cancel(); };
                var limits = new AgentRunLimits(2, 1);
                var stopped = await f.RunAsync(cancel.Token, limits);
                var continuation = AgentRunContinuation.RestoreCheckpoint(new AgentRunState(stopped.Summary, limits),
                    f.Store.Events.Count, stopped.AcceptedMessages);
                f.Store.OnAppended = null;
                var result = await f.Kernel.ContinueAsync(continuation, CancellationToken.None);
                AssertEqual("run", result.Summary.RunId, "run identity retained");
                AssertEqual("turn", result.Summary.TurnId, "turn identity retained");
                AssertEqual(2, result.Summary.IterationsUsed, "remaining iteration spent exactly once");
                AssertEqual(1, result.Summary.ToolStepsUsed, "tool budget not reset");
                AssertEqual(1, f.Tools.Calls.Count, "completed write not replayed and new call cannot exceed budget");
                AssertEqual(1, result.Summary.ToolCounts.WriteOk, "verified effect count retained");
                AssertEqual(nextTool ? "tool_step_limit" : "model_finish", result.Summary.Reason, "original limit enforced");
                await KernelThrowsAsync<RunStoreException>(() => f.Kernel.ContinueAsync(continuation, CancellationToken.None));
                AssertEqual(2, f.Model.Requests.Count, "stale cursor cannot dispatch model");
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreCheckpoint(
                    new AgentRunState(result.Summary, limits), f.Store.Events.Count, result.AcceptedMessages), "terminal run cannot continue");
            }
        }

        private static async Task KernelRejectsUnsafeCheckpoint()
        {
            using (var cancel = new CancellationTokenSource())
            {
                var f = new KernelFixture(KernelResponse(KernelCall("write")));
                f.Store.OnAppended = fact => { if (fact.Kind == AgentRunEventKind.ResponseAccepted) cancel.Cancel(); };
                var stopped = await f.RunAsync(cancel.Token);
                var limits = new AgentRunLimits(10, 10);
                var incomplete = stopped.AcceptedMessages.Where(message => message.Kind != AgentMessageKind.ToolResult).ToArray();
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreCheckpoint(
                    new AgentRunState(stopped.Summary, limits), 0, incomplete), "unresolved accepted call cannot be replayed");
                var context = new ToolExecutionContext(new ToolCall("unfinished", "write", "{}"), f.Tools.Policies["write"],
                    "run", "turn", "step", DateTime.UtcNow, false, 1);
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreCheckpoint(
                    new AgentRunState(stopped.Summary, limits, context), 0, stopped.AcceptedMessages), "in-flight tool blocks continuation");
                var unknown = new RunSummary("run", "turn", RunLifecycle.Cancelled, new ToolCounts(writeUnknown: 1),
                    1, 1, "", "cancelled", null);
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreCheckpoint(
                    new AgentRunState(unknown, limits), 0, stopped.AcceptedMessages), "unknown effect blocks continuation");
                var exhausted = new RunSummary("run", "turn", RunLifecycle.Running, new ToolCounts(), 10, 0, "", null, null);
                KernelCheckpointRejected(() => AgentRunContinuation.RestoreCheckpoint(
                    new AgentRunState(exhausted, limits), 0, new[] { AgentMessage.User("Task") }), "abandoned request still consumed its iteration");
            }
        }

        private sealed class KernelFixture
        {
            internal readonly KernelModelFake Model;
            internal readonly KernelToolFake Tools;
            internal readonly KernelStoreFake Store = new KernelStoreFake();
            internal readonly AgentKernel Kernel;
            internal Func<string> NewCallId;
            internal int AllocationCount;

            internal KernelFixture(params AgentResponseDraft[] responses)
            {
                Model = new KernelModelFake(Store, responses);
                Tools = new KernelToolFake(Store);
                Kernel = new AgentKernel(Model, Tools, Store,
                    () => new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), AllocateCallId);
            }

            private string AllocateCallId()
            {
                AllocationCount++;
                return NewCallId == null ? "call_" + AllocationCount : NewCallId();
            }

            internal Task<AgentRunResult> RunAsync(CancellationToken token = default(CancellationToken), AgentRunLimits limits = null)
            {
                return Kernel.RunAsync(new AgentRunRequest("run", "turn", "Change requested.", limits ?? new AgentRunLimits(10, 10)), token);
            }
        }

        private sealed class KernelModelFake : IModelProtocol
        {
            internal readonly List<AgentModelRequest> Requests = new List<AgentModelRequest>();
            internal Func<AgentModelRequest, CancellationToken, Task<AgentModelResult>> OnSend;
            private readonly KernelStoreFake _store;
            private readonly Queue<AgentResponseDraft> _responses;

            internal KernelModelFake(KernelStoreFake store, IEnumerable<AgentResponseDraft> responses)
            {
                _store = store;
                _responses = new Queue<AgentResponseDraft>(responses);
            }

            public async Task<AgentModelResult> SendAsync(AgentModelRequest request, CancellationToken token)
            {
                Requests.Add(request);
                AssertEqual(AgentRunEventKind.ModelStepStarted, _store.Events.Last().Kind, "model boundary persisted before dispatch");
                var result = OnSend != null ? await OnSend(request, token) : AgentModelResult.Accepted(_responses.Dequeue());
                var draft = result?.Response;
                if (result.CompletionRejected || draft == null || draft.Action != ConversationResponse.FinishAction ||
                    draft.Reason != KernelFixtureFinishReason || draft.Results.Count != 0)
                    return result;
                // Fixture shorthand cites the latest terminal fact in this run; an explicitly
                // constructed empty finish remains empty so admission tests can reject it.
                var terminal = _store.Events.LastOrDefault(item => item.Kind == AgentRunEventKind.ToolCompleted &&
                    item.Summary.RunId == request.RunId && item.Summary.TurnId == request.TurnId &&
                    item.Execution.Outcome != ToolExecutionOutcome.AwaitingConfirmation);
                if (terminal == null) return result;
                var outcome = terminal.Execution.Outcome;
                var assessment = outcome == ToolExecutionOutcome.Ok ? ConversationAssessment.Satisfied :
                    outcome == ToolExecutionOutcome.Unknown ? ConversationAssessment.Unverified :
                    ConversationAssessment.NotSatisfied;
                var claim = new ConversationResultClaim("Observed runtime outcome.",
                    new[] { terminal.Execution.Context.Call.Id }, assessment);
                return AgentModelResult.Accepted(new AgentResponseDraft(ConversationResponse.FinishAction,
                    draft.Reason, draft.Message, results: new[] { claim }, outcome: assessment == ConversationAssessment.Satisfied
                        ? ConversationOutcome.Completed : ConversationOutcome.UnableToComplete), result.SourceModelAttemptId);
            }
        }

        private sealed class KernelToolFake : IToolRuntime, IToolWaitRuntime
        {
            internal readonly List<ToolExecutionContext> Calls = new List<ToolExecutionContext>();
            internal readonly Dictionary<string, ToolPolicySnapshot> Policies = new Dictionary<string, ToolPolicySnapshot>
            {
                ["read"] = new ToolPolicySnapshot("read", "r1", new ToolPolicy(
                    ToolEffect.Read, ToolVerification.None, false, true, new[] { "agent" })),
                ["agents.send"] = new ToolPolicySnapshot("agents.send", "r1",
                    AgentCommunicationToolCatalog.GetTools().Single(tool => tool.Id == AgentCommunicationToolCatalog.Send).Policy),
                ["write"] = new ToolPolicySnapshot("write", "r1", new ToolPolicy(
                    ToolEffect.Write, ToolVerification.Tool, false, false, new[] { "agent" })),
                ["external"] = new ToolPolicySnapshot("external", "r1", new ToolPolicy(
                    ToolEffect.External, ToolVerification.None, false, false, new[] { "agent" })),
                ["confirm"] = new ToolPolicySnapshot("confirm", "r1", new ToolPolicy(
                    ToolEffect.Write, ToolVerification.Tool, true, false, new[] { "agent" })),
                ["unclassified"] = new ToolPolicySnapshot("unclassified", "r1", new ToolPolicy(
                    ToolEffect.Unclassified, ToolVerification.None, false, false, new[] { "agent" }))
            };
            internal Func<ToolExecutionContext, CancellationToken, Task<ToolExecutionRecord>> OnExecute;
            internal Func<PendingToolWait, CancellationToken, Task<ToolExecutionRecord>> OnWait;
            public Task<ToolExecutionRecord> CompleteWaitAsync(PendingToolWait pending, CancellationToken token)
            { return OnWait(pending, token); }
            internal Action BeforeDescribe;
            private readonly KernelStoreFake _store;
            internal KernelToolFake(KernelStoreFake store) { _store = store; }

            public ToolPolicySnapshot Describe(ToolCall call)
            {
                if (BeforeDescribe != null) BeforeDescribe();
                return Policies[call.Name];
            }

            public Task<ToolExecutionRecord> ExecuteAsync(ToolExecutionContext context, CancellationToken token)
            {
                Calls.Add(context);
                AssertEqual(AgentRunEventKind.ToolStarted, _store.Events.Last().Kind, "tool boundary persisted before dispatch");
                AssertTrue(_store.Events.Any(e => e.Kind == AgentRunEventKind.ResponseAccepted && e.Response.ToolCalls.Any(call =>
                    call.Id == context.Call.Id && call.Name == context.Call.Name && call.ArgumentsJson == context.Call.ArgumentsJson)),
                    "execution uses the exact call and runtime id from durable acceptance");
                return OnExecute != null ? OnExecute(context, token) : Task.FromResult(KernelRecord(context));
            }
        }

        // Only a port fake. This is not existing ChatStore replay or crash recovery coverage.
        private sealed class KernelStoreFake : IRunStore
        {
            public Action BeforeWaitCommit;
            public Task<long> AppendWaitAsync(Func<bool, AgentRunEvent> select, long expectedRevision)
            {
                BeforeWaitCommit?.Invoke();
                return AppendAsync(select(false), expectedRevision, CancellationToken.None);
            }

            internal readonly List<AgentRunEvent> Events = new List<AgentRunEvent>();
            internal Action<AgentRunEvent> OnAppended;
            internal Func<AgentRunEvent, bool> FailOn;
            internal bool ReturnUnchangedCursor;
            internal int FailedAppends;
            private long _revision;

            internal Func<ToolCall, ToolExecutionProgress> ReplayGuard;
            public Task<ToolExecutionProgress> ReadReplayGuardAsync(ToolCall call, long expectedRevision, CancellationToken token)
            {
                if (expectedRevision != _revision) throw new InvalidOperationException("Stale replay-guard cursor.");
                token.ThrowIfCancellationRequested();
                return Task.FromResult(ReplayGuard?.Invoke(call));
            }

            public Task<FinishAdmission> EvaluateFinishAsync(string runId, string turnId,
                IReadOnlyList<string> acceptedCallIds, IReadOnlyList<ConversationResultClaim> results,
                long expectedRevision, CancellationToken token)
            {
                if (expectedRevision != _revision) throw new InvalidOperationException("Stale finish cursor.");
                var accepted = Events.Where(item => item.Kind == AgentRunEventKind.ResponseAccepted &&
                    item.Summary.RunId == runId && item.Summary.TurnId == turnId)
                    .SelectMany(item => item.Response.ToolCalls).Select(item => item.Id).ToArray();
                if (!accepted.OrderBy(id => id).SequenceEqual(acceptedCallIds.OrderBy(id => id)))
                    throw new InvalidOperationException("Accepted call state disagrees with the fake event log.");
                if (accepted.Length == 0)
                    return Task.FromResult(results.Count == 0 ? FinishAdmission.Allow() :
                        FinishAdmission.Reject("unknown_evidence", "No accepted calls belong to this run."));
                var terminal = new HashSet<string>(Events.Where(item => item.Kind == AgentRunEventKind.ToolCompleted &&
                    item.Summary.RunId == runId && item.Execution.Outcome != ToolExecutionOutcome.AwaitingConfirmation)
                    .Select(item => item.Execution.Context.Call.Id), StringComparer.Ordinal);
                var references = results.SelectMany(item => item.Evidence).ToArray();
                if (results.Count == 0 || references.Length == 0)
                    return Task.FromResult(FinishAdmission.Reject("missing_finish_evidence", "Terminal evidence is required."));
                return Task.FromResult(references.All(id => terminal.Contains(id)) ? FinishAdmission.Allow() :
                    FinishAdmission.Reject("nonterminal_evidence", "Evidence is not terminal in this run."));
            }

            public Task<long> AppendAsync(AgentRunEvent fact, long expectedRevision, CancellationToken token)
            {
                AssertTrue(!token.CanBeCanceled, "mandatory terminal evidence cannot be dropped by cancellation");
                if (expectedRevision != _revision) throw new InvalidOperationException("Stale continuation cursor.");
                if (FailOn != null && FailOn(fact))
                {
                    FailedAppends++;
                    throw new IOException("Injected append failure.");
                }
                Events.Add(fact);
                _revision++;
                if (OnAppended != null) OnAppended(fact);
                return Task.FromResult(ReturnUnchangedCursor ? expectedRevision : _revision);
            }
        }
    }
}
