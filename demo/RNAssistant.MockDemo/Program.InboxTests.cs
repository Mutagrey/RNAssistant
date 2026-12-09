using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Office;
using RNAssistant.Harness;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Tools;

namespace RNAssistant.MockDemo
{
    internal static partial class Program
    {
        private static async Task<ChatStateResponse> SubmitAndWaitAsync(AssistantController controller, string text, string chatId)
        {
            controller.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId,
                OperationId = Guid.NewGuid().ToString("N"), Text = text, Delivery = InputDelivery.Queue }, null, null);
            await controller.InboxWorkersDrained.ConfigureAwait(false);
            return controller.GetChatState(chatId);
        }

        private static async Task<int> RunNativeToolRecoveryTestAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "RNAssistant.NativeToolRecovery." + Guid.NewGuid().ToString("N"));
            try
            {
                var paths = AppDataPaths.CreateForRoot(root);
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                new SettingsService(paths).Save(new AppSettings { AutoCompressContext = false, SmartChatTitles = false,
                    ContextWindowOverrideTokens = 65536, MaxAgentFormatRetries = 0 });
                var calls = 0;
                var finishOnly = false;
                var editReceipt = false;
                System.Collections.Generic.Queue<string> questionResponses = null;
                using (var controller = new AssistantController(adapter, paths, (settings, messages, token) =>
                {
                    if (finishOnly && !editReceipt) throw new Exception("The edit receipt must reach the UI before the model request.");
                    calls++;
                    if (questionResponses != null)
                        return Task.FromResult(new LlmCompletionResult { Content = questionResponses.Dequeue() });
                    string response;
                    if (!finishOnly && calls <= 2)
                    {
                        var call = calls == 1 ? new ConversationToolCall { Name = "core.tools.read",
                            Arguments = new JObject { ["id"] = ExcelReadToolIds.Inspect } } :
                            new ConversationToolCall { Name = ExcelReadToolIds.Inspect,
                                Arguments = new JObject { ["kind"] = "workbook" } };
                        response = ModelProtocolWire.WriteAcceptedCall("Inspect the workbook.", null, call);
                    }
                    else
                    {
                        var results = finishOnly ? new ConversationResultClaim[0] : new[] {
                            new ConversationResultClaim("Workbook inspected.", ModelReferenceProjection.Delivered(messages.ToArray()),
                                ConversationAssessment.Satisfied) };
                        response = ModelProtocolWire.WriteAcceptedDecision("finish", "Report the result.", "Done.",
                            outcome: ConversationOutcome.Completed, results: results);
                    }
                    return Task.FromResult(new LlmCompletionResult { Content = response });
                }))
                {
                    var id = controller.Initialize().ActiveChatId;
                    var publishedResults = 0;
                    controller.SubmitChatInput(new SubmitChatInputPayload { ChatId = id,
                        OperationId = "native-tool-recovery", Text = "Inspect the workbook.", Delivery = InputDelivery.Queue },
                        (run, phase, message, activity) =>
                        {
                            if (phase != "tool_result") return;
                            publishedResults++;
                            activity.Title = "Changed in progress callback";
                        }, null);
                    await controller.InboxWorkersDrained.ConfigureAwait(false);
                    var state = controller.GetChatState(id);
                    var toolRunPassed = calls == 3 && state.RunViewState?.Lifecycle == RunViewLifecycles.Completed &&
                        state.RunViewState.SuccessfulReads == 2 && publishedResults == 2 &&
                        state.Messages.Count(item => item.Activity?.ToolCallId != null &&
                            item.Activity.Status == "completed" && item.Activity.Title != "Changed in progress callback") == 2;
                    if (!toolRunPassed)
                        Console.Error.WriteLine("Tool run failed: " + string.Join(" | ", state.Messages.Select(item => item.Content)));

                    if (!controller.StopChatInbox(id, controller.GetChatInbox(id).StopId).Paused)
                        throw new Exception("The empty inbox was not paused.");
                    ChatCreationSessions(paths, adapter, out var store);
                    var transcript = store.Load(id).Messages;
                    var original = transcript.FindIndex(message => message.Role == "user");
                    var messageId = transcript[original].Id;
                    const string revised = "Use the revised request.";
                    JToken waitingPush = null;
                    var bridge = new MockBridgeHost(controller, json =>
                    {
                        var evt = JObject.Parse(json);
                        var payload = evt["payload"];
                        if ((string)evt["id"] == "edit" && (string)payload?["chatId"] == id && (string)payload?["editedMessageId"] == messageId)
                            editReceipt = store.Load(id).Messages.Any(item => item.Id == messageId && item.Content == revised);
                        if ((string)evt["type"] == "chatState" && (string)payload?["activeChatId"] == id &&
                            (string)payload?["runViewState"]?["Lifecycle"] == RunViewLifecycles.AwaitingUser)
                            waitingPush = payload;
                    });
                    var token = (string)Payload(await SendAsync(bridge, "init", "init", null, null))["bridgeToken"];
                    finishOnly = true;
                    var callsBeforeEdit = calls;
                    await SendAsync(bridge, "edit", "editMessage", new { chatId = id, id = messageId, index = original, text = revised }, token);
                    var edited = controller.GetChatState(id);
                    if (calls != callsBeforeEdit + 1 || edited.RunViewState?.Lifecycle != RunViewLifecycles.Completed ||
                        !editReceipt || edited.Inbox.Paused || !edited.Messages.Any(item => item.Id == messageId && item.Content == revised))
                        throw new Exception("Editing an idle chat did not start a new run after an empty queue pause.");

                    controller.SetChatMode(id, ChatModes.Plan);
                    var questionPrompt = "Choose format " + new string('x', 9000);
                    questionResponses = new System.Collections.Generic.Queue<string>(new[] {
                        ModelProtocolWire.WriteAcceptedCall("Load the workbook reader.", null, new ConversationToolCall {
                            Name = "core.tools.read", Arguments = new JObject { ["id"] = ExcelReadToolIds.Inspect } }),
                        ModelProtocolWire.WriteAcceptedCall("Inspect workbook before asking.", null, new ConversationToolCall {
                            Name = ExcelReadToolIds.Inspect, Arguments = new JObject { ["kind"] = "workbook" } }),
                        ModelProtocolWire.WriteAcceptedCall("Load the question tool.", null, new ConversationToolCall {
                            Name = "core.tools.read", Arguments = new JObject { ["id"] = "core.ask" } }),
                        ModelProtocolWire.WriteAcceptedCall("Ask for the report format.", null, new ConversationToolCall {
                            Name = "core.ask", Arguments = JObject.FromObject(new { questions = new[] { new {
                                header = "Format", prompt = questionPrompt, selection = "single",
                                options = new[] { new { label = "Markdown", description = "Text" }, new { label = "HTML", description = "Web" } }
                            } } }) })
                    });
                    var submitted = await bridge.HandleAsync(JsonConvert.SerializeObject(new BridgeRequest {
                        ContractVersion = BridgeOperationCatalog.Version, Id = "question-turn", Type = "submitChatInput", BridgeToken = token,
                        Payload = new JObject { ["chatId"] = id, ["operationId"] = "question-turn", ["text"] = "Ask before continuing.", ["delivery"] = "Queue" }
                    }));
                    if ((bool?)JObject.Parse(submitted.Response)["ok"] != true)
                        throw new Exception("The Office question turn was rejected.");
                    await bridge.DrainAsync();
                    var waiting = Payload(await SendAsync(bridge, "waiting", "getChatState", new { chatId = id }, token));
                    var question = store.Load(id).Messages.Single(item => item.ToolName == "core.ask" && item.ResultPayload != null);
                    foreach (var snapshot in new[] { waitingPush, waiting })
                    {
                        var input = snapshot?["userInput"];
                        if ((string)input?["runId"] != question.RunId || (string)input?["questionSet"]?["questions"]?[0]?["prompt"] != questionPrompt)
                            throw new Exception("An awaiting-user snapshot did not include the full accepted CAS question.");
                    }
                    if (!toolRunPassed) return 1;
                    Console.WriteLine("PASS native Office tool run, pre-model edit receipt, and CAS question in live and reopened chat state");
                    return 0;
                }
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static async Task<int> RunUnifiedAgentTestAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "RNAssistant.Unified." + Guid.NewGuid().ToString("N"));
            AssistantController controller = null;
            try
            {
                var paths = AppDataPaths.CreateForRoot(root);
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var responses = new System.Collections.Generic.Queue<string>();
                var calls = 0;
                Func<AppSettings, System.Collections.Generic.IEnumerable<ChatMessage>, CancellationToken, Task<LlmCompletionResult>> model =
                    (settings, messages, token) => { calls++; return Task.FromResult(new LlmCompletionResult { Content = responses.Dequeue() }); };
                Func<string, object, string> tool = (name, arguments) => Newtonsoft.Json.JsonConvert.SerializeObject(new {
                    message = "", action = "tool", tool_calls = new[] { new { name, arguments } } });
                const string done = "{\"message\":\"Done\",\"action\":\"done\",\"tool_calls\":[]}";
                new SettingsService(paths).Save(new AppSettings { AutoConfirmToolActions = false, SmartChatTitles = false, ContextWindowOverrideTokens = 131072 });
                controller = new AssistantController(adapter, paths, model);
                var id = controller.Initialize().ActiveChatId;
                responses.Enqueue(done);
                var direct = await SubmitAndWaitAsync(controller, "Direct answer", id);
                if (calls != 1 || direct.RunViewState.Lifecycle != "completed") throw new Exception("direct answer did not finish once");
                responses.Enqueue(tool("core.tools.read", new { id = "excel.sheet.add" }));
                responses.Enqueue(tool("excel.sheet.add", new { name = "ApprovedSheet" }));
                await SubmitAndWaitAsync(controller, "Create sheet", id);
                var store = new ChatStore(paths);
                var pending = store.Load(id).LastRun.KernelState.Summary.PendingConfirmation;
                if (pending == null || adapter.HasSheet("ApprovedSheet")) throw new Exception("write bypassed approval");
                var controls = controller.GetSettings().Settings;
                controls.AutoConfirmToolActions = true;
                controller.SaveSettings(new SaveSettingsPayload { ChatId = id, Settings = controls,
                    ExpectedPromptPublication = controller.GetSettings().Prompts.Publication }, CancellationToken.None);
                if (adapter.HasSheet("ApprovedSheet") || store.Load(id).LastRun.ConversationPolicy.AutoConfirmToolActions)
                    throw new Exception("settings toggle changed the accepted pending run");
                controller.Dispose();
                controller = new AssistantController(adapter, paths, model);
                responses.Enqueue(done);
                var approved = await controller.ConfirmAgentToolAsync(pending.PendingId, id);
                if (!adapter.HasSheet("ApprovedSheet") || approved.RunViewState.Lifecycle != "completed")
                    throw new Exception("controller lost accepted policy across approval/restart");
                if (adapter.ExcelSheetRequests.Count(request => request.ToolId == "excel.sheet.add") != 1)
                    throw new Exception("approved mutation dispatched more than once");
                responses.Enqueue(tool("excel.sheet.add", new { name = "AutomaticSheet" }));
                responses.Enqueue(done);
                var automatic = await SubmitAndWaitAsync(controller, "Create sheet automatically", id);
                if (!adapter.HasSheet("AutomaticSheet") || automatic.RunViewState.Lifecycle != "completed" ||
                    !store.Load(id).LastRun.ConversationPolicy.AutoConfirmToolActions)
                    throw new Exception("new controller run did not capture automatic approval");

                controller.SetChatMutationPolicy(id, RNAssistant.Core.Services.MutationPolicy.Deny);
                controller.SetChatMode(id, ChatModes.Plan);
                responses.Enqueue(tool("core.tools.read", new { id = "plan.document.save" }));
                responses.Enqueue(tool("plan.document.save", new { title = "Review", markdown = "# Review", status = "draft" }));
                responses.Enqueue(tool("core.tools.read", new { id = "task.list.set" }));
                responses.Enqueue(tool("task.list.set", new { action = "save", goal = "Review", steps = new[] { new { text = "Inspect", status = "pending" } } }));
                responses.Enqueue(done);
                var planned = await SubmitAndWaitAsync(controller, "Save the plan and task list", id);
                var saved = store.Load(id);
                if (planned.ActiveChatMode != ChatModes.Plan || saved.MutationPolicy != RNAssistant.Core.Services.MutationPolicy.Deny ||
                    string.IsNullOrEmpty(saved.ActivePlanDocumentArtifactId) || string.IsNullOrEmpty(saved.ActiveTaskListArtifactId) ||
                    planned.RunViewState.ExecutionHealth != "clean") throw new Exception("Plan/Deny did not preserve both planning artifacts");

                responses.Enqueue(tool("core.tools.read", new { id = "core.ask" }));
                responses.Enqueue(tool("core.ask", new { questions = new[] { new {
                    header = "Format", prompt = "Choose format " + new string('x', 9000), selection = "single", allowFreeText = true,
                    options = new[] { new { label = "Markdown", description = "Text" }, new { label = "HTML", description = "Web" } }
                } } }));
                await SubmitAndWaitAsync(controller, "Ask before continuing", id);
                var questionState = store.Load(id);
                if (!questionState.Messages.Any(m => m.ToolName == "core.ask" && m.ResultPayload != null))
                    throw new Exception("large question fixture did not reach CAS");
                controller.Dispose();
                controller = new AssistantController(adapter, paths, model);
                var question = RNAssistant.Core.Services.UserQuestionAnswers.Pending(store.Load(id), new ChatBlobStore(paths));
                var answer = new SubmitChatInputPayload { ChatId = id, OperationId = "typed-answer", Delivery = InputDelivery.Steer,
                    Answers = new UserQuestionAnswerCommand { RunId = question.RunId, QuestionSetId = question.QuestionSet.QuestionSetId,
                        Answers = question.QuestionSet.Questions.Select(q => new UserQuestionAnswer {
                            QuestionId = q.Id, OptionIds = new System.Collections.Generic.List<string> { q.Options[0].Id }, FreeText = "Examples"
                        }).ToList() } };
                var beforeAnswer = calls;
                var expectedSet = answer.Answers.QuestionSetId;
                answer.Answers.QuestionSetId = "stale";
                var invalidAnswer = false;
                try { controller.SubmitChatInput(answer, null, null); }
                catch (ArgumentException) { invalidAnswer = true; }
                if (!invalidAnswer || calls != beforeAnswer) throw new Exception("stale question was accepted");
                answer.Answers.QuestionSetId = expectedSet;
                responses.Enqueue(done);
                var receipt = controller.SubmitChatInput(answer, null, null).AcceptedInput;
                await controller.InboxWorkersDrained.ConfigureAwait(false);
                var repeated = controller.SubmitChatInput(answer, null, null).AcceptedInput;
                if (receipt.Id != repeated.Id || calls != beforeAnswer + 1 || store.Load(id).LastRun.KernelState.Summary.Lifecycle != RNAssistant.Core.Agent.RunLifecycle.Completed ||
                    !receipt.Text.Contains("Markdown") || receipt.Text.Contains(expectedSet))
                    throw new Exception("typed answer receipt or semantic projection was not stable");
                answer.Answers.Answers[0].FreeText = "Changed";
                invalidAnswer = false;
                try { controller.SubmitChatInput(answer, null, null); }
                catch (ArgumentException) { invalidAnswer = true; }
                if (!invalidAnswer || calls != beforeAnswer + 1) throw new Exception("conflicting answer receipt replayed input");
                answer.OperationId = "another-answer";
                invalidAnswer = false;
                try { controller.SubmitChatInput(answer, null, null); }
                catch (ArgumentException) { invalidAnswer = true; }
                if (!invalidAnswer || calls != beforeAnswer + 1) throw new Exception("already answered question was accepted");

                controller.SetChatMode(id, ChatModes.Agent);
                controller.SetChatMutationPolicy(id, RNAssistant.Core.Services.MutationPolicy.Ask);
                controls = controller.GetSettings().Settings;
                controls.AutoConfirmToolActions = false;
                controller.SaveSettings(new SaveSettingsPayload { ChatId = id, Settings = controls,
                    ExpectedPromptPublication = controller.GetSettings().Prompts.Publication }, CancellationToken.None);
                responses.Enqueue(tool("core.tools.read", new { id = "excel.sheet.add" }));
                responses.Enqueue(tool("excel.sheet.add", new { name = "CancelledSheet" }));
                await SubmitAndWaitAsync(controller, "Create another sheet", id);
                pending = store.Load(id).LastRun.KernelState.Summary.PendingConfirmation;
                if (pending == null) throw new Exception("second mutation did not wait");
                var before = calls;
                controller.SetChatMutationPolicy(id, RNAssistant.Core.Services.MutationPolicy.Deny);
                var rejected = false;
                try { await controller.ConfirmAgentToolAsync(pending.PendingId, id); }
                catch (InvalidOperationException) { rejected = true; }
                if (!rejected || adapter.HasSheet("CancelledSheet") || calls != before) throw new Exception("stale approval was not cancelled");
                controller.SetChatMutationPolicy(id, RNAssistant.Core.Services.MutationPolicy.Ask);
                responses.Enqueue(tool("core.tools.read", new { id = "excel.sheet.add" }));
                responses.Enqueue(tool("excel.sheet.add", new { name = "UserCancelledSheet" }));
                await SubmitAndWaitAsync(controller, "Ask permission for a sheet", id);
                pending = store.Load(id).LastRun.KernelState.Summary.PendingConfirmation;
                if (pending == null) throw new Exception("explicit cancellation fixture did not wait");
                before = calls;
                var cancelled = controller.CancelAgentTool(pending.PendingId, id);
                var cancelledSession = store.Load(id);
                var cancellation = store.ReadEvents(cancelledSession.Host, cancelledSession.DocumentKey, id)
                    .Last(item => item.Type == SessionEventTypes.SessionCommit);
                if (cancelled.RunViewState.Lifecycle != "cancelled" || calls != before || adapter.HasSheet("UserCancelledSheet") ||
                    !cancellation.Data["Operations"].Any(op => (string)op["Type"] == SessionOperationTypes.ToolResultRecorded &&
                        (string)op["Data"]?["Value"]?["ToolCallId"] == pending.Call.Id))
                    throw new Exception("user cancellation lost its explicit result or dispatched a tool");
                Console.WriteLine("PASS unified controller: direct answer, approval/restart, Plan/Deny artifacts, typed CAS questions/restart, idempotent answers, stale/conflicting input rejected, policy change cancels pending");
                return 0;
            }
            catch (Exception error) { Console.WriteLine("FAIL unified controller: " + error); return 1; }
            finally { controller?.Dispose(); if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static async Task<int> RunInboxTestAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "RNAssistant.Inbox." + Guid.NewGuid().ToString("N"));
            AssistantController controller = null;
            try
            {
                var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var calls = 0; var sawSteer = false;
                controller = new AssistantController(FakeOfficeAdapter.ForHost("Excel"), AppDataPaths.CreateForRoot(root),
                    async (settings, messages, token) =>
                    {
                        if (Interlocked.Increment(ref calls) == 1)
                        {
                            started.TrySetResult(true);
                            await Task.Delay(10000, token).ConfigureAwait(false);
                            throw new InvalidOperationException("steer did not interrupt transport");
                        }
                        if (messages.Any(m => (m.Content ?? "").Contains("steer-marker"))) sawSteer = true;
                        return new LlmCompletionResult { Content = "{\"action\":\"finish\",\"reason\":\"The request is answered.\",\"outcome\":\"completed\",\"results\":[],\"message\":\"Done\"}" };
                    });
                var init = controller.Initialize(); var chatId = init.ActiveChatId;
                controller.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "initial-marker",
                    Text = "initial-marker", Delivery = InputDelivery.Queue }, null, null);
                var run = controller.InboxWorkersDrained;
                if (await Task.WhenAny(started.Task, Task.Delay(10000)) != started.Task)
                    throw new Exception("initial run never reached model");
                var bytes = System.Text.Encoding.UTF8.GetBytes("inbox attachment evidence");
                var upload = controller.BeginChatResourceUpload(new ResourceUploadOpenRequest { ChatId = chatId,
                    FileName = "inbox.txt", ContentType = "text/plain", ByteLength = bytes.Length });
                using (var body = new MemoryStream(bytes, false))
                using (var response = controller.HandleResourceData("POST", upload.Url + "?offset=0&count=" + bytes.Length,
                    CancellationToken.None, body).Body) { }
                var attachment = await controller.CompleteChatResourceUploadAsync(new ResourceUploadLeaseRequest { ChatId = chatId, LeaseId = upload.LeaseId });
                var selection = controller.StageSelectionInput("full", chatId);
                controller.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "queued-marker",
                    Text = "queued-marker", Delivery = InputDelivery.Queue }, null, null);
                controller.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "steer-marker",
                    Text = "steer-marker", Delivery = InputDelivery.Steer,
                    SteerRunId = new ChatStore(AppDataPaths.CreateForRoot(root)).Load(chatId).LastRun.RunId,
                    ResourceDraftIds = new System.Collections.Generic.List<string> { attachment.Resource.Id, selection.Resource.Id } }, null, null);
                if (await Task.WhenAny(run, Task.Delay(10000)) != run) throw new Exception("steered run stalled");
                await run;
                var drained = controller.InboxWorkersDrained;
                if (await Task.WhenAny(drained, Task.Delay(10000)) != drained) throw new Exception("queue stalled");
                await drained;
                if (!sawSteer) throw new Exception("materialized model request omitted steer");
                var inbox = controller.GetChatInbox(chatId);
                if (inbox.Items.Count != 0) throw new Exception("queue not drained: " + inbox.PauseReason + "; " +
                    new ChatStore(AppDataPaths.CreateForRoot(root)).Load(chatId).LastRun.KernelState.Summary.AssistantMessage);
                var chat = controller.GetChatState(chatId);
                var json = Newtonsoft.Json.JsonConvert.SerializeObject(chat);
                if (!json.Contains("queued-marker") || !json.Contains("steer-marker")) throw new Exception("messages missing from durable chat");
                Console.WriteLine("PASS inbox controller: transport interruption, exact next request, attachments/selection during run, durable queue drain");
                return await RunCrossControllerInboxTestAsync().ConfigureAwait(false);
            }
            catch (Exception error) { Console.WriteLine("FAIL inbox controller: " + error); return 1; }
            finally
            {
                if (controller != null) { controller.StopInboxWorkers(); await controller.InboxWorkersDrained; controller.Dispose(); }
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static async Task<int> RunCrossControllerInboxTestAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "RNAssistant.Inbox.Cross." + Guid.NewGuid().ToString("N"));
            AssistantController owner = null, sender = null;
            var releaseModel = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var calls = 0;
                var sawSteerInOwnerTurn = false;
                var sawQueueInOwnerTurn = false;
                var sawQueueInNextTurn = false;
                var paths = AppDataPaths.CreateForRoot(root);
                owner = new AssistantController(FakeOfficeAdapter.ForHost("Excel"), paths,
                    async (settings, messages, token) =>
                    {
                        var call = Interlocked.Increment(ref calls);
                        if (call == 1)
                        {
                            started.TrySetResult(true);
                            try { await Task.Delay(5000, token).ConfigureAwait(false); }
                            catch (OperationCanceledException)
                            {
                                cancelled.TrySetResult(true);
                                await releaseModel.Task.ConfigureAwait(false);
                                throw;
                            }
                            throw new InvalidOperationException("Other controller's steer did not interrupt the model request.");
                        }
                        var hasSteer = messages.Any(m => (m.Content ?? "").Contains("cross-steer"));
                        var hasQueue = messages.Any(m => (m.Content ?? "").Contains("cross-queue"));
                        if (call == 2) { sawSteerInOwnerTurn = hasSteer; sawQueueInOwnerTurn = hasQueue; }
                        if (call == 3) sawQueueInNextTurn = hasQueue;
                        return new LlmCompletionResult { Content = "{\"action\":\"finish\",\"reason\":\"The request is answered.\",\"outcome\":\"completed\",\"results\":[],\"message\":\"Done\"}" };
                    });
                var chatId = owner.Initialize().ActiveChatId;
                owner.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "cross-initial",
                    Text = "cross-initial", Delivery = InputDelivery.Queue }, null, null);
                var ownerRun = owner.InboxWorkersDrained;
                if (await Task.WhenAny(started.Task, Task.Delay(5000)) != started.Task)
                    throw new Exception("Owner's model request did not start.");
                sender = new AssistantController(FakeOfficeAdapter.ForHost("Excel"), paths,
                    (settings, messages, token) => { throw new Exception("Sender must not start a competing run."); });
                sender.Initialize();
                sender.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "cross-queued",
                    Text = "cross-queue", Delivery = InputDelivery.Queue }, null, null);
                sender.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "cross-steered",
                    Text = "cross-steer", Delivery = InputDelivery.Steer,
                    SteerRunId = new ChatStore(paths).Load(chatId).LastRun.RunId }, null, null);
                if (sender.GetChatInbox(chatId).Items.Count != 2 || owner.GetChatInbox(chatId).Items.Count != 2)
                    throw new Exception("Controllers did not project the same pending inputs.");
                if (await Task.WhenAny(cancelled.Task, Task.Delay(5000)) != cancelled.Task)
                    throw new Exception("Owner did not interrupt its model-request token.");
                releaseModel.TrySetResult(true);
                if (await Task.WhenAny(ownerRun, Task.Delay(5000)) != ownerRun)
                    throw new Exception("Owner did not complete after steer.");
                await ownerRun;
                if (calls != 3 || !sawSteerInOwnerTurn || sawQueueInOwnerTurn || !sawQueueInNextTurn ||
                    owner.GetChatInbox(chatId).Items.Count != 0)
                    throw new Exception("Cross-controller steer/queue was not delivered in separate ordered turns.");
                Console.WriteLine("PASS inbox cross-controller: steer interrupts owner model and FIFO queue drains");
                return 0;
            }
            catch (Exception error) { Console.WriteLine("FAIL inbox cross-controller: " + error); return 1; }
            finally
            {
                releaseModel.TrySetResult(true);
                if (sender != null) { sender.StopInboxWorkers(); await sender.InboxWorkersDrained; sender.Dispose(); }
                if (owner != null) { owner.StopInboxWorkers(); await owner.InboxWorkersDrained; owner.Dispose(); }
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
