using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Application.Conversations;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office;
using RNAssistant.Office.WebView;
using RNAssistant.Runtime;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void WorkspaceSteeringUsesRunOwner()
        {
            var fixtures = new JObject();
            foreach (var scenario in new[] { "model", "tool", "stop" }) WithPluginPaths(paths =>
            {
                var probe = new TcpListener(IPAddress.Loopback, 0);
                probe.Start(); var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
                using (var listener = new HttpListener())
                using (var firstModel = new ManualResetEventSlim())
                using (var secondModel = new ManualResetEventSlim())
                using (var finish = new ManualResetEventSlim())
                using (var tool = new WorkspaceSteeringRead())
                using (var cancel = new CancellationTokenSource())
                using (var owner = new WorkspaceConversationService(paths, extraTools: (_, session) => new[] {
                    new WorkspaceToolContribution { Entry = PackageTool("fixture.wait", ToolExposure.Direct), Handler = tool } }))
                using (var application = new PluginApplicationService(paths))
                using (var bridge = new AssistantWebBridge(new AssistantController(paths), ignored => { }) { Plugins = application })
                {
                    var settings = new AppSettings { BaseUrl = "http://127.0.0.1:" + port, Model = "test-model",
                        AgentResponseMode = "json_object", StreamResponses = false, SmartChatTitles = false,
                        AutoCompressContext = false, AutoConfirmToolActions = true };
                    new SettingsService(paths).Save(settings);
                    var workspaceId = application.CreateProjectWorkspace(new ProjectConnectionRequest {
                        RootPath = Path.Combine(paths.Root, "steer") }).SelectedWorkspaceId;
                    var workspace = new WorkspaceStore(paths).OpenConnected(workspaceId);
                    var chat = application.CreateProjectChat(new ProjectChatRequest { WorkspaceId = workspaceId });
                    JObject lastRequest = null;
                    var fileCheckExamples = new System.Collections.Generic.List<bool>();
                    var requests = 0;
                    var expectedRequests = scenario == "model" ? 2 : 3;
                    listener.Prefixes.Add("http://127.0.0.1:" + port + "/"); listener.Start();
                    var server = Task.Run(async () =>
                    {
                        HttpListenerContext first = null;
                        for (var index = 0; index < expectedRequests; index++)
                        {
                            var context = await listener.GetContextAsync().ConfigureAwait(false);
                            using (var reader = new StreamReader(context.Request.InputStream))
                                lastRequest = JObject.Parse(await reader.ReadToEndAsync().ConfigureAwait(false));
                            fileCheckExamples.Add(lastRequest["messages"].Any(message =>
                                ((string)message["content"])?.Contains("\"after_change\":\"read_then_verify\"") == true));
                            Interlocked.Increment(ref requests);
                            if (index == 0)
                            {
                                first = context; firstModel.Set();
                                if (scenario != "model")
                                    await SteeringReply(context, new ConversationResponse(ConversationResponse.ExecuteAction,
                                        "Load the exact optional tool schema before use.", "Loading the tool.",
                                        calls: new[] { new ConversationToolCall { Name = CapabilityToolCatalog.ReadToolId,
                                            Arguments = new JObject { ["id"] = "fixture.wait" } } }).ToJson()).ConfigureAwait(false);
                                continue;
                            }
                            if (scenario != "model" && index == 1)
                            {
                                await SteeringReply(context, new ConversationResponse(ConversationResponse.ExecuteAction,
                                    "Use the admitted exact tool.", "Reading before answering.", calls: new[] {
                                        new ConversationToolCall { Name = "fixture.wait", Arguments = new JObject() } }).ToJson()).ConfigureAwait(false);
                                continue;
                            }
                            secondModel.Set();
                            if (!finish.Wait(10000)) throw new TimeoutException("Steering test did not release response.");
                            if (scenario == "model")
                            {
                                // A late tool proposal from the cancelled request must never execute.
                                try { await SteeringReply(first, new ConversationResponse(ConversationResponse.ExecuteAction,
                                    "Late response.", "Create.", calls: new[] { new ConversationToolCall { Name = "files.create",
                                        Arguments = new JObject { ["relativePath"] = "late.txt", ["text"] = "WRONG" } } }).ToJson()).ConfigureAwait(false); }
                                catch (Exception error) when (error is HttpListenerException || error is IOException || error is ObjectDisposedException) { }
                            }
                            var content = scenario == "tool" ? ScriptedVerifiedFinish(owner.GetSession(workspace, chat.SessionId),
                                "Use the latest input.", "Уточнение принято.", "Read completed.", "fixture.wait") :
                                ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction, "Use the latest input.",
                                    "Ответ по уточнению.", results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed);
                            await SteeringReply(context, content).ConfigureAwait(false);
                        }
                    });
                    Task<WorkspaceRunResult> run = null;
                    try
                    {
                        run = owner.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest { SessionId = chat.SessionId,
                            RequestId = "initial", Message = "Original task" }, settings, () => "", cancellationToken: cancel.Token);
                        AssertTrue(firstModel.Wait(5000), "initial model reached");
                        if (scenario != "model") AssertTrue(tool.Entered.Wait(5000), "tool executes before steer");
                        var waiting = application.ProjectChat(new ProjectChatRequest { WorkspaceId = workspaceId, SessionId = chat.SessionId });
                        AssertTrue(waiting.State.CanSteer, "another service discovers the input capability through the owner's pipe");
                        var request = new ProjectChatRequest { WorkspaceId = workspaceId, SessionId = chat.SessionId,
                            Input = new WorkspaceSubmitInputRequest { SessionId = chat.SessionId, RequestId = "steer-once",
                                Message = "STEER_UNIQUE_MESSAGE", SteerRunId = waiting.State.RunId } };
                        var accepted = WorkspaceBridgeCall(bridge, BridgeToken(bridge), "submitProjectChat", request);
                        AssertTrue((bool)accepted["ok"], "native bridge accepts steer: " + accepted);
                        var receipt = accepted["payload"]["inputReceipt"].ToObject<WorkspaceInputReceipt>();
                        AssertTrue(receipt.Steering && receipt.RunId == waiting.State.RunId, "receipt pins intake to the active run");
                        var duplicate = WorkspaceBridgeCall(bridge, BridgeToken(bridge), "submitProjectChat", request);
                        AssertTrue((bool)duplicate["ok"], "duplicate receipt is readable: " + duplicate);
                        AssertEqual(receipt.InputId, (string)duplicate["payload"]["inputReceipt"]["InputId"], "retry has one durable identity");
                        request.Input.Message = "changed";
                        var conflict = WorkspaceBridgeCall(bridge, BridgeToken(bridge), "submitProjectChat", request);
                        AssertTrue(!(bool)conflict["ok"] && conflict.ToString().Contains("request_id_conflict"), "request reuse rejects changed text");
                        request.Input.Message = "STEER_UNIQUE_MESSAGE";
                        request.Input.SteerRunId = "other-run"; request.Input.RequestId = "foreign";
                        AssertTrue(!(bool)WorkspaceBridgeCall(bridge, BridgeToken(bridge), "submitProjectChat", request)["ok"], "another run cannot receive input");
                        request.Input.SteerRunId = waiting.State.RunId; request.Input.RequestId = "steer-once";
                        if (scenario != "model")
                        {
                            AssertTrue(!receipt.DeliveryRecorded && !tool.Token.IsCancellationRequested && requests == 2,
                                "intake returns before tool completion without cancelling it or starting another model");
                            var pending = application.ProjectChat(request);
                            AssertEqual("STEER_UNIQUE_MESSAGE", pending.State.PendingInputs.Single().Text, "durable pending input is visible");
                            AssertEqual(1, pending.Messages.Count(message => message.Role == "user" && !message.ProtocolMessage),
                                "intake never edits the running message list");
                            if (scenario == "tool") { fixtures["waiting"] = JObject.FromObject(waiting); fixtures["accepted"] = accepted; }
                            if (scenario == "stop") cancel.Cancel();
                            tool.Release.Set();
                        }
                        if (scenario == "stop")
                        {
                            AssertTrue(run.Wait(5000) && owner.RunsDrained.Wait(5000), "stop drains the original owner");
                            AssertEqual(RunLifecycle.Cancelled, run.Result.Summary.Lifecycle, "explicit stop stays cancellation");
                            var stopped = application.ProjectChat(request);
                            AssertTrue(!stopped.State.CanSteer && stopped.State.PendingInputs.Count == 1, "unapplied input survives stop visibly");
                            fixtures["stopped"] = JObject.FromObject(stopped);
                            var retained = stopped.State.PendingInputs.Single();
                            application.UpdateProjectChatInputAsync(new ProjectChatRequest { WorkspaceId = workspaceId,
                                SessionId = chat.SessionId, Inbox = new WorkspaceInboxCommand { SessionId = chat.SessionId,
                                    Action = WorkspaceInboxAction.Remove, InputId = retained.Id, ExpectedRevision = retained.Revision } },
                                settings, () => "", CancellationToken.None).GetAwaiter().GetResult();
                            application.UpdateProjectChatInputAsync(new ProjectChatRequest { WorkspaceId = workspaceId,
                                SessionId = chat.SessionId, Inbox = new WorkspaceInboxCommand { SessionId = chat.SessionId,
                                    Action = WorkspaceInboxAction.Resume } },
                                settings, () => "", CancellationToken.None).GetAwaiter().GetResult();
                            // A fresh application/run must not automatically replay an earlier exact-run steer.
                            using (var reopened = new WorkspaceConversationService(paths))
                            {
                                var next = reopened.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest {
                                    SessionId = chat.SessionId, RequestId = "new-task", Message = "NEW_TASK" }, settings, () => "");
                                var started = secondModel.Wait(5000);
                                AssertTrue(started, "explicit next turn starts: requests=" + requests +
                                    " faulted=" + next.IsFaulted + " exception=" + next.Exception); finish.Set();
                                AssertTrue(next.Wait(5000) && reopened.RunsDrained.Wait(5000), "fresh run drains");
                                AssertEqual(0, owner.GetSession(workspace, chat.SessionId).Messages.Count(message => message.Id == receipt.InputId),
                                    "retained steer is not replayed into a different run");
                            }
                        }
                        else
                        {
                            AssertTrue(secondModel.Wait(5000), "same kernel requests after steering");
                            var actual = owner.GetSession(workspace, chat.SessionId);
                            AssertEqual(waiting.State.RunId, actual.LastRun.RunId, "steer does not create a new run");
                            AssertEqual(1, actual.Messages.Count(message => message.Id == receipt.InputId && message.Role == "user"), "one persisted user message");
                            var receiptAfter = application.ProjectChat(new ProjectChatRequest { WorkspaceId = workspaceId,
                                SessionId = chat.SessionId, ReceiptRequestId = "steer-once" }).InputReceipt;
                            AssertTrue(receiptAfter.DeliveryRecorded, "reconnect sees applied receipt without replay");
                            finish.Set(); AssertTrue(run.Wait(5000) && owner.RunsDrained.Wait(5000), "steered run completes");
                            AssertEqual(RunLifecycle.Completed, run.Result.Summary.Lifecycle, "kernel owns completed outcome");
                            var lateRetry = WorkspaceBridgeCall(bridge, BridgeToken(bridge), "submitProjectChat", request);
                            AssertTrue((bool)lateRetry["ok"] &&
                                (string)lateRetry["payload"]["inputReceipt"]["InputId"] == receipt.InputId,
                                "duplicate steer after completion returns the original receipt without a new run");
                            if (scenario == "tool")
                            {
                                AssertTrue(fileCheckExamples.SequenceEqual(new[] { true, false, true }),
                                    "show the ordered check example on intake and new instructions, once per decision");
                                fixtures["completed"] = JObject.FromObject(application.ProjectChat(request));
                            }
                        }
                        AssertTrue(server.Wait(5000), "scripted provider drains");
                        var contentText = lastRequest["messages"].ToString(Formatting.None);
                        AssertEqual(scenario == "stop" ? 0 : 1,
                            System.Text.RegularExpressions.Regex.Matches(contentText, "STEER_UNIQUE_MESSAGE").Count,
                            "actual model request includes consumed input exactly once, never an unapplied input");
                        AssertTrue(!File.Exists(Path.Combine(workspace.RootPath, "late.txt")), "late discarded model response has no file effect");
                        AssertEqual(expectedRequests, requests, "only expected model requests");
                    }
                    finally
                    {
                        finish.Set(); tool.Release.Set(); cancel.Cancel(); listener.Stop();
                        try { owner.CloseAsync().Wait(5000); server.Wait(5000); } catch { }
                    }
                }
            });
            var fixture = Environment.GetEnvironmentVariable("RNA_WORKSPACE_STEER_FIXTURE");
            if (!string.IsNullOrWhiteSpace(fixture))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fixture)));
                File.WriteAllText(fixture, fixtures.ToString(Formatting.Indented));
            }
        }

        private static void WorkspaceQueueUsesCommonOwner()
        {
            foreach (var stop in new[] { false, true }) WithPluginPaths(paths => {
                var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
                var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
                using (var listener = new HttpListener())
                using (var arrived = new ManualResetEventSlim())
                using (var finish = new ManualResetEventSlim())
                using (var cancel = new CancellationTokenSource())
                using (var owner = new WorkspaceConversationService(paths))
                using (var application = new PluginApplicationService(paths))
                {
                    var settings = new AppSettings { BaseUrl = "http://127.0.0.1:" + port, Model = "test-model",
                        StreamResponses = false, SmartChatTitles = false, AutoCompressContext = false };
                    var workspaceId = application.CreateProjectWorkspace(new ProjectConnectionRequest {
                        RootPath = Path.Combine(paths.Root, "queue") }).SelectedWorkspaceId;
                    var workspace = new WorkspaceStore(paths).OpenConnected(workspaceId);
                    var chat = application.CreateProjectChat(new ProjectChatRequest { WorkspaceId = workspaceId });
                    var requests = new System.Collections.Generic.List<string>();
                    listener.Prefixes.Add("http://127.0.0.1:" + port + "/"); listener.Start();
                    var server = Task.Run(async () => {
                        for (var index = 0; index < 2; index++)
                        {
                            var context = await listener.GetContextAsync().ConfigureAwait(false);
                            using (var reader = new StreamReader(context.Request.InputStream))
                                requests.Add(await reader.ReadToEndAsync().ConfigureAwait(false));
                            if (index == 0) { arrived.Set(); if (!finish.Wait(10000)) throw new TimeoutException("Queue response not released."); }
                            try { await SteeringReply(context, ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                                "No tools needed.", "Готово.", results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed)).ConfigureAwait(false); }
                            catch (Exception error) when (stop && index == 0 && (error is IOException || error is HttpListenerException || error is ObjectDisposedException)) { }
                        }
                    });
                    try
                    {
                        var run = owner.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest { SessionId = chat.SessionId,
                            RequestId = "first", Message = "FIRST" }, settings, () => "", cancellationToken: cancel.Token);
                        AssertTrue(arrived.Wait(5000), "first model request starts");
                        var initial = application.ProjectChat(new ProjectChatRequest { WorkspaceId = workspaceId, SessionId = chat.SessionId });
                        var store = new AttachmentStore(paths);
                        var draft = store.Import("queue.txt", "text/plain", Encoding.UTF8.GetBytes("queued original"), chat.SessionId);
                        store.SaveDraftMetadata(draft);
                        var queued = new ProjectChatRequest { WorkspaceId = workspaceId, SessionId = chat.SessionId,
                            Input = new WorkspaceSubmitInputRequest { SessionId = chat.SessionId, RequestId = "queued-once",
                                Enqueue = true, Message = "QUEUED", ResourceDraftIds = new System.Collections.Generic.List<string> { draft.Id } } };
                        var accepted = application.SubmitProjectChatAsync(queued, settings, () => "", CancellationToken.None).GetAwaiter().GetResult();
                        AssertTrue(accepted.InputReceipt.Queued && !accepted.InputReceipt.DeliveryRecorded &&
                            accepted.InputReceipt.RunId == null && accepted.State.RunId == initial.State.RunId,
                            "queue receipt proves intake without claiming delivery or a new run");
                        var pending = accepted.State.PendingInputs.Single();
                        AssertEqual(InputDelivery.Queue, pending.Delivery, "pending delivery stays Queue");
                        application.UpdateProjectChatInputAsync(new ProjectChatRequest { WorkspaceId = workspaceId, SessionId = chat.SessionId,
                            Inbox = new WorkspaceInboxCommand { SessionId = chat.SessionId, Action = WorkspaceInboxAction.Edit,
                                InputId = pending.Id, ExpectedRevision = pending.Revision, Text = "QUEUED_EDITED" } },
                            settings, () => "", CancellationToken.None).GetAwaiter().GetResult();
                        var duplicate = application.SubmitProjectChatAsync(queued, settings, () => "", CancellationToken.None).GetAwaiter().GetResult();
                        AssertEqual(accepted.InputReceipt.InputId, duplicate.InputReceipt.InputId, "retry keeps the original queued identity after edit");
                        AssertEqual(1, duplicate.Messages.Count(item => item.Role == "user"), "queue intake does not alter the running transcript");
                        var active = owner.ActiveChatRuns().Single();
                        AssertTrue(active.ChatId == chat.SessionId && active.RunId == initial.State.RunId && active.WorkspaceId == workspaceId,
                            "active run listing is independent of UI selection and history reads");
                        AssertTrue(!owner.StopActiveChatRun(workspaceId, chat.SessionId, "stale-run"), "menu cannot stop a replacement run");
                        if (stop) AssertTrue(owner.StopActiveChatRun(workspaceId, chat.SessionId, initial.State.RunId), "menu stops its exact run");
                        finish.Set();
                        AssertTrue(run.Wait(5000) && owner.RunsDrained.Wait(5000), "original run and automatic queue drain");
                        if (stop)
                        {
                            AssertEqual(RunLifecycle.Cancelled, run.Result.Summary.Lifecycle, "Stop cancels the first run");
                            var paused = application.ProjectChat(queued);
                            AssertTrue(paused.State.PendingInputs.Count == 1 && paused.Messages.Count(item => item.Role == "user") == 1,
                                "Stop retains queued input without automatic replay");
                            application.UpdateProjectChatInputAsync(new ProjectChatRequest { WorkspaceId = workspaceId, SessionId = chat.SessionId,
                                Inbox = new WorkspaceInboxCommand { SessionId = chat.SessionId, Action = WorkspaceInboxAction.Resume } },
                                settings, () => "", CancellationToken.None).GetAwaiter().GetResult();
                            AssertTrue(application.Conversations.RunsDrained.Wait(5000), "explicit resume drains retained queue");
                        }
                        AssertTrue(server.Wait(5000), "exactly two model requests complete: " + JsonConvert.SerializeObject(run.Result.Summary) +
                            "; queue=" + new ConversationInputJournal(new ChatStore(paths))
                                .Read(owner.GetSession(workspace, chat.SessionId), false).LastOrDefault()?.Change.PauseReason);
                        var session = owner.GetSession(workspace, chat.SessionId);
                        var user = session.Messages.Single(item => item.Id == pending.Id);
                        AssertTrue(user.RunId != initial.State.RunId && user.Content == "QUEUED_EDITED" &&
                            Encoding.UTF8.GetString(store.ReadBytes(user.Attachments.Single())) == "queued original",
                            "next run consumes the edited queued message and immutable attachment once");
                        AssertTrue(!requests[0].Contains("QUEUED_EDITED") && requests[1].Contains("QUEUED_EDITED"), "queue never steers the first model request");
                    }
                    finally { finish.Set(); cancel.Cancel(); listener.Stop(); }
                }
            });
        }

        private static async Task SteeringReply(HttpListenerContext context, string content)
        {
            var bytes = Encoding.UTF8.GetBytes(new JObject { ["choices"] = new JArray(new JObject {
                ["message"] = new JObject { ["content"] = content } }) }.ToString(Formatting.None));
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            context.Response.Close();
        }

        private static void WorkspaceSteerRecovery()
        {
            foreach (var persisted in new[] { false, true }) WithPluginPaths(paths =>
            {
                using (var application = new PluginApplicationService(paths))
                {
                    var workspaceId = application.CreateProjectWorkspace(new ProjectConnectionRequest {
                        RootPath = Path.Combine(paths.Root, "recovery") }).SelectedWorkspaceId;
                    var workspace = new WorkspaceStore(paths).OpenConnected(workspaceId);
                    var session = application.Conversations.CreateSession(workspace, "Recovery");
                    var store = application.Conversations.ConversationStore;
                    store.Commit(session, new ConversationCommit());
                    var events = (IEventStore)store;
                    var journal = new ConversationInputJournal(events);
                    var input = new ConversationInput { Id = "steer-input", OperationId = "steer-operation",
                        Revision = 1, AcceptedRunId = "original-run", RequestFingerprint = "fixture",
                        Text = "Retained steer", Status = ConversationInputStatus.Pending, Delivery = InputDelivery.Steer,
                        CreatedUtc = DateTime.UtcNow, DocumentRuntimeKey = workspaceId };
                    journal.Append(session, new ConversationInputEvent { Input = input });
                    input.Revision++; input.Status = ConversationInputStatus.Delivering;
                    journal.Append(session, new ConversationInputEvent { Input = input });
                    if (persisted)
                    {
                        var message = new ChatMessage { Id = input.Id, RunId = input.AcceptedRunId, Role = "user", Content = input.Text };
                        session.Messages.Add(message); store.Commit(session, ConversationCommit.UserInput(message));
                    }
                    var recovered = application.Conversations.PrepareResume(workspace, session.Id);
                    var receipt = application.Conversations.ReadInputReceipt(recovered, input.OperationId);
                    AssertEqual(persisted, receipt.DeliveryRecorded, "recovery only acknowledges a persisted exact user message");
                    AssertTrue(receipt.Steering, "recovery retains intake kind");
                    AssertEqual(persisted ? 0 : 1, application.Conversations.ReadState(workspace, recovered).PendingInputs.Count,
                        "unapplied body remains visible after restart");
                    if (!persisted)
                    {
                        var inbox = new ConversationInboxService(events);
                        inbox.Resume(recovered);
                        AssertTrue(!inbox.TryStartWorker(recovered) && inbox.TakeNext(recovered) == null,
                            "exact-run input cannot become a queued new task");
                        recovered.LastRun = new ChatRunRecord { RunId = "another-run" };
                        inbox.Bind(recovered);
                        AssertTrue(!inbox.HasRunInput(recovered) && inbox.TakeRunInput(recovered).Count == 0,
                            "a later run cannot consume retained steering");
                    }
                }
            });
        }

        private sealed class WorkspaceSteeringRead : IReadOnlyToolHandler, IDisposable
        {
            internal readonly ManualResetEventSlim Entered = new ManualResetEventSlim();
            internal readonly ManualResetEventSlim Release = new ManualResetEventSlim();
            internal CancellationToken Token;
            public async Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken token)
            {
                Token = token; Entered.Set();
                await Task.Run(() => { if (!Release.Wait(10000)) throw new TimeoutException("Read not released."); }).ConfigureAwait(false);
                return new ToolHandlerResult(ToolResult.Ok("Read complete", "{}"), ToolEffectEvidence.None);
            }
            public void Dispose() { Entered.Dispose(); Release.Dispose(); }
        }
    }
}
