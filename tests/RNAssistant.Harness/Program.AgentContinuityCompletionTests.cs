using RNAssistant.Core.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Storage;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Office;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void AgentContinuityReadPresentation()
        {
            WithTempPaths(paths => {
                var payloads = new ChatBlobStore(paths);
                var store = new ChatStore(paths);
                var session = store.Create("Excel", "read-presentation", "Book", "Read");
                foreach (var size in new[] { 3563, 10000, 40000 })
                {
                    var data = JsonConvert.SerializeObject(new { kind = "resource-read", representation = "source",
                        text = new string('x', size), returnedCharacters = size, complete = true });
                    var activity = SummaryActivity("core.read", data, "read" + size);
                    activity.RunId = "run";
                    session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ExcludeFromModelContext = true, Activity = activity });
                }
                store.Save(session);
                var loaded = store.Load(session.Id);
                foreach (var message in loaded.Messages.Where(m => m.Activity != null))
                {
                    var activity = message.Activity;
                    var size = activity.ResultSummary.ReturnedCharacters.Value;
                    AssertEqual("source", activity.ResultSummary.Representation, "summary survives event replay");
                    AssertTrue(size < 8192 || activity.DataJson == null && activity.ResultPayload != null, "large body is externalized");
                    var preview = new ToolResultPresentationService(null, payloads).Read(loaded, "run", activity.ToolCallId);
                    var block = preview.Blocks.OfType<ToolTextBlockDto>().Single();
                    AssertTrue(block.Text.StartsWith(new string('x', Math.Min(size, 12000))), "exact retained body supplies bounded preview");
                    if (activity.ResultPayload == null) continue;
                    activity.ResultPayload = new PayloadRef(new string('e', 64), 20000, "application/json");
                    var missing = new ToolResultPresentationService(null, payloads).Read(loaded, "run", activity.ToolCallId);
                    AssertContains(missing.Blocks.OfType<ToolTextBlockDto>().Single().Text, "недоступно", "missing CAS is explicit");
                    AssertEqual(size, activity.ResultSummary.ReturnedCharacters.Value, "missing body does not rewrite the read outcome");
                }
                var cases = new[] {
                    new { Tool = "core.find", Name = "find-empty", Data = JsonConvert.SerializeObject(new
                        { items = new object[0], total = 0, complete = true }), Count = (int?)0, Rows = (int?)null,
                        Complete = true, Partial = false, Representation = (string)null },
                    new { Tool = "core.find", Name = "find-partial", Data = JsonConvert.SerializeObject(new
                        { items = new[] { new { target = "document: A" } }, total = 1, complete = false,
                            unavailableScopes = new[] { "document" } }), Count = (int?)1, Rows = (int?)null,
                        Complete = false, Partial = true, Representation = (string)null },
                    new { Tool = "core.read", Name = "read-empty", Data = JsonConvert.SerializeObject(new
                        { kind = "resource-read", representation = "text", text = "", returnedCharacters = 0, complete = true }), Count = (int?)null, Rows = (int?)null,
                        Complete = true, Partial = false, Representation = "text" },
                    new { Tool = "core.read", Name = "read-partial", Data = JsonConvert.SerializeObject(new
                        { kind = "resource-read", representation = "table", table = new { rows = new[] { new { value = 1 } } }, complete = false }), Count = (int?)null, Rows = (int?)1,
                        Complete = false, Partial = false, Representation = "table" },
                    new { Tool = "core.tools.search", Name = "cap-empty", Data = JsonConvert.SerializeObject(new
                        { kind = "capability-search", items = new object[0], total = 0, complete = true }), Count = (int?)0, Rows = (int?)null,
                        Complete = true, Partial = false, Representation = (string)null },
                    new { Tool = "core.tools.search", Name = "cap-incomplete", Data = JsonConvert.SerializeObject(new
                        { kind = "capability-search", items = new[] { new { id = "sample" } }, total = 2, complete = false }), Count = (int?)1, Rows = (int?)null,
                        Complete = false, Partial = false, Representation = (string)null },
                    new { Tool = "core.tools.read", Name = "cap-read", Data = JsonConvert.SerializeObject(new
                        { kind = "skill", complete = true, bodyMarkdown = "" }), Count = (int?)null, Rows = (int?)null,
                        Complete = true, Partial = false, Representation = "skill" },
                    new { Tool = "core.tools.read", Name = "cap-reference", Data = JsonConvert.SerializeObject(new
                        { kind = "reference", complete = false, returnedChars = 5, content = "hello" }), Count = (int?)null, Rows = (int?)null,
                        Complete = false, Partial = false, Representation = "reference" }
                };
                foreach (var item in cases)
                {
                    var activity = SummaryActivity(item.Tool, item.Data, item.Name);
                    AssertTrue(activity.ResultSummary != null, item.Name + " has a typed summary");
                    AssertEqual(item.Count, activity.ResultSummary.ReturnedItems, item.Name + " count");
                    AssertEqual(item.Rows, activity.ResultSummary.ReturnedRows, item.Name + " rows");
                    AssertEqual(item.Complete, activity.ResultSummary.Complete, item.Name + " coverage");
                    AssertEqual(item.Partial, activity.ResultSummary.Partial, item.Name + " unavailable-source flag");
                    AssertEqual(item.Representation, activity.ResultSummary.Representation, item.Name + " representation");
                    session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ExcludeFromModelContext = true, Activity = activity });
                }
                var large = new[] {
                    new { Tool = "core.find", Name = "large-find", Data = JsonConvert.SerializeObject(new
                        { items = new[] { new { target = "document: A" } }, total = 1, complete = false,
                            unavailableScopes = new[] { "document" }, padding = new string('x', 130000) }) },
                    new { Tool = "core.read", Name = "large-read", Data = JsonConvert.SerializeObject(new
                        { kind = "resource-read", representation = "source", text = new string('x', 130000), returnedCharacters = 130000, complete = false }) },
                    new { Tool = "core.tools.search", Name = "large-cap-search", Data = JsonConvert.SerializeObject(new
                        { kind = "capability-search", items = new[] { new { id = "sample" } }, total = 2, complete = false, padding = new string('x', 130000) }) },
                    new { Tool = "core.tools.read", Name = "large-cap-read", Data = JsonConvert.SerializeObject(new
                        { kind = "skill", complete = true, bodyMarkdown = new string('x', 130000) }) }
                };
                foreach (var item in large)
                {
                    AssertTrue(item.Data.Length > 128000, item.Name + " crosses transcript bound");
                    var activity = SummaryActivity(item.Tool, item.Data, item.Name);
                    AssertTrue(activity.ResultSummary != null, item.Name + " retains typed metadata");
                    AssertTrue(JObject.Parse(activity.DataJson).Value<bool>("truncated"), item.Name + " transcript is bounded");
                    session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ExcludeFromModelContext = true, Activity = activity });
                }
                var readContext = new ToolRuntimeFixture().Context(toolId: "core.read");
                var originalRead = ToolResult.Ok("Read", large[1].Data);
                var readRecord = new ToolExecutionRecord(readContext, ToolExecutionOutcome.Ok,
                    readContext.StartedUtc, "Read", result: originalRead);
                var prepared = new ToolResultMaterialization(originalRead);
                prepared.ReplaceResult(ToolResult.Ok("Prepared", "{\"externalized\":true}"));
                var projectedRead = ToolRunResultFactory.Create(readRecord, prepared);
                AssertEqual(130000, projectedRead.ResultSummary.ReturnedCharacters.Value,
                    "summary comes from terminal data before request-local replacement");
                AssertEqual("{\"externalized\":true}", projectedRead.DataJson,
                    "request-local data remains separate from summary");
                AssertEqual(large[1].Data, readRecord.Result.DataJson, "durable terminal data stays exact");
                var mediaData = JsonConvert.SerializeObject(new
                    { kind = "resource-read", representation = "media", complete = true, hydratedForNextModelStep = true });
                var media = SummaryActivity("core.read", mediaData, "media");
                AssertTrue(!media.ResultSummary.HydratedForNextModelStep,
                    "raw result data cannot claim request-local media hydration");
                var mediaContext = new ToolRuntimeFixture().Context(toolId: "core.read");
                var mediaResult = ToolResult.Ok("Read", mediaData);
                var mediaRecord = new ToolExecutionRecord(mediaContext, ToolExecutionOutcome.Ok,
                    mediaContext.StartedUtc, "Read", result: mediaResult);
                var mediaPrepared = new ToolResultMaterialization(mediaResult, new[] { new ChatAttachment {
                    Kind = "image", FileName = "pixel.png", ContentType = "image/png" } });
                AssertTrue(!ToolRunResultFactory.Create(mediaRecord, mediaPrepared).ResultSummary.HydratedForNextModelStep,
                    "pending attachments do not confirm preparation before routing");
                media = AgentTranscript.CreateToolActivity(new ToolInvocation { ToolId = "core.read",
                    ToolCallId = "media" }, ToolRunResultFactory.Create(mediaRecord, mediaPrepared,
                        ResourceMediaMessages.Create(mediaPrepared)), "tool");
                AssertTrue(media.ResultSummary.HydratedForNextModelStep,
                    "actual request-local attachment is retained separately from effects");
                AssertTrue(media.ExecutionEvidence == null, "summary does not invent effect evidence");
                var legacy = new ChatActivity { Kind = "tool", ToolId = "core.read", ToolCallId = "legacy",
                    ReadSummary = new ResourceReadSummary { Representation = "source", ReturnedCharacters = 12, Complete = false } };
                session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ExcludeFromModelContext = true, Activity = legacy });
                store.Save(session);
                loaded = store.Load(session.Id);
                AssertEqual(12, loaded.Messages.Last().Activity.ReadSummary.ReturnedCharacters.Value,
                    "legacy read summary survives replay");
                AssertTrue(loaded.Messages.Last().Activity.ResultSummary == null,
                    "replay does not synthesize a new summary from old business JSON");
                foreach (var name in cases.Select(item => item.Name).Concat(large.Select(item => item.Name)))
                    AssertTrue(loaded.Messages.Any(message => message.Activity?.ToolCallId == name &&
                        message.Activity.ResultSummary != null), name + " summary survives replay");
            });
        }

        private static ChatActivity SummaryActivity(string toolId, string data, string callId)
        {
            var context = new ToolRuntimeFixture().Context(toolId: toolId);
            var terminal = ToolResult.Ok("Read", data);
            var record = new ToolExecutionRecord(context, ToolExecutionOutcome.Ok,
                context.StartedUtc, "Read", result: terminal);
            var projected = ToolRunResultFactory.Create(record);
            AssertEqual(data, projected.DataJson, callId + " preserves the raw result");
            return AgentTranscript.CreateToolActivity(new ToolInvocation {
                ToolId = toolId, ToolCallId = callId }, projected, "tool");
        }

        private static void AgentContinuityTaskContext()
        {
            WithTempPaths(paths => {
                var chats = new ChatStore(paths);
                var session = chats.Create("Excel", "task-context", "Book", "Tasks");
                var service = new TaskListService();
                AssertTrue(service.Set(session, "Fix CSS and JS", new List<ChatTaskStep> {
                    new ChatTaskStep { Text = "Fix styles" }, new ChatTaskStep { Text = "Fix script" }
                }, () => {}).Success, "plan can precede source discovery");
                var original = session.Artifacts.Last().InlineText;
                AssertTrue(service.Set(session, "Restore slider", new List<ChatTaskStep> {
                    new ChatTaskStep { Text = "Fix styles", Status = "completed", Note = "CSS applied." },
                    new ChatTaskStep { Text = "Inspect script", Status = "completed", Note = "Reviewed JS; no edit needed." },
                    new ChatTaskStep { Text = "Verify dragging", Status = "pending" }
                }, () => {}, "Inspection changed the proposed implementation.").Success, "model can revise plan and explain no-op");
                var marker = new ChatMessage { Role = "user", Content = "Continue" };
                session.Messages.Add(marker);
                var checkpoint = new ContextCheckpoint { ThroughMessageId = marker.Id };
                session.ContextCheckpoints.Add(checkpoint); session.ActiveContextCheckpointId = checkpoint.Id;
                chats.Save(session);
                session = chats.Load(session.Id);
                var runtime = RuntimeMetadata(ConversationPromptComposer.BuildRuntimeContext("agent", null, new ToolCatalogEntry[0], new SkillDefinition[0], null, session));
                var task = runtime["active_task_list"];
                AssertEqual("Restore slider", (string)task["goal"], "latest revised goal survives compaction and persistence");
                AssertEqual("agent_assessment", (string)task["statusSource"], "assessment is distinct from authoritative tool receipts");
                AssertEqual("Reviewed JS; no edit needed.", (string)task["steps"][1]["note"], "rationale survives independently of history");
                AssertEqual("pending", (string)task["steps"][2]["status"], "remaining verification is pinned");
                AssertEqual(original, session.Artifacts.First().InlineText, "replanning retains previous plan history");
                AssertTrue(service.CloseActive(session, "blocked", null, () => {}, "Need browser access").Success, "blocker can be saved outside a live run");
                chats.Save(session); session = chats.Load(session.Id);
                AssertEqual("Need browser access", TaskListService.Active(session).Blocker, "blocker survives reload");
                AssertTrue(service.UpdateStatuses(session, null, new List<TaskListStatusUpdate> {
                    new TaskListStatusUpdate { Index = 3, Status = "in_progress", Note = "Browser access is available." }
                }, () => {}).Success, "agent can resume without a run-bound blocker handshake");
                AssertEqual("active", TaskListService.Active(session).Status, "progress resumes plan");
                AssertTrue(TaskListService.Active(session).Blocker == null, "resolved blocker does not remain current");
                AssertEqual("Inspection changed the proposed implementation.", TaskListService.Active(session).Reason,
                    "resuming preserves plan rationale without keeping the resolved blocker as its reason");
            });
        }

        private static void AgentContinuityBlockedFinal()
        {
            foreach (var blocked in new[] { false, true })
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                Func<JObject, string> taskCall = args => ModelProtocolWire.WriteAcceptedCall(
                    "Update the saved task state.", "Сохраняю состояние задачи.",
                    new ConversationToolCall { Name = TaskListToolCatalog.SetToolId, Arguments = args });
                var responses = new Queue<string>(new[] {
                    LoadToolSchemaResponse(TaskListToolCatalog.SetToolId),
                    taskCall(new JObject { ["action"] = "save", ["goal"] = "Two deliverables", ["steps"] = new JArray(
                        new JObject { ["text"] = "First result" }, new JObject { ["text"] = "Second result" }) }) });
                if (blocked) responses.Enqueue(taskCall(new JObject { ["action"] = "close", ["outcome"] = "blocked", ["reason"] = "Need the missing input" }));
                var session = NewSession(adapter);
                var firstFinishSent = false;
                var requests = new List<IReadOnlyList<ChatMessage>>();
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) => {
                    requests.Add(messages.ToList());
                    string content;
                    if (responses.Count > 0) content = responses.Dequeue();
                    else if (!firstFinishSent)
                    {
                        content = ScriptedVerifiedFinish(session, "Report the unfinished deliverables.",
                            "Нужны исходные данные; результаты ещё не готовы.", "Deliverables remain unfinished.",
                            blocked ? new[] { TaskListToolCatalog.SetToolId, TaskListToolCatalog.SetToolId }
                                : new[] { TaskListToolCatalog.SetToolId });
                        firstFinishSent = true;
                    }
                    else content = ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                        "Answer the follow-up about remaining work.", "Нужны исходные данные; результаты ещё не готовы.",
                        results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed);
                    return Task.FromResult(new LlmCompletionResult { Content = content });
                });
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var completed = service.ExecuteAsync(ChatModes.Agent, "Подготовь два результата.", session, NewContext(adapter),
                    new AppSettings(), tools, (Action<string, string, ChatActivity>)null, null).GetAwaiter().GetResult();
                AssertEqual(AgentResponseStatuses.Completed, completed.ResponseStatus, "an open or blocked list does not override model final");
                AssertEqual(blocked ? 4 : 3, requests.Count, "no forced corrective continuation");
                var activeId = session.ActiveTaskListArtifactId;
                var task = TaskListService.Active(session);
                AssertEqual(blocked ? "blocked" : "active", task.Status, "final retains exact task state");
                AssertTrue(task.Steps.All(step => step.Status == "pending"), "ending the answer does not complete deliverables");
                var next = service.ExecuteAsync(ChatModes.Agent, "Что ещё осталось?", session, NewContext(adapter),
                    new AppSettings(), tools, (Action<string, string, ChatActivity>)null, null).GetAwaiter().GetResult();
                AssertEqual(AgentResponseStatuses.Completed, next.ResponseStatus, "next run can answer about work without a task-list ritual");
                AssertEqual(blocked ? 5 : 4, requests.Count, "next final also does not force a recovery loop");
                AssertEqual(activeId, session.ActiveTaskListArtifactId, "new run does not change saved plan");
                AssertContains(FlattenSimple(requests.Last()), "Second result", "unfinished work reaches next run context");
                if (blocked) AssertContains(FlattenSimple(requests.Last()), "Need the missing input", "saved blocker reaches next run context");
            });
        }

        private static void AgentContinuityTwoFileLoop(string responseMode)
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var session = NewSession(adapter);
                var skill = BuiltInSkillProvider.GetSkills(adapter).Single(item => item.Id == "skills.html.workspace.authoring");
                var profile = new AppSettings { AgentResponseMode = responseMode, ContextWindowOverrideTokens = 32768,
                    MaxTokens = 4096, AutoCompressContext = false };
                foreach (var file in new[] { new[] { "index.html", "html", "<!doctype html><html><head><title>Test</title></head><body><main>Chart</main></body></html>" },
                    new[] { "styles.css", "css", "body{color:red}" }, new[] { "app.js", "script", "const zoom = false;" } })
                    executor.MutateLocalResources(session, HtmlWorkspaceToolCatalog.WriteFileToolId, null,
                        () => HtmlWorkspaceToolService.UpsertFile(session, file[0], file[1], file[2], true));
                var cssTarget = executor.ResourceGateway.Find(session, "styles.css", "html").Items.Single(i => i.Type == "HTML file").Target;
                var jsTarget = executor.ResourceGateway.Find(session, "app.js", "html").Items.Single(i => i.Type == "HTML file").Target;
                Func<string, JObject, string> call = (tool, args) => ModelProtocolWire.WriteAcceptedCall(
                    "Complete the next workflow step.", "Выполняю следующий шаг.",
                    new ConversationToolCall { Name = tool, Arguments = args });
                var close = call(TaskListToolCatalog.SetToolId, new JObject { ["action"] = "close", ["outcome"] = "completed",
                    ["updates"] = new JArray(new JObject { ["index"] = 1, ["status"] = "completed" }, new JObject { ["index"] = 2, ["status"] = "completed", ["note"] = "Reviewed JS; no change needed." }) });
                var responses = new Queue<string>(new[] {
                    call(ResourceToolCatalog.ReadToolId, new JObject { ["target"] = cssTarget, ["representation"] = "source" }),
                    call(ResourceToolCatalog.ReadToolId, new JObject { ["target"] = jsTarget, ["representation"] = "source" }),
                    LoadToolSchemaResponse(TaskListToolCatalog.SetToolId),
                    call(TaskListToolCatalog.SetToolId, new JObject { ["action"] = "save", ["goal"] = "Restore chart appearance",
                        ["steps"] = new JArray(new[] { cssTarget, jsTarget }.Select(target => new JObject { ["text"] = target })) }),
                    LoadSkillResponse(skill.Id),
                    call(ResourceMutationToolCatalog.Write, new JObject { ["target"] = cssTarget, ["content"] = "body{color:blue}" }),
                    close });
                var requests = new List<IReadOnlyList<ChatMessage>>();
                var service = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) => {
                    requests.Add(messages.ToList());
                    AssertEqual(responseMode, options.ResponseFormat, "the requested transport stays active");
                    AssertTrue(ModelContextBudget.EstimateRequestTokens(requests.Last(), options, settings) <=
                        ModelContextBudget.InputBudgetTokens(settings), "each complete HTML request fits the 32K profile");
                    if (requests.Count == 6)
                    {
                        var context = FlattenSimple(messages);
                        AssertContains(context, "body{color:red}", "the CSS source survives skill selection");
                        AssertContains(context, "const zoom = false;", "the JS source survives skill selection");
                    }
                    if (requests.Count >= 6)
                    {
                        var selected = "SELECTED_SKILL " + skill.Id + "\n" + skill.BodyMarkdown;
                        AssertTrue(requests.Last().Any(item => item.Content == selected), "the full HTML skill reaches the model");
                        var callable = session.LastContextReceipt.Arsenal.Tools.Select(item => item.Id).ToArray();
                        AssertTrue(skill.Package.RequiredTools.All(tool => callable.Contains(tool.Id)), "all HTML tools remain callable");
                        AssertTrue(AgentCommunicationToolCatalog.GetTools().All(tool => callable.Contains(tool.Id)),
                            "the full collaboration surface remains callable");
                    }
                    return Task.FromResult(new LlmCompletionResult { Content = responses.Count > 0
                        ? responses.Dequeue()
                        : ScriptedVerifiedFinish(session, "Report the completed CSS change and JS review.",
                            "Изменён CSS; JS проверен, правка не потребовалась.", "CSS updated and JS reviewed.",
                            ResourceToolCatalog.ReadToolId, ResourceToolCatalog.ReadToolId,
                            ResourceMutationToolCatalog.Write) });
                });
                var completed = service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Проверь CSS и JS и исправь оформление графика.", session, NewContext(adapter), profile,
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(),
                    (Action<string, string, ChatActivity>)null, null).GetAwaiter().GetResult();
                if (completed.ResponseStatus != AgentResponseStatuses.Completed)
                    foreach (var message in session.Messages) {
                        ToolResultWireReadResult wire; string error;
                        if (ToolResultHistoryReader.TryRead(message, out wire, out error))
                            Console.WriteLine(wire.Name + ": " + wire.Result.Status + " " + wire.Result.Message);
                    }
                AssertEqual(AgentResponseStatuses.Completed, completed.ResponseStatus,
                    "native loop accepts reasoned completion without a redundant JS edit (requests=" + requests.Count + "; " + completed.AssistantText + ")");
                AssertEqual(8, requests.Count, "no extra read, edit or completion repair is required");
                AssertContains(FlattenSimple(requests.Last()), "Reviewed JS; no change needed.", "assessment rationale reaches the next model request");
                AssertTrue(string.IsNullOrEmpty(session.ActiveTaskListArtifactId), "explicit model close archives its plan");
                var write = session.Messages.Single(message => message.Activity?.ToolId == ResourceMutationToolCatalog.Write).Activity;
                AssertEqual("completed", write.Status, "the single planned write succeeds: " + write.ResultMessage);
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
                AssertEqual("const zoom = false;", session.HtmlWorkspace.Files.Single(f => f.Path == "app.js").Content, "JS remains unchanged");
                AssertEqual("body{color:blue}", session.HtmlWorkspace.Files.Single(f => f.Path == "styles.css").Content, "CSS change was actually applied");
            });
        }

        private static void AgentContinuitySourceRecovery()
        {
            WithTempPaths(paths => {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession(); var scope = authority.Scope(session, false);
                var body = "alpha\r\nbeta\rgamma\ndelta\n" + new string('z', 40000);
                var evidence = PublishContinuitySource(store, payloads, scope, "lines", body);
                var snapshot = new ModelAuthoritySnapshot(authority.CaptureMany(new[] { scope }), "pack", new SkillCatalogSnapshot(null), null, 0);
                {
                    var result = ContinuityResult("large", "core.read", ToolResult.Ok("Read", JsonConvert.SerializeObject(new {
                        kind = "resource-read", target = "Source lines", text = body, complete = true })), ToolResultRoles.User);
                    result.ResourceEvidence.Add(evidence);
                    result.ResultPayload = PayloadRef.FromBlob(payloads.StoreText(result.Content, "application/json"));
                    var compiled = new ModelContextCompiler(payloads, projection: ModelToolResultProjection.Instance).Compile(snapshot, new ChatMessage[0], new[] { ContinuityCall(result), result }, null, new ToolCatalogEntry[0], new AppSettings(), 1000);
                    AssertEqual(2, compiled.Messages.Count, "body omission retains the latest pair");
                    var receipt = compiled.Messages.Last();
                    ToolResultWireReadResult wire; string error;
                    AssertTrue(ToolResultHistoryReader.TryRead(receipt, out wire, out error), "omitted source is a valid terminal result");
                    AssertEqual(ToolResultStatus.Ok, wire.Result.Status, "oversized read keeps its actual outcome");
                    AssertEqual(ToolResultRoles.User, receipt.Role, "source omission keeps the user transport role");
                    AssertEqual("large", receipt.ToolCallId, "source omission keeps call correlation");
                    AssertContains(receipt.Content, "startLine/lineCount", "model can recover using bounded lines");
                    AssertTrue(compiled.Messages.All(m => m.ResourceEvidence.Count == 0), "omitted body gives no overwrite authority");
                }
                var gateway = new ResourceGatewayService(null, null, null, authority: authority);
                var selected = gateway.ReadLines(session, evidence.Resource, "text", 2, 2);
                AssertEqual("beta\rgamma\n", selected.Result.Text, "line selection preserves mixed newlines exactly");
                AssertTrue(!selected.Result.Complete && selected.Result.Coverage.Kind == ResourceCoverageKinds.CharacterRange, "excerpt cannot become whole-source evidence");
                AssertEqual(7, selected.Result.Offset, "coverage uses original character coordinates");
                var excerptEvidence = gateway.Evidence(session, selected.Result).Single();
                AssertTrue(!excerptEvidence.Complete && excerptEvidence.Coverage.Kind == ResourceCoverageKinds.CharacterRange,
                    "retaining an excerpt never upgrades its evidence to a whole read");
                AssertEqual(selected.Result.Text, payloads.ReadText(excerptEvidence.Payload.ToBlobReference()), "only excerpt bytes enter observed payload");
                AssertEqual("resource_lines_too_large", RuntimeThrows<ResourceRequestException>(() => gateway.ReadLines(session, evidence.Resource, "text", 5, 1)).ErrorCode, "oversized line fails with actionable recovery");
                var tailStart = body.IndexOf('z') + 32000;
                var characters = gateway.ReadCharacters(session, evidence.Resource, "text", tailStart, 32000);
                AssertEqual(new string('z', 8000), characters.Result.Text,
                    "a long single line remains readable from an exact character offset");
                var charProjection = ResourceReadProjection.FromCharacters(characters.Result,
                    "Source lines", "file", "document", tailStart, 32000);
                var visible = ModelResultProjection.ProjectResourceData(ResourceToolCatalog.ReadToolId,
                    JObject.FromObject(charProjection));
                AssertTrue((bool)visible["selectionComplete"] && !(bool)visible["complete"] &&
                    (int)visible["startChar"] == tailStart && (int)visible["requestedCharacters"] == 32000 &&
                    (int)visible["coverage"]["start"] == tailStart &&
                    (int)visible["coverage"]["end"] == body.Length,
                    "selected characters report requested window, actual EOF and no whole-source claim");
                var charEvidence = gateway.Evidence(session, characters.Result).Single();
                AssertTrue(!charEvidence.Complete && charEvidence.Coverage.Kind == ResourceCoverageKinds.CharacterRange,
                    "character excerpt cannot authorize a whole-source write");
                AssertEqual(characters.Result.Text, payloads.ReadText(charEvidence.Payload.ToBlobReference()),
                    "only selected characters enter observed payload");
                characters.Result.Coverage = new ResourceCoverage(ResourceCoverageKinds.CharacterRange,
                    start: tailStart, end: body.Length - 1);
                RuntimeThrows<InvalidOperationException>(() => ResourceReadProjection.FromCharacters(
                    characters.Result, "Source lines", "file", "document", tailStart, 32000));
                var unicode = PublishContinuitySource(store, payloads, scope, "unicode", "A\uD83D\uDE00B");
                AssertEqual("\uD83D\uDE00", gateway.ReadCharacters(session, unicode.Resource, "text", 1, 2).Result.Text,
                    "a complete surrogate pair is readable");
                AssertEqual("resource_chars_invalid", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ReadCharacters(session, unicode.Resource, "text", 1, 1)).ErrorCode,
                    "selection cannot end inside a surrogate pair");
                AssertEqual("resource_chars_invalid", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ReadCharacters(session, unicode.Resource, "text", 2, 1)).ErrorCode,
                    "selection cannot start inside a surrogate pair");
                var schema = JObject.Parse(ResourceReadToolHandler.Descriptor.ParametersJson);
                var arguments = new JObject { ["target"] = "Source lines", ["representation"] = "text", ["startLine"] = 2, ["lineCount"] = 2 };
                string schemaError;
                AssertTrue(ToolSchemaSupport.ValidateArguments(arguments, schema, false, out schemaError), "schema admits bounded source lines");
                arguments["offset"] = 1;
                AssertTrue(!ToolSchemaSupport.ValidateArguments(arguments, schema, false, out schemaError), "line and row selectors cannot mix");
                arguments = new JObject { ["target"] = "Source lines", ["representation"] = "text",
                    ["startChar"] = tailStart, ["charCount"] = 32000 };
                AssertTrue(ToolSchemaSupport.ValidateArguments(arguments, schema, false, out schemaError),
                    "schema admits bounded character selection");
                arguments["startLine"] = 1;
                AssertTrue(!ToolSchemaSupport.ValidateArguments(arguments, schema, false, out schemaError),
                    "character and line selectors cannot mix");
            });
        }

        private static ResourceEvidence PublishContinuitySource(ResourceAuthorityStore store, ChatBlobStore payloads,
            ResourceAuthorityScopeId scope, string name, string body)
        {
            var identity = ResourceStateProvider.Identity(scope, name);
            var snapshot = store.Capture(scope); var previous = snapshot.GetHead(identity)?.Revision;
            var reference = new ResourceRef(identity.Uri, "r" + Guid.NewGuid().ToString("N"));
            var payload = PayloadRef.FromBlob(payloads.StoreText(body, "text/plain"));
            store.RegisterRevision(scope, new ResourceRevisionMetadata(reference, payload.Sha256, payload, previous, previous));
            store.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                new[] { new ResourceHeadChange(identity, snapshot.GetHead(identity), ResourceHeadState.Known(reference, snapshot.Generation + 1)) },
                previous == null ? AuthorityCommitReason.InitialObservation : AuthorityCommitReason.Restore));
            return new ResourceEvidence(name + reference.Revision, scope, reference, "text", ResourceCoverage.Whole(), true,
                snapshot.Generation + 1, payload, contentSha256: payload.Sha256);
        }
    }
}
