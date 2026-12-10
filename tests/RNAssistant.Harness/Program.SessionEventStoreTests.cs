using System;
using RNAssistant.Application.Conversations;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Domains.Outlook;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;
using TerminalToolResult = RNAssistant.Core.Tools.Contracts.ToolResult;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void KernelSummaryReplaysOutcome(string outcome)
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Outlook"), (executor, adapter) =>
            {
                var store = new ChatStore(FixturePaths.Value);
                var session = NewSession(adapter);
                session.LastRun = new ChatRunRecord { RunId = "replay-run", TurnId = "replay-turn", RuntimeId = "runtime" };
                store.Save(session);
                if (outcome == "unknown")
                    adapter.OutlookThrowAfterMutation = true;
                else if (outcome == "error")
                    adapter.QueueOutlookCreateDraftFailure(
                        "Write failed", "write_rejected", false);
                var responses = new Queue<string>(new[]
                {
                    LoadToolSchemaResponse("outlook.draft.create"),
                    ModelProtocolWire.WriteAcceptedCall("Create the requested draft.", "Write",
                        new ConversationToolCall { Name = "outlook.draft.create",
                            Arguments = new JObject { ["kind"] = "new", ["body"] = "Replay" } })
                });
                var modelCalls = 0;
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) =>
                {
                    modelCalls++;
                    var persisted = new ChatStore(FixturePaths.Value).Load(session.Host, session.DocumentKey, session.Id);
                    AssertEqual(RunLifecycle.Running, persisted.LastRun.KernelState.Summary.Lifecycle, "summary saved before every model dispatch");
                    AssertEqual(modelCalls, persisted.LastRun.KernelState.Summary.IterationsUsed,
                        "model cursor saved before dispatch: " + (messages.LastOrDefault()?.Content ?? string.Empty));
                    if (responses.Count > 0)
                        return Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() });
                    var write = session.Messages.Last(item => item.ToolName == "outlook.draft.create" &&
                        item.ExecutionProgress != null);
                    var assessment = outcome == "ok" ? ConversationAssessment.Satisfied :
                        outcome == "error" ? ConversationAssessment.NotSatisfied : ConversationAssessment.Unverified;
                    var finish = ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                        "Report the observed draft outcome.", outcome == "ok" ? "Draft created." :
                            outcome == "error" ? "Draft creation failed." : "The draft cannot be inspected with available tools.",
                        results: new[] { new ConversationResultClaim("Draft creation outcome: " + outcome + ".",
                            new[] { write.EvidenceReference.Alias }, assessment) },
                        outcome: outcome == "ok" ? ConversationOutcome.Completed : ConversationOutcome.UnableToComplete);
                    return Task.FromResult(new LlmCompletionResult { Content = finish });
                });
                ChatTurnResult result;
                using (RunCausalTrace.Begin(EventStore(store), session))
                    result = service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Write once", session, NewContext(adapter),
                        new AppSettings { AutoConfirmToolActions = true }, OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(),
                        (phase, text, activity) =>
                        {
                            if (phase != "tool_running") return;
                            var loaded = new ChatStore(FixturePaths.Value).Load(session.Host, session.DocumentKey, session.Id);
                            AssertEqual(activity.ToolCallId, loaded.LastRun.KernelState.InFlightTool.Call.Id, "tool boundary saved before executor entry");
                            var accepted = loaded.Messages.Single(message => message.ProtocolMessage && message.Role == "assistant" &&
                                message.ToolCallId == activity.ToolCallId);
                            AssertTrue(accepted.AcceptedCallOrigin != null, "accepted call origin is durable before executor entry");
                            AssertEqual(loaded.LastRun.KernelState.InFlightTool.StepId, accepted.AcceptedCallOrigin.StepId,
                                "durable call origin matches the dispatch step");
                        }).GetAwaiter().GetResult();
                var replay = AssertKernelReplay(session);
                AssertEqual(outcome == "unknown" ? RunLifecycle.Failed : RunLifecycle.Completed,
                    replay.LastRun.KernelState.Summary.Lifecycle,
                    "unknown effect without inspection cannot be finished: " + replay.LastRun.KernelState.Summary.Reason + " " +
                    string.Join(" | ", replay.Messages.Where(message => message.Activity?.Kind == "diagnostic").Select(message => message.Content)));
                if (outcome == "unknown")
                    AssertEqual("repeated_finish_no_progress", replay.LastRun.KernelState.Summary.Reason,
                        "the kernel rejects repeated finishes while the effect remains unresolved");
                AssertEqual(outcome == "ok" ? "clean" :
                    outcome == "error" ? "errors" : "unknown",
                    result.RunViewState.ExecutionHealth,
                    "health comes from direct typed effect evidence");
                AssertEqual(1, result.RunViewState.SuccessfulReads, "schema read counted once");
                AssertEqual(outcome == "ok" ? 1 : 0,
                    result.RunViewState.VerifiedWrites,
                    "successful direct write is verified");
                AssertEqual(0, result.RunViewState.UnverifiedWrites,
                    "direct Outlook handler never creates unverified legacy evidence");
                AssertEqual(outcome == "error" ? 1 : 0, result.RunViewState.FailedCalls, "error call count");
                AssertEqual(outcome == "unknown" ? 1 : 0,
                    result.RunViewState.UnknownEffects,
                    "unknown effect count");
                AssertEqual(1, adapter.OutlookBackendCalls.Count(operation =>
                    operation == FakeOfficeAdapter.OutlookCreateDraftOperation),
                    "single execution, no retry");
                AssertTrue(replay.LastRun.KernelState.InFlightTool == null, "terminal clears in-flight evidence");
            });
        }

        private static void KernelNativeResourceReadEvidenceReplays()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var expectedEvidence = JsonConvert.SerializeObject(new ToolExecutionEvidence(
                    ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.None));
                var responses = new Queue<string>(new[]
                {
                    ModelProtocolWire.WriteAcceptedCall("Find the requested resources.", "Find chat resources.",
                        new ConversationToolCall { Name = ResourceToolCatalog.FindToolId,
                            Arguments = new JObject { ["scope"] = "conversation" } })
                });
                var modelCalls = 0;
                var completedSaves = 0;
                LlmCompletionDelegate completion = (settings, messages, options, stream, token) =>
                {
                    modelCalls++;
                    return Task.FromResult(new LlmCompletionResult { Content = responses.Count > 0
                        ? responses.Dequeue() : ScriptedVerifiedFinish(session, "The resource list was read.",
                            "Resources listed.", "Chat resources were listed.", ResourceToolCatalog.FindToolId) });
                };
                var conversationBackend = new ChatStore(FixturePaths.Value);
                var service = new ConversationRunService(
                    adapter,
                    executor,
                    ConversationStore(conversationBackend),
                    EventStore(conversationBackend),
                    completion,
                    null,
                    saved: saved =>
                {
                    if (saved.LastRun.KernelState.Summary.ToolCounts.ReadOk != 1) return;
                    var durable = new ChatStore(FixturePaths.Value).Load(saved.Host, saved.DocumentKey, saved.Id);
                    var activity = durable.Messages.Single(message => message.Activity != null &&
                        message.Activity.ToolId == ResourceToolCatalog.FindToolId).Activity;
                    AssertEqual(expectedEvidence, JsonConvert.SerializeObject(activity.ExecutionEvidence),
                        "native read evidence is durable at completion and every later materialization save");
                    completedSaves++;
                });
                var result = service.ExecuteAsync(ChatModes.Agent, "List chat resources", session, NewContext(adapter),
                    new AppSettings(), executor.GetControllerTools().ToList(), null).GetAwaiter().GetResult();

                AssertEqual(RunViewLifecycles.Completed, result.RunViewState.Lifecycle, "native resource read finishes normally");
                AssertEqual(1, result.RunViewState.SuccessfulReads, "native read is counted once");
                AssertEqual(2, modelCalls, "native bootstrap read needs no repair or extra schema request");
                AssertTrue(completedSaves >= 2, "evidence is checked before and after result materialization");
                var replay = AssertKernelReplay(session);
                var clone = ChatCloneService.CloneSessionSnapshot(replay);
                foreach (var projection in new[] { session, replay, clone })
                {
                    var activity = projection.Messages.Single(message => message.Activity != null &&
                        message.Activity.ToolId == ResourceToolCatalog.FindToolId).Activity;
                    AssertEqual(expectedEvidence, JsonConvert.SerializeObject(activity.ExecutionEvidence),
                        "producer evidence survives session replay and clone without inference");
                }
            });
        }

        private static ChatSession AssertKernelReplay(ChatSession session)
        {
            return AssertKernelReplay(session, new ChatStore(FixturePaths.Value));
        }

        private static ChatSession AssertKernelReplay(ChatSession session, IConversationStore store)
        {
            var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
            AssertEqual(JsonConvert.SerializeObject(session.LastRun.KernelState), JsonConvert.SerializeObject(loaded.LastRun.KernelState),
                "fresh event replay preserves lifecycle, health, counts, limits and pending policy/call");
            var projectionSettings = new JsonSerializerSettings { DateTimeZoneHandling = DateTimeZoneHandling.Utc };
            AssertEqual(JsonConvert.SerializeObject(session.Messages.Select(message => message.RunViewState), projectionSettings),
                JsonConvert.SerializeObject(loaded.Messages.Select(message => message.RunViewState), projectionSettings),
                "explicit commits retain the latest message projections as well as kernel facts");
            var acceptedCalls = AcceptedCallIdentitiesJson(session);
            AssertEqual(acceptedCalls, AcceptedCallIdentitiesJson(loaded), "event replay preserves accepted call IDs and model attempt origins without allocation");
            var runJson = JObject.FromObject(loaded.LastRun);
            AssertTrue(runJson["KernelState"] != null && runJson["ExecutionSummary"] == null, "run stores only typed authority, not a duplicate flat summary");
            var clone = ChatCloneService.CloneSessionSnapshot(loaded);
            AssertEqual(JsonConvert.SerializeObject(loaded.LastRun.KernelState), JsonConvert.SerializeObject(clone.LastRun.KernelState), "session clone retains authority");
            AssertEqual(acceptedCalls, AcceptedCallIdentitiesJson(clone), "session clone retains accepted call IDs and origins");
            AssertEqual(loaded.LastRun.Status, store.ListHeaders().Single(header => header.Id == loaded.Id).RunStatus, "header projection uses same lifecycle");
            return loaded;
        }

        private static string AcceptedCallIdentitiesJson(ChatSession session)
        {
            var calls = session.Messages.Where(message => message.ProtocolMessage && message.Role == "assistant" &&
                !string.IsNullOrWhiteSpace(message.ToolName)).ToArray();
            AssertTrue(calls.All(message => !string.IsNullOrWhiteSpace(message.ToolCallId) && message.AcceptedCallOrigin != null),
                "every accepted call has a runtime ID and complete model attempt origin");
            return JsonConvert.SerializeObject(calls.Select(message => new
            {
                message.Id,
                message.ToolCallId,
                message.AcceptedCallOrigin
            }));
        }

        private static void KernelSummaryReplaysConfirmation()
        {
            foreach (var role in new[] { ToolResultRoles.User, ToolResultRoles.Developer, ToolResultRoles.Tool })
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var settingsForRun = new AppSettings { AutoConfirmToolActions = false, ToolResultRole = role };
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var responses = KernelConfirmationResponses();
                var activeSession = session;
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) =>
                    Task.FromResult(new LlmCompletionResult { Content = responses.Count > 0
                        ? responses.Dequeue()
                        : ScriptedVerifiedFinish(activeSession, "Report the confirmed skill write.", "Done",
                            "Skill created.", "skills.upsert") }));
                var first = service.ExecuteAsync(ChatModes.Agent, "Create a skill", session,
                    NewContext(adapter), settingsForRun, tools, null,
                    (pendingSession, pendingCommand, result) => "pending_replay")
                    .GetAwaiter().GetResult();
                AssertTrue(first.WaitingForConfirmation, "skill preparation reaches confirmation: " + first.AssistantText);
                var pending = AssertKernelReplay(session);
                activeSession = pending;
                var acceptedRunId = pending.LastRun.RunId;
                AssertEqual(RunLifecycle.AwaitingConfirmation, pending.LastRun.KernelState.Summary.Lifecycle, "pending replay lifecycle");
                AssertEqual(0, pending.LastRun.KernelState.Summary.ToolCounts.WriteOk, "confirmation has not dispatched a mutation");
                var stale = new ChatStore(FixturePaths.Value).Load(session.Host, session.DocumentKey, session.Id);
                var pendingId = pending.LastRun.KernelState.Summary.PendingConfirmation.PendingId;
                var command = PendingCommand(pending);
                var acceptedCalls = AcceptedCallIdentitiesJson(pending);
                var accepted = pending.Messages.Single(message => message.ProtocolMessage && message.Role == "assistant" &&
                    message.ToolName == "skills.upsert");
                AssertEqual(command.ToolCallId, accepted.ToolCallId, "pending command retains the accepted runtime ID");
                AssertEqual(pending.LastRun.KernelState.Summary.PendingConfirmation.StepId, accepted.AcceptedCallOrigin.StepId,
                    "pending command retains its originating model step");
                var resumed = service.ConfirmAsync(pendingId, command, pending,
                    new ConversationRunInput(settingsForRun, NewContext(adapter), tools), null).GetAwaiter().GetResult();
                AssertEqual(RunViewLifecycles.Completed, resumed.RunViewState.Lifecycle,
                    "resumed invocation ends through kernel: " + resumed.RunViewState.Reason + " / " + resumed.RunViewState.Narrative);
                AssertEqual(1, resumed.RunViewState.VerifiedWrites,
                    "confirmed native skill write retains verification");
                AssertEqual(0, resumed.RunViewState.UnverifiedWrites,
                    "confirmed native skill write is not unverified");
                AssertEqual(2, pending.LastRun.ToolStepsUsed, "confirmation replaces reserved step");
                AssertEqual(acceptedRunId, pending.LastRun.KernelState.Summary.RunId,
                    "confirmation retains the accepted run identity");
                AssertEqual(acceptedCalls, AcceptedCallIdentitiesJson(pending), "confirmation preserves the original accepted IDs and origins without allocating again");
                AssertTrue(pending.Messages.Any(message => message.Activity == null && message.ProtocolMessage && message.Role != "assistant" &&
                    message.ToolCallId == accepted.ToolCallId && message.RunId == acceptedRunId),
                    "confirmed result uses the original accepted ID in the resumed run");
                AssertTrue(new SkillStore(FixturePaths.Value).Load().Any(skill => skill.Id == "skills.user.replay"), "actual confirmed skill persisted");
                AssertKernelReplay(pending);
                var rejected = false;
                try { service.ConfirmAsync(pendingId, PendingCommand(stale), stale,
                    new ConversationRunInput(settingsForRun, NewContext(adapter), tools), null).GetAwaiter().GetResult(); }
                catch (RunStoreException) { rejected = true; }
                AssertTrue(rejected, "stale replay cannot claim the continuation cursor or dispatch again");
                AssertEqual(0, responses.Count, "no extra model call on stale confirmation");
                AssertEqual(1, new ChatStore(FixturePaths.Value).Load(session.Host, session.DocumentKey, session.Id)
                    .LastRun.KernelState.Summary.ToolCounts.WriteOk, "stale attempt cannot overwrite committed summary");
            });
        }

        private static void KernelConfirmationCancellationReplays()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var responses = KernelConfirmationResponses();
                var settingsForRun = new AppSettings { AutoConfirmToolActions = false };
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) =>
                    Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() }));
                var first = service.ExecuteAsync(ChatModes.Agent, "Create skill", session,
                    NewContext(adapter), settingsForRun, tools, null,
                    (pendingSession, command, pendingResult) =>
                        "pending_replay_cancel")
                    .GetAwaiter().GetResult();
                AssertTrue(first.WaitingForConfirmation, "cancellation fixture reaches confirmation: " + first.AssistantText);
                var pending = AssertKernelReplay(session);
                var acceptedCalls = AcceptedCallIdentitiesJson(pending);
                var result = service.ConfirmAsync(pending.LastRun.KernelState.Summary.PendingConfirmation.PendingId,
                    PendingCommand(pending), pending, new ConversationRunInput(settingsForRun, NewContext(adapter), tools), null,
                    cancellationToken: new CancellationToken(true)).GetAwaiter().GetResult();
                AssertEqual(RunViewLifecycles.Cancelled, result.RunViewState.Lifecycle, "cancelled confirmation stops without another model request");
                AssertEqual(0, responses.Count, "no model request after cancellation");
                AssertEqual(0, result.RunViewState.VerifiedWrites + result.RunViewState.UnverifiedWrites +
                    result.RunViewState.FailedCalls + result.RunViewState.UnknownEffects, "cancel before dispatch has no effect count");
                AssertTrue(!new SkillStore(FixturePaths.Value).Load().Any(skill => skill.Id == "skills.user.replay"), "cancelled confirmation never writes");
                var replay = AssertKernelReplay(pending);
                AssertEqual(acceptedCalls, AcceptedCallIdentitiesJson(replay), "cancelled confirmation keeps accepted IDs and origins");
                AssertTrue(replay.LastRun.KernelState.Summary.PendingConfirmation == null, "cancelled pending is closed durably");
            });
        }

        private static Queue<string> KernelConfirmationResponses()
        {
            return new Queue<string>(new[]
            {
                LoadSkillResponse("skills.skill.authoring"),
                ModelProtocolWire.WriteAcceptedCall("Create the requested skill.", "Create skill",
                    new ConversationToolCall { Name = "skills.upsert", Arguments = new JObject {
                        ["id"] = "skills.user.replay", ["description"] = "Replay test", ["bodyMarkdown"] = "# Replay" } })
            });
        }

        private static void KernelSummaryRetainsEffectAfterPreparationFailure()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var responses = KernelConfirmationResponses();
                var session = NewSession(adapter);
                var settingsForRun = new AppSettings { AutoConfirmToolActions = false };
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) =>
                    Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() }));
                var first = service.ExecuteAsync(ChatModes.Agent, "Create skill", session,
                    NewContext(adapter), settingsForRun, tools, null,
                    (pendingSession, command, pendingResult) =>
                        "pending_replay_preparation")
                    .GetAwaiter().GetResult();
                AssertTrue(first.WaitingForConfirmation, "preparation failure fixture reaches confirmation: " + first.AssistantText);
                var loaded = AssertKernelReplay(session);
                var acceptedCalls = AcceptedCallIdentitiesJson(loaded);
                var result = service.ConfirmAsync(loaded.LastRun.KernelState.Summary.PendingConfirmation.PendingId, PendingCommand(loaded), loaded,
                    new ConversationRunInput(settingsForRun, NewContext(adapter), tools), null, refreshModelInput: token =>
                    {
                        var durable = new ChatStore(FixturePaths.Value).Load(loaded.Host, loaded.DocumentKey, loaded.Id);
                        AssertEqual(1, durable.LastRun.KernelState.Summary.ToolCounts.WriteOk, "known write saved before model context refresh");
                        throw new InvalidOperationException("context preparation fault");
                    }).GetAwaiter().GetResult();
                AssertEqual(RunViewLifecycles.Failed, result.RunViewState.Lifecycle, "local preparation failure stops the kernel");
                AssertEqual(1, result.RunViewState.VerifiedWrites,
                    "later model preparation failure preserves verified skill mutation evidence");
                AssertEqual(0, result.RunViewState.UnverifiedWrites,
                    "later model preparation failure cannot degrade verified evidence");
                AssertEqual(0, result.RunViewState.UnknownEffects,
                    "verified skill mutation does not become unknown after model preparation failure");
                AssertEqual(0, responses.Count, "failed preparation never reaches another model request");
                AssertEqual(acceptedCalls, AcceptedCallIdentitiesJson(loaded), "preparation failure does not replace confirmed call identity or origin");
                AssertKernelReplay(loaded);
            });
        }

        private static void KernelRecoveryPreservesKnownUnprojectedEffect()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var session = NewSession(adapter);
                var responses = new Queue<string>(new[]
                {
                    LoadToolSchemaResponse("excel.sheet.add"),
                    ModelProtocolWire.WriteAcceptedCall("Write the requested sheet.", "Write",
                        new ConversationToolCall { Name = "excel.sheet.add", Arguments = new JObject { ["name"] = "Once" } })
                });
                LlmCompletionDelegate completion = (settings, messages, options, stream, token) =>
                    Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() });
                var conversationBackend = new ChatStore(paths);
                var service = new ConversationRunService(
                    adapter,
                    executor,
                    ConversationStore(conversationBackend),
                    EventStore(conversationBackend),
                    completion,
                    null,
                    saved: saved =>
                {
                    if (saved.LastRun.KernelState.Summary.ToolCounts.WriteOk != 1) return;
                    var accepted = saved.Messages.Single(message => message.ProtocolMessage && message.Role == "assistant" &&
                        message.ToolName == "excel.sheet.add");
                    if (!saved.Messages.Any(message =>
                        message.ProtocolMessage && message.Role != "assistant" && message.ToolCallId == accepted.ToolCallId))
                        throw new IOException("stopped after terminal evidence but before result projection");
                });
                var interrupted = false;
                try { service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Write once", session, NewContext(adapter), new AppSettings { AutoConfirmToolActions = true },
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), null).GetAwaiter().GetResult(); }
                catch (RunStoreException) { interrupted = true; }
                AssertTrue(interrupted, "fault injected at actual completed-evidence append");
                new ChatSessionService(adapter, ConversationStore(new ChatStore(paths))).ReconcileInterruptedRuns("replacement");
                var recovered = new ChatStore(paths).Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual(1, recovered.LastRun.KernelState.Summary.ToolCounts.WriteOk, "known terminal survives crash before materialization");
                AssertEqual(0, recovered.LastRun.KernelState.Summary.ToolCounts.WriteUnknown, "projection gap cannot make a known effect unknown");
                AssertEqual(RunLifecycle.Failed, recovered.LastRun.KernelState.Summary.Lifecycle, "interrupted lifecycle failed");
                var discovery = recovered.Messages.Where(message => message.ProtocolMessage &&
                    message.ToolName == CapabilityToolCatalog.ReadToolId).ToArray();
                AssertEqual(2, discovery.Length, "completed schema read remains a paired exchange");
                AssertTrue(discovery.All(message => !message.ExcludeFromModelContext),
                    "completed schema read stays available in model context");
                var unfinishedWrite = recovered.Messages.Where(message => message.ProtocolMessage &&
                    message.ToolName == "excel.sheet.add").ToArray();
                AssertEqual(1, unfinishedWrite.Length, "crash leaves only the accepted write call in history");
                AssertTrue(unfinishedWrite[0].ExcludeFromModelContext,
                    "unpaired write call is not replayed into model context");
                AssertEqual(1, adapter.ExcelSheetRequests.Count(command => command.ToolId == "excel.sheet.add"), "recovery never replays known mutation");
                AssertKernelReplay(recovered);
            });
        }

        private static void KernelStoreFailureStopsAndRecovers(bool afterDispatch)
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var store = new ChatStore(paths);
                var session = NewSession(adapter);
                var registry = new ConversationRunOwner(ConversationLeaseService.ForOffice(paths));
                var recovery = CreateTargetedRunRecovery(adapter, paths, registry);
                var runLease = registry.Start(session.Id, "controller-start", session);
                var responses = new Queue<string>(new[]
                {
                    LoadToolSchemaResponse("excel.sheet.add"),
                    ModelProtocolWire.WriteAcceptedCall("Write the requested sheet.", "Write",
                        new ConversationToolCall { Name = "excel.sheet.add", Arguments = new JObject { ["name"] = "Once" } })
                });
                Action injectConcurrentCommit = () =>
                {
                    var other = store.Load(session.Host, session.DocumentKey, session.Id);
                    other.Title = "concurrent commit";
                    store.Save(other);
                };
                var calls = 0;
                var writeEntries = 0;
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) =>
                {
                    calls++;
                    if (!afterDispatch && calls == 2) injectConcurrentCommit();
                    return Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() });
                });
                RunStoreException failure = null;
                try
                {
                    service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Write once", session, NewContext(adapter), new AppSettings { AutoConfirmToolActions = false },
                        OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), (phase, message, activity) =>
                        {
                            if (afterDispatch && phase == "tool_running" && activity.ToolId == "excel.sheet.add" && ++writeEntries == 2) injectConcurrentCommit();
                        }).GetAwaiter().GetResult();
                }
                catch (RunStoreException ex) { failure = ex; }
                AssertTrue(failure != null, "mandatory store failure escapes without retry");
                AssertEqual(afterDispatch ? 1 : 0, adapter.ExcelSheetRequests.Count(command => command.ToolId == "excel.sheet.add"), "no dispatch before accepted append / no retry after effect");
                AssertEqual(afterDispatch ? 1 : 0, failure.UnpersistedSummary.ToolCounts.WriteOk, "unpersisted effect is not passed off as durable evidence");
                var owned = recovery.ReloadAndReconcileInterruptedRun(session.Host, session.DocumentKey, session.Id);
                AssertEqual(RunLifecycle.Running, owned.LastRun.KernelState.Summary.Lifecycle,
                    "recovery cannot mutate canonical state while controller owns the run");
                runLease.Dispose();
                var recovered = recovery.ReloadAndReconcileInterruptedRun(session.Host, session.DocumentKey,
                    session.Id, failure.Message);
                AssertEqual(RunLifecycle.Failed, recovered.LastRun.KernelState.Summary.Lifecycle, "interrupted runtime is locally failed");
                AssertEqual(afterDispatch ? 1 : 0, recovered.LastRun.KernelState.Summary.ToolCounts.WriteUnknown, "open dispatched boundary remains unknown");
                AssertTrue(recovered.LastRun.KernelState.InFlightTool == null, "recovery clears boundary once without replay");
                AssertContains(recovered.Messages.Last(message => message.Activity?.Kind == "diagnostic").Content,
                    "Run evidence could not be appended",
                    "recovery retains the original run-store failure for the diagnostics screen");
                var recoveredRevision = recovered.Revision;
                recovered = recovery.ReloadAndReconcileInterruptedRun(session.Host, session.DocumentKey, session.Id);
                AssertEqual(recoveredRevision, recovered.Revision, "same-process recovery is idempotent");
                AssertKernelReplay(recovered);
            });
        }

        private static void KernelConfirmationStoreFailureStopsAndRecovers(bool afterDispatch)
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var store = new ChatStore(paths);
                var session = NewSession(adapter);
                var settings = new AppSettings { AutoConfirmToolActions = false };
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var responses = KernelConfirmationResponses();
                var service = CreateConversationRunService(adapter, executor,
                    (appSettings, messages, options, stream, token) =>
                        Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() }));
                service.ExecuteAsync(ChatModes.Agent, "Create skill", session,
                    NewContext(adapter), settings, tools, null,
                    (pendingSession, pendingCommand, pendingResult) =>
                        "pending_replay_store_failure")
                    .GetAwaiter().GetResult();
                var pending = AssertKernelReplay(session);
                var pendingId = pending.LastRun.KernelState.Summary.PendingConfirmation.PendingId;
                var command = PendingCommand(pending);
                var registry = new ConversationRunOwner(ConversationLeaseService.ForOffice(paths));
                var recovery = CreateTargetedRunRecovery(adapter, paths, registry);
                var runLease = registry.Start(pending.Id, "controller-confirmation", pending);
                Action injectConcurrentCommit = () =>
                {
                    var other = store.Load(pending.Host, pending.DocumentKey, pending.Id);
                    other.Title = afterDispatch ? "confirmation dispatch conflict" : "confirmation claim conflict";
                    store.Save(other);
                };
                if (!afterDispatch) injectConcurrentCommit();

                RunStoreException failure = null;
                try
                {
                    service.ConfirmAsync(pendingId, command, pending,
                        new ConversationRunInput(settings, NewContext(adapter), tools),
                        (phase, message, activity) =>
                        {
                            if (afterDispatch && phase == "tool_running") injectConcurrentCommit();
                        }).GetAwaiter().GetResult();
                }
                catch (RunStoreException ex)
                {
                    failure = ex;
                }

                AssertTrue(failure != null, "confirmation store failure escapes without retry");
                AssertEqual(afterDispatch ? 1 : 0, failure.UnpersistedSummary.ToolCounts.WriteOk,
                    "confirmation failure keeps possible effect explicitly unpersisted");
                AssertEqual(afterDispatch, new SkillStore(paths).Load().Any(skill => skill.Id == "skills.user.replay"),
                    "confirmed write executes exactly on the post-dispatch failure path");

                var owned = recovery.ReloadAndReconcileInterruptedRun(pending.Host, pending.DocumentKey, pending.Id);
                AssertEqual(afterDispatch ? RunLifecycle.Running : RunLifecycle.AwaitingConfirmation,
                    owned.LastRun.KernelState.Summary.Lifecycle,
                    "targeted recovery waits for controller ownership release");
                runLease.Dispose();
                var recovered = recovery.ReloadAndReconcileInterruptedRun(pending.Host, pending.DocumentKey, pending.Id);
                AssertEqual(afterDispatch ? RunLifecycle.Failed : RunLifecycle.AwaitingConfirmation,
                    recovered.LastRun.KernelState.Summary.Lifecycle,
                    "canonical pending is retained before dispatch; open confirmed dispatch is interrupted");
                AssertEqual(afterDispatch ? 1 : 0, recovered.LastRun.KernelState.Summary.ToolCounts.WriteUnknown,
                    "only an open confirmed dispatch becomes unknown");
                AssertEqual(!afterDispatch, recovered.LastRun.KernelState.Summary.PendingConfirmation != null,
                    "pre-dispatch failure keeps the durable pending call available");
                var recoveredRevision = recovered.Revision;
                recovered = recovery.ReloadAndReconcileInterruptedRun(pending.Host, pending.DocumentKey, pending.Id);
                AssertEqual(recoveredRevision, recovered.Revision, "confirmation recovery is idempotent");
                AssertEqual(afterDispatch, new SkillStore(paths).Load().Any(skill => skill.Id == "skills.user.replay"),
                    "canonical reload never replays the confirmed tool");
                AssertKernelReplay(recovered);
            });
        }

        private static ChatSessionService CreateTargetedRunRecovery(
            FakeOfficeAdapter adapter,
            AppDataPaths paths,
            ConversationRunOwner registry)
        {
            var recovery = new ChatSessionService(adapter, ConversationStore(new ChatStore(paths)));
            recovery.RunOwnershipProvider = registry.IsConversationReserved;
            recovery.RunRecoveryLeaseProvider = session => registry.Start(
                session.Id,
                "recover_" + Guid.NewGuid().ToString("N"),
                session);
            return recovery;
        }

        private static void JsonlByteOffsetsAreExact()
        {
            WithTempPaths(paths =>
            {
                var path = Path.Combine(paths.Root, "offset-reader.jsonl");
                var firstText = "{\"value\":\"" + new string('x', 8181) + "я\"}";
                var thirdText = "{\"value\":3}";
                var firstBytes = Encoding.UTF8.GetByteCount(firstText);
                var thirdOffset = firstBytes + 3L;
                var content = firstText + "\r\n\n" + thirdText;
                File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));

                using (var reader = new JsonlByteReader(path))
                {
                    var first = reader.ReadLine();
                    AssertEqual(0L, first.Offset, "first record starts at byte zero");
                    AssertEqual(firstBytes + 2L, first.NextOffset, "CRLF counts as two bytes");
                    AssertTrue(first.Terminated, "CRLF record is terminated");
                    AssertEqual(firstText, first.Text, "UTF-8 split across buffers decodes exactly");

                    var blank = reader.ReadLine();
                    AssertEqual(first.NextOffset, blank.Offset, "blank record keeps its byte offset");
                    AssertEqual(thirdOffset, blank.NextOffset, "blank LF advances one byte");
                    AssertTrue(blank.Terminated, "blank LF record is terminated");

                    var third = reader.ReadLine();
                    AssertEqual(thirdOffset, third.Offset, "final record offset is exact");
                    AssertEqual(Encoding.UTF8.GetByteCount(content), third.NextOffset, "final byte position is exact");
                    AssertTrue(!third.Terminated, "unterminated final record is explicit");
                    AssertEqual(thirdText, third.Text, "unterminated content is preserved");
                    AssertTrue(reader.ReadLine() == null, "reader stops at the captured file length");
                }

                using (var reader = new JsonlByteReader(path, thirdOffset))
                {
                    var third = reader.ReadLine();
                    AssertEqual(thirdText, third.Text, "reader seeks directly to a known record offset");
                    AssertEqual(thirdOffset, third.Offset, "seek preserves absolute offsets");
                }

                var hugeText = new string('я', 1024 * 1024) + "😀";
                File.WriteAllBytes(path, Encoding.UTF8.GetBytes(hugeText + "\r\nsmall\n"));
                using (var reader = new JsonlByteReader(path))
                {
                    var huge = reader.ReadLine();
                    AssertEqual(hugeText, huge.Text, "oversized record is decoded before its reusable buffer is released");
                    var small = reader.ReadLine();
                    AssertEqual("small", small.Text, "the next record uses a fresh bounded buffer");
                    reader.Seek(0);
                    AssertEqual(hugeText, reader.ReadLine().Text, "backward seek works after an oversized record");
                    reader.Seek(small.Offset);
                    AssertEqual("small", reader.ReadLine().Text, "forward seek preserves the exact next record");
                }
            });
        }

        private static void BoundedCacheHonorsLruAndWeights()
        {
            var cache = new BoundedLruCache<string>(
                2,
                3,
                4,
                value => value == null ? 0 : value.Length,
                StringComparer.OrdinalIgnoreCase);
            string cachedValue;

            cache.Set("first", "aa");
            cache.Set("second", "bb");
            AssertTrue(cache.TryGet("FIRST", out cachedValue) && cachedValue == "aa", "cache comparer and lookup work");

            cache.Set("third", "c");
            AssertTrue(!cache.TryGet("second", out cachedValue), "least recently used entry is evicted");
            AssertTrue(cache.TryGet("first", out cachedValue) && cachedValue == "aa", "recent entry survives eviction");

            cache.Set("first", "oversized");
            AssertTrue(!cache.TryGet("first", out cachedValue), "oversized replacement removes the stale value");
            AssertTrue(cache.TryGet("third", out cachedValue) && cachedValue == "c", "oversized replacement preserves other entries");

            cache.Move("third", "THIRD");
            AssertTrue(cache.TryGet("third", out cachedValue) && cachedValue == "c", "case-equivalent move preserves cache weight");
            cache.Set("target", "tt");
            cache.Move("third", "target");
            AssertTrue(!cache.TryGet("third", out cachedValue), "move removes the old key");
            AssertTrue(cache.TryGet("target", out cachedValue) && cachedValue == "c", "move replaces the destination atomically");
        }

        private static void DisposablePairReleasesBothResources()
        {
            var firstDisposed = false;
            var secondDisposed = false;
            var pair = new DisposablePair(
                new CallbackDisposable(() => firstDisposed = true),
                new CallbackDisposable(() =>
                {
                    secondDisposed = true;
                    throw new InvalidOperationException("second dispose failed");
                }));
            var failed = false;
            try
            {
                pair.Dispose();
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }

            AssertTrue(failed, "dispose preserves the original failure");
            AssertTrue(secondDisposed, "second resource is released first");
            AssertTrue(firstDisposed, "first resource is released even if the second release fails");

            var acquiredFirstDisposed = false;
            failed = false;
            try
            {
                DisposablePair.Acquire(
                    () => new CallbackDisposable(() => acquiredFirstDisposed = true),
                    () => { throw new InvalidOperationException("second acquisition failed"); });
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            AssertTrue(failed, "second acquisition failure is preserved");
            AssertTrue(acquiredFirstDisposed, "first resource is released when second acquisition fails");
        }

        private static void ProjectionCacheTrustsOnlyOwnedAppends()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var created = writer.Create("Word", "projection-cache", "Cache.docx", "Initial");
                created.Messages.Add(new ChatMessage { Role = "user", Content = "seed" });
                writer.Save(created);

                var reader = new ChatStore(paths);
                var loaded = reader.Load(created.Host, created.DocumentKey, created.Id);
                AssertTrue(reader.SqliteProjectionHitCount > 0, "first load uses the indexed cursor");
                AssertEqual("seed", loaded.Messages.Single().Content, "indexed projection retains the message");

                loaded.Title = "Reader save";
                reader.Save(loaded);
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount,
                    "save does not rebuild the indexed prefix");
                AssertEqual("Reader save", reader.Load(loaded.Id).Title, "same-head cache hit projects current state");
                AssertEqual(0L, reader.ProjectionFullReplayCount, "same-head cache hit avoids a full replay");

                var external = new ChatStore(paths);
                var externalSession = external.Load(created.Id);
                externalSession.Title = "External append";
                external.Save(externalSession);

                var refreshed = reader.Load(created.Id);
                AssertEqual("External append", refreshed.Title, "new commit replays from the cached byte boundary");
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount,
                    "external append keeps the trusted indexed prefix");
                AssertEqual(0L, reader.ProjectionIncrementalReplayCount,
                    "unowned growth is never accepted as a trusted suffix");

                reader.AppendTrace(refreshed, SessionEventTypes.AssistantChunk,
                    new { chunkCount = 1 }, null, null, "run-cache", "turn-cache", "step-cache");
                refreshed = reader.Load(created.Id);
                AssertEqual("External append", refreshed.Title, "owned trace append leaves canonical state unchanged");
                AssertEqual(1L, reader.ProjectionIncrementalReplayCount,
                    "owned trace append advances the verified cache directly");
                AssertEqual(0L, reader.ProjectionFullReplayCount,
                    "owned append does not rescan the prefix");

                refreshed.Title = "Saved after trace";
                reader.Save(refreshed);
                AssertEqual(0L, reader.ProjectionFullReplayCount,
                    "save after incremental trace replay still uses the verified baseline");

                var path = SessionEventFile(paths, refreshed);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-10));
                AssertEqual("Saved after trace", reader.Load(created.Id).Title,
                    "metadata rewrite falls back to a complete verified replay");
                AssertEqual(1L, reader.SqliteProjectionFullBuildCount,
                    "non-append metadata change rebuilds the trusted index");
            });
        }

        private static void SessionReadUsesDocumentBoundary()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "active-writer", "Active.docx", "Active");
                var other = writer.Create("Word", "other-document", "Other.docx", "Other");
                var gate = typeof(ChatStore).GetMethod("AcquireDocumentLock", BindingFlags.Instance | BindingFlags.NonPublic);
                Task<ChatSession> read;
                using (var started = new ManualResetEventSlim())
                using ((IDisposable)gate.Invoke(writer, new object[] { chat.Host, chat.DocumentKey, "testWriter" }))
                {
                    read = Task.Run(() => { started.Set(); return new ChatStore(paths).Load(chat.Host, chat.DocumentKey, chat.Id); });
                    AssertTrue(started.Wait(3000), "reader starts while the document append boundary is held");
                    AssertTrue(!read.Wait(150), "full projection cannot race the current document writer");
                    var separate = Task.Run(() => new ChatStore(paths).Load(other.Host, other.DocumentKey, other.Id));
                    AssertTrue(separate.Wait(3000) && separate.Result != null, "other documents are not blocked");
                }
                AssertTrue(read.Wait(3000) && read.Result != null, "chat remains available after the append boundary releases");
                AssertEqual(chat.Revision, read.Result.Revision, "read uses a complete durable revision");
            });
        }

        private static void BusyChatDoesNotBecomeNewChat()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var writer = new ChatStore(paths);
                var chat = writer.Create(adapter.HostName, adapter.DocumentKey, adapter.DocumentTitle, "Existing");
                chat.LastRun = new ChatRunRecord
                {
                    RunId = "busy-recovery", RuntimeId = "previous", Status = "running",
                    StartedUtc = DateTime.UtcNow
                };
                writer.Save(chat);
                var diagnostics = new List<string>();
                writer.PerformanceLog = diagnostics.Add;
                var reader = new ChatStore(paths)
                {
                    ReadLockTimeout = TimeSpan.FromMilliseconds(300),
                    PerformanceLog = diagnostics.Add
                };
                var service = new ChatSessionService(adapter, ConversationStore(reader));
                var gate = typeof(ChatStore).GetMethod("AcquireDocumentLock", BindingFlags.Instance | BindingFlags.NonPublic);
                using ((IDisposable)gate.Invoke(writer, new object[] { chat.Host, chat.DocumentKey, "testWriter" }))
                {
                    service.ReconcileInterruptedRuns("current");
                    var refused = false;
                    try { reader.LoadOrCreateActive(chat.Host, chat.DocumentKey, chat.DocumentTitle); }
                    catch (ChatStorageLockTimeoutException) { refused = true; }
                    AssertTrue(refused, "busy active chat is not replaced by a transient new chat");
                    var eventStore = EventStore(reader);
                    foreach (var mode in new[] { SessionEventReadMode.Validated, SessionEventReadMode.RequireComplete })
                    {
                        var timer = System.Diagnostics.Stopwatch.StartNew();
                        RuntimeThrows<ChatStorageLockTimeoutException>(() => eventStore.Read(ConversationMetadata.From(chat), mode));
                        AssertTrue(timer.ElapsedMilliseconds < 3000, "diagnostic event reads use the short read timeout");
                    }
                }
                AssertTrue(diagnostics.Any(line => line.Contains("stage=documentLockTimeout") &&
                    line.Contains("localThread=") && line.Contains("ownerOperation=testWriter") &&
                    line.Contains("operation=ReadEvents")), "busy lock identifies the reader and holder without a path");
                AssertTrue(diagnostics.Any(line => line.Contains("stage=documentLockHeld") &&
                    line.Contains("operation=testWriter")), "slow holder reports its duration after release");
                var recovered = service.LoadSession(null);
                AssertEqual(chat.Id, recovered.Id, "existing active chat opens after its lock releases");
                AssertEqual("interrupted", recovered.LastRun.Status,
                    "deferred recovery closes the interrupted run on opening the chat");
            });
        }

        private static void ColdCatalogDefersMessageIndexes()
        {
            foreach (var encrypted in new[] { false, true }) WithTempPaths(paths =>
            {
                var protector = encrypted ? new StorageProtector(HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256, "cold catalog secret",
                    Enumerable.Range(1, 32).Select(value => (byte)value).ToArray()) : StorageProtector.None;
                var writer = new ChatStore(paths, () => protector);
                var chats = new List<ChatSession>();
                for (var index = 0; index < 2; index++)
                {
                    var chat = writer.Create("Word", "cold-catalog-" + index, "Catalog.docx", "History " + index);
                    for (var message = 0; message < 120; message++)
                        chat.Messages.Add(new ChatMessage { Role = "user", Content = "message-" + message });
                    writer.Save(chat);
                    writer.AppendTrace(chat, SessionEventTypes.AssistantChunk, new { chunkCount = 1 },
                        new string('b', 128 * 1024), "text/plain", "catalog-run", "turn", "step");
                    chats.Add(chat);
                    File.Delete(SessionEventFile(paths, chat) + ".projection.sqlite");
                }
                // A missing historical diagnostic body cannot block the catalog or UI.
                foreach (var blob in Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories))
                    File.Delete(blob);
                var eventBytes = chats.Select(chat => File.ReadAllBytes(SessionEventFile(paths, chat))).ToArray();
                var reader = new ChatStore(paths, () => protector);
                new ChatSessionService(FakeOfficeAdapter.ForHost("Word"), ConversationStore(reader))
                    .ReconcileInterruptedRuns("cold-start");
                var headers = reader.ListHeaders();
                AssertEqual(2, headers.Count, "cold startup retains both chats without historical blobs");
                AssertTrue(headers.All(header => header.MessageCount == 120 && header.CasMissingBlobCount == 1),
                    "header metadata and missing-body diagnostics survive cold replay");
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount,
                    "catalog/recovery must not build full indexes for inactive chats");
                AssertEqual(2L, reader.HeaderFullReplayCount, "one reducer build per cold chat");
                foreach (var chat in chats)
                using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                    DataSource = SessionEventFile(paths, chat) + ".projection.sqlite", Pooling = false }.ToString()))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "SELECT materialized + (SELECT COUNT(*) FROM messages) + " +
                            "(SELECT COUNT(*) FROM artifacts) FROM projection";
                        AssertEqual(0L, Convert.ToInt64(command.ExecuteScalar()),
                            "catalog persists no message or artifact rows");
                    }
                }
                reader = new ChatStore(paths, () => protector);
                AssertEqual(2, reader.ListHeaders().Count, "restart reuses the persisted reducer");
                AssertEqual(0L, reader.HeaderFullReplayCount, "restart does not replay indexed history");
                var indexPath = SessionEventFile(paths, chats[0]) + ".projection.sqlite";
                var oldIndex = File.ReadAllBytes(indexPath);
                writer.AppendTrace(chats[0], SessionEventTypes.AssistantChunk, new { chunkCount = 2 },
                    null, null, "catalog-run", "turn", "step");
                AssertEqual(chats[0].Revision, reader.ListHeaders().Single(header => header.Id == chats[0].Id).Revision,
                    "owned append advances a header-only index");
                File.WriteAllBytes(indexPath, oldIndex);
                reader = new ChatStore(paths, () => protector);
                AssertEqual(chats[0].Revision, reader.ListHeaders().Single(header => header.Id == chats[0].Id).Revision,
                    "lagged header index validates and applies only the suffix");
                AssertEqual(1L, reader.HeaderIncrementalReplayCount, "lagged header uses a suffix replay");
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount, "suffix indexing remains metadata-only");
                var loaded = reader.Load(chats[0].Id);
                AssertEqual("message-119", loaded.Messages.Last().Content, "selected chat materializes exact history");
                AssertEqual(1L, reader.SqliteProjectionFullBuildCount, "only the selected chat builds message rows");
                var page = reader.ReadMessageWindow(chats[0].Id, 40, 20);
                AssertEqual(20, page.PageMessages.Count, "selected history supports existing pagination");
                AssertEqual(1L, reader.SqliteProjectionFullBuildCount, "pagination reuses the complete index");
                AssertTrue(File.ReadAllBytes(SessionEventFile(paths, chats[1])).SequenceEqual(eventBytes[1]),
                    "catalog/index builds never rewrite inactive history");
            });
        }

        private static void SqliteCatalogAndPagesShareDocumentBoundary()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "catalog-lock", "Catalog.docx", "Original");
                chat.Messages.Add(new ChatMessage { Role = "user", Content = "retained history" });
                writer.Save(chat);
                var path = SessionEventFile(paths, chat);
                File.Delete(path + ".projection.sqlite");
                var reader = new ChatStore(paths);
                var gate = typeof(ChatStore).GetMethod("AcquireDocumentLock", BindingFlags.Instance | BindingFlags.NonPublic);
                Task<IReadOnlyList<ChatSessionHeader>> catalog;
                Task<ConversationMessageWindow> page;
                using ((IDisposable)gate.Invoke(writer, new object[] { chat.Host, chat.DocumentKey, "testWriter" }))
                {
                    catalog = Task.Run(() => reader.ListHeaders());
                    page = Task.Run(() => reader.ReadMessageWindow(chat.Id, 1, 1));
                    AssertTrue(!Task.WaitAll(new Task[] { catalog, page }, 150),
                        "catalog and page indexing wait for the document writer");
                    AssertTrue(!File.Exists(path + ".projection.sqlite"), "neither reader writes a sidecar before the boundary");
                }
                AssertTrue(Task.WaitAll(new Task[] { catalog, page }, 5000), "both readers finish after release");
                AssertEqual("retained history", page.Result.PageMessages.Single().Content, "page keeps exact history");
                AssertEqual(1, catalog.Result.Count, "catalog retains the chat");
                var hits = reader.SqliteProjectionHitCount;
                reader.ListHeaders();
                reader.ListHeaders();
                AssertEqual(hits, reader.SqliteProjectionHitCount, "unchanged catalog uses the bounded header cache");
                writer.SetTitle(chat, "Changed externally");
                AssertEqual("Changed externally", reader.ListHeaders().Single().Title, "cache observes another store's append");
            });
        }

        private static void SqliteBusyReadCanRetry()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var chat = store.Create("Word", "sqlite-busy", "Busy.docx", "Retained");
                var path = SessionEventFile(paths, chat);
                var canonical = File.ReadAllBytes(path);
                using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                    DataSource = path + ".projection.sqlite", Pooling = false }.ToString()))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "BEGIN EXCLUSIVE";
                        command.ExecuteNonQuery();
                        var refused = false;
                        var timer = Stopwatch.StartNew();
                        try { store.ListHeaders(); }
                        catch (ChatStorageLockTimeoutException) { refused = true; }
                        AssertTrue(refused, "SQLite contention is typed busy, never missing/corrupt history");
                        AssertTrue(timer.Elapsed < TimeSpan.FromSeconds(6), "read cannot wait the default 30 seconds");
                        command.CommandText = "ROLLBACK";
                        command.ExecuteNonQuery();
                    }
                }
                AssertEqual(chat.Id, store.ListHeaders().Single().Id, "same reader can retry after contention");
                AssertTrue(canonical.SequenceEqual(File.ReadAllBytes(path)), "busy recovery preserves canonical bytes");
            });
        }

        private static void SqliteProtectionChecksAreBounded()
        {
            foreach (var encrypted in new[] { false, true }) WithTempPaths(paths =>
            {
                var protector = encrypted ? new StorageProtector(HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256, "bounded sqlite secret",
                    Enumerable.Range(1, 32).Select(value => (byte)value).ToArray()) : StorageProtector.None;
                var writer = new ChatStore(paths, () => protector);
                var chat = writer.Create("Word", "protector-bound", "History.docx", "History");
                for (var index = 0; index < 240; index++)
                    chat.Messages.Add(new ChatMessage { Role = "user", Content = "exact body " + index });
                writer.Save(chat);
                File.Delete(SessionEventFile(paths, chat) + ".projection.sqlite");
                var calls = 0;
                Func<ChatStore> reader = () => new ChatStore(paths, () => { calls++; return protector; });
                AssertEqual(240, reader().Load(chat.Id).Messages.Count, "cold rebuild retains all messages");
                AssertTrue(calls < 24, "index build captures protection per batch, not per message");
                calls = 0;
                AssertEqual(240, reader().Load(chat.Id).Messages.Count, "restart reads exact rows");
                AssertTrue(calls < 24, "indexed load does not query protection files per row");
                calls = 0;
                AssertEqual(80, reader().ReadMessageWindow(chat.Id, 120, 80).PageMessages.Count, "bounded page is exact");
                AssertTrue(calls < 24, "paged load does not query protection files per row");
            });
        }

        private static void TracePublicationSharesMaintenanceBoundary()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "trace-maintenance", "Trace.docx", "Trace");
                using (var publicationStarted = new ManualResetEventSlim())
                using (var appendStarted = new ManualResetEventSlim())
                {
                    var appender = new ChatStore(paths, () => { publicationStarted.Set(); return StorageProtector.None; });
                    var gate = typeof(ChatStore).GetMethod("AcquirePersistenceWrite", BindingFlags.Instance | BindingFlags.NonPublic);
                    Task<SessionEvent> append;
                    bool publishedDuringMaintenance;
                    using ((IDisposable)gate.Invoke(writer, null))
                    {
                        append = Task.Run(() => {
                            appendStarted.Set();
                            return appender.AppendTrace(chat, SessionEventTypes.AssistantChunk, new { chunkCount = 1 },
                                "exact retained trace", "text/plain", "run", "turn", "step");
                        });
                        AssertTrue(appendStarted.Wait(3000), "append starts during maintenance");
                        publishedDuringMaintenance = publicationStarted.Wait(150);
                    }
                    AssertTrue(append.Wait(5000), "append completes after maintenance");
                    AssertTrue(!publishedDuringMaintenance, "CAS publication cannot start inside the GC snapshot window");
                    AssertEqual("exact retained trace", new ChatBlobStore(paths).ReadText(append.Result.Payload),
                        "durable trace still points to its exact CAS body");
                }
            });
        }

        private static void MissingRuntimeBodyIsolatesStartupRecovery()
        {
            foreach (var corrupt in new[] { false, true }) WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var writer = new ChatStore(paths);
                var healthy = writer.Create(adapter.HostName, adapter.DocumentKey, adapter.DocumentTitle, "Healthy");
                healthy.LastRun = new ChatRunRecord { RunId = "healthy-run", RuntimeId = "previous", Status = "running" };
                writer.Save(healthy);
                var broken = writer.Create("Word", "missing-runtime", "Broken.docx", "Unavailable");
                broken.Messages.Add(new ChatMessage { Role = "user", Content = "Retained history" });
                broken.LastRun = LargePendingRuntimeRun();
                writer.Save(broken);
                var bodyPath = Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Single();
                if (corrupt) File.WriteAllText(bodyPath, "damaged CAS body");
                else File.Delete(bodyPath);
                var eventPath = SessionEventFile(paths, broken);
                var canonical = File.ReadAllBytes(eventPath);
                var reader = new ChatStore(paths);
                var service = new ChatSessionService(adapter, ConversationStore(reader));
                service.ReconcileInterruptedRuns("current");
                AssertEqual("interrupted", reader.Load(healthy.Id).LastRun.Status,
                    "an unavailable runtime body does not block recovery of another chat");
                AssertEqual(2, reader.ListHeaders().Count, "unavailable chat remains listed");
                var page = ConversationStore(reader).ReadMessageWindow(broken.Id, 1, 80);
                AssertEqual("Retained history", ChatCloneService.CloneMessagesForBridge(
                    page.Metadata, page.Artifacts, page.PageMessages).Single().Content,
                    "Office history pages do not require the unavailable execution body");
                AssertEqual(broken.Revision, page.Metadata.Revision, "paging does not recover or reset the unfinished run");
                RuntimeThrows<RuntimePayloadUnavailableException>(() => service.LoadAddressedSession(broken.Id));
                AssertEqual(broken.Id, service.LoadDiagnosticsMetadata(broken.Id).Id,
                    "diagnostics remain addressable without hydrating unavailable execution bodies");
                AssertEqual(healthy.Id, service.LoadAddressedSession(healthy.Id).Id, "healthy chat can open");
                AssertTrue(canonical.SequenceEqual(File.ReadAllBytes(eventPath)),
                    "missing evidence cannot rewrite the run or mark an unobserved tool as completed");
                AssertEqual(0L, reader.HeaderFullReplayCount, "recovery does not discard a healthy header index");
            });
        }

        private static ChatRunRecord LargePendingRuntimeRun()
        {
            var call = new RNAssistant.Core.Agent.ToolCall("broken-call", "tools.upsert",
                "{\"source\":\"" + new string('x', 9000) + "\"}");
            var running = new RunSummary("broken-run", "broken-turn", RunLifecycle.Running,
                new ToolCounts(), 1, 0, string.Empty, null, null);
            var execution = new ToolExecutionContext(call, new ToolPolicySnapshot(call.Name, "catalog-r1", true, true),
                running.RunId, running.TurnId, "step", DateTime.UtcNow, false, 16);
            return new ChatRunRecord { RunId = running.RunId, TurnId = running.TurnId,
                RuntimeId = "previous", Status = "running", KernelState = new AgentRunState(running,
                    new AgentRunLimits(8, 16), execution) };
        }

        private static void SqliteProjectionPagesMessages()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "indexed-pages", "Pages.docx", "Pages");
                for (var index = 0; index < 190; index++)
                    chat.Messages.Add(new ChatMessage { Id = Guid.NewGuid().ToString("N"),
                        Role = "user", Content = "message-" + index });
                writer.Save(chat);
                var canonical = File.ReadAllBytes(SessionEventFile(paths, chat));

                var reader = new ChatStore(paths);
                AssertTrue(reader.Load("Word", "indexed-pages", "missing") == null,
                    "a missing chat does not create an orphan SQLite index");
                var page = reader.ReadMessageWindow(chat.Id, 190, 80);
                AssertTrue(page != null, "persisted chat has an indexed message page");
                AssertEqual(chat.Id, page.Metadata.Id, "page carries the exact chat address");
                AssertEqual(chat.Revision, page.Metadata.Revision, "page carries the observed durable revision");
                AssertEqual(110, page.StartIndex, "page starts at the requested bounded window");
                AssertEqual(190, page.TotalCount, "page reports complete transcript count");
                AssertEqual(80, page.PageMessages.Count, "page materializes only requested messages");
                AssertEqual("message-110", page.PageMessages[0].Content, "first row matches storage order");
                AssertEqual("message-189", page.PageMessages[79].Content, "last row matches storage order");
                AssertEqual(80L, reader.MaterializedMessageCount, "no off-page messages are hydrated");
                AssertEqual(0L, reader.ProjectionFullReplayCount, "indexed page does not replay the JSONL prefix");

                page = reader.ReadMessageWindow(chat.Id, page.StartIndex, 80);
                AssertEqual(30, page.StartIndex, "previous page uses logical transcript positions");
                AssertEqual("message-30", page.PageMessages[0].Content, "older page stays ordered");
                AssertTrue(File.ReadAllBytes(SessionEventFile(paths, chat)).SequenceEqual(canonical),
                    "page reads leave the canonical stream unchanged");
            });
        }

        private static void SqlitePagePreservesTombstoneContext()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var chat = store.Create("Word", "indexed-tombstone", "Tombstone.docx", "Tombstone");
                for (var index = 0; index < 190; index++)
                    chat.Messages.Add(new ChatMessage { Id = Guid.NewGuid().ToString("N"),
                        Role = "user", Content = "message-" + index });
                var tombstone = new ChatArtifact
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Kind = ChatArtifactKinds.PlanDocument,
                    Title = "Removed plan",
                    Revision = 2,
                    SourceMessageId = chat.Messages[0].Id,
                    MetadataJson = "{\"planId\":\"plan-1\",\"removed\":true}"
                };
                chat.Artifacts.Add(tombstone);
                chat.Messages[189].ResourceRefs.Add(ChatResourceUri.CreateArtifactRevision(chat, tombstone));
                var selected = new ChatArtifact { Id = "task-r1", Kind = ChatArtifactKinds.TaskList,
                    Title = "Selected tasks", Revision = 1, MetadataJson = "{\"taskListId\":\"tasks\"}" };
                var branch = new ChatArtifact { Id = "task-r2", Kind = ChatArtifactKinds.TaskList,
                    Title = "Later tasks", Revision = 2, ParentArtifactId = selected.Id, MetadataJson = selected.MetadataJson };
                chat.Artifacts.AddRange(new[] { selected, branch });
                chat.ActiveTaskListArtifactId = selected.Id;
                chat.Messages[189].ResourceRefs.Add(ChatResourceUri.CreateArtifactRevision(chat, branch));
                HtmlWorkspaceToolService.UpsertFile(chat, "index.html", "html", new string('h', 64000), true);
                var htmlId = chat.ActiveHtmlArtifactId;
                chat.Messages[187].ResourceRefs.Add(ChatResourceUri.CreateArtifactRevision(chat,
                    chat.Artifacts.Single(item => item.Id == htmlId)));
                chat.Messages[188].Activity = new ChatActivity { Kind = "chart", Status = "completed",
                    DataJson = "{\"type\":\"rnassistant.chart\",\"title\":\"Page chart\"}" };
                var checkpoint = new ContextCheckpoint { ThroughMessageId = chat.Messages[0].Id,
                    SummaryMarkdown = "page compaction summary", SourceMessageCount = 1 };
                var compaction = new ChatArtifact { Id = checkpoint.Id, Kind = ChatArtifactKinds.Compaction,
                    SourceMessageId = chat.Messages[186].Id, MimeType = "application/json",
                    InlineText = JsonConvert.SerializeObject(checkpoint), MetadataJson = "{\"sourceMessageCount\":1}" };
                chat.Artifacts.Add(compaction);
                chat.Messages[186].Content = checkpoint.SummaryMarkdown;
                chat.Messages[186].Activity = new ChatActivity { Kind = "compaction", Status = "completed",
                    ResultMessage = checkpoint.SummaryMarkdown, DataJson = compaction.MetadataJson };
                chat.Messages[186].ResourceRefs.Add(ChatResourceUri.CreateArtifactRevision(chat, compaction));
                store.Save(chat);
                var canonical = File.ReadAllBytes(SessionEventFile(paths, chat));

                var reader = new ChatStore(paths);
                var full = reader.Load(chat.Id);
                var materialized = reader.MaterializedMessageCount;
                var page = reader.ReadMessageWindow(chat.Id, 190, 80);
                AssertEqual(80L, reader.MaterializedMessageCount - materialized,
                    "page materialization never adds synthetic source messages");
                AssertTrue(full.Artifacts.Single(item => item.Id == htmlId).InlineText.Length > 64000,
                    "full editor projection needs the HTML workspace body");
                AssertTrue(page.Artifacts.Single(item => item.Id == htmlId).InlineText == null,
                    "history cards do not hydrate the unused HTML workspace body");
                AssertEqual("page compaction summary", page.PageMessages.Single(item => item.Id == compaction.SourceMessageId).Content,
                    "the visible compaction summary still comes from its CAS artifact");
                AssertTrue(page.PageMessages.Single(item => item.Id == chat.Messages[188].Id).Activity.DataJson.Contains("Page chart"),
                    "the visible chart still comes from its CAS artifact");
                AssertEqual(JsonConvert.SerializeObject(ChatCloneService.CloneMessagesForBridge(full, full.Messages.Skip(110))),
                    JsonConvert.SerializeObject(ChatCloneService.CloneMessagesForBridge(page.Metadata, page.Artifacts, page.PageMessages)),
                    "real Office message projection retains chart, compaction and resource descriptors");
                var expected = ArtifactLibraryProjectionService.ProjectMessagePage(full,
                    ChatCloneService.CloneMessagesForBridge(full, full.Messages.Skip(110)));
                var actual = ArtifactLibraryProjectionService.ProjectMessagePage(page,
                    ChatCloneService.CloneMessagesForBridge(page.Metadata, page.Artifacts, page.PageMessages));
                AssertEqual(80, page.PageMessages.Count, "the bridge page stays bounded");
                AssertTrue(page.ApplicableTombstoneIds.Contains(tombstone.Id),
                    "off-page source existence is retained without exposing ID-only messages");
                AssertTrue(expected.Library.RemovedResourceUris.Count > 0,
                    "the fixture exposes a removed resource on the requested page");
                AssertEqual(JsonConvert.SerializeObject(expected.Library.RemovedResourceUris),
                    JsonConvert.SerializeObject(actual.Library.RemovedResourceUris),
                    "indexed page retains the old source-message existence needed by tombstones");
                AssertEqual(selected.Id, actual.Artifacts.Single(item => item.Id == branch.Id).LibraryHead.ArtifactId,
                    "page retains the selected head even when a newer branch is visible");
                AssertEqual(JsonConvert.SerializeObject(expected.Artifacts), JsonConvert.SerializeObject(actual.Artifacts),
                    "page resource cards preserve exact revision, lineage and ownership");
                AssertTrue(File.ReadAllBytes(SessionEventFile(paths, chat)).SequenceEqual(canonical),
                    "direct page projection never changes canonical history");
            });
        }

        private static void SqliteMetadataCommitAvoidsFullDiff()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var chat = store.Create("Word", "indexed-metadata", "Meta.docx", "Original");
                chat.Messages.Add(new ChatMessage { Id = Guid.NewGuid().ToString("N"),
                    Role = "user", Content = new string('x', 1024) });
                store.Save(chat);
                var previous = chat.Revision;
                chat.Title = "Renamed";
                store.SetTitle(chat, chat.Title);
                AssertEqual(previous + 1, chat.Revision, "metadata change appends one event");
                var reader = new ChatStore(paths);
                var loaded = reader.Load(chat.Id);
                AssertEqual("Renamed", loaded.Title, "metadata change is recovered from SQLite");
                AssertEqual(1, loaded.Messages.Count, "metadata change preserves messages");
                AssertEqual("Renamed", reader.ListHeaders().Single().Title,
                    "catalog uses updated indexed header");
                AssertEqual(0L, reader.ProjectionFullReplayCount,
                    "metadata commit and indexed reads avoid a full replay");
            });
        }

        private static void SqliteCursorCatchesUpAfterLag()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "indexed-lag", "Lag.docx", "Before");
                var indexPath = SessionEventFile(paths, chat) + ".projection.sqlite";
                var backup = indexPath + ".backup";
                File.Copy(indexPath, backup);
                writer.AppendTrace(chat, SessionEventTypes.AssistantChunk,
                    new { Part = "new" }, null, null, "run-lag", "turn-lag", "step-lag");
                File.Copy(backup, indexPath, true);
                var reader = new ChatStore(paths);
                var loaded = reader.Load(chat.Id);
                AssertEqual(chat.Revision, loaded.Revision, "indexed cursor advances to durable trace tail");
                AssertEqual("Before", loaded.Title, "non-projecting trace preserves chat state");
                AssertEqual(1L, reader.SqliteProjectionSuffixCount,
                    "recovery validates and reads only the missing suffix");
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount,
                    "lag does not force a prefix replay");
            });
        }

        private static void CorruptSqliteIndexRebuildsFromEvents()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "indexed-corrupt", "Index.docx", "Recovered");
                var indexPath = SessionEventFile(paths, chat) + ".projection.sqlite";
                File.WriteAllText(indexPath, "corrupt derived index");
                var reader = new ChatStore(paths);
                AssertEqual("Recovered", reader.Load(chat.Id).Title,
                    "corrupt derived index rebuilds from the authoritative event log");
                AssertEqual(1L, reader.SqliteProjectionFullBuildCount,
                    "corrupt index causes one complete verified rebuild");
            });
        }

        private static void CorruptSqliteRowRebuildsFromEvents()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "indexed-corrupt-row", "Row.docx", "Recovered");
                chat.Messages.Add(new ChatMessage { Id = Guid.NewGuid().ToString("N"),
                    Role = "user", Content = "canonical body" });
                writer.Save(chat);
                var indexPath = SessionEventFile(paths, chat) + ".projection.sqlite";
                Action damage = () =>
                {
                    using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                    {
                        DataSource = indexPath,
                        Pooling = false
                    }.ToString()))
                    {
                        connection.Open();
                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText = "UPDATE messages SET payload=$payload";
                            command.Parameters.AddWithValue("$payload", Encoding.UTF8.GetBytes("{broken"));
                            command.ExecuteNonQuery();
                        }
                    }
                };
                damage();
                var reader = new ChatStore(paths);
                AssertEqual("canonical body", reader.ReadMessageWindow(chat.Id, 1, 80).PageMessages[0].Content,
                    "a damaged indexed page is rebuilt from the event stream");
                damage();
                reader = new ChatStore(paths);
                AssertEqual("canonical body", reader.Load(chat.Id).Messages[0].Content,
                    "a damaged indexed full projection is rebuilt from the event stream");
                AssertEqual(1L, reader.SqliteProjectionFullBuildCount,
                    "damaged payload triggers one complete verified rebuild");
            });
        }

        private static void DamagedSqliteMetadataPreservesStartup()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "damaged-index-metadata", "Metadata.docx", "Canonical title");
                chat.Messages.Add(new ChatMessage { Role = "user", Content = "canonical history" });
                writer.Save(chat);
                var path = SessionEventFile(paths, chat);
                var events = File.ReadAllBytes(path);
                var invalidRoot = new JObject { ["Id"] = chat.Id, ["FormatVersion"] = chat.FormatVersion,
                    ["Host"] = new JArray() }.ToString(Formatting.None);
                foreach (var sql in new[] {
                    "UPDATE projection SET root='wrong sqlite storage class'",
                    "UPDATE projection SET root=CAST('{\"FormatVersion\":[]}' AS BLOB)",
                    "UPDATE projection SET root=CAST('" + invalidRoot + "' AS BLOB)",
                    "UPDATE projection SET header=CAST('{\"Seeded\":true,\"CreatedUtc\":[]}' AS BLOB)",
                    "UPDATE projection SET header=CAST('{\"Seeded\":true,\"CasReferences\":null}' AS BLOB)",
                    "UPDATE projection SET header=CAST('{\"Seeded\":true,\"Id\":\"wrong-chat\"}' AS BLOB)",
                    "UPDATE projection SET header=CAST('{\"Seeded\":true}' AS BLOB)",
                    "UPDATE messages SET payload='wrong sqlite storage class'",
                    "UPDATE projection SET tail_offset=-1, next_offset=-1",
                    "DROP TABLE messages" })
                foreach (var surface in new[] { "headers", "session", "page", "startup" })
                {
                    using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                        DataSource = path + ".projection.sqlite", Pooling = false }.ToString()))
                    {
                        connection.Open();
                        using (var command = connection.CreateCommand())
                        { command.CommandText = sql; command.ExecuteNonQuery(); }
                    }
                    var reader = new ChatStore(paths);
                    try
                    {
                        if (surface == "startup")
                            new ChatSessionService(FakeOfficeAdapter.ForHost("Word"), ConversationStore(reader))
                                .ReconcileInterruptedRuns("metadata-startup");
                        if (surface == "headers")
                            AssertEqual("Canonical title", reader.ListHeaders().Single().Title,
                                "startup catalog rebuilds disposable metadata");
                        var messages = surface == "page" ? reader.ReadMessageWindow(chat.Id, 1, 80)?.PageMessages : reader.Load(chat.Id)?.Messages;
                        AssertTrue(messages != null, "damaged index cannot hide the chat");
                        AssertEqual("canonical history", messages.Single().Content,
                            "damaged metadata cannot hide canonical messages");
                    }
                    catch (Exception ex) { throw new InvalidOperationException(surface + ": " + sql, ex); }
                    AssertEqual(1L, reader.SqliteProjectionFullBuildCount, "one bounded rebuild from validated events");
                    AssertTrue(File.ReadAllBytes(path).SequenceEqual(events), "rebuilding metadata never rewrites durable history");
                }
                var damaged = writer.Create("Word", "damaged-event-log", "Damaged.docx", "Damaged");
                var damagedPath = SessionEventFile(paths, damaged);
                File.AppendAllText(damagedPath, "{not-json}\n");
                var damagedEvents = File.ReadAllBytes(damagedPath);
                var startup = new ChatStore(paths);
                new ChatSessionService(FakeOfficeAdapter.ForHost("Word"), ConversationStore(startup))
                    .ReconcileInterruptedRuns("mixed-startup");
                AssertEqual(chat.Id, startup.ListHeaders().Single().Id,
                    "a damaged durable stream cannot stop startup for a healthy chat");
                AssertEqual("canonical history", startup.Load(chat.Id).Messages.Single().Content,
                    "healthy history survives startup with a damaged sibling");
                AssertTrue(File.ReadAllBytes(damagedPath).SequenceEqual(damagedEvents),
                    "startup preserves the damaged durable stream for recovery");
            });
        }

        private static void SqliteAuditRepairsDivergentProjection()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var chat = writer.Create("Word", "indexed-audit", "Audit.docx", "Audit");
                chat.Messages.Add(new ChatMessage { Id = Guid.NewGuid().ToString("N"),
                    Role = "user", Content = "canonical body" });
                writer.Save(chat);
                var indexPath = SessionEventFile(paths, chat) + ".projection.sqlite";
                using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = indexPath,
                    Pooling = false
                }.ToString()))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "UPDATE messages SET payload=$payload";
                        command.Parameters.AddWithValue("$payload", Encoding.UTF8.GetBytes(new JObject
                        {
                            ["Id"] = chat.Messages[0].Id,
                            ["Role"] = "user",
                            ["Content"] = "divergent index body"
                        }.ToString(Formatting.None)));
                        command.ExecuteNonQuery();
                    }
                }
                var reader = new ChatStore(paths);
                CasService(paths, reader, new VbaJournalStore(paths), () => StorageProtector.None).Audit();
                AssertEqual("canonical body", reader.Load(chat.Id).Messages[0].Content,
                    "explicit full audit repairs a divergent index from authenticated JSONL");
                AssertEqual(1L, reader.SqliteProjectionFullBuildCount,
                    "audit performs one complete index rebuild after detecting divergence");
            });
        }

        private static void SeparateDocumentsAvoidSharedSaveWait()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var first = store.Create("Word", "lock-first", "First.docx", "First");
                var second = store.Create("Word", "lock-second", "Second.docx", "Second");
                store.Save(first);
                store.Save(second);
                first.Title = "First updated";
                second.Title = "Second updated";

                var documentLockTarget = SessionDirectory(paths, first) + ".document";
                var lockDirectory = Path.Combine(paths.Root, "locks");
                Directory.CreateDirectory(lockDirectory);
                var lockPath = Path.Combine(lockDirectory,
                    "chat_" + AppDataPaths.SafeFileName(Path.GetFullPath(documentLockTarget)) + ".lck");
                var gate = (ReaderWriterLockSlim)typeof(ChatStore)
                    .GetField("PersistenceSync", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                Task blocked = null;
                try
                {
                    using (var fileLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        blocked = Task.Run(() => store.Save(first));
                        var deadline = DateTime.UtcNow.AddSeconds(5);
                        while (gate.CurrentReadCount == 0 && !blocked.IsCompleted && DateTime.UtcNow < deadline)
                            Thread.Sleep(10);
                        AssertTrue(gate.CurrentReadCount > 0 && !blocked.IsCompleted,
                            "first document waits while holding a shared storage lease");
                        var unrelated = Task.Run(() => store.Save(second));
                        AssertTrue(unrelated.Wait(TimeSpan.FromSeconds(2)),
                            "saving a separate document is not blocked by the first document lock");
                    }
                }
                finally { if (blocked != null) blocked.GetAwaiter().GetResult(); }
                AssertEqual("First updated", store.Load(first.Id).Title, "first save completes after its lock releases");
                AssertEqual("Second updated", store.Load(second.Id).Title, "independent save stays durable");
            });
        }

        private static void IndexedInputJournalPreservesCanonicalReplay()
        {
            foreach (var encrypted in new[] { false, true }) WithTempPaths(paths =>
            {
                var protector = encrypted ? new StorageProtector(HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256, "input index test secret",
                    Enumerable.Range(1, 32).Select(value => (byte)value).ToArray()) : StorageProtector.None;
                var writer = new ChatStore(paths, () => protector);
                var session = writer.Create("Word", "input-index", "Input.docx", "Input index");
                var inbox = new ConversationInboxService(writer);
                inbox.Submit(session, InboxInput("indexed-input", "Keep the receipt", InputDelivery.Queue));
                inbox.TakeNext(session);
                var message = new ChatMessage { Id = "indexed-input", Role = "user", Content = "Keep the receipt" };
                session.Messages.Add(message);
                writer.Commit(session, ConversationCommit.UserInput(message));
                inbox.Applied(session, message.Id);
                for (var i = 0; i < 12; i++)
                    writer.AppendTrace(session, SessionEventTypes.AssistantChunk,
                        new { Text = new string('x', 32 * 1024) }, null, null, "run", "turn", "step");
                for (var i = 0; i < 24; i++) writer.SetTitle(session, "Заголовок " + i);
                var path = SessionEventFile(paths, session);
                var canonical = writer.ReadCompleteEvents(session.Host, session.DocumentKey, session.Id)
                    .Where(item => item.Type == SessionEventTypes.ConversationInputChanged || item.Type == SessionEventTypes.SessionCommit)
                    .Select(item => JsonConvert.SerializeObject(item)).ToArray();
                var original = File.ReadAllBytes(path);
                File.Delete(path + ".projection.sqlite");
                var protectionReads = 0;
                var reader = new ChatStore(paths, () => { protectionReads++; return protector; });
                Func<IReadOnlyList<SessionEvent>> read = () => reader.ReadCompleteInputJournalEvents(session.Host, session.DocumentKey, session.Id);
                Action check = () => AssertEqual(string.Join("\n", canonical),
                    string.Join("\n", read().Select(item => JsonConvert.SerializeObject(item))), "indexed replay returns exact canonical events in order");
                check();
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount, "input replay does not materialize the full message projection");
                AssertEqual(1L, reader.HeaderFullReplayCount, "cold input lookup validates the stream once with its header");
                var reads = reader.InputJournalEventReads;
                protectionReads = 0;
                check();
                AssertEqual((long)canonical.Length, reader.InputJournalEventReads - reads, "warm replay reads only input/commit records, no model trace bodies");
                AssertEqual(1L, reader.HeaderFullReplayCount, "warm replay does not scan JSONL again");
                AssertTrue(protectionReads < 12, "indexed replay captures protection per batch, not per event");
                var loaded = reader.Load(session.Id);
                AssertEqual(message.Content, loaded.Messages.Single().Content, "header-to-session materialization preserves history");
                AssertEqual(1L, reader.HeaderFullReplayCount, "opening a catalog chat reuses the validated stream");
                AssertTrue(reader.IndexedMaterializationEventReads > 0 && reader.IndexedMaterializationEventReads <= canonical.Length + 1,
                    "full session materialization visits only projection records, not input or model trace bodies");
                AssertEqual(0, new ConversationInboxService(reader).Snapshot(session).Items.Count,
                    "indexed receipt remains applied and cannot replay its input");
                foreach (var sql in new[] {
                    "DELETE FROM event_locators WHERE sequence=(SELECT MAX(sequence) FROM event_locators)",
                    "UPDATE event_locators SET locator=X'00' WHERE sequence=(SELECT MIN(sequence) FROM event_locators)",
                    "PRAGMA user_version=7" })
                {
                    using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                        DataSource = path + ".projection.sqlite", Pooling = false }.ToString()))
                    {
                        connection.Open();
                        using (var command = connection.CreateCommand()) { command.CommandText = sql; command.ExecuteNonQuery(); }
                    }
                    check();
                    AssertTrue(original.SequenceEqual(File.ReadAllBytes(path)), "index repair leaves the canonical stream unchanged");
                }
                writer.SetTitle(session, "Foreign append");
                AssertEqual(canonical.Length + 1, read().Count, "a foreign append advances the same locator index");
                File.AppendAllText(path, "{\"incomplete\":");
                var refused = false;
                try { read(); } catch (ChatConcurrencyException) { refused = true; }
                AssertTrue(refused, "incomplete input journal refuses instead of reporting an empty queue");
            });
        }

        private static void ChatNavigationWithTracesProfile()
        {
            if (Environment.GetEnvironmentVariable("RNA_CHAT_PERF") != "1") return;
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var session = writer.Create("Word", "navigation-profile", "Profile.docx", "300 messages");
                for (var index = 0; index < 300; index++)
                    session.Messages.Add(new ChatMessage { Role = index % 2 == 0 ? "user" : "assistant",
                        Content = new string('m', 768) });
                writer.Save(session);
                var inbox = new ConversationInboxService(writer);
                inbox.Submit(session, InboxInput("profile-input", "Pending input", InputDelivery.Queue));
                for (var i = 0; i < 120; i++)
                    writer.AppendTrace(session, SessionEventTypes.AssistantChunk,
                        new { Text = new string('t', 192 * 1024) }, null, null, "run", "turn", "step");
                var path = SessionEventFile(paths, session);
                var reader = new ChatStore(paths) { PerformanceLog = Console.WriteLine };
                var timer = Stopwatch.StartNew();
                File.Delete(path + ".projection.sqlite");
                reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle);
                var catalogMs = timer.ElapsedMilliseconds;
                timer.Restart();
                var loaded = reader.Load(session.Id);
                var loadMs = timer.ElapsedMilliseconds;
                // Reference full-stream read: the old filtered inbox scan has been
                // removed from production, not retained as a navigation fallback.
                timer.Restart();
                reader.ReadCompleteEvents(session.Host, session.DocumentKey, session.Id);
                var scanMs = timer.ElapsedMilliseconds;
                timer.Restart();
                var snapshot = new ConversationInboxService(reader).Snapshot(loaded);
                var inboxMs = timer.ElapsedMilliseconds;
                timer.Restart();
                reader.Load(session.Id);
                var warmMs = timer.ElapsedMilliseconds;
                AssertEqual(1, snapshot.Items.Count, "pending input remains visible without automatic replay");
                Console.WriteLine("PROFILE navigation messages=300 journalMiB=" + (new FileInfo(path).Length / 1048576.0).ToString("F1", CultureInfo.InvariantCulture) +
                    " catalogMs=" + catalogMs + " loadMs=" + loadMs + " warmMs=" + warmMs + " fullScanMs=" + scanMs +
                    " indexedInboxMs=" + inboxMs + " inputEventReads=" + reader.InputJournalEventReads);
            });
        }

        private static void LargeChatPerformanceProfile()
        {
            if (Environment.GetEnvironmentVariable("RNA_CHAT_PERF") != "1")
            {
                Console.WriteLine("SKIP storage perf: set RNA_CHAT_PERF=1 for temporary 30/50 MiB fixtures");
                return;
            }
            foreach (var targetMiB in new[] { 30, 50 })
            {
                WithTempPaths(paths =>
                {
                    var writer = new ChatStore(paths);
                    var chat = writer.Create("Word", "perf-" + targetMiB, "Synthetic.docx", "Synthetic");
                    var content = new string('m', 768);
                    for (var index = 0; index < 6000; index++)
                        chat.Messages.Add(new ChatMessage { Id = Guid.NewGuid().ToString("N"),
                            Role = "user", Content = content + index.ToString(CultureInfo.InvariantCulture) });
                    HtmlWorkspaceToolService.UpsertFile(chat, "index.html", "html", "<html><body>0</body></html>", true);
                    writer.Save(chat);
                    for (var revision = 1; revision <= 8; revision++)
                    {
                        HtmlWorkspaceToolService.UpsertFile(chat, "index.html", "html",
                            "<html><body>" + revision.ToString(CultureInfo.InvariantCulture) + "</body></html>", true);
                        writer.Save(chat);
                    }
                    var path = SessionEventFile(paths, chat);
                    var padding = new string('d', 192 * 1024);
                    while (new FileInfo(path).Length < targetMiB * 1024L * 1024L)
                        writer.AppendTrace(chat, SessionEventTypes.AssistantChunk,
                            new { Padding = padding }, null, null, "perf-run", "perf-turn", "perf-step");

                    File.Delete(path + ".projection.sqlite");
                    var timer = Stopwatch.StartNew();
                    new ChatStore(paths).Load(chat.Id);
                    var indexBuildMs = timer.ElapsedMilliseconds;
                    var reader = new ChatStore(paths);
                    timer.Restart();
                    var loaded = reader.Load(chat.Id);
                    var coldMs = timer.ElapsedMilliseconds;
                    timer.Restart();
                    reader.Load(chat.Id);
                    var warmMs = timer.ElapsedMilliseconds;
                    AssertTrue(reader.SqliteProjectionHitCount >= 1,
                        "large projected chat uses the durable indexed cursor");
                    int startIndex;
                    var visible = ChatCloneService.CloneRecentMessagesForBridge(loaded, out startIndex);
                    timer.Restart();
                    ArtifactLibraryProjectionService.ProjectState(loaded, visible);
                    var libraryMs = timer.ElapsedMilliseconds;
                    timer.Restart();
                    ContextUsageEstimator.FromSession(loaded, new AppSettings());
                    var usageMs = timer.ElapsedMilliseconds;
                    timer.Restart();
                    HtmlWorkspaceEditorResourceService.Metadata(loaded);
                    var htmlMs = timer.ElapsedMilliseconds;
                    loaded.Title = "Synthetic updated";
                    timer.Restart();
                    reader.Save(loaded);
                    var saveMs = timer.ElapsedMilliseconds;
                    loaded.Title = "Synthetic direct metadata";
                    timer.Restart();
                    reader.SetTitle(loaded, loaded.Title);
                    var metadataMs = timer.ElapsedMilliseconds;
                    Console.WriteLine("PROFILE chatMiB=" + (new FileInfo(path).Length / 1048576.0).ToString("F1", CultureInfo.InvariantCulture) +
                        " indexBuildMs=" + indexBuildMs + " coldMs=" + coldMs + " warmMs=" + warmMs + " saveMs=" + saveMs +
                        " metadataMs=" + metadataMs +
                        " libraryMs=" + libraryMs + " usageMs=" + usageMs + " htmlMs=" + htmlMs +
                        " messages=" + loaded.Messages.Count + " artifacts=" + loaded.Artifacts.Count);
                });
            }
        }

        private static void CacheRejectsTamperedPrefixBeforeSuffix()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var session = writer.Create("Word", "tampered-suffix", "Tampered.docx", "Original");
                session.Title = "Updated!";
                writer.Save(session);

                var projectionReader = new ChatStore(paths);
                var cachedSession = projectionReader.Load(session.Id);
                var headerReader = new ChatStore(paths);
                AssertEqual(1, headerReader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Count,
                    "header cache is warm before tampering");

                writer.AppendTrace(session, SessionEventTypes.AssistantChunk,
                    new { chunkCount = 1 }, null, null, "run-tamper", "turn-tamper", "step-tamper");
                var path = SessionEventFile(paths, session);
                ReplaceFileBytes(path, "Original", "Corrupt!");

                AssertTrue(projectionReader.Load(session.Id) == null,
                    "projection cache does not mask a corrupt prefix behind a valid suffix");
                AssertEqual(0, headerReader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Count,
                    "header cache does not mask a corrupt prefix behind a valid suffix");

                var saveRejected = false;
                try
                {
                    cachedSession.Title = "Must not append";
                    projectionReader.Save(cachedSession);
                }
                catch (ChatConcurrencyException)
                {
                    saveRejected = true;
                }
                AssertTrue(saveRejected, "a warm projection cannot append to the corrupt durable stream");
            });
        }

        private static void CausalTraceScopesAreIsolated()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var sessions = Enumerable.Range(1, 2).Select(index =>
                {
                    var session = store.Create("Excel", "trace-doc-" + index, "Trace", "Trace");
                    session.LastRun = new ChatRunRecord
                    {
                        RunId = "run-" + index, TurnId = "turn-" + index, Status = "completed",
                        DocumentRuntimeKey = "runtime-" + index, StartedUtc = DateTime.UtcNow
                    };
                    store.Save(session);
                    return session;
                }).ToList();
                Task.WhenAll(sessions.Select(session => Task.Run(async () =>
                {
                    using (RunCausalTrace.Begin(EventStore(store), session))
                    {
                        RunCausalTrace.Record(new CausalTraceRecord(SessionEventKind.RunStartedObservation));
                        await Task.Yield();
                        RunCausalTrace.Summary(session);
                        RunCausalTrace.Projected("test_projection");
                    }
                    RunCausalTrace.Projected("outside_scope");
                }))).GetAwaiter().GetResult();
                foreach (var session in sessions)
                {
                    var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                        .Where(item => item.Type == "run.started" || item.Type == "run.summary.created" || item.Type == "ui.projected").ToList();
                    AssertEqual(3, events.Count, "scope ends without leaking into unrelated work");
                    AssertTrue(events.All(item => item.RunId == session.LastRun.RunId && item.TurnId == session.LastRun.TurnId),
                        "async concurrent sessions retain their own run and turn");
                    AssertEqual("completed", (string)events[1].Data["Status"], "summary only observes the existing run record");
                    AssertEqual("test_projection", (string)events[2].Data["Boundary"], "projection boundary is explicit");
                }
                var gate = new TaskCompletionSource<bool>();
                Task late;
                using (RunCausalTrace.Begin(EventStore(store), sessions[0]))
                {
                    late = Task.Run(async () => { await gate.Task; RunCausalTrace.Projected("late_child"); });
                }
                var before = sessions[0].Revision;
                gate.SetResult(true);
                late.GetAwaiter().GetResult();
                AssertEqual(before, store.Load(sessions[0].Id).Revision, "disposed scope cannot write from inherited background context");
            });
        }

        private static void CausalTraceConfirmationKeepsTurnAndJournalOrigin()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var journal = new VbaJournalStore(paths);
                var executor = new OfficeToolExecutor(adapter, journal, new SkillStore(paths));
                var store = new ChatStore(paths);
                var session = NewSession(adapter);
                session.LastRun = new ChatRunRecord
                {
                    RunId = "before-confirm", TurnId = "logical-turn", Status = "running",
                    DocumentRuntimeKey = adapter.RuntimeDocumentKey, StartedUtc = DateTime.UtcNow
                };
                store.Save(session);
                var command = new ToolInvocation
                {
                    ToolId = "core.write", ToolCallId = "confirmed", RuntimeStepId = "original-step",
                    Arguments = new Dictionary<string, object>
                    {
                        { "target", "VBA module: Module1" }, { "content", "Sub Main()\nDebug.Print 42\nEnd Sub" }
                    }
                };
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var settings = new AppSettings { AutoConfirmToolActions = false };
                using (RunCausalTrace.Begin(EventStore(store), session))
                {
                    AssertEqual("awaiting_confirmation", executor.ExecuteManual(command, tools, settings, false, false, session).Status,
                        "first run pauses before mutation");
                }
                AssertEqual(0, journal.ListMutations(adapter.HostName, adapter.DocumentKey).Count, "confirmation pause has no mutation");
                session.LastRun.RunId = "after-confirm";
                store.Save(session);
                using (RunCausalTrace.Begin(EventStore(store), session))
                {
                    AssertTrue(executor.ExecuteManual(command, tools, settings, false, true, session).Success, "confirmed call executes");
                }
                var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                    .Where(item => item.Type.StartsWith("tool.execution.", StringComparison.Ordinal) || item.Type.StartsWith("domain.effect.", StringComparison.Ordinal)).ToList();
                var starts = events.Where(item => item.Type == "tool.execution.started").ToList();
                AssertEqual("before-confirm,after-confirm", string.Join(",", starts.Select(item => item.RunId)), "confirmation creates a distinct execution run");
                AssertTrue(events.All(item => item.TurnId == "logical-turn" && item.StepId == "original-step" &&
                    (string)item.Data["ToolCallId"] == "confirmed"), "turn, originating step and call survive confirmation");
                var mutation = journal.ListMutations(adapter.HostName, adapter.DocumentKey).Single();
                var effects = events.Where(item => item.Type.StartsWith("domain.effect.", StringComparison.Ordinal)).ToList();
                AssertEqual(3, effects.Count, "only confirmed run reaches domain boundaries");
                AssertTrue(effects.All(item => item.RunId == "after-confirm" &&
                    (string)item.Data["JournalRunId"] == mutation.Prepared.RunId &&
                    (string)item.Data["MutationId"] == mutation.Prepared.MutationId), "actual execution run and journal guard origin are not confused");
                AssertEqual(1, adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "confirmation writes once");
            });
        }

        private static void CausalTraceFailureDoesNotChangeExecution()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths));
                var session = NewSession(adapter); // Deliberately not persisted: optional appends must fail harmlessly.
                session.LastRun = new ChatRunRecord { RunId = "unsaved-run", TurnId = "unsaved-turn" };
                using (RunCausalTrace.Begin(EventStore(store), session))
                {
                    var result = executor.ExecuteManual(new ToolInvocation
                    {
                        ToolId = "excel.sheet.add", ToolCallId = "one-write",
                        Arguments = new Dictionary<string, object> { { "name", "TraceFailure" } }
                    }, OfficeToolCatalog.ForHost(adapter.HostName).ToList(), new AppSettings { AutoConfirmToolActions = true }, false, false, session);
                    AssertTrue(result.Success && adapter.HasSheet("TraceFailure"), "trace failure does not block or reinterpret a tool");
                }
                LlmCompletionDelegate completion = (settings, messages, options, stream, token) =>
                {
                    options.TraceSink = record => { throw new InvalidOperationException("optional acceptance trace failed"); };
                    return Task.FromResult(new LlmCompletionResult
                    {
                        Content = ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                            "Answer the request.", "Answer.", results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed)
                    });
                };
                var final = CreateConversationRunService(adapter, executor, completion).ExecuteAsync(
                    ChatModes.Agent, "Answer.", session, NewContext(adapter), new AppSettings(),
                    OfficeToolCatalog.ForHost(adapter.HostName).ToList(), null).GetAwaiter().GetResult();
                AssertEqual("Answer.", final.AssistantText, "optional accepted trace failure preserves response");
                AssertEqual(RunViewLifecycles.Completed, final.RunViewState.Lifecycle, "optional accepted trace failure preserves outcome");
                AssertEqual(1, adapter.ExcelSheetRequests.Count(item => item.ToolId == "excel.sheet.add"), "trace failure never retries a write");
            });
        }

        private static void SessionEventLogIsCanonical()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "event-doc", "Event.docx", "Event chat");
                session.Messages.Add(new ChatMessage { Role = "user", Content = "hello event log" });
                store.Commit(session, ConversationCommit.UserInput(session.Messages.Last()));

                var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                AssertEqual(2, events.Count, "created and commit events");
                AssertEqual(SessionEventTypes.SessionCreated, events[0].Type, "first event type");
                AssertEqual(SessionEventTypes.SessionCommit, events[1].Type, "commit event type");
                AssertTrue(events[1].Data["Operations"].Any(operation =>
                    string.Equals((string)operation["Type"], SessionOperationTypes.UserMessageAppended, StringComparison.Ordinal)),
                    "user message has a semantic operation");
                AssertEqual(events.Last().Sequence, session.Revision, "revision is stream sequence");

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual("hello event log", loaded.Messages.Single().Content, "projection replay");
                AssertEqual(0, Directory.GetFiles(SessionDirectory(paths, session), "*.json").Length,
                    "mutable session snapshot is absent");
                AssertEqual(1, Directory.GetFiles(SessionDirectory(paths, session), "*.events.jsonl").Length,
                    "one canonical event stream");

                var evidenceCases = new ToolExecutionEvidence[]
                {
                    new ToolExecutionEvidence(ToolDispatchEvidence.NotDispatched, ToolEffectEvidence.Unreported),
                    new ToolExecutionEvidence(ToolDispatchEvidence.NotDispatched, ToolEffectEvidence.None),
                    new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.Unreported),
                    new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.None),
                    new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.VerifiedNoChange),
                    new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.VerifiedChange),
                    new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.Unknown),
                    null
                };
                const string payloadMarker = "large-tool-evidence-payload";
                var activityMessages = evidenceCases.Select((evidence, index) => new ChatMessage
                {
                    Role = "assistant",
                    Activity = new ChatActivity
                    {
                        Kind = "tool", ToolId = "fixture.tool", ToolCallId = "evidence-" + index,
                        Status = "completed", ExecutionStatus = "completed", ExecutionEvidence = evidence,
                        DataJson = index == 0 ? "{\"value\":\"" + payloadMarker + new string('x', 32768) + "\"}" : null
                    }
                }).ToArray();
                session.Messages.AddRange(activityMessages);
                var previousRevision = session.Revision;
                store.Save(session);
                var commit = store.ReadEvents(session.Host, session.DocumentKey, session.Id).Last();
                AssertEqual(previousRevision + 1, session.Revision, "compact evidence uses one existing session commit");
                AssertEqual(SessionEventTypes.SessionCommit, commit.Type, "no separate evidence event or index is introduced");
                var compactEvidence = commit.Data.SelectTokens("$..ExecutionEvidence").OfType<JObject>().ToArray();
                AssertEqual(evidenceCases.Length - 1, compactEvidence.Length, "historical null evidence is omitted from the commit");
                AssertTrue(compactEvidence.All(value => value.Count == 2 && value["Dispatch"] != null && value["Effect"] != null),
                    "persisted evidence contains only compact dispatch and effect facts");
                AssertEqual(0, commit.Data.ToString(Formatting.None).Split(new[] { payloadMarker }, StringSplitOptions.None).Length - 1,
                    "large result data stays out of the commit projection");
                AssertTrue(commit.Data.SelectTokens("$..ResultPayload").Any(),
                    "large result data retains an exact CAS reference");

                loaded = new ChatStore(paths).Load(session.Host, session.DocumentKey, session.Id);
                var clone = ChatCloneService.CloneSessionSnapshot(loaded);
                foreach (var original in activityMessages)
                {
                    var expected = JsonConvert.SerializeObject(original.Activity.ExecutionEvidence);
                    var replayed = loaded.Messages.Single(message => message.Id == original.Id).Activity;
                    var cloned = clone.Messages.Single(message => message.Id == original.Id).Activity;
                    AssertEqual(expected, JsonConvert.SerializeObject(replayed.ExecutionEvidence), "event replay preserves each evidence pair including null");
                    AssertEqual(expected, JsonConvert.SerializeObject(cloned.ExecutionEvidence), "clone preserves immutable compact evidence");
                    if (original.Activity.ExecutionEvidence == null)
                        AssertTrue(JObject.FromObject(replayed)["ExecutionEvidence"] == null,
                            "successful historical activity without evidence is not assigned a verified effect");
                }
            });
        }

        private static void TypedEventPortPreservesClassifiedWire()
        {
            WithTempPaths(paths =>
            {
                var descriptors = SessionEventDescriptors.All;
                AssertEqual(Enum.GetValues(typeof(SessionEventKind)).Length - 1, descriptors.Count,
                    "closed catalog covers every non-unknown event kind");
                AssertEqual(descriptors.Count, descriptors.Select(item => item.Kind).Distinct().Count(),
                    "event kinds are unique");
                AssertEqual(descriptors.Count, descriptors.Select(item => item.Type).Distinct().Count(),
                    "persisted event types are unique");
                var declaredTypes = typeof(SessionEventTypes)
                    .GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(field => field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(string))
                    .Select(field => (string)field.GetRawConstantValue())
                    .ToArray();
                // Native chat commits project a diagnostic row without an appendable event-port kind.
                var classified = descriptors.Select(item => item.Type).Concat(new[] { SessionEventTypes.ChatCommitted });
                AssertTrue(declaredTypes.OrderBy(type => type, StringComparer.Ordinal)
                    .SequenceEqual(classified.OrderBy(type => type, StringComparer.Ordinal)),
                    "the wire catalog contains every classified kind and the native chat projection exactly once");

                var storageDescriptor = SessionEventDescriptors.For(SessionEventKind.SessionCommit);
                AssertEqual(SessionEventWriteScope.StorageInternal, storageDescriptor.WriteScope,
                    "session projection commits remain owned by ChatStore");
                RuntimeThrows<InvalidOperationException>(() => new SessionEventWrite(
                    storageDescriptor, new { }, null, null));

                var requestDescriptor = SessionEventDescriptors.For(SessionEventKind.ModelRequestPrepared);
                AssertEqual(SessionEventLane.Agent, requestDescriptor.Lane, "materialized request is an Agent event");
                AssertEqual(SessionEventAuthority.Authority, requestDescriptor.Authority,
                    "materialized request is pre-dispatch authority");
                AssertEqual(SessionEventDurability.Mandatory, requestDescriptor.Durability,
                    "materialized request append is mandatory");
                AssertEqual(SessionEventWriteScope.EventPort, requestDescriptor.WriteScope,
                    "Office source owner may append only declared event-port kinds");

                var rejectedDescriptor = SessionEventDescriptors.For(SessionEventKind.ModelAttemptRejected);
                AssertEqual(SessionEventAuthority.Diagnostic, rejectedDescriptor.Authority,
                    "rejected model attempt grants no authority");
                AssertEqual(SessionEventDurability.BestEffort, rejectedDescriptor.Durability,
                    "the rejection trace is optional alongside the retained kernel attempt");
                var retainedAttempt = SessionEventDescriptors.For(SessionEventKind.ModelAttemptRetained);
                AssertEqual(SessionEventDurability.Mandatory, retainedAttempt.Durability,
                    "the kernel attempt itself must be durable");
                AssertEqual(SessionEventAuthority.Authority, retainedAttempt.Authority,
                    "the retained attempt owns the accepted or rejected disposition");

                var acceptedMarker = SessionEventDescriptors.For(SessionEventKind.ModelResponseAccepted);
                AssertEqual(SessionEventAuthority.Diagnostic, acceptedMarker.Authority,
                    "accepted trace marker does not replace accepted run history");
                AssertEqual(SessionEventDurability.BestEffort, acceptedMarker.Durability,
                    "accepted trace marker remains optional after protocol acceptance");

                var acceptedPack = SessionEventDescriptors.For(SessionEventKind.ToolPackExtensionAccepted);
                AssertEqual(SessionEventAuthority.Authority, acceptedPack.Authority,
                    "accepted ToolPack extension is reconstruction authority");
                AssertEqual(SessionEventDurability.Mandatory, acceptedPack.Durability,
                    "ToolPack publication requires the durable event");
                var rejectedPack = SessionEventDescriptors.For(SessionEventKind.ToolPackExtensionRejected);
                AssertEqual(SessionEventAuthority.Diagnostic, rejectedPack.Authority,
                    "rejected ToolPack extension grants no callable authority");

                var causalDescriptor = SessionEventDescriptors.For(SessionEventKind.DomainEffectVerified);
                AssertEqual(SessionEventLane.DomainDiagnostic, causalDescriptor.Lane,
                    "domain effect observation is separate from Agent authority");
                AssertEqual(SessionEventAuthority.Diagnostic, causalDescriptor.Authority,
                    "domain journal remains the effect authority");
                AssertEqual(SessionEventDurability.BestEffort, causalDescriptor.Durability,
                    "causal observation cannot change the domain outcome");
                RuntimeThrows<ArgumentOutOfRangeException>(() =>
                    new CausalTraceRecord(SessionEventKind.ModelRequestPrepared));

                SessionEventDescriptor roundTripDescriptor;
                AssertTrue(SessionEventDescriptors.TryForType(SessionEventTypes.DomainEffectVerified,
                    out roundTripDescriptor) && ReferenceEquals(causalDescriptor, roundTripDescriptor),
                    "persisted wire type resolves to the canonical descriptor");
                RuntimeThrows<ArgumentOutOfRangeException>(() =>
                    SessionEventDescriptors.For((SessionEventKind)999));

                var store = new ChatStore(paths);
                var session = store.Create("Word", "typed-event-port", "Typed.docx", "Typed events");
                var eventStore = EventStore(store);
                var traceOptions = new LlmRequestOptions { TraceSession = session };
                new ModelTracePersistenceService(eventStore).Configure(traceOptions);
                RuntimeThrows<InvalidOperationException>(() => traceOptions.TraceSink(new LlmTraceRecord
                {
                    Type = "unexpected",
                    RequestId = "unexpected-trace"
                }));
                var request = eventStore.Append(session, new SessionEventWrite(
                    requestDescriptor,
                    new { Stage = "model.request.prepared", RequestId = "transport-1", Purpose = "agent" },
                    SessionEventPayload.FromText("{\"request\":true}", "application/json"),
                    new SessionEventCorrelation("run-1", "turn-1", "transport-1")));
                AssertEqual(SessionEventTypes.LlmRequest, request.Type, "adapter preserves the existing request type");
                AssertEqual("transport-1", request.StepId, "adapter preserves correlation");
                AssertEqual("{\"request\":true}", eventStore.ReadPayload(ConversationMetadata.From(session), request),
                    "adapter preserves exact payload through existing CAS");
                var otherSession = store.Create("Word", "typed-event-port-other", "Other.docx", "Other chat");
                RuntimeThrows<InvalidOperationException>(() => eventStore.ReadPayload(ConversationMetadata.From(otherSession), request));

                var diagnostic = eventStore.Append(session, new SessionEventWrite(
                    causalDescriptor,
                    new { Stage = SessionEventTypes.DomainEffectVerified, Status = "verified" },
                    null,
                    new SessionEventCorrelation("run-1", "turn-1", "step-1")));
                AssertEqual(SessionEventTypes.DomainEffectVerified, diagnostic.Type,
                    "typed diagnostic keeps its existing wire type");
                var historical = store.AppendTrace(session, "legacy.unknown", new { Marker = "retained" },
                    null, null, "run-1", "turn-1", "step-legacy");
                var complete = eventStore.Read(ConversationMetadata.From(session), SessionEventReadMode.RequireComplete);
                AssertTrue(complete.Any(item => item.EventId == request.EventId) &&
                    complete.Any(item => item.EventId == diagnostic.EventId) &&
                    complete.Any(item => item.EventId == historical.EventId),
                    "one adapter reads the same canonical stream it appends");
            });
        }

        private static void NaturalListChangesOmitReorder()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "natural-order", "Order.docx", "Order");
                var first = new ChatMessage { Role = "user", Content = "first" };
                var second = new ChatMessage { Role = "assistant", Content = "second" };
                session.Messages.Add(first);
                session.Messages.Add(second);
                store.Save(session);

                var commit = store.ReadEvents(session.Host, session.DocumentKey, session.Id).Last();
                AssertTrue(!commit.Data["Operations"].Any(operation =>
                    string.Equals((string)operation["Type"], SessionOperationTypes.MessagesReorder, StringComparison.Ordinal)),
                    "pure appends do not persist a full order vector");

                session.Messages.Reverse();
                store.Save(session);
                commit = store.ReadEvents(session.Host, session.DocumentKey, session.Id).Last();
                AssertTrue(commit.Data["Operations"].Any(operation =>
                    string.Equals((string)operation["Type"], SessionOperationTypes.MessagesReorder, StringComparison.Ordinal)),
                    "an explicit reorder remains canonical");
                AssertTrue(store.Load(session.Id).Messages.Select(item => item.Id)
                    .SequenceEqual(new[] { second.Id, first.Id }), "reordered messages replay exactly");

                session.Messages.RemoveAt(0);
                store.Commit(session, new ConversationCommit(removed: new[] { second.Id }));
                commit = store.ReadEvents(session.Host, session.DocumentKey, session.Id).Last();
                AssertTrue(!commit.Data["Operations"].Any(operation =>
                    string.Equals((string)operation["Type"], SessionOperationTypes.MessagesReorder, StringComparison.Ordinal)),
                    "removal preserves replay order without a full order vector");
            });
        }

        private static void ChatHeadersUseArtifactMetadata()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "header-metadata", "Header.docx", "Header");
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<h1>header</h1>", true);
                HtmlWorkspaceToolService.UpsertDataSource(session, "rows", "{\"rows\":[1]}");
                store.Save(session);

                var active = session.Artifacts.Single(item => item.Id == session.ActiveHtmlArtifactId);
                var blob = Directory.GetFiles(paths.ChatBlobDirectory, active.ContentSha256 + ".blob", SearchOption.AllDirectories).Single();
                File.Delete(blob);
                var header = store.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(1, header.HtmlFileCount, "header reads file count without hydrating CAS");
                AssertEqual(1, header.HtmlDataSourceCount, "header reads data source count without hydrating CAS");
            });
        }

        private static void HeaderCacheTrustsOnlyOwnedAppends()
        {
            WithTempPaths(paths =>
            {
                var writer = new ChatStore(paths);
                var session = writer.Create("Word", "header-reducer", "Header.docx", "Initial");
                session.Messages.Add(new ChatMessage { Role = "user", Content = "visible" });
                session.Messages.Add(new ChatMessage
                {
                    Role = "assistant",
                    Content = "protocol",
                    ProtocolMessage = true
                });
                session.LastRun = new ChatRunRecord
                {
                    RunId = "run-header",
                    RuntimeId = "runtime-header",
                    Status = "completed",
                    Phase = "final",
                    StartedUtc = DateTime.UtcNow.AddMinutes(-1)
                };
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<h1>header</h1>", true);
                writer.Save(session);
                session.Artifacts.Single(item => item.Id == session.ActiveHtmlArtifactId).MetadataJson = "{}";
                writer.Save(session);

                var reader = new ChatStore(paths);
                var header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual("Initial", header.Title, "minimal reducer retains session metadata");
                AssertEqual(1, header.MessageCount, "minimal reducer excludes protocol messages");
                AssertEqual("runtime-header", header.RunRuntimeId, "minimal reducer retains run header fields");
                AssertEqual(0, header.HtmlFileCount,
                    "invalid legacy metadata does not hydrate the active CAS body during header replay");
                AssertTrue(reader.SqliteProjectionHitCount > 0, "cold header reads the indexed reducer");
                AssertEqual(0L, reader.ProjectionFullReplayCount, "header read does not build a full projection");

                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(0L, reader.HeaderFullReplayCount, "unchanged header avoids a full replay");

                session.Title = "Appended";
                var removedMessageId = session.Messages[0].Id;
                session.Messages.RemoveAt(0);
                session.Messages.Single().ProtocolMessage = false;
                session.Messages.Add(new ChatMessage { Role = "assistant", Content = "second visible" });
                session.Messages.Reverse();
                HtmlWorkspaceToolService.UpsertDataSource(session, "rows", "{\"rows\":[1]}");
                writer.Commit(session, new ConversationCommit(session.Messages, new[] { removedMessageId }));

                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual("Appended", header.Title, "full replay applies externally appended metadata operations");
                AssertEqual(2, header.MessageCount, "full replay applies message upsert/remove/reorder operations");
                AssertEqual(1, header.HtmlDataSourceCount, "full replay follows a new active HTML artifact");
                AssertEqual(session.Revision, header.Revision, "header revision follows the validated stream tail");
                AssertEqual(0L, reader.SqliteProjectionFullBuildCount,
                    "growth from another store retains the indexed prefix");
                AssertEqual(0L, reader.HeaderIncrementalReplayCount,
                    "unowned growth is never accepted as a trusted suffix");
                AssertEqual(0L, reader.ProjectionFullReplayCount, "header replay remains projection-free");

                var owned = reader.Load(session.Id);
                reader.AppendTrace(owned, SessionEventTypes.AssistantChunk,
                    new { chunkCount = 1 }, null, null, "run-header", "turn-header", "step-header");
                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(owned.Revision, header.Revision, "owned trace append advances the header revision");
                AssertEqual(0L, reader.HeaderFullReplayCount,
                    "owned trace append advances the indexed reducer without replay");

                owned.Title = "Owned save";
                reader.Save(owned);
                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual("Owned save", header.Title, "owned commit advances the cached header reducer");
                AssertEqual(0L, reader.HeaderFullReplayCount,
                    "owned projection append avoids a prefix replay");
            });
        }

        private static void ChatHeadersReportStorageUsage()
        {
            WithTempPaths(paths =>
            {
                var body = "{\"value\":\"" + new string('ж', 32 * 1024) + "\"}";
                var logicalByteLength = Encoding.UTF8.GetByteCount(body);
                var writer = new ChatStore(paths);
                var session = writer.Create("Word", "storage-usage", "Storage.docx", "Storage usage");
                var artifact = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.PlanDocument,
                    MimeType = "application/json",
                    InlineText = body
                };
                session.Artifacts.Add(artifact);
                session.ActivePlanDocumentArtifactId = artifact.Id;
                writer.Save(session);
                writer.AppendTrace(session, SessionEventTypes.AssistantChunk,
                    new { chunkCount = 1 }, body, "application/json",
                    "storage-run", "storage-turn", "storage-step");

                var blobPath = Path.Combine(paths.ChatBlobDirectory,
                    artifact.ContentSha256.Substring(0, 2), artifact.ContentSha256 + ".blob");
                var reader = new ChatStore(paths);
                var header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(new FileInfo(SessionEventFile(paths, session)).Length, header.JsonlByteLength,
                    "header reports the exact JSONL file length");
                AssertEqual(1, header.CasBlobCount, "equal artifact and trace payload bytes count once");
                AssertEqual((long)logicalByteLength, header.CasLogicalByteLength,
                    "header reports unique plaintext CAS bytes");
                AssertEqual(new FileInfo(blobPath).Length, header.CasStoredByteLength,
                    "header reports the actual compressed CAS file length");
                AssertTrue(header.CasStoredByteLength < header.CasLogicalByteLength,
                    "stored usage reflects compression");
                AssertEqual(0, header.CasMissingBlobCount, "present CAS is not reported missing");
                AssertEqual(0, header.CasReferenceIssueCount, "valid CAS references have no issues");
                AssertEqual(ChatStorageWarningLevels.None, header.StorageWarningLevel,
                    "small healthy history has no warning");

                writer.AppendTrace(session, SessionEventTypes.AssistantChunk,
                    new { ContentSha256 = artifact.ContentSha256 },
                    null, null, "storage-run", "storage-turn", "hash-only-step");
                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(1, header.CasBlobCount,
                    "hash-only content evidence is not counted as a CAS reference");
                AssertEqual(0, header.CasReferenceIssueCount,
                    "hash-only content evidence is not reported as a broken CAS link");

                var lowerCaseReference = new ChatBlobStore(paths).StoreText(
                    "{\"lowercase\":true}", "application/json");
                var lowerCaseBlobPath = Path.Combine(paths.ChatBlobDirectory,
                    lowerCaseReference.Sha256.Substring(0, 2),
                    lowerCaseReference.Sha256 + ".blob");
                writer.AppendTrace(session, SessionEventTypes.AssistantChunk,
                    new JObject
                    {
                        ["payload"] = new JObject
                        {
                            ["sha256"] = lowerCaseReference.Sha256,
                            ["byteLength"] = lowerCaseReference.ByteLength
                        }
                    },
                    null, null, "storage-run", "storage-turn", "lowercase-ref-step");
                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(2, header.CasBlobCount,
                    "lowercase payload refs are counted as CAS references");
                AssertEqual(0, header.CasReferenceIssueCount,
                    "lowercase payload refs with length are valid");

                AssertEqual(ChatStorageWarningLevels.Warning,
                    ChatStorageUsagePolicy.GetWarningLevel(
                        ChatStorageUsagePolicy.WarningJsonlByteLength, 0, 0, 0, 0),
                    "JSONL warning threshold is inclusive");
                AssertEqual(ChatStorageWarningLevels.Critical,
                    ChatStorageUsagePolicy.GetWarningLevel(
                        0, 0, ChatStorageUsagePolicy.CriticalStoredFootprintByteLength, 0, 0),
                    "stored footprint critical threshold is inclusive");

                var storedBlob = File.ReadAllBytes(blobPath);
                File.Delete(blobPath);
                var sizeSnapshot = new ChatBlobStore(paths).CreateStorageSizeSnapshot();
                long size;
                AssertTrue(!sizeSnapshot.TryGetStoredByteLength(artifact.ContentSha256, out size),
                    "catalog metadata observes a missing blob");
                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(1, header.CasMissingBlobCount,
                    "warm header cache refreshes missing referenced CAS state");
                AssertEqual(new FileInfo(lowerCaseBlobPath).Length, header.CasStoredByteLength,
                    "missing CAS contributes no stored bytes beyond remaining valid blobs");
                AssertEqual(ChatStorageWarningLevels.Critical, header.StorageWarningLevel,
                    "missing CAS raises a critical warning");

                Directory.CreateDirectory(Path.GetDirectoryName(blobPath));
                File.WriteAllBytes(blobPath, storedBlob);
                AssertTrue(sizeSnapshot.TryGetStoredByteLength(artifact.ContentSha256, out size) && size == storedBlob.Length,
                    "late publication in an enumerated prefix is checked before reporting missing CAS");
                header = reader.ListHeaders(session.Host, session.DocumentKey, session.DocumentTitle).Single();
                AssertEqual(0, header.CasMissingBlobCount,
                    "warm header cache notices a restored referenced CAS blob");
                AssertEqual((long)storedBlob.Length + new FileInfo(lowerCaseBlobPath).Length, header.CasStoredByteLength,
                    "restored CAS contributes its current stored bytes");
                AssertEqual(ChatStorageWarningLevels.None, header.StorageWarningLevel,
                    "restored CAS clears the storage warning without a JSONL append");
            });
        }

        private static void TrajectoryQueryPaginatesAndFilters()
        {
            var resourceUri = ResourceUri.Create("chat", "session-1", "artifact", "artifact-1", "revision", "1");
            var events = new List<SessionEvent>
            {
                new SessionEvent { Sequence = 1, EventId = "event-1", Type = SessionEventTypes.SessionCreated, Data = new JObject { ["Title"] = "Root" } },
                new SessionEvent
                {
                    Sequence = 2,
                    EventId = "event-2",
                    Type = SessionEventTypes.SessionCommit,
                    Data = new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.MessageUpdated,
                            ["Data"] = new JObject
                            {
                                ["Value"] = new JObject
                                {
                                    ["Id"] = "message-1",
                                    ["ResponseStatus"] = AgentResponseStatuses.AwaitingUser,
                                    ["ResourceRefs"] = new JArray(new JObject { ["uri"] = resourceUri, ["revision"] = "1" }),
                                    ["Activity"] = new JObject { ["ToolCallId"] = "tool-call-old", ["Status"] = "running" }
                                }
                            }
                        })
                    }
                },
                new SessionEvent
                {
                    Sequence = 3,
                    EventId = "event-3",
                    Type = SessionEventTypes.SessionCommit,
                    Data = new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.MessageRemove,
                            ["Data"] = new JObject { ["Id"] = "message-1" }
                        })
                    }
                },
                new SessionEvent
                {
                    Sequence = 4,
                    EventId = "event-4",
                    Type = SessionEventTypes.SessionCommit,
                    Data = new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.ArtifactRevisionCreated,
                            ["Data"] = new JObject { ["Value"] = new JObject { ["Id"] = "artifact-1", ["Title"] = "Plan" } }
                        })
                    }
                },
                new SessionEvent
                {
                    Sequence = 5,
                    EventId = "event-5",
                    Type = SessionEventTypes.AgentResponseRejected,
                    RunId = "run-failed",
                    TurnId = "turn-failed",
                    StepId = "step-failed",
                    Data = new JObject { ["Status"] = "failed", ["Reason"] = "unique repair marker" }
                }
            };
            var query = new EventStreamTrajectoryQuery();
            var first = query.Query(events, new TrajectoryQueryRequest { PageSize = 2 });
            AssertEqual(5, first.TotalEvents, "query reports canonical event count");
            AssertEqual(5, first.TotalMatches, "unfiltered query matches all events");
            AssertEqual(5L, first.Records[0].Event.Sequence, "query is newest first");
            AssertEqual(4L, first.Records[1].Event.Sequence, "first page is bounded");
            AssertEqual("seq:4", first.NextCursor, "cursor is sequence based");
            AssertTrue(first.HasMore, "older events remain");

            var second = query.Query(events, new TrajectoryQueryRequest { PageSize = 2, Cursor = first.NextCursor });
            AssertEqual(3L, second.Records[0].Event.Sequence, "cursor continues without overlap");
            AssertEqual(2L, second.Records[1].Event.Sequence, "second page remains newest first");
            AssertEqual(2L, second.Records[1].SourceEventSeqs.Single(), "projection keeps source sequence");
            AssertEqual("event-2", second.Records[1].SourceEventIds.Single(), "projection keeps source event id");

            AssertEqual(2L, query.Query(events, new TrajectoryQueryRequest { Visibility = TrajectoryVisibility.Shadowed })
                .Records.Single().Event.Sequence, "superseded projection mutation is shadowed");
            AssertEqual(5L, query.Query(events, new TrajectoryQueryRequest { Visibility = TrajectoryVisibility.LogOnly })
                .Records.Single().Event.Sequence, "trace event is log-only");
            AssertEqual(3, query.Query(events, new TrajectoryQueryRequest { Visibility = TrajectoryVisibility.Current }).TotalMatches,
                "seed and live projection mutations are current");
            AssertEqual(2L, query.Query(events, new TrajectoryQueryRequest { ToolCallId = "tool-call-old" }).Records.Single().Event.Sequence,
                "tool-call correlation filter searches event data");
            AssertEqual(2L, query.Query(events, new TrajectoryQueryRequest
                { Status = AgentResponseStatuses.AwaitingUser }).Records.Single().Event.Sequence,
                "response status participates in trajectory status filters");
            var resourceRecord = query.Query(events, new TrajectoryQueryRequest { ResourceUri = resourceUri }).Records.Single();
            AssertEqual(2L, resourceRecord.Event.Sequence, "resource filter resolves canonical message references");
            AssertEqual("1", resourceRecord.ResourceRefs.Single().Revision, "resource projection preserves revision evidence");
            AssertEqual(4L, query.Query(events, new TrajectoryQueryRequest { ArtifactId = "artifact-1" }).Records.Single().Event.Sequence,
                "artifact filter resolves operation values");
            AssertEqual(5L, query.Query(events, new TrajectoryQueryRequest { Search = "unique marker", Status = "failed", RunId = "run-failed" })
                .Records.Single().Event.Sequence, "full-text/status/run filters compose");
            AssertEqual(2, query.Query(events, new TrajectoryQueryRequest
            {
                EventTypes = new List<string> { SessionEventTypes.SessionCommit },
                MinSequence = 3,
                MaxSequence = 4
            }).TotalMatches, "event type and sequence filters compose");
        }

        private static void TrajectoryDerivedViewsRetainSourcesAndUsage()
        {
            var started = new DateTime(2026, 8, 25, 10, 0, 0, DateTimeKind.Utc);
            var events = new List<SessionEvent>
            {
                TrajectoryEvent(1, SessionEventTypes.TurnStarted, started, "run-1", "turn-1", null, new JObject { ["Status"] = "running" }),
                TrajectoryEvent(2, SessionEventTypes.StepStarted, started.AddSeconds(1), "run-1", "turn-1", "step-1", new JObject { ["Purpose"] = "agent", ["Status"] = "running" }),
                TrajectoryEvent(3, SessionEventTypes.LlmRequest, started.AddSeconds(2), "run-1", "turn-1", "step-1", new JObject { ["Model"] = "model-a", ["EstimatedPromptTokens"] = 12 }),
                TrajectoryEvent(4, SessionEventTypes.LlmResponse, started.AddSeconds(3), "run-1", "turn-1", "step-1", new JObject
                {
                    ["PromptTokens"] = 10,
                    ["CompletionTokens"] = 4,
                    ["TotalTokens"] = 14,
                    ["UsageJson"] = "{\"cost_usd\":0.002}"
                }),
                TrajectoryEvent(5, SessionEventTypes.StepEnded, started.AddSeconds(4), "run-1", "turn-1", "step-1", new JObject { ["Status"] = "completed" }),
                TrajectoryEvent(6, SessionEventTypes.SessionCommit, started.AddSeconds(5), "run-1", "turn-1", null, new JObject
                {
                    ["Operations"] = new JArray(
                        new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolCallRecorded,
                            ["Data"] = new JObject { ["Value"] = new JObject { ["ToolCalls"] = new JArray(new JObject { ["Id"] = "call-1", ["Name"] = "excel.inspect" }) } }
                        },
                        new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolExecutionFinished,
                            ["Data"] = new JObject { ["Value"] = new JObject { ["Activity"] = new JObject { ["ToolCallId"] = "call-1", ["ToolId"] = "excel.inspect", ["Status"] = "waiting", ["ExecutionStatus"] = "waiting_confirmation" } } }
                        },
                        new JObject
                        {
                            ["Type"] = SessionOperationTypes.ArtifactRevisionCreated,
                            ["Data"] = new JObject { ["Value"] = new JObject { ["Id"] = "artifact-1", ["ParentArtifactId"] = "artifact-root", ["Kind"] = "html_workspace", ["Title"] = "Dashboard", ["Revision"] = 2 } }
                        })
                }),
                TrajectoryEvent(7, SessionEventTypes.SessionCommit, started.AddSeconds(7), "run-1", "turn-1", null, new JObject
                {
                    ["Operations"] = new JArray(new JObject
                    {
                        ["Type"] = SessionOperationTypes.ToolExecutionFinished,
                        ["Data"] = new JObject { ["Value"] = new JObject { ["Activity"] = new JObject { ["ToolCallId"] = "call-1", ["ToolId"] = "excel.inspect", ["Status"] = "completed", ["ExecutionStatus"] = "completed" } } }
                    })
                }),
                TrajectoryEvent(8, SessionEventTypes.AgentResponseRejected, started.AddSeconds(8), "run-1", "turn-1", "step-1", new JObject { ["Attempt"] = 2, ["FailureKind"] = "invalid_agent_response" }),
                TrajectoryEvent(9, SessionEventTypes.TurnEnded, started.AddSeconds(10), "run-1", "turn-1", null, new JObject { ["Status"] = "completed" })
            };

            var query = new EventStreamTrajectoryQuery();
            var model = query.QueryView(events, new TrajectoryViewQueryRequest { View = TrajectoryViews.ModelReplay }).Rows.Single();
            AssertEqual("rejected", model.Status, "model view exposes format repair");
            AssertEqual(14, model.TotalTokens, "model usage is correlated to the step");
            AssertEqual(0.002m, model.CostUsd, "provider-reported cost is preserved");
            AssertTrue(model.SourceEventSeqs.SequenceEqual(new long[] { 2, 3, 4, 5, 8 }), "model row retains every contributing event sequence");
            AssertEqual(model.SourceEventSeqs.Count, model.SourceEventIds.Count, "model source ids remain correlated");

            var tool = query.QueryView(events, new TrajectoryViewQueryRequest { View = TrajectoryViews.ToolExecution, ToolCallId = "call-1" }).Rows.Single();
            AssertEqual("completed", tool.Status, "tool view follows execution through confirmation");
            AssertTrue(tool.SourceEventSeqs.SequenceEqual(new long[] { 6, 7 }), "tool row deduplicates commit sources");
            var confirmation = query.QueryView(events, new TrajectoryViewQueryRequest { View = TrajectoryViews.ConfirmationPauses }).Rows.Single();
            AssertEqual("resolved", confirmation.Status, "confirmation pause has terminal outcome");
            AssertEqual(2000L, confirmation.DurationMs, "confirmation duration uses waiting and terminal events");

            var artifact = query.QueryView(events, new TrajectoryViewQueryRequest { View = TrajectoryViews.ArtifactLineage, ArtifactId = "artifact-root" }).Rows.Single();
            AssertEqual("artifact-1", artifact.ArtifactId, "artifact lineage filters by parent id");
            AssertEqual(6L, artifact.SourceEventSeqs.Single(), "artifact row retains revision source");
            AssertEqual("rna://chat/trajectory-chat/artifact/artifact-1/revision/2", artifact.ResourceRefs.Single().Uri,
                "artifact diagnostics expose the canonical revision-pinned resource URI");

            var failure = query.QueryView(events, new TrajectoryViewQueryRequest { View = TrajectoryViews.FailureRetries }).Rows.Single();
            AssertEqual("model-failure", failure.Kind, "failure view records rejected model attempt");
            AssertEqual(1, (int)failure.Data["retryCount"], "failure view exposes retry count");

            var turn = query.QueryView(events, new TrajectoryViewQueryRequest { View = TrajectoryViews.TurnUsage }).Rows.Single();
            AssertEqual(10000L, turn.DurationMs, "turn timing uses lifecycle boundaries");
            AssertEqual(14, turn.TotalTokens, "turn usage aggregates model steps");
            AssertEqual(0.002m, turn.CostUsd, "turn cost aggregates provider usage");
            AssertTrue(turn.SourceEventSeqs.SequenceEqual(Enumerable.Range(1, 9).Select(value => (long)value)), "turn row retains complete event lineage");

            var declaredOutcomes = new List<SessionEvent>
            {
                TrajectoryEvent(1, SessionEventTypes.TurnStarted, started, "run-blocked", "turn-blocked", null,
                    new JObject { ["Status"] = "running" }),
                TrajectoryEvent(2, SessionEventTypes.TurnEnded, started.AddSeconds(1), "run-blocked", "turn-blocked", null,
                    new JObject { ["Status"] = AgentResponseStatuses.Blocked }),
                TrajectoryEvent(3, SessionEventTypes.TurnStarted, started.AddSeconds(2), "run-awaiting", "turn-awaiting", null,
                    new JObject { ["Status"] = "running" }),
                TrajectoryEvent(4, SessionEventTypes.TurnEnded, started.AddSeconds(3), "run-awaiting", "turn-awaiting", null,
                    new JObject { ["Status"] = AgentResponseStatuses.AwaitingUser })
            };
            var declaredFailures = query.QueryView(declaredOutcomes,
                new TrajectoryViewQueryRequest { View = TrajectoryViews.FailureRetries }).Rows;
            AssertEqual(1, declaredFailures.Count,
                "blocked outcome is diagnosable while awaiting_user is not mislabeled as failure");
            AssertEqual(AgentResponseStatuses.Blocked, declaredFailures.Single().Status,
                "declared blocked outcome is preserved in failure diagnostics");
        }

        private static void TrajectoryRunCausalProjectionCorrelatesExactEvidence()
        {
            var displayCall = new ToolInvocation
            {
                ToolId = "core.read",
                Arguments = new Dictionary<string, object> { ["target"] = "Продажи!A1:D120", ["representation"] = "table" }
            };
            var displayActivity = RNAssistant.Office.AgentTranscript.CreateRunningToolActivity(displayCall, "step", "Inspect");
            AssertEqual("Продажи!A1:D120 · Таблица", displayActivity.Subtitle, "activity displays accepted semantic target without resource lookup");
            AssertEqual("running", displayActivity.Status, "display does not change lifecycle");
            AssertTrue(displayActivity.ExecutionEvidence == null, "a target caption does not fabricate execution evidence");
            var slideCall = new ToolInvocation { ToolId = "powerpoint.text.set", Arguments = new Dictionary<string, object>
                { ["slideIndex"] = 3L, ["target"] = "shape", ["shapeName"] = "Заголовок", ["text"] = "Новый текст" } };
            var exactArguments = JsonConvert.SerializeObject(slideCall.Arguments);
            AssertEqual("Слайд 3 · Заголовок", ToolDisplayCatalog.Target(slideCall), "slide and shape stay visible");
            AssertEqual(exactArguments, JsonConvert.SerializeObject(slideCall.Arguments), "display does not rewrite model arguments");
            AssertEqual("Конец документа", ToolDisplayCatalog.Target(new ToolInvocation {
                ToolId = "word.text.write", Arguments = new Dictionary<string, object> { ["mode"] = "paragraph", ["location"] = "end", ["text"] = "Body" }
            }), "Word insertion location is visible without body text");
            AssertEqual("Вся презентация · Доход", ToolDisplayCatalog.Target(new ToolInvocation {
                ToolId = "powerpoint.text.search", Arguments = new Dictionary<string, object> { ["query"] = "Доход", ["slideIndex"] = 0L }
            }), "deck search is not described as an active-slide read");
            AssertEqual("Выделение", ToolDisplayCatalog.Target(new ToolInvocation {
                ToolId = "word.text.write", Arguments = new Dictionary<string, object> { ["mode"] = "replaceSelection", ["location"] = "end" }
            }), "selection replacement ignores paragraph-only location");
            AssertEqual("Выделение", ToolDisplayCatalog.Target(new ToolInvocation {
                ToolId = "word.text.format", Arguments = new Dictionary<string, object> { ["kind"] = "style", ["style"] = "Heading 1" }
            }), "default style target is the selection");
            AssertEqual("Ответ всем · Текущее письмо", ToolDisplayCatalog.Target(new ToolInvocation {
                ToolId = "outlook.draft.create", Arguments = new Dictionary<string, object> { ["kind"] = "replyAll" }
            }), "reply draft retains the addressed operation target");
            AssertEqual("Отчёт · team@example.test", ToolDisplayCatalog.Target(new ToolInvocation {
                ToolId = "outlook.draft.create", Arguments = new Dictionary<string, object> { ["kind"] = "new", ["subject"] = "Отчёт", ["to"] = "team@example.test" }
            }), "mail draft shows subject and recipient");

            var started = new DateTime(2026, 8, 29, 8, 0, 0, DateTimeKind.Utc);
            var events = new List<SessionEvent>
            {
                TrajectoryEvent(1, SessionEventTypes.TurnStarted, started, "run-1", "turn-1", null,
                    new JObject { ["Status"] = "running" }),
                TrajectoryEvent(2, SessionEventTypes.LlmRequest, started.AddSeconds(1), "run-1", "turn-1", "transport-1",
                    new JObject { ["Stage"] = "model.request.prepared", ["StepId"] = "logical-1", ["ModelAttemptId"] = "attempt-1", ["RequestId"] = "transport-1" }),
                TrajectoryEvent(3, SessionEventTypes.LlmResponse, started.AddSeconds(2), "run-1", "turn-1", "transport-1",
                    new JObject { ["StepId"] = "logical-1", ["ModelAttemptId"] = "attempt-1" }),
                TrajectoryEvent(4, SessionEventTypes.AgentResponseRejected, started.AddSeconds(3), "run-1", "turn-1", "transport-1",
                    new JObject { ["Stage"] = "model.attempt.rejected", ["StepId"] = "logical-1", ["ModelAttemptId"] = "attempt-1", ["FailureKind"] = "invalid_agent_response", ["Error"] = "duplicate model call id" }),
                TrajectoryEvent(5, SessionEventTypes.LlmRequest, started.AddSeconds(4), "run-1", "turn-1", "transport-2",
                    new JObject { ["Stage"] = "model.request.prepared", ["StepId"] = "logical-1", ["ModelAttemptId"] = "attempt-2", ["RequestId"] = "transport-2",
                        ["RequestCause"] = JObject.FromObject(new ModelRequestCause(ModelRequestCauseKind.FormatRepair, "attempt-1", "duplicate model call id")) }),
                TrajectoryEvent(6, SessionEventTypes.LlmResponse, started.AddSeconds(5), "run-1", "turn-1", "transport-2",
                    new JObject
                    {
                        ["StepId"] = "logical-1",
                        ["ModelAttemptId"] = "attempt-2",
                        ["Resource"] = new JObject { ["uri"] = "rna://chat/trajectory-chat/artifact/html-1/revision/2", ["revision"] = "2" }
                    }),
                TrajectoryEvent(7, "model.response.accepted", started.AddSeconds(6), "run-1", "turn-1", "transport-2",
                    new JObject { ["Stage"] = "model.response.accepted", ["StepId"] = "logical-1", ["ModelAttemptId"] = "attempt-2", ["ResponseStatus"] = AgentResponseStatuses.InProgress }),
                TrajectoryEvent(8, SessionEventTypes.SessionCommit, started.AddSeconds(7), "run-1", "turn-1", null,
                    new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolCallRecorded,
                            ["Data"] = new JObject { ["Value"] = new JObject
                            {
                                ["Id"] = "accepted-message-1",
                                ["RunId"] = "run-1",
                                ["ToolCallId"] = "call-1",
                                ["ToolName"] = "html.source.write",
                                ["AcceptedCallOrigin"] = new JObject { ["StepId"] = "logical-1", ["ModelAttemptId"] = "attempt-2", ["CallIndex"] = 0 },
                                ["ToolCalls"] = new JArray(new JObject { ["Id"] = "call-1", ["Name"] = "html.source.write", ["Arguments"] = "{\"path\":\"index.html\",\"content\":\"<main>ok</main>\"}" })
                            } }
                        })
                    }),
                TrajectoryEvent(9, SessionEventTypes.SessionCommit, started.AddSeconds(8), "run-1", "turn-1", "logical-1",
                    new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolExecutionStarted,
                            ["Data"] = new JObject { ["Value"] = new JObject { ["Activity"] = new JObject
                            {
                                ["RunId"] = "run-1", ["StepId"] = "logical-1", ["ToolCallId"] = "call-1",
                                ["ToolId"] = "html.source.write", ["Status"] = "running"
                            } } }
                        })
                    }),
                TrajectoryEvent(10, "tool.execution.started", started.AddSeconds(9), "run-1", "turn-1", "logical-1",
                    new JObject { ["ToolCallId"] = "call-1", ["ToolId"] = "html.source.write", ["Status"] = "running", ["Boundary"] = "office_tool_executor" }),
                TrajectoryEvent(11, "domain.effect.prepared", started.AddSeconds(10), "run-1", "turn-1", "logical-1",
                    new JObject { ["ToolCallId"] = "call-1", ["MutationId"] = "mutation-1", ["JournalRunId"] = "journal-run-1", ["Status"] = "prepared" }),
                TrajectoryEvent(12, "domain.effect.dispatched", started.AddSeconds(11), "run-1", "turn-1", "logical-1",
                    new JObject { ["ToolCallId"] = "call-1", ["MutationId"] = "mutation-1", ["JournalRunId"] = "journal-run-1", ["Status"] = "dispatched" }),
                TrajectoryEvent(13, "domain.effect.verified", started.AddSeconds(12), "run-1", "turn-1", "logical-1",
                    new JObject { ["ToolCallId"] = "call-1", ["MutationId"] = "mutation-1", ["JournalRunId"] = "journal-run-1", ["Status"] = "committed" }),
                TrajectoryEvent(14, "tool.execution.completed", started.AddSeconds(13), "run-1", "turn-1", "logical-1",
                    new JObject { ["ToolCallId"] = "call-1", ["ToolId"] = "html.source.write", ["Status"] = "ok", ["Boundary"] = "office_tool_executor" }),
                TrajectoryEvent(15, SessionEventTypes.SessionCommit, started.AddSeconds(14), "run-1", "turn-1", "logical-1",
                    new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolExecutionFinished,
                            ["Data"] = new JObject { ["Value"] = new JObject { ["Activity"] = new JObject
                            {
                                ["RunId"] = "run-1", ["StepId"] = "logical-1", ["ToolCallId"] = "call-1",
                                ["ToolId"] = "html.source.write", ["Status"] = "completed", ["ExecutionStatus"] = "completed",
                                ["ArgumentsJson"] = "{\"path\":\"index.html\",\"content\":\"<main>ok</main>\"}",
                                ["Subtitle"] = "index.html", ["ResultMessage"] = "Workspace updated.", ["DataJson"] = "{\"changed\":true}",
                                ["ExecutionEvidence"] = new JObject { ["Dispatch"] = "MayHaveDispatched", ["Effect"] = "VerifiedChange" }
                            } } }
                        },
                        new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolResultRecorded,
                            ["Data"] = new JObject { ["Value"] = new JObject
                            {
                                ["ToolCallId"] = "call-1", ["ToolName"] = "html.source.write",
                                ["ToolResultProtocolVersion"] = ToolResultWire.CurrentVersion,
                                ["Content"] = ToolResultWire.Write("call-1", "html.source.write",
                                    TerminalToolResult.Ok("Workspace updated.", "{\"changed\":true}"))
                            } }
                        })
                    }),
                TrajectoryEvent(16, SessionEventTypes.TurnEnded, started.AddSeconds(15), "run-1", "turn-1", null,
                    new JObject { ["Status"] = "completed" }),
                TrajectoryEvent(17, "ui.projected", started.AddSeconds(16), "run-1", "turn-1", null,
                    new JObject { ["Boundary"] = "SendChatResponse" }),
                TrajectoryEvent(18, SessionEventTypes.TurnStarted, started.AddSeconds(17), "run-2", "turn-2", null,
                    new JObject { ["Status"] = "running" }),
                TrajectoryEvent(19, SessionEventTypes.LlmRequest, started.AddSeconds(18), "run-2", "turn-2", "transport-3",
                    new JObject { ["Stage"] = "model.request.prepared", ["StepId"] = "logical-2", ["ModelAttemptId"] = "attempt-3" }),
                TrajectoryEvent(20, SessionEventTypes.LlmResponse, started.AddSeconds(19), "run-2", "turn-2", "transport-3",
                    new JObject { ["StepId"] = "logical-2", ["ModelAttemptId"] = "attempt-3" }),
                TrajectoryEvent(21, SessionEventTypes.TurnEnded, started.AddSeconds(20), "run-2", "turn-2", null,
                    new JObject { ["Status"] = "failed" }),
                TrajectoryEvent(22, SessionEventTypes.TurnStarted, started.AddSeconds(21), "run-3", "turn-3", null,
                    new JObject { ["Status"] = "running" }),
                TrajectoryEvent(23, SessionEventTypes.SessionCommit, started.AddSeconds(22), "run-3", "turn-3", null,
                    new JObject
                    {
                        ["Operations"] = new JArray(new JObject
                        {
                            ["Type"] = SessionOperationTypes.ToolResultRecorded,
                            ["Data"] = new JObject { ["Value"] = new JObject
                            {
                                ["ToolCallId"] = "call-missing", ["ToolName"] = "excel.range.write",
                                ["AcceptedCallOrigin"] = new JObject { ["StepId"] = "logical-3", ["ModelAttemptId"] = "attempt-4", ["CallIndex"] = 0 }
                            } }
                        })
                    }),
                TrajectoryEvent(24, SessionEventTypes.TurnEnded, started.AddSeconds(23), "run-3", "turn-3", null,
                    new JObject { ["Status"] = "failed" })
            };
            events[5].Payload = new ChatBlobReference
            {
                Sha256 = new string('a', 64), ByteLength = 4096, ContentType = "application/json"
            };

            var query = new EventStreamTrajectoryQuery();
            var first = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal,
                RunId = "run-1",
                PageSize = 4
            });
            AssertEqual(1L, first.Rows.First().FirstSequence, "run causal rows are chronological");
            AssertTrue(first.HasMore, "run causal projection is bounded and paged");
            AssertContains(first.NextCursor, "view:run-causal:24:4", "run causal cursor pins the source snapshot");

            events.Add(TrajectoryEvent(25, "ui.projected", started.AddSeconds(24), "run-1", "turn-1", null,
                new JObject { ["Boundary"] = "late-ui-projection" }));
            events.Add(TrajectoryEvent(26, SessionEventTypes.SessionCommit, started.AddSeconds(25), "run-4", "turn-4", null,
                new JObject
                {
                    ["Operations"] = new JArray(new JObject
                    {
                        ["Type"] = SessionOperationTypes.MessageUpdated,
                        ["Data"] = new JObject { ["Value"] = new JObject
                        {
                            ["Id"] = "diagnostic-4", ["RunId"] = "run-4", ["Role"] = "assistant",
                            ["Activity"] = new JObject
                            {
                                ["Kind"] = "diagnostic", ["RunId"] = "run-4", ["Status"] = "failed",
                                ["ExecutionStatus"] = "interrupted",
                                ["ResultMessage"] = "Сохранённые результаты не повторялись автоматически."
                            }
                        } }
                    })
                }));
            events.Add(TrajectoryEvent(27, SessionEventTypes.SessionCommit, started.AddSeconds(26), "run-5", "turn-5", null,
                new JObject
                {
                    ["Operations"] = new JArray(new JObject
                    {
                        ["Type"] = SessionOperationTypes.AssistantMessageAppended,
                        ["Data"] = new JObject { ["Value"] = new JObject
                        {
                            ["Id"] = "diagnostic-5", ["RunId"] = "run-5", ["Role"] = "assistant",
                            ["Activity"] = new JObject
                            {
                                ["Kind"] = "diagnostic", ["RunId"] = "run-5", ["Status"] = "failed",
                                ["ExecutionStatus"] = "interrupted",
                                ["ResultMessage"] = "Run evidence could not be appended."
                            }
                        } }
                    })
                }));
            var remainder = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal,
                RunId = "run-1",
                Cursor = first.NextCursor,
                PageSize = 200
            });
            AssertTrue(remainder.Rows.All(item => item.LastSequence <= 24), "cursor excludes appends after its snapshot");
            AssertEqual(0, first.Rows.Select(item => item.Id).Intersect(remainder.Rows.Select(item => item.Id)).Count(),
                "run causal pagination does not duplicate rows");

            var run = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal,
                RunId = "run-1",
                PageSize = 200
            }).Rows;
            var rejected = run.Single(item => item.ModelAttemptId == "attempt-1" && item.Status == "rejected");
            var repeated = run.Single(item => item.ModelAttemptId == "attempt-2" && item.Kind == "model.request.prepared");
            var repeatedDto = TrajectoryViewRowDto.From(repeated);
            AssertEqual(ModelRequestCauseKind.FormatRepair, repeatedDto.RequestCause.Kind, "repeat cause reaches the existing typed journal contract");
            AssertEqual("attempt-1", repeatedDto.RequestCause.SourceModelAttemptId, "source attempt survives projection without adjacency guessing");
            AssertEqual("duplicate model call id", repeatedDto.RequestCause.Feedback, "diagnostics retain the parser feedback");
            var accepted = run.Single(item => item.Kind == SessionOperationTypes.ToolCallRecorded && item.ToolCallId == "call-1");
            AssertTrue(rejected.LastSequence < accepted.FirstSequence, "rejected repair attempt remains before accepted call mapping");
            AssertEqual("attempt-2", accepted.ModelAttemptId, "accepted call links the exact raw model attempt");
            AssertEqual("logical-1", accepted.StepId, "accepted call preserves logical step origin");
            AssertEqual(0, (int)accepted.Data["acceptedCallOrigin"]["CallIndex"], "accepted call preserves raw call position");
            AssertTrue((bool)accepted.Data["argumentsAvailable"], "accepted call points to persisted executor arguments");
            AssertEqual("<main>ok</main>", (string)accepted.Data["arguments"]["content"],
                "accepted call exposes exact executor arguments without opening raw storage JSON");
            AssertTrue(accepted.SourceEventSeqs.SequenceEqual(new long[] { 8 }), "accepted call retains exact source event");

            var finished = run.Single(item => item.Kind == SessionOperationTypes.ToolExecutionFinished);
            var displayRow = TrajectoryViewRowDto.From(finished);
            AssertEqual("Workspace updated.", displayRow.Summary, "cause/result is a typed field outside technical JSON");
            AssertEqual("index.html", displayRow.Target, "target is retained in diagnostic projection");
            AssertEqual(ToolEffectEvidence.VerifiedChange, displayRow.ExecutionEvidence.Effect, "typed effect matches exact source evidence");
            AssertEqual("Workspace updated.", (string)finished.Data["resultMessage"],
                "tool completion exposes the executor result message");
            AssertEqual(true, (bool)finished.Data["resultData"]["changed"],
                "tool completion exposes structured result data");
            AssertEqual("VerifiedChange", (string)finished.Data["executionEvidence"]["Effect"],
                "tool completion exposes exact effect evidence");
            var toolResult = run.Single(item => item.Kind == SessionOperationTypes.ToolResultRecorded);
            AssertEqual("ok", (string)toolResult.Data["toolResult"]["status"],
                "tool result wire is readable in the run journal projection");

            var raw = run.Single(item => item.ModelAttemptId == "attempt-2" && item.Kind == SessionEventTypes.LlmResponse);
            AssertEqual(new string('a', 64), (string)raw.Data["payload"]["sha256"], "raw response keeps lazy CAS metadata");
            AssertEqual("2", raw.ResourceRefs.Single().Revision, "run causal row keeps exact revision evidence");
            var effect = run.Single(item => item.Kind == "domain.effect.verified");
            AssertEqual("committed", effect.Status, "verified effect keeps domain assessment");
            AssertEqual("mutation-1", effect.MutationId, "effect links mutation journal identity");
            AssertEqual("journal-run-1", effect.JournalRunId, "effect keeps journal run distinct from execution run");
            AssertTrue(!run.Any(item => item.Kind == "diagnostic.evidence.missing"), "complete run has no invented gap");
            AssertEqual("projected", run.First(item => item.Kind == "ui.projected").Status,
                "UI projection is not promoted to delivered");

            var missingVerdict = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal, RunId = "run-2", PageSize = 200
            }).Rows.Single(item => item.Kind == "diagnostic.evidence.missing");
            AssertEqual("model.verdict", (string)missingVerdict.Data["expectedStage"], "terminal run exposes missing model verdict");
            AssertTrue(missingVerdict.SourceEventSeqs.SequenceEqual(new long[] { 19, 21 }), "gap links request and terminal evidence");

            var incompatibleRun = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal, RunId = "run-3", PageSize = 200
            }).Rows;
            var incompatibleResult = incompatibleRun.Single(item =>
                item.Kind == SessionOperationTypes.ToolResultRecorded);
            AssertEqual("incompatible", incompatibleResult.Status,
                "pre-R37 misclassified operation is not reinterpreted as current evidence");
            AssertEqual(true, (bool)incompatibleResult.Data["requiresReset"],
                "incompatible retained evidence explicitly requires reset");
            AssertTrue(!incompatibleRun.Any(item => item.Kind == "diagnostic.evidence.missing"),
                "incompatible result is not promoted to an accepted call with invented dispatch expectations");
            var incompatibleTools = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.ToolExecution, RunId = "run-3", PageSize = 200
            }).Rows;
            AssertEqual(0, incompatibleTools.Count,
                "pre-R37 operation grants neither accepted-call nor completed-result authority");

            var recoveredDiagnostic = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal, RunId = "run-4", PageSize = 200
            }).Rows.Single(item => item.Kind == SessionOperationTypes.MessageUpdated);
            AssertEqual("failed", recoveredDiagnostic.Status,
                "a retained recovery diagnostic remains visible when no kernel checkpoint exists");
            AssertEqual("Run diagnostic recorded", recoveredDiagnostic.Title,
                "the recovery diagnostic has a stable journal title");
            AssertEqual("interrupted", (string)recoveredDiagnostic.Data["executionStatus"],
                "the journal retains the exact interrupted status");
            AssertEqual("Сохранённые результаты не повторялись автоматически.", recoveredDiagnostic.Summary,
                "the journal retains the user-visible recovery reason");

            var kernelDiagnostic = query.QueryView(events, new TrajectoryViewQueryRequest
            {
                View = TrajectoryViews.RunCausal, RunId = "run-5", PageSize = 200
            }).Rows.Single(item => item.Kind == SessionOperationTypes.AssistantMessageAppended);
            AssertEqual("failed", kernelDiagnostic.Status,
                "kernel-backed recovery remains a problem row instead of a normal persisted answer");
            AssertEqual("Run diagnostic recorded", kernelDiagnostic.Title,
                "kernel-backed recovery uses the same stable journal title");
            AssertEqual("Run evidence could not be appended.", kernelDiagnostic.Summary,
                "the journal retains the exact technical recovery cause");

            var dto = TrajectoryViewRowDto.From(accepted);
            AssertEqual("attempt-2", dto.ModelAttemptId, "bridge DTO exposes attempt correlation");
            AssertEqual("call-1", dto.ToolCallId, "bridge DTO exposes tool correlation");
        }

        private static void AcceptedCallOperationIgnoresResultRole()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "accepted-call-operation", "Calls.xlsx", "Calls");
                session.LastRun = new ChatRunRecord { RunId = "run-roles", TurnId = "run-roles" };
                var summary = new RunSummary("run-roles", "run-roles", RunLifecycle.Running, new ToolCounts(), 1, 0, "", null, null);
                var roles = new[] { ToolResultRoles.User, ToolResultRoles.Developer, ToolResultRoles.Tool };
                foreach (var role in roles)
                {
                    var id = "call-" + role;
                    var call = new AgentToolCall
                    {
                        Id = id,
                        Name = "excel.read_range",
                        Arguments = new Dictionary<string, object> { ["range"] = "A1" }
                    };
                    var message = ConversationRunProjection.CreateToolCallMessage(call, "Read.",
                        "Read the requested range.", null, role,
                        new AcceptedToolCallOrigin("step-" + role, "attempt-" + role, 0));
                    message.RunId = "run-roles";
                    session.Messages.Add(message);
                    new ConversationRunCommit(session, new AgentRunEvent(AgentRunEventKind.ResponseAccepted, summary,
                        response: new AgentResponse(ConversationResponse.ExecuteAction, "Read the requested range.", "Read.",
                            new[] { PersistenceContext(summary.RunId, id).Call })), new[] { message }).Persist(store.CommitRun, session);
                }

                var callOperations = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                    .Where(item => item.Type == SessionEventTypes.SessionCommit)
                    .SelectMany(item => ((JArray)item.Data["Operations"]).OfType<JObject>())
                    .Where(operation => operation["Data"]?["Value"]?["AcceptedCallOrigin"] != null)
                    .ToList();
                AssertEqual(roles.Length, callOperations.Count, "every configured result role persists one accepted call");
                AssertTrue(callOperations.All(operation =>
                    (string)operation["Type"] == SessionOperationTypes.ToolCallRecorded),
                    "the accepted runtime fact owns operation classification for every role");

                foreach (var role in roles)
                {
                    var id = "call-" + role;
                    var result = AgentJsonProtocol.CreateToolResultMessage(
                        new ToolInvocation { ToolCallId = id, ToolId = "excel.read_range" },
                        TerminalToolResult.Ok("Read complete."), role);
                    result.RunId = "run-roles";
                    session.Messages.Add(result);
                    new ConversationRunCommit(session, new AgentRunEvent(AgentRunEventKind.ToolCompleted, summary,
                        execution: KernelRecord(PersistenceContext(summary.RunId, id))), new[] { result }).Persist(store.CommitRun, session);
                }
                var resultOperations = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                    .Where(item => item.Type == SessionEventTypes.SessionCommit)
                    .SelectMany(item => ((JArray)item.Data["Operations"]).OfType<JObject>())
                    .Where(operation => operation["Data"]?["Value"]?["AcceptedCallOrigin"] == null &&
                        roles.Any(role => (string)operation["Data"]?["Value"]?["ToolCallId"] == "call-" + role))
                    .ToList();
                AssertEqual(roles.Length, resultOperations.Count, "every configured result role persists one result");
                AssertTrue(resultOperations.All(operation =>
                    (string)operation["Type"] == SessionOperationTypes.ToolResultRecorded),
                    "result messages remain distinct from accepted calls");
            });
        }

        private static void RuntimeCommitsPreserveFinalResponseSemantics()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Workspace", "runtime-commits", "Workspace", "Runtime facts");
                session.LastRun = new ChatRunRecord { RunId = "run-explicit", TurnId = "turn-explicit" };
                store.Save(session);
                var summary = new RunSummary("run-explicit", "turn-explicit", RunLifecycle.Running,
                    new ToolCounts(), 1, 0, "", null, null);
                foreach (var index in Enumerable.Range(0, 3))
                {
                    var action = index == 2 ? ConversationResponse.FinishAction : ConversationResponse.ReflectionAction;
                    var reason = "Record the model's no-call decision.";
                    var decision = index == 2 ? null : "Consider the remaining work.";
                    var results = index == 2 ? new ConversationResultClaim[0] : null;
                    var outcome = index == 2 ? (ConversationOutcome?)ConversationOutcome.Completed : null;
                    var message = new ChatMessage { Role = "assistant", ProtocolMessage = true,
                        ResponseProtocolVersion = ConversationResponse.ProtocolVersion, RunId = summary.RunId,
                        Content = ModelProtocolWire.WriteAcceptedDecision(action, reason, action,
                            decision: decision, results: results, outcome: outcome) };
                    session.Messages.Add(message);
                    var fact = new AgentRunEvent(AgentRunEventKind.ResponseAccepted, summary,
                        response: new AgentResponse(action, reason, action,
                            decision: decision, results: results, outcome: outcome));
                    new ConversationRunCommit(session, fact, new[] { message }).Persist(store.CommitRun, session);
                }
                var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                var causal = new EventStreamTrajectoryQuery().QueryView(events, new TrajectoryViewQueryRequest
                { View = TrajectoryViews.RunCausal, RunId = summary.RunId, PageSize = 100 }).Rows;
                AssertEqual(3, causal.Count(row => row.Kind == SessionOperationTypes.AssistantMessageAppended),
                    "each terminal model response is recorded as an assistant response");
                AssertEqual(0, causal.Count(row => row.Kind == SessionOperationTypes.ToolResultRecorded),
                    "no phantom tool result is created by protocol message format");
                var reopened = new ChatStore(paths).Load(session.Id);
                AssertTrue(reopened.Messages.Select(message => message.Content).SequenceEqual(
                    session.Messages.Select(message => message.Content)), "runtime commits replay exact messages in order");
                var revision = session.Revision;
                var unlisted = new ChatMessage { Role = "assistant", Content = "not in commit" };
                session.Messages.Add(unlisted);
                try
                {
                    new ConversationRunCommit(session,
                        new AgentRunEvent(AgentRunEventKind.ModelStepStarted, summary), new ChatMessage[0]).Persist(store.CommitRun, session);
                    throw new Exception("An incomplete runtime commit was accepted.");
                }
                catch (InvalidOperationException) { }
                AssertEqual(revision, new ChatStore(paths).Load(session.Id).Revision,
                    "an omitted message fails before append");
            });
        }

        private static ToolExecutionContext PersistenceContext(string runId, string callId)
        {
            var policy = new ToolPolicySnapshot("excel.read_range", "fixture", new ToolPolicy(ToolEffect.Read,
                ToolVerification.None, false, false, new[] { "agent" }, 0));
            return new ToolExecutionContext(new ToolCall(callId, policy.ToolId, "{\"range\":\"A1\"}"),
                policy, runId, runId, "step-" + callId, DateTime.UtcNow, false, 1);
        }

        private static void MessageOperationsRecordStateTransitionsOnce()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "message-operation-transitions", "Calls.xlsx", "Calls");
                session.LastRun = new ChatRunRecord { RunId = "run-transition", TurnId = "run-transition" };
                var summary = new RunSummary("run-transition", "run-transition", RunLifecycle.Running, new ToolCounts(), 1, 0, "", null, null);
                var context = PersistenceContext(summary.RunId, "call-transition");
                var accepted = ConversationRunProjection.CreateToolCallMessage(
                    new AgentToolCall
                    {
                        Id = "call-transition",
                        Name = "excel.read_range",
                        Arguments = new Dictionary<string, object> { ["range"] = "A1" }
                    },
                    "Read.",
                    "Read the requested range.",
                    null,
                    ToolResultRoles.User,
                    new AcceptedToolCallOrigin("step-transition", "attempt-transition", 0));
                accepted.RunId = "run-transition";
                var activity = new ChatMessage
                {
                    Role = "assistant",
                    Content = "Running.",
                    RunId = "run-transition",
                    Activity = new ChatActivity
                    {
                        RunId = "run-transition",
                        ToolCallId = "call-transition",
                        ToolId = "excel.read_range",
                        Status = "running",
                        ExecutionStatus = "executing"
                    }
                };
                session.Messages.Add(accepted);
                new ConversationRunCommit(session, new AgentRunEvent(AgentRunEventKind.ResponseAccepted, summary,
                    response: new AgentResponse(ConversationResponse.ExecuteAction, "Read the requested range.",
                        "Read.", new[] { context.Call })), new[] { accepted }).Persist(store.CommitRun, session);
                session.Messages.Add(activity);
                new ConversationRunCommit(session, new AgentRunEvent(AgentRunEventKind.ToolStarted, summary,
                    toolContext: context), new ChatMessage[0], activity).Persist(store.CommitRun, session);

                accepted.Sequence = 1;
                activity.Activity.ResultMessage = "Still running.";
                store.Commit(session, new ConversationCommit(new[] { accepted, activity }));
                AssertTrue(store.HasOpenToolExecution(session, "run-transition"),
                    "a metadata update does not close the active execution");

                activity.Activity.Status = "completed";
                activity.Activity.ExecutionStatus = "completed";
                store.Commit(session, new ConversationCommit(new[] { activity }));
                AssertTrue(store.HasOpenToolExecution(session, "run-transition"),
                    "a terminal UI label cannot manufacture a runtime completion");
                new ConversationRunCommit(session, new AgentRunEvent(AgentRunEventKind.ToolCompleted, summary,
                    execution: KernelRecord(context)), new ChatMessage[0], activity).Persist(store.CommitRun, session);
                AssertTrue(!store.HasOpenToolExecution(session, "run-transition"),
                    "the terminal transition closes the active execution");

                activity.Activity.DataJson = "{\"rows\":1}";
                store.Commit(session, new ConversationCommit(new[] { activity }));
                AssertTrue(!store.HasOpenToolExecution(session, "run-transition"),
                    "post-terminal hydration does not create another execution boundary");

                var operations = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                    .Where(item => item.Type == SessionEventTypes.SessionCommit)
                    .SelectMany(item => ((JArray)item.Data["Operations"]).OfType<JObject>())
                    .ToList();
                var acceptedTypes = operations
                    .Where(operation => (string)operation["Data"]?["Value"]?["Id"] == accepted.Id)
                    .Select(operation => (string)operation["Type"])
                    .ToArray();
                var activityTypes = operations
                    .Where(operation => (string)operation["Data"]?["Value"]?["Id"] == activity.Id)
                    .Select(operation => (string)operation["Type"])
                    .ToArray();
                AssertTrue(acceptedTypes.SequenceEqual(new[]
                {
                    SessionOperationTypes.ToolCallRecorded,
                    SessionOperationTypes.MessageUpdated
                }), "accepted call is recorded once and later annotation is a message update");
                AssertTrue(activityTypes.SequenceEqual(new[]
                {
                    SessionOperationTypes.ToolExecutionStarted,
                    SessionOperationTypes.MessageUpdated,
                    SessionOperationTypes.MessageUpdated,
                    SessionOperationTypes.ToolExecutionFinished,
                    SessionOperationTypes.MessageUpdated
                }), "execution boundaries are emitted only for actual state transitions");
            });
        }

        private static void TrajectoryExportRedactsAndVerifiesBundle()
        {
            WithTempPaths(paths =>
            {
                const string credential = "TRAJECTORY_SECRET_91c8";
                const string visible = "TRAJECTORY_VISIBLE_5b42";
                const string payload = "TRAJECTORY_PAYLOAD_a0e7";
                var protector = new StorageProtector(
                    HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256,
                    "trajectory export key",
                    Enumerable.Range(61, 32).Select(value => (byte)value).ToArray());
                Func<StorageProtector> protection = () => protector;
                var store = new ChatStore(paths, protection);
                var session = store.Create("Word", "trajectory-export", "Export.docx", "Export");
                store.AppendTrace(session, SessionEventTypes.LlmRequest,
                    new { ApiKey = credential, SafeValue = visible },
                    payload, "application/json", "run-export", "turn-export", "step-export");
                var events = store.ReadCompleteEvents(session.Host, session.DocumentKey, session.Id);
                var exporter = new TrajectoryExportService(paths, protection, new EventStreamTrajectoryQuery());

                var metadata = exporter.Export(session.Host, session.DocumentKey, session.Id, events,
                    new TrajectoryExportRequest
                    {
                        EventTypes = new List<string> { SessionEventTypes.LlmRequest },
                        RedactionMode = TrajectoryExportRedactionModes.Metadata
                    });
                var metadataEvents = ZipEntryText(metadata.BundleBytes, "events.jsonl");
                AssertTrue(metadataEvents.IndexOf(credential, StringComparison.Ordinal) < 0, "metadata export removes credential");
                AssertTrue(metadataEvents.IndexOf(visible, StringComparison.Ordinal) < 0, "metadata export removes event data");
                AssertContains(metadataEvents, "\"redacted\":true", "metadata export marks redaction");
                AssertContains(ZipEntryText(metadata.BundleBytes, "checksums.sha256"), "manifest.json", "export checksums cover manifest");
                AssertTrue(!ZipEntryNames(metadata.BundleBytes).Any(name => name.StartsWith("cas/", StringComparison.Ordinal)),
                    "metadata export excludes CAS bodies");

                var secrets = exporter.Export(session.Host, session.DocumentKey, session.Id, events,
                    new TrajectoryExportRequest
                    {
                        EventTypes = new List<string> { SessionEventTypes.LlmRequest },
                        RedactionMode = TrajectoryExportRedactionModes.Secrets
                    });
                var secretEvents = ZipEntryText(secrets.BundleBytes, "events.jsonl");
                AssertTrue(secretEvents.IndexOf(credential, StringComparison.Ordinal) < 0, "credential field is redacted");
                AssertContains(secretEvents, visible, "non-credential event data remains in secrets mode");

                var full = exporter.Export(session.Host, session.DocumentKey, session.Id, events,
                    new TrajectoryExportRequest
                    {
                        EventTypes = new List<string> { SessionEventTypes.LlmRequest },
                        RedactionMode = TrajectoryExportRedactionModes.None,
                        IncludeCasPayloads = true
                    });
                var manifest = JObject.Parse(ZipEntryText(full.BundleBytes, "manifest.json"));
                var exportedPath = (string)manifest["references"][0]["exportPath"];
                AssertEqual(payload, ZipEntryText(full.BundleBytes, exportedPath), "full export decrypts and verifies CAS body");
                AssertContains(ZipEntryText(full.BundleBytes, "events.jsonl"), credential, "full export preserves event data");
                AssertEqual(64, full.BundleSha256.Length, "bundle has SHA-256");

                var derived = exporter.Export(session.Host, session.DocumentKey, session.Id, events,
                    new TrajectoryExportRequest { View = TrajectoryViews.RunCausal });
                AssertTrue(JArray.Parse(ZipEntryText(derived.BundleBytes, "views/run-causal.json")).Count > 0,
                    "bounded streamed row serialization preserves derived exports");
                RuntimeThrows<OperationCanceledException>(() => exporter.Export(session.Host, session.DocumentKey, session.Id, events,
                    new TrajectoryExportRequest(), new CancellationToken(true)));
                var oversized = new[] { new SessionEvent { SessionId = session.Id, Sequence = 1, Type = SessionEventTypes.LlmRequest,
                    Payload = new ChatBlobReference { Sha256 = new string('a', 64), ByteLength = 33L * 1024 * 1024 } } };
                AssertContains(RuntimeThrows<InvalidOperationException>(() => exporter.Export(session.Host, session.DocumentKey, session.Id, oversized,
                    new TrajectoryExportRequest { RedactionMode = TrajectoryExportRedactionModes.None, IncludeCasPayloads = true })).Message,
                    "remaining uncompressed budget", "an oversized reference is rejected before trying to hydrate its missing CAS body");

                File.AppendAllText(SessionEventFile(paths, session), "{\"incomplete\"");
                var incompleteRejected = false;
                try
                {
                    store.ReadCompleteEvents(session.Host, session.DocumentKey, session.Id);
                }
                catch (ChatConcurrencyException)
                {
                    incompleteRejected = true;
                }
                AssertTrue(incompleteRejected, "trajectory export source rejects incomplete tail");
            });
        }

        private static SessionEvent TrajectoryEvent(
            long sequence,
            string type,
            DateTime createdUtc,
            string runId,
            string turnId,
            string stepId,
            JToken data)
        {
            return new SessionEvent
            {
                SessionId = "trajectory-chat",
                Sequence = sequence,
                EventId = "derived-event-" + sequence.ToString(CultureInfo.InvariantCulture),
                Type = type,
                CreatedUtc = createdUtc,
                RunId = runId,
                TurnId = turnId,
                StepId = stepId,
                Data = data
            };
        }

        private static void SessionEventIntegrityRejectsTampering()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "integrity-doc", "Integrity.xlsx", "Original");
                var path = SessionEventFile(paths, session);
                var lines = File.ReadAllLines(path);
                var first = JObject.Parse(lines[0]);
                first["Data"]["Title"] = "Tampered";
                lines[0] = first.ToString(Newtonsoft.Json.Formatting.None);
                File.WriteAllLines(path, lines);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));

                var appendRejected = false;
                try
                {
                    store.AppendTrace(session, SessionEventTypes.AssistantChunk,
                        new { requestId = "tampered-prefix", chunkCount = 1 },
                        null, null, "run-tampered", "turn-tampered", "tampered-prefix");
                }
                catch (ChatConcurrencyException)
                {
                    appendRejected = true;
                }
                AssertTrue(appendRejected, "fast append falls back to full validation after an external file change");

                AssertTrue(store.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "hash mismatch rejects projection");
                AssertEqual(0, store.List(session.Host, session.DocumentKey, session.DocumentTitle).Count,
                    "corrupt stream is excluded from listing");
            });

            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "shape-doc", "Shape.xlsx", "Shape");
                var path = SessionEventFile(paths, session);
                var lines = File.ReadAllLines(path);
                var first = JObject.Parse(lines[0]);
                first["UnhashedExtension"] = "must-not-be-ignored";
                lines[0] = first.ToString(Newtonsoft.Json.Formatting.None);
                File.WriteAllLines(path, lines);

                AssertTrue(store.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "unknown unhashed event fields reject the stream");
            });

            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "blank-doc", "Blank.xlsx", "Blank");
                var path = SessionEventFile(paths, session);
                File.AppendAllText(path, "\n");
                AssertTrue(store.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "blank canonical JSONL records reject the stream");
            });
        }

        private static void PreCutoverSessionFormatsAreResetOnly()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "old-schema-doc", "Old.xlsx", "Old schema");
                var path = SessionEventFile(paths, session);
                var lines = File.ReadAllLines(path);
                var seed = JObject.Parse(lines[0]);
                seed["SchemaVersion"] = SessionEvent.CurrentSchemaVersion - 1;
                seed["Hash"] = ComputeUnkeyedEventHash(seed);
                lines[0] = seed.ToString(Newtonsoft.Json.Formatting.None);
                File.WriteAllLines(path, lines);

                var reader = new ChatStore(paths);
                AssertTrue(reader.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "pre-cutover schema is refused instead of migrated");
                AssertEqual(0, reader.List(session.Host, session.DocumentKey, session.DocumentTitle).Count,
                    "pre-cutover stream is skipped until Chats/Data is cleared");
            });

            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "old-format-doc", "OldFormat.xlsx", "Old format");
                var path = SessionEventFile(paths, session);
                var lines = File.ReadAllLines(path);
                var seed = JObject.Parse(lines[0]);
                seed["Data"]["FormatVersion"] = 5;
                seed["Hash"] = ComputeUnkeyedEventHash(seed);
                lines[0] = seed.ToString(Newtonsoft.Json.Formatting.None);
                File.WriteAllLines(path, lines);

                var reader = new ChatStore(paths);
                AssertTrue(reader.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "pre-cutover projection format is refused instead of normalized");
                AssertEqual(0, reader.List(session.Host, session.DocumentKey, session.DocumentTitle).Count,
                    "pre-cutover projection format is excluded from headers");
            });
        }

        private static void UnifiedHistoryRemainsReadOnly()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "prior-contract", "Old.xlsx", "Historical chat");
                var path = SessionEventFile(paths, session);
                var lines = File.ReadAllLines(path);
                var seed = JObject.Parse(lines[0]);
                seed["Data"]["FormatVersion"] = 6;
                seed["Data"]["Mode"] = "chat";
                seed["Data"]["LastRun"] = JObject.FromObject(new ChatRunRecord
                    { RunId = "prior-run", RuntimeId = "prior-runtime", Status = "running" });
                ((JObject)seed["Data"]).Remove("MutationPolicy");
                seed["Hash"] = ComputeUnkeyedEventHash(seed);
                lines[0] = seed.ToString(Newtonsoft.Json.Formatting.None);
                File.WriteAllLines(path, lines);
                var before = File.ReadAllBytes(path);
                var reader = new ChatStore(paths);
                var restored = reader.Load(session.Host, session.DocumentKey, session.Id);
                AssertTrue(restored != null && restored.FormatVersion == 6 && restored.Mode == "chat", "prior contract is readable without migration");
                AssertEqual(1, reader.List(session.Host, session.DocumentKey, session.DocumentTitle).Count, "prior header is discoverable");
                new RNAssistant.Office.Services.ChatSessionService(new FakeOfficeAdapter(), ConversationStore(reader))
                    .ReconcileInterruptedRuns("current-runtime");
                AssertEqual("running", reader.Load(session.Id).LastRun.Status, "startup does not rewrite prior run history");
                RuntimeThrows<InvalidOperationException>(() => RNAssistant.Core.Services.ConversationRunPolicy.ForSession(restored));
                AssertTrue(before.SequenceEqual(File.ReadAllBytes(path)), "read and refusal preserve original stream bytes");
            });
        }

        private static void SessionEventHmacRequiresMatchingKey()
        {
            WithTempPaths(paths =>
            {
                var salt = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
                var protector = new StorageProtector(
                    HistoryIntegrityModes.HmacSha256,
                    HistoryEncryptionModes.None,
                    "correct portable secret",
                    salt);
                var store = new ChatStore(paths, () => protector);
                var session = store.Create("Word", "hmac-doc", "Hmac.docx", "Signed history");
                session.Messages.Add(new ChatMessage { Role = "user", Content = "readable but signed" });
                store.Save(session);

                var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                AssertTrue(events.All(item => item.HashAlgorithm == HistoryIntegrityModes.HmacSha256),
                    "all events use HMAC");
                AssertTrue(events.All(item => item.ProtectionKeyId == protector.KeyId),
                    "all events identify the HMAC key");
                AssertContains(File.ReadAllText(SessionEventFile(paths, session)), "readable but signed",
                    "HMAC does not encrypt history");

                var wrong = new StorageProtector(
                    HistoryIntegrityModes.HmacSha256,
                    HistoryEncryptionModes.None,
                    "different portable secret",
                    salt);
                var wrongStore = new ChatStore(paths, () => wrong);
                AssertTrue(wrongStore.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "another HMAC key cannot validate history");
            });
        }

        private static void EncryptedHistoryProtectsEventsAndCas()
        {
            WithTempPaths(paths =>
            {
                const string titleMarker = "PRIVATE_TITLE_7f29";
                const string messageMarker = "PRIVATE_MESSAGE_58c1";
                const string artifactMarker = "PRIVATE_ARTIFACT_f04a";
                const string payloadMarker = "PRIVATE_MODEL_PAYLOAD_91de";
                var salt = Enumerable.Range(33, 32).Select(value => (byte)value).ToArray();
                var protector = new StorageProtector(
                    HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256,
                    "portable encrypted secret",
                    salt);
                var store = new ChatStore(paths, () => protector);
                var session = store.Create("Excel", "encrypted-doc", "Encrypted.xlsx", titleMarker);
                session.Messages.Add(new ChatMessage { Role = "user", Content = messageMarker });
                session.Artifacts.Add(new ChatArtifact
                {
                    Kind = ChatArtifactKinds.Markdown,
                    MimeType = "text/markdown",
                    InlineText = artifactMarker
                });
                store.Save(session);
                store.AppendTrace(
                    session,
                    SessionEventTypes.LlmRequest,
                    new { requestId = "encrypted-request", purpose = "agent" },
                    payloadMarker,
                    "application/json",
                    "encrypted-run",
                    "encrypted-turn",
                    "encrypted-request");

                var eventText = File.ReadAllText(SessionEventFile(paths, session));
                AssertContains(eventText, "EncryptedData", "encrypted event envelope");
                AssertTrue(eventText.IndexOf(titleMarker, StringComparison.Ordinal) < 0, "title is not plaintext");
                AssertTrue(eventText.IndexOf(messageMarker, StringComparison.Ordinal) < 0, "message is not plaintext");
                AssertTrue(eventText.IndexOf(artifactMarker, StringComparison.Ordinal) < 0, "artifact is not in event plaintext");
                AssertTrue(eventText.IndexOf(payloadMarker, StringComparison.Ordinal) < 0, "model payload is not in event plaintext");
                var projectionBytes = File.ReadAllBytes(SessionEventFile(paths, session) + ".projection.sqlite");
                AssertTrue(!ContainsBytes(projectionBytes, Encoding.UTF8.GetBytes(titleMarker)),
                    "SQLite projection does not expose the encrypted title");
                AssertTrue(!ContainsBytes(projectionBytes, Encoding.UTF8.GetBytes(messageMarker)),
                    "SQLite projection does not expose encrypted messages");
                foreach (var path in Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories))
                {
                    var raw = File.ReadAllBytes(path);
                    AssertTrue(StorageProtector.IsProtectedPayload(raw), "CAS blob uses protected envelope");
                    AssertTrue(!ContainsBytes(raw, Encoding.UTF8.GetBytes(artifactMarker)), "artifact CAS body is encrypted");
                    AssertTrue(!ContainsBytes(raw, Encoding.UTF8.GetBytes(payloadMarker)), "model CAS payload is encrypted");
                }

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual(titleMarker, loaded.Title, "encrypted title replays");
                AssertEqual(messageMarker, loaded.Messages.Single().Content, "encrypted message replays");
                AssertEqual(artifactMarker, loaded.Artifacts.Single().InlineText, "encrypted artifact hydrates");
                var trace = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                    .Single(item => item.Type == SessionEventTypes.LlmRequest);
                AssertEqual(payloadMarker, store.ReadEventPayload(trace), "encrypted model payload roundtrip");

                File.AppendAllText(SessionEventFile(paths, session), "{\"SchemaVersion\":");
                session.Title = titleMarker + "_UPDATED";
                store.Save(session);
                AssertTrue(File.ReadAllText(SessionEventFile(paths, session)).IndexOf(titleMarker, StringComparison.Ordinal) < 0,
                    "encrypted tail recovery does not leak hydrated data");
                AssertEqual(titleMarker + "_UPDATED", store.Load(session.Host, session.DocumentKey, session.Id).Title,
                    "encrypted tail recovery replays");

                var wrong = new StorageProtector(
                    HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256,
                    "wrong encrypted secret",
                    salt);
                AssertTrue(new ChatStore(paths, () => wrong).Load(session.Host, session.DocumentKey, session.Id) == null,
                    "wrong encryption key cannot project history");

                var lines = File.ReadAllLines(SessionEventFile(paths, session));
                var rewritten = JObject.Parse(lines[0]);
                rewritten["Type"] = SessionEventTypes.SessionForked;
                rewritten["Hash"] = ComputeUnkeyedEventHash(rewritten);
                lines[0] = rewritten.ToString(Newtonsoft.Json.Formatting.None);
                File.WriteAllLines(SessionEventFile(paths, session), lines);
                AssertTrue(store.Load(session.Host, session.DocumentKey, session.Id) == null,
                    "encryption authenticates event metadata even after SHA is recomputed");
            });
        }

        private static void StorageProtectionHandlesBlockBoundaries()
        {
            var protector = new StorageProtector(
                HistoryIntegrityModes.Sha256,
                HistoryEncryptionModes.Aes256CbcHmacSha256,
                "low-copy protection secret",
                Enumerable.Range(121, 32).Select(value => (byte)value).ToArray());
            foreach (var length in new[] { 0, 1, 15, 16, 17, 31, 32, 33, 1024 * 1024 + 3 })
            {
                var plaintext = Enumerable.Range(0, length).Select(value => (byte)(value % 251)).ToArray();
                var stored = protector.Protect(plaintext, "block-boundary");
                AssertEqual(protector.StoredByteLength(plaintext.LongLength), stored.LongLength,
                    "protected envelope length is exact at plaintext size " + length);
                AssertTrue(plaintext.SequenceEqual(protector.Unprotect(stored, "block-boundary")),
                    "protected payload roundtrips at plaintext size " + length);

                byte[] streamed;
                using (var input = new MemoryStream(plaintext, false))
                using (var output = new MemoryStream())
                {
                    protector.ProtectStream(input, output, "block-boundary");
                    streamed = output.ToArray();
                }
                AssertEqual(protector.StoredByteLength(plaintext.LongLength), streamed.LongLength,
                    "streamed protected envelope length is exact at plaintext size " + length);
                AssertTrue(plaintext.SequenceEqual(protector.Unprotect(streamed, "block-boundary")),
                    "byte-array reader accepts streamed ciphertext at plaintext size " + length);
                using (var input = new MemoryStream(stored, false))
                using (var output = new MemoryStream())
                {
                    protector.UnprotectToStream(input, output, "block-boundary");
                    AssertTrue(plaintext.SequenceEqual(output.ToArray()),
                        "stream reader accepts byte-array ciphertext at plaintext size " + length);
                }
            }

            var tampered = protector.Protect(Encoding.UTF8.GetBytes("authenticated"), "tamper-test");
            tampered[tampered.Length - 1] ^= 0x01;
            try
            {
                protector.Unprotect(tampered, "tamper-test");
                throw new InvalidOperationException("tampered protected payload was accepted");
            }
            catch (CryptographicException)
            {
            }
        }

        private static string ComputeUnkeyedEventHash(JObject record)
        {
            var canonical = new JObject
            {
                ["SchemaVersion"] = record["SchemaVersion"],
                ["SessionId"] = record["SessionId"],
                ["Sequence"] = record["Sequence"],
                ["EventId"] = record["EventId"],
                ["CreatedUtc"] = record["CreatedUtc"].Value<DateTime>().ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                ["Type"] = record["Type"],
                ["RunId"] = record["RunId"] == null ? JValue.CreateNull() : record["RunId"].DeepClone(),
                ["TurnId"] = record["TurnId"] == null ? JValue.CreateNull() : record["TurnId"].DeepClone(),
                ["StepId"] = record["StepId"] == null ? JValue.CreateNull() : record["StepId"].DeepClone(),
                ["PreviousHash"] = record["PreviousHash"] == null ? JValue.CreateNull() : record["PreviousHash"].DeepClone(),
                ["HashAlgorithm"] = record["HashAlgorithm"],
                ["ProtectionKeyId"] = record["ProtectionKeyId"] == null ? JValue.CreateNull() : record["ProtectionKeyId"].DeepClone(),
                ["Data"] = record["Data"] == null ? JValue.CreateNull() : record["Data"].DeepClone(),
                ["EncryptedData"] = record["EncryptedData"] == null ? JValue.CreateNull() : record["EncryptedData"].DeepClone(),
                ["Payload"] = record["Payload"] == null ? JValue.CreateNull() : record["Payload"].DeepClone()
            };
            using (var sha = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(canonical.ToString(Newtonsoft.Json.Formatting.None));
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static bool ContainsBytes(byte[] source, byte[] value)
        {
            if (source == null || value == null || value.Length == 0 || source.Length < value.Length) return false;
            for (var offset = 0; offset <= source.Length - value.Length; offset++)
            {
                var matches = true;
                for (var index = 0; index < value.Length; index++)
                {
                    if (source[offset + index] == value[index]) continue;
                    matches = false;
                    break;
                }
                if (matches) return true;
            }
            return false;
        }

        private static void SessionForkLineageIsCanonical()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var parent = store.Create("Word", "fork-doc", "Fork.docx", "Parent");
                parent.Messages.Add(new ChatMessage { Role = "user", Content = "fork boundary" });
                store.Save(parent);
                var fork = store.CreateTransient(parent.Host, parent.DocumentKey, parent.DocumentTitle, "Fork");
                fork.ParentSessionId = parent.Id;
                fork.ParentSessionRevision = parent.Revision;
                fork.ForkedThroughMessageId = parent.Messages.Single().Id;
                store.Save(fork);

                var first = store.ReadEvents(fork.Host, fork.DocumentKey, fork.Id).Single();
                AssertEqual(SessionEventTypes.SessionForked, first.Type, "fork uses a distinct seed event");
                var loaded = store.Load(fork.Id);
                AssertEqual(parent.Id, loaded.ParentSessionId, "parent id replays");
                AssertEqual(parent.Revision, loaded.ParentSessionRevision.Value, "parent revision replays");
                AssertEqual(parent.Messages.Single().Id, loaded.ForkedThroughMessageId, "fork message boundary replays");
            });
        }

        private static void DeletesDocumentEventLogs()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                store.Create("Excel", "delete-doc", "Delete.xlsx", "First");
                store.Create("Excel", "delete-doc", "Delete.xlsx", "Second");
                store.Create("Excel", "keep-doc", "Keep.xlsx", "Keep");

                AssertTrue(store.DeleteDocument("Excel", "delete-doc"), "document event directory deleted");
                AssertEqual(0, store.List("Excel", "delete-doc", "Delete.xlsx").Count, "deleted projections absent");
                AssertEqual(1, store.List("Excel", "keep-doc", "Keep.xlsx").Count, "other stream preserved");
            });
        }

        private static void ArtifactBodiesUseContentAddressing()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var timestamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                var first = store.Create("Word", "cas-1", "One.docx", "One");
                first.HtmlWorkspace.ActiveFileId = "index";
                first.HtmlWorkspace.Files.Add(new HtmlWorkspaceFile
                {
                    Id = "index", Path = "index.html", Kind = "html", Content = "unique-cas-body",
                    CreatedUtc = timestamp, UpdatedUtc = timestamp
                });
                HtmlWorkspaceArtifactService.CaptureCurrent(first, "HTML workspace");
                store.Save(first);
                var firstArtifact = first.Artifacts.Single(item => item.Id == first.ActiveHtmlArtifactId);

                var second = store.Create("Word", "cas-2", "Two.docx", "Two");
                second.HtmlWorkspace.ActiveFileId = "index";
                second.HtmlWorkspace.Files.Add(new HtmlWorkspaceFile
                {
                    Id = "index", Path = "index.html", Kind = "html", Content = "unique-cas-body",
                    CreatedUtc = timestamp, UpdatedUtc = timestamp
                });
                HtmlWorkspaceArtifactService.CaptureCurrent(second, "HTML workspace");
                store.Save(second);
                var secondArtifact = second.Artifacts.Single(item => item.Id == second.ActiveHtmlArtifactId);

                AssertEqual(firstArtifact.ContentSha256, secondArtifact.ContentSha256, "same content has same hash");
                AssertEqual(1, Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Length,
                    "content is stored once");
                AssertTrue(!File.ReadAllText(SessionEventFile(paths, first)).Contains("unique-cas-body"),
                    "artifact body is not duplicated into event log");
                AssertEqual("unique-cas-body",
                    store.Load(first.Host, first.DocumentKey, first.Id).HtmlWorkspace.Files.Single().Content,
                    "active workspace projects from CAS artifact");
            });
        }

        private static void UnchangedArtifactsSkipCasExternalization()
        {
            WithTempPaths(paths =>
            {
                const string original = "{\"goal\":\"reuse known artifact body\"}";
                const string changed = "{\"goal\":\"changed artifact body\"}";
                var store = new ChatStore(paths);
                var session = store.Create("Word", "cas-fast-skip", "CAS.docx", "CAS skip");
                var artifact = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.PlanDocument,
                    MimeType = "application/json",
                    InlineText = original
                };
                session.Artifacts.Add(artifact);
                session.ActivePlanDocumentArtifactId = artifact.Id;
                store.Save(session);
                AssertEqual(1L, store.ArtifactCasExternalizationCount, "new body enters CAS once");

                session.Title = "Metadata only";
                store.Save(session);
                AssertEqual(1L, store.ArtifactCasExternalizationCount,
                    "metadata-only save skips unchanged trusted artifact text");

                artifact.InlineText = new string(original.ToCharArray());
                store.Save(session);
                AssertEqual(1L, store.ArtifactCasExternalizationCount,
                    "equal text remains reusable even when its string instance changes");

                artifact.InlineText = changed;
                store.Save(session);
                AssertEqual(2L, store.ArtifactCasExternalizationCount, "changed text is externalized");
                var blobPath = Path.Combine(paths.ChatBlobDirectory,
                    artifact.ContentSha256.Substring(0, 2), artifact.ContentSha256 + ".blob");
                File.Delete(blobPath);
                store.Save(session);
                AssertEqual(3L, store.ArtifactCasExternalizationCount, "missing known blob falls back to StoreText");
                AssertTrue(File.Exists(blobPath), "fallback restores the missing CAS body");

                var reloadedStore = new ChatStore(paths);
                var loaded = reloadedStore.Load(session.Id);
                AssertEqual(changed, loaded.Artifacts.Single(item => item.Id == artifact.Id).InlineText,
                    "load verifies and remembers the trusted body");
                loaded.Title = "Loaded metadata only";
                reloadedStore.Save(loaded);
                AssertEqual(0L, reloadedStore.ArtifactCasExternalizationCount,
                    "verified loaded body also takes the fast skip path");
            });
        }

        private static void SuppliedArtifactTextPreservesRetainedCorruption()
        {
            foreach (var encrypted in new[] { false, true })
            foreach (var compressed in new[] { false, true })
            WithTempPaths(paths =>
            {
                var protector = encrypted ? new StorageProtector(HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256, "CAS repair fixture",
                    Enumerable.Range(1, 32).Select(value => (byte)value).ToArray()) : StorageProtector.None;
                Func<StorageProtector> protection = () => protector;
                var body = compressed ? new string('ж', 32000) : "Exact supplied source";
                var store = new ChatStore(paths, protection);
                var session = store.Create("Word", "cas-repair", "Repair.docx", "Repair");
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Markdown,
                    MimeType = "text/markdown", InlineText = body };
                session.Artifacts.Add(artifact);
                store.Save(session);
                var hash = artifact.ContentSha256;
                var blobPath = Path.Combine(paths.ChatBlobDirectory, hash.Substring(0, 2), hash + ".blob");
                var stored = File.ReadAllBytes(blobPath);
                stored[stored.Length - 1] ^= 1;
                File.WriteAllBytes(blobPath, stored);

                var reopenedStore = new ChatStore(paths, protection);
                var reopened = reopenedStore.Load(session.Id);
                var damaged = reopened.Artifacts.Single();
                AssertTrue(damaged.InlineText == null, "corrupt bytes are not hydrated");
                damaged.InlineText = body;
                var rejected = false;
                try { reopenedStore.Save(reopened); }
                catch (IOException) { rejected = true; }
                AssertTrue(rejected, "corrupt immutable CAS must reject publication");
                AssertTrue(stored.SequenceEqual(File.ReadAllBytes(blobPath)), "supplied text cannot overwrite retained corruption");
                AssertTrue(new ChatStore(paths, protection).Load(session.Id).Artifacts.Single().InlineText == null,
                    "failed publication never reports a repaired body");
                AssertEqual(1, Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Length,
                    "rejection creates no parallel body or format");
            });
        }

        private static void CasPublicationIsCreateOnly()
        {
            var salt = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
            var protectedA = new StorageProtector(HistoryIntegrityModes.Sha256,
                HistoryEncryptionModes.Aes256CbcHmacSha256, "cas-a", salt);
            var protectedB = new StorageProtector(HistoryIntegrityModes.Sha256,
                HistoryEncryptionModes.Aes256CbcHmacSha256, "cas-b", salt);
            var bytes = Encoding.UTF8.GetBytes(new string('ж', 8192));
            foreach (var file in new[] { false, true })
            foreach (var mismatch in new[] { "hash", "format", "key", "plaintext", "encrypted" })
            WithTempPaths(paths =>
            {
                var originalProtection = mismatch == "encrypted" ? StorageProtector.None : protectedA;
                var first = new ChatBlobStore(paths, () => originalProtection);
                var reference = first.StoreBytes(bytes, "text/plain");
                var blob = Path.Combine(paths.ChatBlobDirectory, reference.Sha256.Substring(0, 2), reference.Sha256 + ".blob");
                var original = File.ReadAllBytes(blob);
                if (mismatch == "hash") original[original.Length - 1] ^= 1;
                if (mismatch == "format") original = Encoding.UTF8.GetBytes("RNA-CAS-unknown-format");
                File.WriteAllBytes(blob, original);
                var writer = new ChatBlobStore(paths, () => mismatch == "key" ? protectedB :
                    mismatch == "plaintext" ? StorageProtector.None : protectedA);
                var source = Path.Combine(paths.Root, "source.txt"); File.WriteAllBytes(source, bytes);
                var rejected = false;
                try { if (file) writer.StoreFile(source, "text/plain"); else writer.StoreBytes(bytes, "text/plain"); }
                catch (IOException) { rejected = true; }
                AssertTrue(rejected, "mismatch rejected: file=" + file + ", " + mismatch);
                AssertTrue(original.SequenceEqual(File.ReadAllBytes(blob)), "existing bytes preserved: " + mismatch);
                AssertEqual(0, Directory.GetFiles(paths.ChatBlobDirectory, "*.tmp", SearchOption.AllDirectories).Length,
                    "temporary publication files cleaned");
            });

            foreach (var file in new[] { false, true })
            foreach (var sameProtection in new[] { false, true })
            for (var repetition = 0; repetition < 8; repetition++)
            WithTempPaths(paths =>
            {
                var source = Path.Combine(paths.Root, "source.txt"); File.WriteAllBytes(source, bytes);
                var writers = new[] { new ChatBlobStore(paths, () => protectedA),
                    new ChatBlobStore(paths, () => sameProtection ? protectedA : protectedB) };
                var published = new byte[2][];
                using (var barrier = new Barrier(2))
                {
                    var tasks = writers.Select((writer, index) => Task.Run(() =>
                    {
                        barrier.SignalAndWait();
                        try
                        {
                            var reference = file ? writer.StoreFile(source, "text/plain") : writer.StoreBytes(bytes, "text/plain");
                            var blob = Path.Combine(paths.ChatBlobDirectory, reference.Sha256.Substring(0, 2), reference.Sha256 + ".blob");
                            published[index] = File.ReadAllBytes(blob);
                            var reopened = writer.ReadBytes(reference);
                            AssertTrue(reopened != null && bytes.SequenceEqual(reopened), "race winner verifies exact body");
                            return reference;
                        }
                        catch (IOException) { return null; }
                    })).ToArray();
                    Task.WaitAll(tasks);
                    AssertEqual(sameProtection ? 2 : 1, tasks.Count(task => task.Result != null), "compatible reuse or one incompatible winner");
                    var retained = File.ReadAllBytes(Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Single());
                    foreach (var winner in published.Where(value => value != null))
                        AssertTrue(winner.SequenceEqual(retained), "race loser cannot replace the published bytes");
                }
            });
        }

        private static void CasDefaultsRequireRootProtection()
        {
            WithTempPaths(paths =>
            {
                // Reopening a configured root after loss of its protected key.
                new JsonFileStore().Save(paths.SettingsFile, new AppSettings { HistoryEncryptionMode = HistoryEncryptionModes.Aes256CbcHmacSha256 });
                foreach (var publish in new Action[] {
                    () => new ChatBlobStore(paths).StoreText("must not become plaintext", "text/plain"),
                    () => new ChatStore(paths).Create("Word", "protected-root", "Protected.docx", "Protected") })
                {
                    var rejected = false;
                    try { publish(); } catch (InvalidOperationException) { rejected = true; }
                    AssertTrue(rejected, "default owner cannot silently bypass configured protection without its key");
                }
                AssertEqual(0, Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Length,
                    "missing key creates no plaintext CAS");
            });
        }

        private static void OriginalPublicationRejectsCorruptParts()
        {
            foreach (var corruptExtraction in new[] { false, true })
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "cas-original", "Original.docx", "Original");
                session.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                var payloads = new ChatBlobStore(paths);
                var raw = payloads.StoreText("Original bytes", "text/plain");
                var extracted = payloads.StoreText("Extracted text", "text/plain");
                var original = new ChatAttachment { FileName = "original.txt", Kind = "text", ContentType = "text/plain",
                    ContentSha256 = raw.Sha256, ContentByteLength = raw.ByteLength,
                    ExtractedTextSha256 = extracted.Sha256, ExtractedTextByteLength = extracted.ByteLength };
                var artifact = new ChatArtifact { Id = "attachment_" + original.Id, Kind = ChatArtifactKinds.Attachment,
                    DocumentAuthorityId = session.DocumentAuthorityId, Revision = 1,
                    MimeType = original.ContentType, ContentSha256 = raw.Sha256, ContentByteLength = raw.ByteLength };
                var reference = ChatResourceUri.CreateArtifactRevision(session, artifact);
                var damaged = corruptExtraction ? extracted : raw;
                var blobPath = Path.Combine(paths.ChatBlobDirectory, damaged.Sha256.Substring(0, 2), damaged.Sha256 + ".blob");
                var bytes = File.ReadAllBytes(blobPath);
                bytes[bytes.Length - 1] ^= 1;
                File.WriteAllBytes(blobPath, bytes);
                var authority = new ResourceAuthorityStore(paths);
                var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId));
                var generation = authority.Capture(scope).Generation;
                var rejected = false;
                try { store.DocumentArtifacts.PublishOriginal(session, artifact, original); }
                catch (InvalidDataException) { rejected = true; }
                AssertTrue(rejected, "corrupt original/extraction is rejected before publication");
                AssertEqual(generation, authority.Capture(scope).Generation, "rejected publication preserves heads");
                AssertTrue(authority.GetRevision(scope, reference) == null, "rejected publication registers no revision");
                AssertTrue(bytes.SequenceEqual(File.ReadAllBytes(blobPath)), "reference-only publication cannot repair unknown bytes");

                var repairRejected = false;
                try { payloads.StoreText(corruptExtraction ? "Extracted text" : "Original bytes", "text/plain"); }
                catch (IOException) { repairRejected = true; }
                AssertTrue(repairRejected, "supplying known bytes does not authorize an implicit CAS overwrite");
                AssertTrue(bytes.SequenceEqual(File.ReadAllBytes(blobPath)), "failed repair preserves retained bytes");
                AssertTrue(authority.GetRevision(scope, reference) == null, "failed repair cannot publish the artifact");
            });
        }

        private static void CasCompressionIsTransparent()
        {
            var body = "{\"value\":\"" + new string('ж', 32 * 1024) + "\"}";
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "cas-compression", "Compression.docx", "Compression");
                var artifact = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.Markdown,
                    MimeType = "application/json",
                    InlineText = body
                };
                session.Artifacts.Add(artifact);
                store.Save(session);

                var blobPath = Path.Combine(paths.ChatBlobDirectory,
                    artifact.ContentSha256.Substring(0, 2), artifact.ContentSha256 + ".blob");
                var stored = File.ReadAllBytes(blobPath);
                AssertEqual("RNACAS01", Encoding.ASCII.GetString(stored, 0, 8),
                    "compressible plaintext CAS uses the versioned envelope");
                AssertTrue(stored.LongLength < artifact.ContentByteLength.Value / 4,
                    "repetitive JSON consumes substantially fewer stored bytes");
                AssertEqual(body, store.Load(session.Id).Artifacts.Single().InlineText,
                    "compressed plaintext artifact roundtrips exactly");

                session.Title = "Metadata only";
                store.Save(session);
                AssertEqual(1L, store.ArtifactCasExternalizationCount,
                    "compressed blob header preserves the unchanged-artifact fast skip");
                var health = CasService(paths, store, new VbaJournalStore(paths), () => StorageProtector.None).Audit();
                AssertEqual(0, health.CorruptBlobCount, "CAS audit verifies compressed plaintext");

                stored[stored.Length - 1] ^= 0x01;
                File.WriteAllBytes(blobPath, stored);
                AssertTrue(store.Load(session.Id).Artifacts.Single().InlineText == null,
                    "corrupt compressed content is never hydrated");
                health = CasService(paths, store, new VbaJournalStore(paths), () => StorageProtector.None).Audit();
                AssertEqual(1, health.CorruptBlobCount, "CAS audit detects compressed payload corruption");
            });

            WithTempPaths(paths =>
            {
                var protector = new StorageProtector(
                    HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256,
                    "compressed CAS secret",
                    Enumerable.Range(91, 32).Select(value => (byte)value).ToArray());
                Func<StorageProtector> protection = () => protector;
                var store = new ChatStore(paths, protection);
                var session = store.Create("Excel", "cas-compression-protected", "Compression.xlsx", "Compression");
                var artifact = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.Markdown,
                    MimeType = "application/json",
                    InlineText = body
                };
                session.Artifacts.Add(artifact);
                store.Save(session);

                var blobPath = Path.Combine(paths.ChatBlobDirectory,
                    artifact.ContentSha256.Substring(0, 2), artifact.ContentSha256 + ".blob");
                var stored = File.ReadAllBytes(blobPath);
                AssertTrue(StorageProtector.IsProtectedPayload(stored),
                    "compression envelope is encrypted inside the authenticated CAS payload");
                AssertTrue(stored.LongLength < artifact.ContentByteLength.Value / 4,
                    "compression remains effective with history encryption enabled");
                AssertEqual(body, store.Load(session.Id).Artifacts.Single().InlineText,
                    "compressed encrypted artifact roundtrips exactly");

                session.Title = "Protected metadata only";
                store.Save(session);
                AssertEqual(1L, store.ArtifactCasExternalizationCount,
                    "encrypted compressed blob keeps the trusted-reference fast skip");
                var health = CasService(
                    paths,
                    store,
                    new VbaJournalStore(paths, protection),
                    protection).Audit();
                AssertEqual(0, health.CorruptBlobCount, "CAS audit verifies compressed ciphertext");
            });
        }

        private static void FileCasStreamsHashCompressionAndEncryption()
        {
            WithTempPaths(paths =>
            {
                var incompressible = new byte[2 * 1024 * 1024];
                new Random(7).NextBytes(incompressible);
                var blobs = new ChatBlobStore(paths);
                AssertRepeatedCasVerification(blobs, blobs.StoreBytes(incompressible, "application/octet-stream"));
            });
            var bytes = Encoding.UTF8.GetBytes("{\"rows\":\"" + new string('ж', 256 * 1024) + "\"}");
            WithTempPaths(paths =>
            {
                var sourcePath = Path.Combine(paths.Root, "stream-source.json");
                File.WriteAllBytes(sourcePath, bytes);
                var blobs = new ChatBlobStore(paths);
                var reference = blobs.StoreFile(sourcePath, "application/json");
                var blobPath = blobs.PathFor(reference.Sha256);

                AssertEqual((long)bytes.Length, reference.ByteLength, "streamed file reference keeps plaintext length");
                AssertTrue(blobs.HasVerifiedReference(reference), "streaming verifier accepts streamed plaintext CAS");
                AssertRepeatedCasVerification(blobs, reference);
                AssertTrue(bytes.SequenceEqual(blobs.ReadBytes(reference)),
                    "byte-array reader accepts streamed compressed CAS");
                AssertEqual("RNACAS01", Encoding.ASCII.GetString(File.ReadAllBytes(blobPath), 0, 8),
                    "streamed compressible file uses the existing CAS envelope");
                var arrayReference = blobs.StoreBytes(bytes, "application/json");
                AssertEqual(reference.Sha256, arrayReference.Sha256,
                    "streamed and byte-array writers retain identical CAS identity");
                AssertEqual(0, Directory.GetFiles(paths.Root, "*.tmp", SearchOption.AllDirectories).Length,
                    "streaming plaintext write leaves no temporary files");
            });

            WithTempPaths(paths =>
            {
                var protector = new StorageProtector(
                    HistoryIntegrityModes.Sha256,
                    HistoryEncryptionModes.Aes256CbcHmacSha256,
                    "streaming CAS secret",
                    Enumerable.Range(121, 32).Select(value => (byte)value).ToArray());
                Func<StorageProtector> protection = () => protector;
                var sourcePath = Path.Combine(paths.Root, "stream-protected.json");
                File.WriteAllBytes(sourcePath, bytes);
                var blobs = new ChatBlobStore(paths, protection);
                var reference = blobs.StoreFile(sourcePath, "application/json");
                var blobPath = blobs.PathFor(reference.Sha256);
                var stored = File.ReadAllBytes(blobPath);

                AssertTrue(StorageProtector.IsProtectedPayload(stored),
                    "streamed file uses the existing authenticated encryption envelope");
                AssertTrue(blobs.HasVerifiedReference(reference),
                    "streaming verifier authenticates and hashes streamed ciphertext");
                AssertRepeatedCasVerification(blobs, reference);
                var originalProtector = protector;
                protector = new StorageProtector(HistoryIntegrityModes.Sha256, HistoryEncryptionModes.Aes256CbcHmacSha256,
                    "different CAS secret", Enumerable.Range(121, 32).Select(value => (byte)value).ToArray());
                AssertTrue(!blobs.HasVerifiedReference(new ChatBlobReference { Sha256 = reference.Sha256,
                    ByteLength = reference.ByteLength }), "cached encoding never authenticates under a different protection key");
                protector = originalProtector;
                AssertTrue(blobs.HasVerifiedReference(reference), "the original key still verifies the exact source");
                AssertTrue(bytes.SequenceEqual(blobs.ReadBytes(reference)),
                    "byte-array reader decrypts streamed file ciphertext");

                var arrayBytes = Encoding.UTF8.GetBytes("array-to-stream-verifier");
                var arrayReference = blobs.StoreBytes(arrayBytes, "text/plain");
                AssertTrue(blobs.HasVerifiedReference(arrayReference),
                    "streaming verifier accepts byte-array writer ciphertext");

                stored[stored.Length - 1] ^= 0x01;
                File.WriteAllBytes(blobPath, stored);
                AssertTrue(!blobs.HasVerifiedReference(reference),
                    "streaming verifier rejects an invalid authentication tag");
                AssertEqual(0, Directory.GetFiles(paths.Root, "*.tmp", SearchOption.AllDirectories).Length,
                    "streaming encrypted verification leaves no plaintext temporary files");
            });
        }

        private static void AssertRepeatedCasVerification(ChatBlobStore blobs, ChatBlobReference reference)
        {
            var path = blobs.PathFor(reference.Sha256);
            var stored = File.ReadAllBytes(path);
            var timestamp = File.GetLastWriteTimeUtc(path);
            AssertTrue(blobs.HasVerifiedReference(reference) && blobs.HasVerifiedReference(reference),
                "repeated checks retain exact source verification");
            var corrupt = stored.ToArray();
            corrupt[corrupt.Length / 2] ^= 1;
            File.WriteAllBytes(path, corrupt);
            File.SetLastWriteTimeUtc(path, timestamp);
            AssertTrue(!blobs.HasVerifiedReference(reference),
                "same-length corruption with preserved timestamp cannot reuse prior verification");
            File.WriteAllBytes(path, stored);
            AssertTrue(blobs.HasVerifiedReference(reference), "restoring the exact encoding restores availability");
            AssertTrue(!blobs.HasVerifiedReference(new ChatBlobReference { Sha256 = reference.Sha256,
                ByteLength = reference.ByteLength + 1, Encryption = reference.Encryption, ProtectionKeyId = reference.ProtectionKeyId }),
                "verification also binds the declared plaintext length");
            File.Delete(path);
            AssertTrue(!blobs.HasVerifiedReference(reference), "a prior verification cannot conceal missing source bytes");
            File.WriteAllBytes(path, stored);
        }

        private static void PlaintextCasAcceptsEnvelopePrefix()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "cas-magic", "Magic.docx", "Magic");
                session.Artifacts.Add(new ChatArtifact
                {
                    Kind = ChatArtifactKinds.Markdown,
                    MimeType = "text/markdown",
                    InlineText = "RNAENC01-plain-cas-body"
                });
                session.Artifacts.Add(new ChatArtifact
                {
                    Kind = ChatArtifactKinds.Markdown,
                    MimeType = "text/markdown",
                    InlineText = "RNACAS01-plain-cas-body"
                });

                store.Save(session);

                var bodies = store.Load(session.Id).Artifacts.Select(item => item.InlineText).ToList();
                AssertTrue(bodies.Contains("RNAENC01-plain-cas-body"),
                    "plaintext CAS body is not mistaken for an encrypted envelope");
                AssertTrue(bodies.Contains("RNACAS01-plain-cas-body"),
                    "plaintext CAS body is not mistaken for a compression envelope");
            });
        }

        private static void ModelTraceSharesSessionStream()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("PowerPoint", "trace-doc", "Trace.pptx", "Trace");
                var requestBody = "{\"model\":\"test\",\"messages\":[{\"role\":\"user\",\"content\":\"exact\"}]}";
                var trace = store.AppendTrace(session, SessionEventTypes.LlmRequest,
                    new { requestId = "request-1", purpose = "agent", model = "test" },
                    requestBody, "application/json", "run-1", "run-1", null);

                AssertEqual(3L, trace.Sequence, "request follows first-class step start");
                AssertEqual(requestBody, store.ReadEventPayload(trace), "exact request payload roundtrip");
                var responseBody = "{\"choices\":[{\"message\":{\"content\":\"done\"}}]}";
                var response = store.AppendTrace(session, SessionEventTypes.LlmResponse,
                    new { requestId = "request-1", purpose = "agent", model = "test", statusCode = 200 },
                    responseBody, "application/json", "run-1", "run-1", "request-1");
                AssertEqual(4L, response.Sequence, "response precedes first-class step end");
                session.Title = "Saved after trace";
                store.Save(session);
                AssertEqual("Saved after trace", store.Load(session.Id).Title, "state commit follows trace revision");
                var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                AssertEqual(SessionEventTypes.StepStarted, events[1].Type, "step start shares session stream");
                AssertEqual(SessionEventTypes.LlmRequest, events[2].Type, "request shares session stream");
                AssertEqual(SessionEventTypes.LlmResponse, events[3].Type, "response shares session stream");
                AssertEqual(SessionEventTypes.StepEnded, events[4].Type, "step end shares session stream");
                AssertEqual("request-1", events[4].StepId, "step correlation survives terminal event");

                var raw = File.ReadAllBytes(SessionEventFile(paths, session));
                long expectedOffset = 0;
                foreach (var sessionEvent in events)
                {
                    AssertEqual(expectedOffset, sessionEvent.StorageByteOffset,
                        "replayed event exposes its exact byte offset");
                    var lineEnd = Array.IndexOf(raw, (byte)'\n', checked((int)expectedOffset));
                    AssertTrue(lineEnd >= 0, "every durable event has a terminator");
                    expectedOffset = lineEnd + 1L;
                }
                AssertEqual(raw.LongLength, expectedOffset, "event offsets cover the complete stream");
                AssertEqual(events.Last().StorageByteOffset, session.StorageTailByteOffset,
                    "session caches the exact tail offset");
            });
        }

        private static void TurnLifecycleIsFirstClass()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.CreateTransient("Word", "turn-doc", "Turn.docx", "Turn");
                session.LastRun = new ChatRunRecord
                {
                    RunId = "run-1",
                    TurnId = "turn-1",
                    ResponseProtocolVersion = AgentResponseProtocol.CurrentVersion,
                    Status = "running",
                    Phase = "starting",
                    StartedUtc = DateTime.UtcNow
                };
                store.Save(session);

                var events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                AssertEqual(SessionEventTypes.SessionCreated, events[0].Type, "session seed precedes turn");
                AssertEqual(SessionEventTypes.TurnStarted, events[1].Type, "turn start is first-class");
                AssertEqual("turn-1", events[1].TurnId, "turn id is independent from run id");
                AssertEqual(AgentResponseProtocol.CurrentVersion,
                    (int)events[1].Data["ResponseProtocolVersion"],
                    "turn start records the response protocol version");

                session.LastRun = new ChatRunRecord
                {
                    RunId = "run-2",
                    TurnId = "turn-1",
                    ResponseProtocolVersion = AgentResponseProtocol.CurrentVersion,
                    Status = "running",
                    Phase = "executing",
                    StartedUtc = session.LastRun.StartedUtc
                };
                store.Save(session);
                events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                AssertEqual(1, events.Count(item => item.Type == SessionEventTypes.TurnStarted),
                    "confirmation continuation does not open another logical turn");
                AssertEqual(0, events.Count(item => item.Type == SessionEventTypes.TurnEnded),
                    "confirmation continuation keeps logical turn open");

                session.Messages.Add(new ChatMessage
                {
                    Role = "assistant",
                    Content = "Нужны дополнительные данные.",
                    ResponseProtocolVersion = AgentResponseProtocol.CurrentVersion,
                    ResponseStatus = AgentResponseStatuses.AwaitingUser,
                    RunId = "run-2"
                });
                session.Messages.Add(new ChatMessage
                {
                    Role = "assistant",
                    Content = "Подготавливаю старый ответ без метаданных.",
                    RunId = "legacy-run"
                });
                session.LastRun.Status = AgentResponseStatuses.AwaitingUser;
                session.LastRun.Phase = AgentResponseStatuses.AwaitingUser;
                store.Save(session);
                events = store.ReadEvents(session.Host, session.DocumentKey, session.Id);
                AssertEqual(SessionEventTypes.TurnEnded, events.Last().Type, "terminal run closes turn");
                AssertEqual(AgentResponseStatuses.AwaitingUser, (string)events.Last().Data["Status"],
                    "declared terminal status is recorded without inspecting message text");
                AssertEqual(AgentResponseProtocol.CurrentVersion,
                    (int)events.Last().Data["ResponseProtocolVersion"],
                    "turn end records the response protocol version");
                AssertEqual("run-2", events.Last().RunId, "turn end records the final continuation run");
                AssertEqual(events.Last().Sequence, session.Revision, "turn event advances canonical revision");

                var loaded = store.Load(session.Id);
                var current = loaded.Messages.Single(item => item.RunId == "run-2");
                AssertEqual(AgentResponseProtocol.CurrentVersion, current.ResponseProtocolVersion,
                    "accepted response protocol version replays with the assistant message");
                AssertEqual(AgentResponseStatuses.AwaitingUser, current.ResponseStatus,
                    "accepted response status replays with the assistant message");
                var legacy = loaded.Messages.Single(item => item.RunId == "legacy-run");
                AssertEqual(0, legacy.ResponseProtocolVersion,
                    "legacy messages remain explicitly unversioned");
                AssertTrue(string.IsNullOrWhiteSpace(legacy.ResponseStatus),
                    "legacy prose is not backfilled with an inferred status");
                AssertEqual(AgentResponseProtocol.CurrentVersion, loaded.LastRun.ResponseProtocolVersion,
                    "run response protocol version replays");
                AssertEqual(AgentResponseStatuses.AwaitingUser, loaded.LastRun.Status,
                    "declared terminal run status replays");
                var bridge = JObject.FromObject(new ChatStateResponse
                {
                    RunViewState = RunViewStateProjector.Create(loaded),
                    Messages = ChatCloneService.CloneMessagesForBridge(loaded, loaded.Messages)
                });
                AssertTrue(bridge["executionSummary"] == null && bridge["runViewState"] == null,
                    "a run without KernelState cannot fabricate a typed UI outcome");
                var modelMessages = new LlmMessageBuilder().Build(new[] { current }, new AppSettings());
                AssertTrue(!JArray.FromObject(modelMessages.Messages).ToString().Contains("RunViewState"),
                    "UI runtime evidence is not a new model protocol field");

                loaded.LastRun = new ChatRunRecord
                {
                    RunId = "run-3",
                    TurnId = "turn-3",
                    ResponseProtocolVersion = AgentResponseProtocol.CurrentVersion,
                    Status = "running",
                    Phase = "executing",
                    StartedUtc = DateTime.UtcNow
                };
                store.Save(loaded);
                loaded.LastRun.Status = "failed";
                loaded.LastRun.Phase = "failed";
                store.Save(loaded);
                var failedTurn = store.ReadEvents(loaded.Host, loaded.DocumentKey, loaded.Id).Last();
                AssertEqual(SessionEventTypes.TurnEnded, failedTurn.Type,
                    "runtime-owned failure still closes a later turn");
                AssertEqual("failed", (string)failedTurn.Data["Status"],
                    "runtime-owned terminal status remains durable");
            });
        }

        private static void InterruptedStepGetsSyntheticEnd()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.CreateTransient("Excel", "open-step", "Open.xlsx", "Open step");
                session.LastRun = new ChatRunRecord
                {
                    RunId = "run-open",
                    TurnId = "turn-open",
                    Status = "running",
                    StartedUtc = DateTime.UtcNow
                };
                store.Save(session);
                store.AppendTrace(session, SessionEventTypes.LlmRequest,
                    new { requestId = "request-open", purpose = "agent" },
                    "{\"model\":\"test\"}", "application/json",
                    "run-open", "turn-open", "request-open");

                AssertEqual(1, store.CloseOpenSteps(session, "run-open", "interrupted", "runtime stopped"),
                    "one open model step is closed");
                AssertEqual(0, store.CloseOpenSteps(session, "run-open", "interrupted", "runtime stopped"),
                    "synthetic close is idempotent");
                var ended = store.ReadEvents(session.Host, session.DocumentKey, session.Id).Last();
                AssertEqual(SessionEventTypes.StepEnded, ended.Type, "synthetic step end is durable");
                AssertTrue((bool)ended.Data["Synthetic"], "synthetic marker is explicit");
                AssertEqual("request-open", ended.StepId, "open step correlation preserved");
            });
        }

        private static void StreamingFramesAreBufferedAsExactChunks()
        {
            var records = new List<LlmTraceRecord>();
            var options = new LlmRequestOptions
            {
                TracePurpose = "harness",
                TraceSink = records.Add
            };
            var buffer = new LlmStreamTraceBuffer(
                options, "request-stream", "https://example.invalid/v1/chat/completions",
                "test-model", LlmResponseFormats.Text, 2, 42, 1024 * 1024);
            var first = "{\"choices\":[{\"delta\":{\"content\":\"one\"}}]}";
            var second = "{\"choices\":[{\"delta\":{\"content\":\"two\"}}]}";
            buffer.Add(first);
            buffer.Add(second);
            buffer.Flush(true);

            AssertEqual(1, records.Count, "small stream frames flush as one bounded event");
            AssertEqual("chunk", records[0].Type, "stream trace type");
            AssertEqual(0, records[0].ChunkIndex.Value, "chunk starts at first provider frame");
            AssertEqual(2, records[0].ChunkCount.Value, "chunk records provider frame count");
            AssertTrue(records[0].Completed.Value, "final chunk marks completed buffer");
            var payload = JArray.Parse(records[0].PayloadJson);
            AssertEqual(first, (string)payload[0], "first provider frame remains exact");
            AssertEqual(second, (string)payload[1], "second provider frame remains exact");
        }

        private static async Task ModelRequestTracePrecedesDispatch()
        {
            var secret = "must-not-enter-trace";
            var client = new LlmClient(() => secret);
            LlmTraceRecord trace = null;
            var stopped = false;
            try
            {
                await client.CompleteAsync(
                    new AppSettings
                    {
                        BaseUrl = "https://example.invalid",
                        Model = "trace-model",
                        StreamResponses = false
                    },
                    new[] { new ChatMessage { Id = "trace-source", Role = "user", Content = "materialized prompt" } },
                    new LlmRequestOptions
                    {
                        ResponseFormat = LlmResponseFormats.JsonObject,
                        TracePurpose = "harness",
                        TraceContextReceipt = new ContextReceipt { Messages = new List<ContextMessagePresentation> {
                            new ContextMessagePresentation { SourceMessageId = "trace-source", MessageIndex = 0, Presentation = ContextPresentationKind.Full } } },
                        TraceSink = record =>
                        {
                            trace = record;
                            throw new InvalidOperationException("stop-after-trace");
                        }
                    },
                    null);
            }
            catch (InvalidOperationException ex)
            {
                stopped = string.Equals(ex.Message, "stop-after-trace", StringComparison.Ordinal);
            }

            AssertTrue(stopped, "trace persistence failure aborts before HTTP dispatch");
            AssertTrue(trace != null, "final request trace emitted");
            AssertEqual("request", trace.Type, "request trace type");
            AssertEqual(ContextPresentationKind.Full, trace.ContextMessages.Single().Presentation, "compiler provenance reaches exact transport request");
            AssertEqual(0, trace.ContextMessages.Single().MessageIndex.Value, "wire message index retained");
            AssertTrue(trace.RequestComposition != null && trace.RequestComposition.Items.Any(item => item.MessageIndex == 0),
                "final request composition is captured before dispatch");
            AssertTrue(trace.PayloadUtf8Bytes != null && trace.PayloadUtf8Bytes.Length > 0,
                "final request is materialized as reusable UTF-8 bytes");
            AssertTrue(!trace.PayloadTextMaterialized,
                "request trace does not eagerly allocate a duplicate UTF-16 payload");
            var payload = JObject.Parse(trace.PayloadJson);
            AssertTrue(trace.PayloadUtf8Bytes.SequenceEqual(Encoding.UTF8.GetBytes(trace.PayloadJson)),
                "trace bytes are exactly the JSON payload exposed to observers");
            AssertTrue(payload["ContextMessages"] == null && payload["contextMessages"] == null && payload["messages"][0]["SourceMessageId"] == null,
                "diagnostic provenance is never model-facing");
            AssertTrue(payload["RequestComposition"] == null && payload["requestComposition"] == null,
                "composition metadata is never sent to the provider");
            AssertTrue(trace.Settings != null, "request freezes a non-secret settings snapshot before dispatch");
            AssertEqual(LlmResponseFormats.JsonObject, trace.Settings.ResponseFormat, "new response format is frozen");
            AssertEqual(ToolResultRoles.User, trace.Settings.ToolResultRole, "history role remains independent");
            AssertEqual((int?)payload["max_tokens"], trace.Settings.MaxOutputTokens, "actual output limit is frozen");
            AssertEqual((double?)payload["temperature"], trace.Settings.Temperature, "actual sampling setting is frozen");
            AssertTrue(!JsonConvert.SerializeObject(trace.Settings).Contains(secret), "settings snapshot contains no credentials");
            AssertEqual("trace-model", (string)payload["model"], "materialized model recorded");
            AssertEqual("materialized prompt", (string)payload.SelectToken("messages[0].content"),
                "materialized message recorded");
            AssertTrue(trace.PayloadJson.IndexOf(secret, StringComparison.Ordinal) < 0,
                "authorization secret is absent from request payload");

            LlmTraceRecord changedTrace = null;
            try
            {
                await client.CompleteAsync(new AppSettings { BaseUrl = "https://example.invalid",
                        Model = "trace-model", StreamResponses = false },
                    new[] { new ChatMessage { Id = "trace-source", Role = "user", Content = "materialized prompt" } },
                    new LlmRequestOptions { ResponseFormat = LlmResponseFormats.JsonObject,
                        TraceContextReceipt = new ContextReceipt { Messages = new List<ContextMessagePresentation> {
                            new ContextMessagePresentation { SourceMessageId = "trace-source", MessageIndex = 0,
                                Presentation = ContextPresentationKind.Full } } },
                        TraceMessageContentChanged = new[] { true },
                        TraceSink = record => { if (record.Type == "request") changedTrace = record;
                            throw new InvalidOperationException("stop-after-trace"); } }, null);
            }
            catch (InvalidOperationException ex)
            { AssertEqual("stop-after-trace", ex.Message, "changed trace also stops before HTTP dispatch"); }
            AssertTrue(changedTrace != null, "changed request trace emitted");
            AssertEqual(ContextPresentationKind.Unknown, changedTrace.ContextMessages.Single().Presentation,
                "transport preserves changed-content provenance instead of copying Full");
            AssertEqual("materialized prompt", (string)JObject.Parse(changedTrace.PayloadJson)
                .SelectToken("messages[0].content"), "changed diagnostic leaves exact HTTP bytes intact");
        }

        private static async Task ModelRequestAttachmentPartsMatchPayload()
        {
            var imageBytes = new byte[] { 1, 2, 3, 4, 5 };
            var pdfBytes = new byte[] { 6, 7, 8, 9 };
            var image = new ChatAttachment { Id = "image-selected", Kind = "image", FileName = "one.png", ContentType = "image/png" };
            var skippedImage = new ChatAttachment { Id = "image-skipped", Kind = "image", FileName = "two.png", ContentType = "image/png" };
            var pdf = new ChatAttachment { Id = "pdf-source", Kind = "pdf", FileName = "pages.pdf", PageCount = 3,
                PageTextLengths = new List<int> { 100, 100, 100 } };
            var textAttachment = new ChatAttachment { Id = "text-skipped", Kind = "text", FileName = "large.txt",
                ExtractedText = new string('x', 20000), ExtractedCharCount = 20000 };
            var settings = new AppSettings { BaseUrl = "https://example.invalid", Model = "vision-trace",
                StreamResponses = false };
            settings.ModelCapabilities[settings.Model] = new ModelCapabilitySettings
                { SupportsImages = true, MaxImagesPerPrompt = 1 };
            var client = new LlmClient(() => "key", attachment => imageBytes,
                null, (currentSettings, attachment, limit, token) =>
                    attachment.Kind == "pdf" ? new[] { new ModelImagePart { ContentType = "image/jpeg",
                        Bytes = pdfBytes, PageNumber = 2, TotalPages = 3 } } : null);

            LlmTraceRecord trace = null;
            try
            {
                await client.CompleteAsync(settings, new[] { new ChatMessage { Id = "source", Role = "user",
                    Content = "inspect", Attachments = new List<ChatAttachment> { image, skippedImage, pdf } } },
                    new LlmRequestOptions { TraceContextReceipt = new ContextReceipt { Messages = new List<ContextMessagePresentation> {
                        new ContextMessagePresentation { SourceMessageId = "source", MessageIndex = 0,
                            Presentation = ContextPresentationKind.Full } } },
                        TraceSink = record => { trace = record; throw new InvalidOperationException("stop-after-trace"); } }, null);
            }
            catch (InvalidOperationException ex)
            { AssertEqual("stop-after-trace", ex.Message, "image request stops after exact trace"); }
            AssertTrue(trace != null, "image request trace exists");
            var parts = trace.ContextMessages.Single().Parts;
            var delivered = parts.Single(part => part.Kind == "image_url" && part.Presentation == ContextPresentationKind.Full);
            AssertEqual(image.Id, delivered.SourceAttachmentId, "selected image keeps source attachment ID");
            AssertEqual(1, delivered.PartIndex.Value, "selected image occupies final wire part position");
            var request = JObject.Parse(trace.PayloadJson);
            var imageUrl = (string)request.SelectToken("messages[0].content[1].image_url.url");
            AssertEqual("data:image/png;base64," + Convert.ToBase64String(imageBytes), imageUrl,
                "trace matches serialized image part");
            AssertEqual(imageBytes.Length, delivered.ByteLength.Value, "image byte count matches sent bytes");
            using (var sha = SHA256.Create())
                AssertEqual(BitConverter.ToString(sha.ComputeHash(imageBytes)).Replace("-", "").ToLowerInvariant(),
                    delivered.ContentSha256, "image digest matches sent bytes");
            AssertTrue(parts.Any(part => part.SourceAttachmentId == skippedImage.Id &&
                part.Presentation == ContextPresentationKind.Excluded && part.Reason.Contains("Лимит")),
                "image skipped by final limit has explicit reason");
            AssertTrue(parts.Any(part => part.SourceAttachmentId == pdf.Id &&
                part.Presentation == ContextPresentationKind.Excluded && part.OmittedCount == null &&
                part.Reason.Contains("число страниц не проверялось")),
                "PDF skipped before conversion does not claim a confirmed page count");
            AssertEqual(ContextPresentationKind.Unknown, trace.ContextMessages.Single().Presentation,
                "whole message remains Unknown after transport attachment selection");
            AssertTrue(request.SelectToken("messages[0].SourceAttachmentId") == null &&
                !JsonConvert.SerializeObject(trace.ContextMessages).Contains(Convert.ToBase64String(imageBytes)),
                "source diagnostic and media body stay out of each other's payloads");

            trace = null;
            try
            {
                await client.CompleteAsync(settings, new[] { new ChatMessage { Id = "pdf-message", Role = "user",
                    Content = "inspect pages", Attachments = new List<ChatAttachment> { pdf } } },
                    new LlmRequestOptions { TraceSink = record => { trace = record;
                        throw new InvalidOperationException("stop-after-trace"); } }, null);
            }
            catch (InvalidOperationException ex)
            { AssertEqual("stop-after-trace", ex.Message, "PDF request stops after exact trace"); }
            AssertTrue(trace != null, "PDF request trace exists");
            parts = trace.ContextMessages.Single().Parts;
            delivered = parts.Single(part => part.Kind == "image_url" && part.Presentation == ContextPresentationKind.Full);
            AssertEqual(pdf.Id, delivered.SourceAttachmentId, "selected PDF page keeps attachment ID");
            AssertEqual(2, delivered.PageNumber.Value, "selected PDF page is explicit, not inferred from label");
            AssertEqual(1, delivered.PartIndex.Value, "PDF page occupies final wire part position");
            AssertTrue(parts.Any(part => part.SourceAttachmentId == pdf.Id &&
                part.Presentation == ContextPresentationKind.Excluded && part.OmittedCount == 2),
                "other PDF pages have bounded omission count");
            AssertEqual("data:image/jpeg;base64," + Convert.ToBase64String(pdfBytes),
                (string)JObject.Parse(trace.PayloadJson).SelectToken("messages[0].content[1].image_url.url"),
                "PDF page manifest matches final request bytes");

            var audioAttachment = new ChatAttachment { Id = "audio-source", Kind = "audio",
                FileName = "sample.wav", ContentType = "audio/wav" };
            var excerpt = new ChatAttachment { Id = "text-source", Kind = "text", FileName = "note.txt",
                ExtractedText = "selected text", ExtractedCharCount = 13 };
            trace = null;
            try
            {
                await client.CompleteAsync(settings, new[] { new ChatMessage { Id = "mixed-message", Role = "user",
                    Content = "listen", Attachments = new List<ChatAttachment> { excerpt, audioAttachment } } },
                    new LlmRequestOptions { TraceSink = record => { trace = record;
                        throw new InvalidOperationException("stop-after-trace"); } }, null);
            }
            catch (InvalidOperationException ex)
            { AssertEqual("stop-after-trace", ex.Message, "audio request stops after exact trace"); }
            AssertTrue(trace != null, "audio request trace exists");
            parts = trace.ContextMessages.Single().Parts;
            var selectedText = parts.Single(part => part.Kind == "attachment_text");
            var selectedAudio = parts.Single(part => part.Kind == "input_audio");
            AssertEqual(ContextPresentationKind.Full, selectedText.Presentation, "known complete text is selected");
            AssertEqual(0, selectedText.PartIndex.Value, "text occupies first array part");
            AssertEqual(1, selectedAudio.PartIndex.Value, "audio occupies second array part");
            AssertEqual(audioAttachment.Id, selectedAudio.SourceAttachmentId, "audio keeps source attachment ID");
            var mixedPayload = JObject.Parse(trace.PayloadJson);
            AssertContains((string)mixedPayload.SelectToken("messages[0].content[0].text"), excerpt.ExtractedText,
                "text selection appears in exact request");
            AssertEqual(Convert.ToBase64String(imageBytes),
                (string)mixedPayload.SelectToken("messages[0].content[1].input_audio.data"),
                "audio bytes match exact request");
            using (var sha = SHA256.Create())
            {
                AssertEqual(BitConverter.ToString(sha.ComputeHash(imageBytes)).Replace("-", "").ToLowerInvariant(),
                    selectedAudio.ContentSha256, "audio digest matches sent bytes");
                AssertEqual(BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(excerpt.ExtractedText)))
                    .Replace("-", "").ToLowerInvariant(), selectedText.ContentSha256,
                    "selected text digest matches the sent substring");
            }

            var tightSettings = new AppSettings { Model = "text-trace", ContextWindowOverrideTokens = 4096 };
            var tightBuild = new LlmMessageBuilder().Build(new[] { new ChatMessage { Role = "user",
                Content = new string('p', 10000), Attachments = new List<ChatAttachment> { textAttachment } } }, tightSettings);
            AssertTrue(tightBuild.MessageParts.Single().Any(part => part.SourceAttachmentId == textAttachment.Id &&
                part.Kind == "attachment_text" && part.Presentation == ContextPresentationKind.Excluded &&
                part.Reason.Contains("Бюджет")), "text omitted by final attachment budget is explicit");

            var analysis = new AttachmentAnalysisContext { Content = "auxiliary evidence" };
            analysis.AttachmentIds.Add(image.Id);
            var analyzed = new LlmMessageBuilder().Build(new[] { new ChatMessage { Role = "user", Content = "inspect",
                Attachments = new List<ChatAttachment> { image }, AttachmentAnalysis = analysis } }, settings);
            AssertTrue(analyzed.MessageParts.Single().Any(part => part.SourceAttachmentId == image.Id &&
                part.Kind == "attachment_analysis" && part.Presentation == ContextPresentationKind.Summary &&
                part.PartIndex == null), "analyzed attachment is attributed to string content without an array index");
            AssertContains(JsonConvert.SerializeObject(analyzed.Messages), "auxiliary evidence",
                "analysis text, rather than direct media, reaches the request");

            var emptyFirst = new LlmMessageBuilder(attachment => imageBytes, null,
                (currentSettings, attachment, limit, token) => attachment.Id == image.Id
                    ? new[] { new ModelImagePart { ContentType = "image/png", Bytes = new byte[0] } }
                    : null).Build(new[] { new ChatMessage { Role = "user", Content = "inspect",
                        Attachments = new List<ChatAttachment> { image, skippedImage } } }, settings);
            AssertTrue(emptyFirst.MessageParts.Single().Any(part => part.SourceAttachmentId == image.Id &&
                part.Presentation == ContextPresentationKind.Excluded),
                "empty image part is recorded as omitted");
            AssertTrue(emptyFirst.MessageParts.Single().Any(part => part.SourceAttachmentId == skippedImage.Id &&
                part.Presentation == ContextPresentationKind.Full && part.PartIndex == 1),
                "empty image part does not consume a delivered-image slot");
        }

        private static void ModelRequestAttachmentManifestGolden()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "mixed-manifest", "Mixed.docx", "Mixed request");
                var imageBytes = new byte[] { 1, 3, 5, 7 };
                var pdfPageBytes = new byte[] { 2, 4, 6, 8, 10 };
                var audioBytes = new byte[] { 9, 11, 13 };
                var text = "unique attachment text: Ω😀";
                var textAttachment = new ChatAttachment { Id = "golden-text", Kind = "text",
                    FileName = "note.txt", ExtractedText = text, ExtractedCharCount = text.Length };
                var image = new ChatAttachment { Id = "golden-image", Kind = "image",
                    FileName = "one.png", ContentType = "image/png" };
                var pdf = new ChatAttachment { Id = "golden-pdf", Kind = "pdf", FileName = "pages.pdf",
                    PageCount = 3, PageTextLengths = new List<int> { 100, 100, 100 } };
                var audio = new ChatAttachment { Id = "golden-audio", Kind = "audio",
                    FileName = "sample.wav", ContentType = "audio/wav" };
                var laterImage = new ChatAttachment { Id = "golden-later-image", Kind = "image",
                    FileName = "later.png", ContentType = "image/png" };
                var messages = new[] {
                    new ChatMessage { Id = "golden-instruction", Role = "developer", Content = "Keep message order." },
                    new ChatMessage { Id = "golden-mixed", Role = "user", Content = "Inspect these.",
                        Attachments = new List<ChatAttachment> { textAttachment, image, pdf, audio } },
                    new ChatMessage { Id = "golden-later", Role = "user", Content = "And this image.",
                        Attachments = new List<ChatAttachment> { laterImage } }
                };
                var settings = new AppSettings { BaseUrl = "https://example.invalid", Model = "golden-vision",
                    StreamResponses = false };
                settings.ModelCapabilities[settings.Model] = new ModelCapabilitySettings {
                    SupportsImages = true, SupportsAudio = true, MaxImagesPerPrompt = 2 };
                var client = new LlmClient(() => "key",
                    attachment => attachment.Kind == "audio" ? audioBytes : imageBytes,
                    null, (currentSettings, attachment, limit, token) => attachment.Kind == "pdf"
                        ? new[] { new ModelImagePart { ContentType = "image/jpeg", Bytes = pdfPageBytes,
                            PageNumber = 2, TotalPages = 3 } } : null);
                var options = new LlmRequestOptions { TraceSession = session,
                    TraceContextReceipt = new ContextReceipt { Messages = messages.Select((message, index) =>
                        new ContextMessagePresentation { SourceMessageId = message.Id, MessageIndex = index,
                            Role = message.Role, Presentation = ContextPresentationKind.Full }).ToList() } };
                new ModelTracePersistenceService(EventStore(store)).Configure(options, captureRaw: true);
                var persist = options.TraceSink;
                LlmTraceRecord trace = null;
                options.TraceSink = record => { persist(record); trace = record;
                    throw new InvalidOperationException("stop-after-saved-request"); };
                try { client.CompleteAsync(settings, messages, options, null).GetAwaiter().GetResult(); }
                catch (InvalidOperationException ex)
                { AssertEqual("stop-after-saved-request", ex.Message, "golden request stops before HTTP dispatch"); }
                AssertTrue(trace != null && trace.PayloadUtf8Bytes != null, "production serializer produced exact bytes");
                var saved = store.ReadEvents(session.Host, session.DocumentKey, session.Id)
                    .Single(item => item.Type == SessionEventTypes.LlmRequest);
                var savedBytes = ModelDiagnosticBuffer.Shared.Read(session.Id, saved.Data.ToObject<LlmTraceRecord>());
                AssertTrue(trace.PayloadUtf8Bytes.SequenceEqual(savedBytes),
                    "opt-in diagnostic buffer retains the exact bytes handed to HTTP content");
                var request = JObject.Parse(Encoding.UTF8.GetString(savedBytes));
                var wire = (JArray)request["messages"];
                var entries = trace.ContextMessages.Where(item => item.MessageIndex.HasValue)
                    .OrderBy(item => item.MessageIndex).ToArray();
                AssertEqual(3, wire.Count, "three visible messages share one serialized request");
                AssertTrue(trace.RequestComposition != null && trace.RequestComposition.HasMedia,
                    "mixed saved request retains media-aware composition");
                AssertEqual(LlmRequestCompositionGroup.MessagesWithAttachments, trace.RequestComposition.Items[1].Group,
                    "selected text and media are one whole-message cost, not counted again per part");
                AssertEqual(LlmRequestCompositionGroup.Unattributed, trace.RequestComposition.Items[2].Group,
                    "an omitted attachment adds no attachment share to its remaining message");
                AssertEqual(trace.RequestComposition.TotalEstimatedTokens, trace.RequestComposition.Items.Sum(item => (long)item.EstimatedTokens),
                    "recorded total equals all disjoint estimates");
                AssertEqual("golden-instruction,golden-mixed,golden-later",
                    string.Join(",", entries.Select(item => item.SourceMessageId)),
                    "manifest order matches the final message order");
                AssertTrue(entries.Select((entry, index) => entry.MessageIndex == index &&
                    entry.Role == (string)wire[index]["role"]).All(value => value),
                    "every manifest message position and role matches saved bytes");
                var parts = entries[1].Parts;
                var selectedText = parts.Single(item => item.SourceAttachmentId == textAttachment.Id &&
                    item.Kind == "attachment_text");
                var wireParts = (JArray)wire[1]["content"];
                AssertEqual(4 + ModelContextBudget.EstimateTextTokens((string)wire[1]["role"]) +
                    ModelContextBudget.EstimateTextTokens((string)wireParts[0]["text"]) +
                    2 * ModelContextBudget.EstimatedImageTokens + ModelContextBudget.EstimateAudioTokens(audioBytes.Length),
                    trace.RequestComposition.Items[1].EstimatedTokens,
                    "media uses existing image/audio estimates, not base64 transport text length");
                AssertEqual(0, selectedText.PartIndex.Value, "attachment text points to the actual text part");
                var wireText = (string)wireParts[0]["text"];
                AssertContains(wireText, "ATTACHMENT_DELIVERY", "saved request explains media selection to the model");
                AssertContains(wireText, "\"image\":2,\"page\":2", "model-visible PDF page agrees with the final visual-part order");
                var marker = "[Attachment: note.txt]" + Environment.NewLine;
                var start = wireText.IndexOf(marker, StringComparison.Ordinal);
                AssertTrue(start >= 0, "serialized text contains the unique attachment boundary");
                var selected = wireText.Substring(start + marker.Length, text.Length);
                AssertEqual(text, selected, "selected text is extracted from saved request bytes");
                AssertEqual(text.Length, selectedText.SelectedCharacters.Value, "selected text length matches wire text");
                AssertEqual(ContextPresentationKind.Full, selectedText.Presentation, "complete selected text remains full");
                using (var sha = SHA256.Create())
                {
                    var textBytes = Encoding.UTF8.GetBytes(selected);
                    AssertEqual(textBytes.Length, selectedText.ByteLength.Value, "selected text byte count matches wire text");
                    AssertEqual(BitConverter.ToString(sha.ComputeHash(textBytes)).Replace("-", "").ToLowerInvariant(),
                        selectedText.ContentSha256, "selected text digest matches wire text");
                    foreach (var expected in new[] {
                        new { Id = image.Id, Kind = "image_url", Bytes = imageBytes, Position = 1 },
                        new { Id = pdf.Id, Kind = "image_url", Bytes = pdfPageBytes, Position = 2 },
                        new { Id = audio.Id, Kind = "input_audio", Bytes = audioBytes, Position = 3 } })
                    {
                        var entry = parts.Single(item => item.SourceAttachmentId == expected.Id &&
                            item.Kind == expected.Kind && item.Presentation == ContextPresentationKind.Full);
                        AssertEqual(expected.Position, entry.PartIndex.Value, "media position matches saved JSON part");
                        var part = wireParts[entry.PartIndex.Value];
                        var encoded = expected.Kind == "input_audio" ? (string)part["input_audio"]["data"] :
                            ((string)part["image_url"]["url"]).Split(',')[1];
                        var actual = Convert.FromBase64String(encoded);
                        AssertTrue(expected.Bytes.SequenceEqual(actual), "selected media bytes match their exact source fixture");
                        AssertEqual(actual.Length, entry.ByteLength.Value, "media byte count matches saved JSON bytes");
                        AssertEqual(BitConverter.ToString(sha.ComputeHash(actual)).Replace("-", "").ToLowerInvariant(),
                            entry.ContentSha256, "media digest matches saved JSON bytes");
                    }
                }
                AssertEqual(2, parts.Single(item => item.SourceAttachmentId == pdf.Id &&
                    item.Presentation == ContextPresentationKind.Excluded).OmittedCount.Value,
                    "confirmed PDF page count records two omitted pages");
                var omitted = entries[2].Parts.Single(item => item.SourceAttachmentId == laterImage.Id);
                AssertEqual(ContextPresentationKind.Excluded, omitted.Presentation,
                    "later image is omitted after the shared request image limit");
                AssertTrue(!omitted.PartIndex.HasValue && wire[2]["content"].Type == JTokenType.String,
                    "omitted image has no invented JSON part position");
                AssertContains((string)wire[2]["content"], "Лимит изображений", "cutoff reason survives in the exact saved model payload");
                AssertTrue(request["ContextMessages"] == null &&
                    !Encoding.UTF8.GetString(savedBytes).Contains("SourceAttachmentId"),
                    "diagnostic manifest is not duplicated in provider payload");
                AssertTrue(JToken.DeepEquals(JToken.FromObject(trace.ContextMessages), saved.Data["ContextMessages"]),
                    "saved request event keeps the complete typed manifest beside exact payload bytes");
                AssertTrue(JToken.DeepEquals(JToken.FromObject(trace.RequestComposition), saved.Data["RequestComposition"]),
                    "saved request event retains the exact typed composition beside its payload");
                var transportParts = entries.Select(entry => entry.Parts
                    .Where(part => part.Kind != "message").ToList()).ToList();
                options.TraceContextReceipt.Messages[1].EvidenceLinks.Add(new ContextEvidenceLink
                    { BodyIncludedInMessage = true });
                var verified = LlmClient.DescribeWireMessages(messages, options.TraceContextReceipt,
                    new bool[0], transportParts, wire, settings);
                AssertEqual(ContextPresentationKind.Full, verified[1].Parts.Single(part => part.Kind == "message").Presentation,
                    "saved mixed text preserves its exact source prefix");
                AssertTrue(verified[1].Parts.Where(part => part.SourceAttachmentId != null &&
                    part.Presentation != ContextPresentationKind.Excluded).All(part =>
                        part.Presentation == ContextPresentationKind.Full),
                    "selected text and media are verified against serialized request parts");
                var changedText = (JArray)wire.DeepClone();
                ((JObject)((JArray)changedText[1]["content"])[0])["text"] = "different";
                var unproved = LlmClient.DescribeWireMessages(messages, options.TraceContextReceipt,
                    new bool[0], transportParts, changedText, settings);
                AssertEqual(ContextPresentationKind.Unknown, unproved[1].Parts.Single(part => part.Kind == "message").Presentation,
                    "changed serialized text cannot inherit source-body delivery");
                AssertTrue(unproved[1].EvidenceLinks.Single().BodyIncludedInMessage == null &&
                    unproved[1].Parts.Single(part => part.Kind == "attachment_text").Presentation == ContextPresentationKind.Unknown,
                    "changed mixed text clears its source and attachment proofs");
                AssertEqual(ContextPresentationKind.Full, unproved[1].Parts.Single(part =>
                    part.SourceAttachmentId == audio.Id).Presentation,
                    "unchanged audio remains proven independently of changed text");
                var changedImage = (JArray)wire.DeepClone();
                ((JObject)((JArray)changedImage[1]["content"])[1]["image_url"])["url"] =
                    "data:image/png;base64," + Convert.ToBase64String(new byte[] { 9, 9, 9, 9 });
                var mediaMismatch = LlmClient.DescribeWireMessages(messages, options.TraceContextReceipt,
                    new bool[0], transportParts, changedImage, settings);
                AssertEqual(ContextPresentationKind.Unknown, mediaMismatch[1].Parts.Single(part =>
                    part.SourceAttachmentId == image.Id).Presentation,
                    "changed image bytes lose their delivery proof");
                AssertEqual(ContextPresentationKind.Full, mediaMismatch[1].Parts.Single(part =>
                    part.SourceAttachmentId == pdf.Id && part.PartIndex.HasValue).Presentation,
                    "a different exact media part keeps its own proof");
                var changedRole = (JArray)wire.DeepClone();
                ((JObject)changedRole[1])["role"] = "assistant";
                var wrongWireRole = LlmClient.DescribeWireMessages(messages, options.TraceContextReceipt,
                    new bool[0], transportParts, changedRole, settings);
                AssertTrue(wrongWireRole[1].Parts.All(part => part.Presentation != ContextPresentationKind.Full),
                    "a changed serialized role invalidates source and attachment delivery claims");
                var transformed = LlmClient.DescribeWireMessages(messages, options.TraceContextReceipt,
                    new[] { false, true, false }, transportParts, wire, settings);
                AssertTrue(transformed[1].Presentation == ContextPresentationKind.Unknown &&
                    transformed[1].Parts.Single(part => part.SourceAttachmentId == audio.Id).Presentation == ContextPresentationKind.Full,
                    "a transformed source does not erase independently verified attachment delivery");
                options.TraceContextReceipt.Messages[1].Role = "assistant";
                var mismatchedRole = LlmClient.DescribeWireMessages(messages, options.TraceContextReceipt,
                    new bool[0], transportParts, wire, settings);
                AssertEqual(ContextPresentationKind.Unknown, mismatchedRole[1].Parts.Single(part =>
                    part.Kind == "message").Presentation,
                    "a receipt for another role cannot claim the serialized message");
            });
        }

        private static void IncompleteEventTailRecovers()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "tail-doc", "Tail.docx", "Before tail");
                var path = SessionEventFile(paths, session);
                File.WriteAllText(path, File.ReadAllText(path).TrimEnd('\r', '\n') + " \n",
                    new UTF8Encoding(false));
                var validatedPrefix = File.ReadAllBytes(path);
                File.AppendAllText(path, "{\"SchemaVersion\":1");

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual("Before tail", loaded.Title, "valid prefix remains readable");
                loaded.Title = "After recovery";
                store.Save(loaded);
                AssertEqual("After recovery", store.Load(loaded.Id).Title, "next commit removes incomplete tail");
                AssertEqual(2, File.ReadAllLines(path).Length, "stream contains only valid records");
                AssertTrue(File.ReadAllBytes(path).Take(validatedPrefix.Length).SequenceEqual(validatedPrefix),
                    "tail repair preserves the exact validated prefix bytes");
            });
        }

        private static void UnterminatedInvalidRecordsAreNotDiscarded()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var fragments = new[]
                {
                    "{\"SchemaVersion\":4,\"Unexpected\":1}",
                    "{\"SchemaVersion\":4,\"SchemaVersion\":4}",
                    "{not-json}"
                };
                for (var index = 0; index < fragments.Length; index++)
                {
                    var session = store.Create("Word", "invalid-tail-" + index, "Tail.docx", "Before tail");
                    var path = SessionEventFile(paths, session);
                    File.AppendAllText(path, fragments[index]);
                    var corrupted = File.ReadAllBytes(path);
                    AssertTrue(store.Load(session.Id) == null,
                        "complete invalid unterminated chat record is rejected: " + index);
                    var rejected = false;
                    try { store.Save(session); }
                    catch (ChatConcurrencyException) { rejected = true; }
                    AssertTrue(rejected, "append cannot erase invalid chat record: " + index);
                    AssertTrue(File.ReadAllBytes(path).SequenceEqual(corrupted),
                        "invalid chat bytes remain untouched: " + index);
                }

                var journal = new VbaJournalStore(paths);
                journal.Save("Word", "invalid-vba-tail", "Tail.docx", "Module1", "StdModule", "Sub One()\nEnd Sub");
                var journalPath = Path.Combine(paths.VbaJournalDirectory,
                    AppDataPaths.SafeFileName("Word|invalid-vba-tail"), "mutations.events.jsonl");
                File.AppendAllText(journalPath, "{\"SchemaVersion\":4,\"Unexpected\":1}");
                var journalRejected = false;
                try { journal.List("Word", "invalid-vba-tail"); }
                catch (VbaJournalException) { journalRejected = true; }
                AssertTrue(journalRejected, "complete invalid unterminated VBA record is rejected");
            });
        }

        private static void UnterminatedValidEventTailRecovers()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "tail-valid", "Tail.docx", "Before valid tail");
                var path = SessionEventFile(paths, session);
                File.WriteAllText(path, File.ReadAllText(path).TrimEnd('\r', '\n'), new UTF8Encoding(false));

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual("Before valid tail", loaded.Title, "unterminated valid record remains readable");
                loaded.Title = "After valid tail";
                store.Save(loaded);

                var text = File.ReadAllText(path);
                AssertTrue(text.EndsWith("\n", StringComparison.Ordinal), "recovered stream ends with a line terminator");
                AssertEqual(2, File.ReadAllLines(path).Length, "next commit does not concatenate JSON objects");
                AssertEqual("After valid tail", store.Load(loaded.Id).Title, "recovered valid tail replays");

                var journal = new VbaJournalStore(paths);
                journal.Save("Word", "tail-valid-vba", "Tail.docx", "Module1", "StdModule", "Sub One()\nEnd Sub");
                var journalPath = Path.Combine(
                    paths.VbaJournalDirectory,
                    AppDataPaths.SafeFileName("Word|tail-valid-vba"),
                    "mutations.events.jsonl");
                File.WriteAllText(journalPath, File.ReadAllText(journalPath).TrimEnd('\r', '\n'), new UTF8Encoding(false));
                AssertEqual(1, journal.List("Word", "tail-valid-vba").Count,
                    "unterminated valid VBA record remains readable");
                journal.Save("Word", "tail-valid-vba", "Tail.docx", "Module2", "StdModule", "Sub Two()\nEnd Sub");
                AssertEqual(2, File.ReadAllLines(journalPath).Length,
                    "next VBA append does not concatenate JSON objects");
                AssertEqual(2, journal.List("Word", "tail-valid-vba").Count,
                    "recovered VBA tail replays");
            });
        }

        private static void TerminatedCorruptTailsAreRejected()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "tail-corrupt", "Tail.docx", "Before corruption");
                File.AppendAllText(SessionEventFile(paths, session), "{not-json}\n");
                AssertTrue(store.Load(session.Id) == null, "terminated corrupt chat stream is not projected");
                var chatRejected = false;
                try
                {
                    session.Title = "Must not overwrite corruption";
                    store.Save(session);
                }
                catch (ChatConcurrencyException)
                {
                    chatRejected = true;
                }
                AssertTrue(chatRejected, "terminated corrupt chat record is rejected");

                var journal = new VbaJournalStore(paths);
                journal.Save("Word", "tail-corrupt", "Tail.docx", "Module1", "StdModule", "Sub Before()\nEnd Sub");
                var journalPath = Path.Combine(
                    paths.VbaJournalDirectory,
                    AppDataPaths.SafeFileName("Word|tail-corrupt"),
                    "mutations.events.jsonl");
                File.AppendAllText(journalPath, "{not-json}\n");
                var journalRejected = false;
                try
                {
                    journal.List("Word", "tail-corrupt");
                }
                catch (VbaJournalException)
                {
                    journalRejected = true;
                }
                AssertTrue(journalRejected, "terminated corrupt VBA journal record is rejected");
            });
        }

        private static void CorruptedArtifactBlobIsSafe()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "blob-doc", "Blob.docx", "Blob");
                var artifact = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.PlanDocument,
                    MimeType = "application/json",
                    InlineText = "{\"goal\":\"safe\"}"
                };
                session.Artifacts.Add(artifact);
                session.ActivePlanDocumentArtifactId = artifact.Id;
                store.Save(session);
                var blob = Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Single();
                File.WriteAllText(blob, "corrupt");

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertTrue(loaded != null, "metadata projection remains available");
                AssertTrue(string.IsNullOrWhiteSpace(loaded.Artifacts.Single().InlineText),
                    "hash mismatch does not hydrate corrupted content");
                var retained = File.ReadAllBytes(blob);

                var repair = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.PlanDocument,
                    MimeType = "application/json",
                    InlineText = "{\"goal\":\"safe\"}"
                };
                loaded.Artifacts.Add(repair);
                loaded.ActivePlanDocumentArtifactId = repair.Id;
                var rejected = false;
                try { store.Save(loaded); }
                catch (IOException) { rejected = true; }
                AssertTrue(rejected, "known content cannot overwrite a corrupt immutable CAS object");
                AssertTrue(retained.SequenceEqual(File.ReadAllBytes(blob)), "failed save preserves exact corrupt bytes for audit");
                var after = new ChatStore(paths).Load(loaded.Id);
                AssertTrue(after.Artifacts.Count == 1 && string.IsNullOrWhiteSpace(after.Artifacts.Single().InlineText),
                    "failed CAS publication does not report a repaired artifact");
            });
        }

        private static void HtmlNavigationProjectsFromArtifacts()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "html-nav", "Navigation.docx", "Navigation");
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "version one", true);
                store.Save(session);
                var firstId = session.ActiveHtmlArtifactId;
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "version two", true);
                store.Save(session);
                var secondId = session.ActiveHtmlArtifactId;

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual("version two", loaded.HtmlWorkspace.Files.Single().Content, "active revision projected");
                AssertEqual(firstId, loaded.HtmlWorkspace.History.Single().Id, "undo points to parent artifact");
                AssertTrue(loaded.Artifacts.Single(item => item.Id == firstId).InlineText == null, "undo body is not prefetched");
                AssertTrue(store.LoadArtifactBody(loaded, firstId), "selected undo body loads lazily");
                RestoreHtmlFixtureSnapshot(loaded, firstId);
                AssertEqual(firstId, loaded.ActiveHtmlArtifactId, "undo activates prior artifact");
                AssertEqual(secondId, loaded.HtmlWorkspace.RedoBranches.Single().Id, "redo points to direct child artifact");
                store.Save(loaded);

                loaded = store.Load(loaded.Id);
                AssertEqual("version one", loaded.HtmlWorkspace.Files.Single().Content, "undo survives replay");
                AssertTrue(store.LoadArtifactBody(loaded, secondId), "redo artifact body loads lazily");
                RedoHtmlFixtureSnapshot(loaded, secondId);
                AssertEqual("version two", loaded.HtmlWorkspace.Files.Single().Content, "redo activates child artifact");
                AssertEqual(2, loaded.Artifacts.Count(item => item.Kind == ChatArtifactKinds.HtmlWorkspace),
                    "undo and redo do not duplicate revisions");
            });
        }

        private static void HtmlRecoveryBlocksMutationAndSelectsHealthyRevision()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "html-recovery", "Recovery.docx", "Recovery");
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "healthy root", true);
                store.Save(session);
                var rootId = session.ActiveHtmlArtifactId;
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "broken active", true);
                store.Save(session);
                var brokenId = session.ActiveHtmlArtifactId;
                var brokenArtifact = session.Artifacts.Single(item => item.Id == brokenId);
                var brokenBlob = Path.Combine(
                    paths.ChatBlobDirectory,
                    brokenArtifact.ContentSha256.Substring(0, 2),
                    brokenArtifact.ContentSha256 + ".blob");
                File.WriteAllText(brokenBlob, "corrupt");

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual(HtmlWorkspaceRecoveryStatuses.Degraded, loaded.HtmlWorkspaceRecovery.Status,
                    "corrupt active revision enters recovery");
                AssertTrue(!loaded.HtmlWorkspaceRecovery.CanMutate, "corrupt active revision blocks mutation");
                AssertEqual(HtmlWorkspaceRecoveryIssues.ActiveBodyUnavailable, loaded.HtmlWorkspaceRecovery.Issue,
                    "recovery identifies unavailable active body");
                AssertEqual(0, loaded.HtmlWorkspace.Files.Count, "corrupt active body is not projected as editable content");
                AssertTrue(loaded.HtmlWorkspaceRecovery.Candidates.Any(item => item.Id == rootId),
                    "healthy ancestor is offered without eagerly loading its body");

                var blocked = false;
                try
                {
                    HtmlWorkspaceToolService.UpsertFile(loaded, "index.html", "html", "must not write", true);
                }
                catch (InvalidOperationException)
                {
                    blocked = true;
                }
                AssertTrue(blocked, "direct HTML mutation fails closed during recovery");

                var artifactCount = loaded.Artifacts.Count;
                loaded.Messages.Add(new ChatMessage { Role = "user", Content = "chat still works" });
                store.Save(loaded);
                loaded = store.Load(loaded.Id);
                AssertEqual(brokenId, loaded.ActiveHtmlArtifactId, "unrelated save preserves broken active pointer");
                AssertEqual(artifactCount, loaded.Artifacts.Count, "unrelated save does not create an empty HTML branch");
                AssertTrue(!loaded.HtmlWorkspaceRecovery.CanMutate, "recovery survives unrelated session commits");

                AssertTrue(!(store.LoadArtifactBody(loaded, brokenId) && HtmlWorkspaceArtifactService.Restore(loaded, brokenId)),
                    "corrupt recovery candidate is rejected");
                AssertEqual(brokenId, loaded.ActiveHtmlArtifactId, "failed selection does not move the active pointer");
                AssertTrue((store.LoadArtifactBody(loaded, rootId) && HtmlWorkspaceArtifactService.Restore(loaded, rootId)),
                    "explicit healthy revision activates");
                AssertEqual("healthy root", loaded.HtmlWorkspace.Files.Single().Content, "healthy revision body is restored");
                AssertEqual(HtmlWorkspaceRecoveryStatuses.Healthy, loaded.HtmlWorkspaceRecovery.Status,
                    "successful selection clears recovery block");
                store.Save(loaded);

                loaded = store.Load(loaded.Id);
                AssertEqual(rootId, loaded.ActiveHtmlArtifactId, "recovered active revision survives replay");
                AssertEqual("healthy root", loaded.HtmlWorkspace.Files.Single().Content, "recovered body survives replay");
            });
        }

        private static void HtmlRecoveryKeepsReadableActiveWithBrokenParent()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "html-parent-recovery", "Parent.docx", "Parent recovery");
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "root", true);
                store.Save(session);
                var rootId = session.ActiveHtmlArtifactId;
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "readable child", true);
                store.Save(session);
                session.Artifacts.RemoveAll(item => item != null && item.Id == rootId);
                store.Save(session);

                var loaded = store.Load(session.Id);
                AssertEqual("readable child", loaded.HtmlWorkspace.Files.Single().Content,
                    "readable active revision remains available");
                AssertEqual(HtmlWorkspaceRecoveryStatuses.Degraded, loaded.HtmlWorkspaceRecovery.Status,
                    "broken parent degrades navigation");
                AssertEqual(HtmlWorkspaceRecoveryIssues.ParentArtifactMissing, loaded.HtmlWorkspaceRecovery.Issue,
                    "broken parent is classified");
                AssertTrue(loaded.HtmlWorkspaceRecovery.CanMutate,
                    "readable active revision remains mutable despite truncated ancestry");
                AssertEqual(0, loaded.HtmlWorkspace.History.Count, "undo stops before missing parent");

                HtmlWorkspaceToolService.UpsertFile(loaded, "index.html", "html", "new child", true);
                store.Save(loaded);
                AssertEqual("new child", store.Load(loaded.Id).HtmlWorkspace.Files.Single().Content,
                    "new revision can extend a readable degraded branch");
            });
        }

        private static void HtmlRedoBranchesAreExplicitAndLazy()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "html-branches", "Branches.docx", "Branches");
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "root", true);
                store.Save(session);
                var rootId = session.ActiveHtmlArtifactId;

                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch A", true);
                store.Save(session);
                var branchAId = session.ActiveHtmlArtifactId;
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch A child", true);
                store.Save(session);
                var descendantId = session.ActiveHtmlArtifactId;

                RestoreHtmlFixtureSnapshot(session, rootId);
                store.Save(session);
                HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch B", true);
                store.Save(session);
                var branchBId = session.ActiveHtmlArtifactId;
                RestoreHtmlFixtureSnapshot(session, rootId);
                store.Save(session);

                File.AppendAllText(SessionEventFile(paths, session), "{\"SchemaVersion\":");

                var loaded = store.Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual(rootId, loaded.ActiveHtmlArtifactId, "branch point survives replay");
                AssertEqual(2, loaded.HtmlWorkspace.RedoBranches.Count, "both direct redo branches are exposed");
                AssertTrue(loaded.HtmlWorkspace.RedoBranches.All(branch => branch.ParentArtifactId == rootId),
                    "redo choices are direct children");
                AssertTrue(loaded.HtmlWorkspace.RedoBranches.Any(branch => branch.Id == branchAId) &&
                    loaded.HtmlWorkspace.RedoBranches.Any(branch => branch.Id == branchBId),
                    "redo choices preserve both branches");
                AssertTrue(loaded.Artifacts.Where(artifact => artifact.ParentArtifactId == rootId)
                    .All(artifact => artifact.InlineText == null),
                    "redo branch bodies remain lazy after replay");

                var transport = HtmlWorkspaceDto.From(loaded.HtmlWorkspace, loaded.HtmlWorkspaceRecovery);
                AssertEqual(2, transport.RedoBranches.Count, "bridge exposes branch metadata");
                AssertTrue(transport.RedoBranches.All(branch => branch.Revision > 1),
                    "bridge exposes revision numbers");
                AssertEqual(HtmlWorkspaceRecoveryStatuses.Healthy, transport.Recovery.Status,
                    "bridge exposes derived recovery state");

                var ambiguousRejected = false;
                try
                {
                    RedoHtmlFixtureSnapshot(loaded, null);
                }
                catch (InvalidOperationException ex)
                {
                    ambiguousRejected = ex.Message.IndexOf("multiple branches", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                AssertTrue(ambiguousRejected, "redo without id rejects an ambiguous branch point");

                var descendantRejected = false;
                try
                {
                    RedoHtmlFixtureSnapshot(loaded, descendantId);
                }
                catch (InvalidOperationException)
                {
                    descendantRejected = true;
                }
                AssertTrue(descendantRejected, "redo cannot jump over a direct child");

                AssertTrue(store.LoadArtifactBody(loaded, branchAId), "selected branch body loads on demand");
                RedoHtmlFixtureSnapshot(loaded, branchAId);
                AssertEqual("branch A", loaded.HtmlWorkspace.Files.Single().Content, "explicit branch redo succeeds");
                AssertEqual(descendantId, loaded.HtmlWorkspace.RedoBranches.Single().Id,
                    "next direct child becomes the only redo choice");
                AssertTrue(store.LoadArtifactBody(loaded, descendantId), "next branch body loads on demand");
                RedoHtmlFixtureSnapshot(loaded, null);
                AssertEqual("branch A child", loaded.HtmlWorkspace.Files.Single().Content,
                    "redo without id succeeds for exactly one child");
            });
        }

        private static void ChartActivityProjectsFromArtifact()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "chart-doc", "Chart.xlsx", "Chart");
                var message = new ChatMessage
                {
                    Role = "assistant",
                    Activity = new ChatActivity
                    {
                        Kind = "tool",
                        Title = "Chart",
                        Status = "completed",
                        DataJson = "{\"type\":\"rnassistant.chart\",\"title\":\"Sales\",\"rows\":[{\"value\":\"unique-chart-row\"}]}"
                    }
                };
                session.Messages.Add(message);
                store.Save(session);
                var first = session.Artifacts.Single(item => item.Kind == ChatArtifactKinds.Chart);
                AssertTrue(!File.ReadAllText(SessionEventFile(paths, session)).Contains("unique-chart-row"),
                    "chart body is absent from event records");

                var loaded = store.Load(session.Id);
                AssertContains(loaded.Messages.Single().Activity.DataJson, "unique-chart-row", "chart activity projection");
                loaded.Messages.Single().Activity.DataJson =
                    "{\"type\":\"rnassistant.chart\",\"title\":\"Sales\",\"rows\":[{\"value\":\"updated\"}]}";
                store.Save(loaded);
                var second = loaded.Artifacts.Single(item => item.Kind == ChatArtifactKinds.Chart && item.Id != first.Id);
                AssertEqual(first.Id, second.ParentArtifactId, "chart edit creates linked revision");
                AssertEqual(2, second.Revision, "chart revision increments");
            });
        }

        private static void CompactionProjectsFromArtifact()
        {
            WithTempPaths(paths =>
            {
                var store = new ChatStore(paths);
                var session = store.Create("Word", "compact-doc", "Compact.docx", "Compact");
                var source = new ChatMessage { Role = "user", Content = "old context" };
                session.Messages.Add(source);
                var checkpoint = new ContextCheckpoint
                {
                    ThroughMessageId = source.Id,
                    SummaryJson = "{\"summary\":\"unique-compaction-summary\"}",
                    SummaryMarkdown = "unique-compaction-summary",
                    Model = "test",
                    SourceMessageCount = 1
                };
                var artifact = new ChatArtifact
                {
                    Id = checkpoint.Id,
                    Kind = ChatArtifactKinds.Compaction,
                    MimeType = "application/json",
                    InlineText = Newtonsoft.Json.JsonConvert.SerializeObject(checkpoint),
                    MetadataJson = "{\"sourceMessageCount\":1}"
                };
                var activityMessage = new ChatMessage
                {
                    Role = "assistant",
                    Content = checkpoint.SummaryMarkdown,
                    ExcludeFromModelContext = true,
                    Activity = new ChatActivity
                    {
                        Kind = "compaction",
                        Status = "completed",
                        ResultMessage = checkpoint.SummaryMarkdown,
                        DataJson = artifact.MetadataJson
                    },
                    ResourceRefs = new System.Collections.Generic.List<ResourceRef> { ArtifactReference(session, artifact) }
                };
                artifact.SourceMessageId = activityMessage.Id;
                session.Artifacts.Add(artifact);
                session.Messages.Add(activityMessage);
                session.ContextCheckpoints.Add(checkpoint);
                session.ActiveContextCheckpointId = artifact.Id;
                store.Save(session);

                AssertTrue(!File.ReadAllText(SessionEventFile(paths, session)).Contains("unique-compaction-summary"),
                    "compaction body is externalized");
                var loaded = store.Load(session.Id);
                AssertEqual(artifact.Id, loaded.ContextCheckpoints.Single().Id, "checkpoint id is artifact revision id");
                AssertEqual("unique-compaction-summary", loaded.ContextCheckpoints.Single().SummaryMarkdown,
                    "checkpoint projection reads artifact body");
                AssertEqual("unique-compaction-summary", loaded.Messages.Single(item => item.Id == activityMessage.Id).Content,
                    "compaction message projects from artifact body");
            });
        }

        private static void ReplaceFileBytes(string path, string expected, string replacement)
        {
            var expectedBytes = Encoding.UTF8.GetBytes(expected ?? string.Empty);
            var replacementBytes = Encoding.UTF8.GetBytes(replacement ?? string.Empty);
            if (expectedBytes.Length == 0 || expectedBytes.Length != replacementBytes.Length)
            {
                throw new InvalidOperationException("Byte-preserving replacement requires equal non-empty UTF-8 lengths.");
            }
            var bytes = File.ReadAllBytes(path);
            var offset = -1;
            for (var index = 0; index <= bytes.Length - expectedBytes.Length; index++)
            {
                var matches = true;
                for (var inner = 0; inner < expectedBytes.Length; inner++)
                {
                    if (bytes[index + inner] == expectedBytes[inner]) continue;
                    matches = false;
                    break;
                }
                if (!matches) continue;
                offset = index;
                break;
            }
            if (offset < 0) throw new InvalidOperationException("Expected byte sequence was not found.");
            Buffer.BlockCopy(replacementBytes, 0, bytes, offset, replacementBytes.Length);
            File.WriteAllBytes(path, bytes);
        }

        private static string SessionDirectory(AppDataPaths paths, ChatSession session)
        {
            return Path.Combine(paths.ChatDirectory,
                AppDataPaths.SafeFileName((session.Host ?? string.Empty) + "|" + (session.DocumentKey ?? string.Empty)));
        }

        private static string SessionEventFile(AppDataPaths paths, ChatSession session)
        {
            return Path.Combine(SessionDirectory(paths, session), AppDataPaths.SafeFileName(session.Id) + ".events.jsonl");
        }

        private static string ZipEntryText(byte[] bytes, string path)
        {
            using (var stream = new MemoryStream(bytes))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var entry = archive.GetEntry(path);
                if (entry == null) throw new InvalidOperationException("ZIP entry was not found: " + path);
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        private static List<string> ZipEntryNames(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                return archive.Entries.Select(entry => entry.FullName).ToList();
            }
        }
    }
}
