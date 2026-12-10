using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void WorkspacePlanScopedReads()
        {
            WithTempPaths(paths =>
            {
                var workspaces = new WorkspaceStore(paths);
                var workspace = workspaces.Open(System.IO.Path.Combine(paths.Root, "plans"));
                IConversationStore chats = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                var authority = new ResourceJournal(paths);
                var payloads = new ChatBlobStore(paths);
                var artifacts = new DocumentArtifactStore(authority, authority, payloads);
                var session = workspaces.CreateSession(chats, workspace, "Scoped read");
                var metadata = chats.ReadMetadata(session.Id);
                var planId = "plan_doc_" + new string('a', 64);
                var artifact = new ChatArtifact { Id = ChatResourceUri.CreateSnapshotId(planId, 1),
                    Kind = ChatArtifactKinds.PlanDocument, Revision = 1, Title = "Scoped plan",
                    InlineText = "# Workspace plan", MetadataJson = "{\"status\":\"draft\"}" };
                var retained = artifacts.RetainPlan(session, planId, artifact, "attempt", "operation", false);
                var exact = retained[0].Revision;
                RuntimeThrows<System.IO.InvalidDataException>(() => artifacts.Read(metadata, exact));
                var scope = DocumentArtifactStore.PlanScope(session);
                var heads = retained.Select(item =>
                {
                    var revision = item.Revision ?? new ResourceRef(item.Identity.Uri, item.ContentSha256);
                    if (item.Revision == null)
                        authority.RegisterRevision(scope, new ResourceRevisionMetadata(revision, item.ContentSha256,
                            item.Payload, dependencies: item.Dependencies));
                    return new ResourceHeadChange(item.Identity, null, ResourceHeadState.Known(revision, 1, "fixture"));
                }).ToArray();
                authority.Publish(ResourceAuthorityCommit.Create(scope, 0, null, heads, AuthorityCommitReason.DerivedPublication));
                var consumer = new RNAssistant.Runtime.WorkspacePlanService(paths, chats, payloads, workspace, session, artifacts, authority, authority);
                AssertEqual(artifact.InlineText, consumer.Read("plan: Scoped plan", 1, representation: "text").Result.Text,
                    "Workspace reads the exact published Plan through the scoped resource owner");
                var foreign = new ConversationMetadata(session.Id, session.Revision, session.Host, session.DocumentKey,
                    workspaceId: Guid.NewGuid().ToString("N"));
                RuntimeThrows<System.IO.InvalidDataException>(() => artifacts.InspectMetadata(foreign, exact));
                AssertEqual(metadata.Revision, chats.ReadMetadata(session.Id).Revision,
                    "historical resource reading does not save a partial conversation");
            });
        }

        private static ToolInvocation PlanWriteCommand(params object[] fields)
        {
            var input = new JObject();
            for (var index = 0; index < fields.Length; index += 2) input[Convert.ToString(fields[index])] = JToken.FromObject(fields[index + 1]);
            var command = Command(ResourceMutationToolCatalog.Write, "target", "plan: " + ((string)input["title"] ?? "Plan"),
                "content", PlanSourceDocument.Serialize(new PlanSourceDocument { Title = (string)input["title"] ?? "Plan",
                    Status = (string)input["status"] ?? "draft", Markdown = (string)input["markdown"] ?? "# Plan" }));
            if (input["id"] != null) command.Arguments["id"] = (string)input["id"];
            return command;
        }
        private static ToolInvocation PlanLifecycleCommand(ChatSession session, string id, params object[] fields)
        {
            var command = Command(id, "target", "plan: " + session.Artifacts.Single(item => item.Id == session.ActivePlanDocumentArtifactId).Title);
            for (var index = 0; index < fields.Length; index += 2) command.Arguments[Convert.ToString(fields[index])] = fields[index + 1];
            return command;
        }
        private static ToolCall PlanSourceCall(string id, string title, string markdown, string status)
        {
            var command = PlanWriteCommand("title", title, "markdown", markdown, "status", status);
            return new ToolCall(id, command.ToolId, JsonConvert.SerializeObject(command.Arguments));
        }

        private static void DocumentPlanSharedPublication()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var a = NewSession(adapter);
                a.Mode = ChatModes.Plan;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var create = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Shared plan", "markdown", "# Shared\nFirst exact body.", "status", "draft"), tools, new AppSettings(), false, false, a);
                AssertTrue(create.Success, "document Plan is published by the production runtime");
                var first = a.Artifacts.Single(item => item.Id == a.ActivePlanDocumentArtifactId);
                var planId = PlanDocumentService.PlanId(first);
                var exact = ChatResourceUri.CreateArtifactRevision(a, first);
                var paths = FixturePaths.Value;
                var artifacts = HtmlFixtureOwner(executor);
                var chats = OpenDocumentJournal(paths, a);
                chats.Commit(a, new ConversationCommit());
                var reopened = OpenDocumentJournal(paths, a).Load(a.Id);
                AssertEqual(first.Id, reopened.ActivePlanDocumentArtifactId, "selection survives even before an origin message is linked");
                var bodies = (IConversationArtifactBodyReader)chats;
                AssertTrue(bodies.LoadArtifactBody(reopened, first.Id), "the selected Plan loads on demand");
                AssertEqual(first.InlineText, reopened.Artifacts.Single(item => item.Id == first.Id).InlineText, "snapshot reload uses the document owner");

                var fork = NewSession(adapter);
                fork.DocumentAuthorityId = a.DocumentAuthorityId;
                fork.ParentSessionId = a.Id;
                ChatCloneService.PrepareForkResources(a, fork, bodies.LoadArtifactBody,
                    new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                AssertEqual(first.Id, fork.ActivePlanDocumentArtifactId, "fork keeps the selected document Plan independently of message history");
                AssertEqual(exact.Uri, ChatResourceUri.CreateArtifactRevision(fork, fork.Artifacts.Single(item => item.Id == first.Id)).Uri,
                    "fork keeps the same Plan snapshot rather than a copied identity");

                var b = ChatCloneService.CloneSessionSnapshot(a);
                b.Id = Guid.NewGuid().ToString("N");
                b.Messages.Clear();
                var empty = NewSession(adapter);
                empty.DocumentAuthorityId = a.DocumentAuthorityId;
                var discovery = executor.ResourceGateway.List(empty, "chat", null, null, 50);
                AssertTrue(discovery.Items.Any(item => item.Reference.Uri == exact.Uri), "empty second chat discovers the Plan");
                AssertEqual(first.InlineText, executor.ResourceGateway.Read(empty, new ResourceReadRequest {
                    Reference = exact, Representation = "text", MaxChars = 32000 }).Result.Text, "another chat reads the exact Plan");
                var update = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Shared plan", "markdown", "# Shared\nChanged in B.", "status", "ready"), tools, new AppSettings(), false, false, b);
                AssertTrue(update.Success, "second chat updates the selected shared Plan");
                Func<ChatSession, string, ToolRunResult> edit = (chat, markdown) =>
                {
                    var selected = chat.Artifacts.Single(item => item.Id == chat.ActivePlanDocumentArtifactId);
                    var command = PlanWriteCommand("title", selected.Title, "markdown", markdown, "status", "draft");
                    command.ExpectedArtifactId = selected.Id;
                    return executor.ExecuteManual(command, tools, new AppSettings(), false, false, chat);
                };
                var stale = edit(a, "# stale");
                AssertEqual("source_changed", stale.ErrorCode, "first chat cannot overwrite the newer document head");
                AssertEqual(2, artifacts.PlanHistory(a, planId).Count, "stale call adds no revision");
                AssertEqual(first.InlineText, executor.ResourceGateway.Read(empty, new ResourceReadRequest {
                    Reference = exact, Representation = "text", MaxChars = 32000 }).Result.Text, "old references retain their exact body");

                var c = ChatCloneService.CloneSessionSnapshot(b);
                c.Id = Guid.NewGuid().ToString("N");
                var writers = new[] { b, c }.Select((session, index) => Task.Run(() => edit(session, "# writer " + index))).ToArray();
                Task.WaitAll(writers);
                AssertEqual(1, writers.Count(task => task.Result.Success), "concurrent writers sharing one base publish one child");
                AssertEqual(1, writers.Count(task => task.Result.ErrorCode == "source_changed"), "the competing writer is rejected before dispatch: " +
                    string.Join(" | ", writers.Select(task => task.Result.ErrorCode + ": " + task.Result.Message)));
                AssertEqual(3, artifacts.PlanHistory(a, planId).Count, "document lineage remains linear");

                var independent = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Independent plan", "markdown", "# Separate", "status", "draft"), tools, new AppSettings(), false, false, empty);
                AssertTrue(independent.Success, "another chat can create an independent Plan in the same document");
                AssertEqual(3, artifacts.PlanHistory(a, planId).Count, "independent Plan does not replace the first lineage");
                var winner = new[] { b, c }.Single(session => session.Artifacts.Single(item => item.Id == session.ActivePlanDocumentArtifactId).Revision == 3);
                var independentWriters = new[] { winner, empty }.Select((session, index) => Task.Run(() => edit(session, "# Independent " + index))).ToArray();
                Task.WaitAll(independentWriters);
                AssertTrue(independentWriters.All(task => task.Result.Success), "concurrent edits to different Plans do not conflict on document generation");
                AssertEqual(4, artifacts.PlanHistory(a, planId).Count, "independent edits advance the shared Plan");
                AssertEqual(2, empty.Artifacts.Single(item => item.Id == empty.ActivePlanDocumentArtifactId).Revision,
                    "the second Plan advances its own lineage");
                AssertTrue(chats.Delete(a.Host, a.DocumentKey, a.Id), "delete the originating chat");
                var gc = JournalCasService(paths, StorageProtector.None).Collect();
                AssertTrue(gc.Completed && gc.Health.MissingBlobCount == 0, "document Plan metadata and bodies survive GC");
                var resources = new ResourceJournal(paths);
                var fresh = new DocumentArtifactStore(resources, resources, new ChatBlobStore(paths));
                AssertEqual(first.InlineText, fresh.Read(ConversationMetadata.From(empty), exact).InlineText, "origin deletion and a fresh store preserve historical Plan bytes");
                var foreign = NewSession(adapter);
                foreign.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                RuntimeThrows<System.IO.InvalidDataException>(() => fresh.Read(ConversationMetadata.From(foreign), exact));
                System.IO.File.Delete(executor.Payloads.PathFor(first.ContentSha256));
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() =>
                    executor.ResourceGateway.Read(empty, new ResourceReadRequest { Reference = exact, Representation = "text", MaxChars = 32000 })).ErrorCode,
                    "missing Plan body is explicit and never reconstructed from chat prose");
            });
        }

        private static void DocumentPlanFailedChatLink()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), paths: paths,
                    persistResourceFacts: (saved, commit) => { throw new System.IO.IOException("Injected Plan chat-link failure."); });
                var session = NewSession(adapter);
                session.Mode = ChatModes.Plan;
                var definition = executor.GetControllerTools().Single(item => item.Id == ResourceMutationToolCatalog.Write);
                var runtime = executor.CreateNativeRuntime(session, new[] { definition }, new AppSettings(), ChatModes.Plan, false);
                var call = PlanSourceCall("plan-link-failure", "Retained plan", "# Retained", "draft");
                var failure = RuntimeThrows<System.IO.IOException>(() => ExecuteNative(runtime, call, runtime.Describe(call)));
                AssertEqual("Injected Plan chat-link failure.", failure.Message, "failure follows publication");
                var resources = new ResourceJournal(paths);
                var fresh = new DocumentArtifactStore(resources, resources, new ChatBlobStore(paths));
                var artifact = fresh.List(ConversationMetadata.From(session)).Single(item => item.Kind == ChatArtifactKinds.PlanDocument);
                AssertEqual("# Retained", fresh.Read(ConversationMetadata.From(session), ChatResourceUri.CreateArtifactRevision(session, artifact)).InlineText,
                    "resource publication survives a subsequent failed chat save");
                var linkedRetry = ExecuteNative(runtime, call, runtime.Describe(call));
                AssertTrue(linkedRetry.Outcome != ToolExecutionOutcome.Ok && !linkedRetry.MayHaveDispatched, "retained selection cannot turn a replayed create into an update");
                session.ActivePlanDocumentArtifactId = null;
                session.Artifacts.Clear();
                var retry = ExecuteNative(runtime, call, runtime.Describe(call));
                AssertEqual(ToolDispatchEvidence.NotDispatched, retry.Evidence.Dispatch, "same creation attempt is not replayed");
                AssertTrue(retry.Outcome != ToolExecutionOutcome.Ok, "recovery identifies the retained publication");
                AssertEqual(1, fresh.List(ConversationMetadata.From(session)).Count, "failed chat-link recovery creates no duplicate Plan");
                session.Artifacts.Add(fresh.Read(ConversationMetadata.From(session), ChatResourceUri.CreateArtifactRevision(session, artifact)));
                session.ActivePlanDocumentArtifactId = artifact.Id;
                var update = PlanSourceCall("plan-update-link-failure", "Retained plan", "# Updated", "ready");
                RuntimeThrows<System.IO.IOException>(() => ExecuteNative(runtime, update, runtime.Describe(update)));
                session.Artifacts.Clear();
                session.ActivePlanDocumentArtifactId = null;
                var updateRetry = ExecuteNative(runtime, update, runtime.Describe(update));
                AssertTrue(updateRetry.Outcome != ToolExecutionOutcome.Ok, "a failed update cannot replay as creation after selection is lost");
                AssertEqual(2, fresh.List(ConversationMetadata.From(session)).Count, "only the two committed snapshots remain");
            });
        }

        private static void PlanModeFiltersMutationsAndKeepsPlanningTools()
        {
            AssertEqual(ChatModes.Plan, ChatModes.Normalize("PLAN"), "plan mode normalizes");
            AssertContains(ConversationPromptComposer.BuildInstruction(ChatModes.Plan, new AppSettings()),
                "core.tools.read", "Plan includes progressive capability policy");
            AssertContains(ConversationPromptComposer.BuildInstruction(ChatModes.Plan, new AppSettings()),
                "Save the active draft with core.write as soon as enough facts exist",
                "Plan requires the Markdown artifact");
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var selected = ConversationRunPolicy.For(ChatModes.Plan).SelectTools(tools);
                AssertTrue(selected.Any(item => item.Id == ResourceMutationToolCatalog.Write), "plan save available");
                AssertTrue(!selected.Any(item => item.Id == PlanDocumentToolCatalog.RestoreToolId || item.Id == PlanDocumentToolCatalog.DeleteToolId), "Plan excludes restore and delete");
                AssertTrue(NativeToolRuntimeAdapter.Owns(
                    ResourceMutationToolCatalog.Write),
                    "Plan document tools use the native ToolRuntime");
                var planPolicy = selected.Single(item =>
                    item.Id == ResourceMutationToolCatalog.Write).Policy;
                AssertTrue(planPolicy != null &&
                    planPolicy.Effect == ToolEffect.Write &&
                    planPolicy.Verification == ToolVerification.Tool &&
                    planPolicy.RequiresConfirmation &&
                    planPolicy.AllowedModes.SequenceEqual(new[] { "agent", "plan" }),
                    "Plan document carries exact source-owned verified-write policy");
                AssertTrue(selected.Any(item => item.Id == TaskListToolCatalog.SetToolId), "task list available");
                AssertTrue(selected.Any(item => item.Id == UserQuestionToolCatalog.AskToolId), "questions available");
                AssertTrue(NativeToolRuntimeAdapter.Owns(
                    UserQuestionToolCatalog.AskToolId),
                    "questions use the native ToolRuntime");
                var questionPolicy = selected.Single(item =>
                    item.Id == UserQuestionToolCatalog.AskToolId).Policy;
                AssertTrue(questionPolicy != null &&
                    questionPolicy.Effect == ToolEffect.Read &&
                    !questionPolicy.IndependentLocalRead &&
                    questionPolicy.AllowedModes.SequenceEqual(new[] { "agent", "plan" }),
                    "questions carry exact source-owned Plan/Agent policy");
                AssertTrue(selected.Any(item => item.Id == ResourceToolCatalog.ReadToolId), "resource read available");
                AssertTrue(selected.All(item => !item.MutatesDocument), "document mutations excluded");
                AssertTrue(!ConversationRunPolicy.For(ChatModes.Plan).AllowsConfirmation, "Plan cannot confirm mutations");
                string contractError;
                AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(
                    new ToolCall("old-plan", "plan.document.update", "{}"),
                    out contractError),
                    "pre-11O2 Plan calls require an explicit new chat/reset");
            });
        }

        private static void PlanModePersistsMarkdownAndAwaitsAnswers()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                session.Mode = ChatModes.Plan;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var created = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Migration plan", "markdown", "# Goal\n\nShip safely.", "status", "draft"),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(created.Success, "plan document created");
                var data = JObject.Parse(created.DataJson);
                var planId = (string)data["planId"];
                var revisionId = (string)data["artifactId"];
                var createMessage = AgentTranscript.CreateLocalResultMessage(
                    PlanWriteCommand(
                        "title", "Migration plan", "markdown", "# Goal\n\nShip safely.", "status", "draft"), created);
                session.Messages.Add(createMessage);
                ChatResourceReferenceService.LinkMessageResources(session, 0);
                var projectionCommand = PlanWriteCommand();
                projectionCommand.ToolCallId = "plan-projection";
                var projectedCreate = ModelToolResultProjection.Project(
                    AgentJsonProtocol.CreateToolResultMessage(
                        projectionCommand,
                        RNAssistant.Core.Tools.Contracts.ToolResult.Ok(
                            created.Message, created.DataJson)));
                AssertTrue(projectedCreate.Content.IndexOf("planId", StringComparison.Ordinal) < 0 &&
                    projectedCreate.Content.IndexOf("artifactId", StringComparison.Ordinal) < 0 &&
                    projectedCreate.Content.IndexOf("\"revision\"", StringComparison.Ordinal) < 0 &&
                    projectedCreate.Content.IndexOf("\"version\":1", StringComparison.Ordinal) >= 0,
                    "model Plan result keeps semantic version but omits exact runtime identity");
                var leakedIdentity = executor.ExecuteManual(PlanWriteCommand(
                    "id", planId, "title", "Migration plan", "markdown", "# Changed", "status", "ready"),
                    tools, new AppSettings(), false, false, session);
                AssertEqual("invalid_arguments", leakedIdentity.ErrorCode,
                    "model-owned Plan identity is rejected by the semantic schema");
                var updated = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Migration plan", "markdown", "# Ready\n\nExecute.", "status", "ready"),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(updated.Success, "runtime-guarded revision succeeds");
                var runtimeContext = ConversationPromptComposer.BuildRuntimeContext(
                    ChatModes.Plan, adapter, tools, null, null, session);
                var activePlan = (JObject)RuntimeMetadata(runtimeContext)["active_plan"];
                AssertTrue(runtimeContext.IndexOf("revision_uri", StringComparison.Ordinal) < 0 &&
                    runtimeContext.IndexOf("rna://", StringComparison.Ordinal) < 0 &&
                    activePlan["id"] == null &&
                    (string)activePlan["title"] == "Migration plan" &&
                    (string)activePlan["status"] == "ready",
                    "active plan runtime context hides exact resource identity");
                var updateMessage = AgentTranscript.CreateLocalResultMessage(
                    PlanWriteCommand(
                        "title", "Migration plan", "markdown", "# Ready\n\nExecute.", "status", "ready"), updated);
                session.Messages.Add(updateMessage);
                ChatResourceReferenceService.LinkMessageResources(session, 1);
                session.Messages.Remove(updateMessage);
                ChatResourceReferenceService.RestoreActivePlanDocumentFromMessages(session);
                ChatResourceReferenceService.PruneUnreachable(session);
                AssertEqual(revisionId, session.ActivePlanDocumentArtifactId, "history rewind restores prior plan revision");

                var question = executor.ExecuteManual(Command(UserQuestionToolCatalog.AskToolId, "questions", new JArray(
                    new JObject
                    {
                        ["header"] = "Scope", ["prompt"] = "Choose scope", ["selection"] = "multiple",
                        ["options"] = new JArray(
                            new JObject { ["label"] = "Core", ["description"] = "Core only" },
                            new JObject { ["label"] = "UI", ["description"] = "Include UI" })
                    })), tools, new AppSettings(), false, false, session);
                AssertTrue(question.Status == "awaiting_user", "question pauses for user input: " + question.Message);
                var questionData = JObject.Parse(question.DataJson);
                AssertTrue(!string.IsNullOrWhiteSpace((string)questionData["questionSetId"]) &&
                    !string.IsNullOrWhiteSpace((string)questionData["questions"][0]["id"]) &&
                    !string.IsNullOrWhiteSpace((string)questionData["questions"][0]["options"][0]["id"]),
                    "runtime assigns UI-only question and option identity");

                var invalidQuestion = executor.ExecuteManual(
                    Command(UserQuestionToolCatalog.AskToolId,
                        "questions", new JArray()), tools,
                    new AppSettings(), false, false, session);
                var invalidQuestionRecovery = invalidQuestion.Recovery?.ModelProjection();
                AssertEqual("RejectedNoEffect",
                    (string)invalidQuestionRecovery?["failureKind"],
                    "invalid questions certify no interaction effect");
                AssertEqual("Replan",
                    (string)invalidQuestionRecovery?["retryPolicy"],
                    "invalid questions require a corrected question set");
            });
        }

        private static void PlanModeNativeQuestionPausesKernel()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"),
                delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var calls = 0;
                var responses = new Queue<string>(new[]
                {
                    LoadToolSchemaResponse(UserQuestionToolCatalog.AskToolId),
                    ModelProtocolWire.WriteAcceptedCall("The scope needs the user's choice.", "Нужен выбор.",
                        new ConversationToolCall
                        {
                            Name = UserQuestionToolCatalog.AskToolId,
                            Arguments = new JObject
                            {
                                ["questions"] = new JArray(new JObject
                                {
                                    ["header"] = "Scope",
                                    ["prompt"] = "Choose scope " + new string('x', 9000),
                                    ["selection"] = "single",
                                    ["options"] = new JArray(
                                        new JObject
                                        {
                                            ["label"] = "Core",
                                            ["description"] = "Core only"
                                        },
                                        new JObject
                                        {
                                            ["label"] = "UI",
                                            ["description"] = "Include UI"
                                        })
                                })
                            }
                        })
                });
                IReadOnlyList<ChatMessage> lastRequest = null;
                LlmCompletionDelegate completion =
                    (settings, messages, options, stream, cancellationToken) =>
                {
                    calls++;
                    lastRequest = messages.ToList();
                    return Task.FromResult(new LlmCompletionResult
                    {
                        Content = responses.Dequeue()
                    });
                };
                var session = NewSession(adapter);
                session.Mode = ChatModes.Plan;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName)
                    .Concat(executor.GetControllerTools()).ToList();
                var result = CreateConversationRunService(
                    adapter, executor, completion).ExecuteAsync(
                        ChatModes.Plan,
                        "Составь план и спроси только необходимое.",
                        session,
                        NewContext(adapter),
                        new AppSettings { ContextWindowOverrideTokens = 65536 },
                        tools,
                        null).GetAwaiter().GetResult();

                AssertEqual(2, calls,
                    "schema admission and native question use two model steps without a third");
                AssertEqual("awaiting_user",
                    session.LastRun.KernelState.Summary.Reason,
                    "kernel owns the typed local-interaction pause");
                AssertEqual(AgentResponseStatuses.AwaitingUser,
                    result.ResponseStatus,
                    "Plan projection preserves awaiting-user status");
                var activity = session.Messages.Last(message =>
                    message.Activity != null &&
                    message.Activity.ToolId ==
                        UserQuestionToolCatalog.AskToolId).Activity;
                AssertTrue(activity.DataJson == null && activity.ResultPayload != null,
                    "large question uses the canonical activity payload");
                var shown = new ToolResultPresentationService(null, executor.Payloads)
                    .Read(session, session.LastRun.RunId, activity.ToolCallId);
                AssertContains(shown.Questions.Questions.Single().Prompt, "Choose scope",
                    "model result materialization does not replace the question with an artifact pointer");
                var acceptedCall = session.Messages.Single(message => message.AcceptedCallOrigin != null &&
                    message.ToolName == UserQuestionToolCatalog.AskToolId);
                var terminal = session.Messages.Single(message => message.ToolCallId == acceptedCall.ToolCallId &&
                    message.Role == ToolResultRoles.User);
                var retained = terminal.ResultPayload == null ? terminal.Content :
                    executor.Payloads.ReadText(terminal.ResultPayload.ToBlobReference());
                AssertContains(retained, "Choose scope", "the question closes its accepted call before pausing");
                var reloaded = new ChatStore(FixturePaths.Value).Load(session.Id);
                AssertEqual(RunViewLifecycles.AwaitingUser, reloaded.Messages.Last(message =>
                    message.RunViewState != null).RunViewState.Lifecycle,
                    "the paused message projection is durable without a new terminal message");
                var pending = UserQuestionAnswers.Pending(reloaded, executor.Payloads);
                var question = pending.QuestionSet.Questions.Single();
                var answer = UserQuestionAnswers.Accept(reloaded, new UserQuestionAnswerCommand {
                    RunId = pending.RunId, QuestionSetId = pending.QuestionSet.QuestionSetId,
                    Answers = new List<UserQuestionAnswer> { new UserQuestionAnswer {
                        QuestionId = question.Id, OptionIds = new List<string> { question.Options[0].Id } } }
                }, executor.Payloads);
                AssertContains(answer, "Вопрос: Choose scope", "accepted answers retain the question as readable text");
                AssertContains(answer, "Ответ: Core", "accepted answers contain selected labels without JSON");
                AssertTrue(!answer.Contains(question.Id) && !answer.Contains("PLAN_ANSWERS"), "runtime IDs and raw JSON stay out of chat");
                responses.Enqueue(ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                    "The user selected Core after the question.", "Учту выбранную область Core.",
                    results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed));
                var resumed = CreateConversationRunService(adapter, executor, completion).ExecuteAsync(
                    ChatModes.Plan, answer, reloaded, NewContext(adapter),
                    new AppSettings { ContextWindowOverrideTokens = 65536 }, tools, null).GetAwaiter().GetResult();
                AssertEqual(3, calls, "an answer after reload continues without a repeated question or protocol repair");
                AssertEqual(AgentResponseStatuses.Completed, resumed.ResponseStatus, "answered question can complete");
                var pair = lastRequest.SkipWhile(message => message.Role != "assistant" ||
                    !(message.Content ?? "").Contains(question.Prompt)).Take(2).ToArray();
                AssertEqual(2, pair.Length, "continued request retains the question and its adjacent result");
                var call = JObject.Parse(pair[0].Content)["tool_calls"].Single();
                AssertEqual(UserQuestionToolCatalog.AskToolId, (string)call["name"], "replayed question tool");
                var replayed = pair[1];
                AssertEqual(ToolResultRoles.User, replayed.Role, "v8 result batch role");
                var batch = JObject.Parse(replayed.Content);
                AssertEqual("tool_results", (string)batch["type"], "v8 result batch");
                var entry = batch["results"].Single();
                AssertEqual(0, (int)entry["call_index"], "result points to the preceding question");
                AssertEqual(UserQuestionToolCatalog.AskToolId, (string)entry["name"], "paired result tool");
                AssertEqual(question.Prompt, (string)entry["data"]["questions"].Single()["prompt"],
                    "continued model request hydrates the full retained question");
                AssertTrue(replayed.Content.IndexOf("questionSetId", StringComparison.Ordinal) < 0 &&
                    replayed.Content.IndexOf("\"id\"", StringComparison.Ordinal) < 0,
                    "model replay omits runtime question and option ids");
            });
        }

        private static void QuestionAnswersRequireExplicitSkip()
        {
            var questions = new UserQuestionSet { QuestionSetId = "set", Questions = new List<UserQuestion> {
                new UserQuestion { Id = "q", Prompt = "Какой формат?", Header = "Формат", Selection = "single", AllowFreeText = false,
                    Options = new List<UserQuestionOption> { new UserQuestionOption { Id = "a", Label = "Markdown", Recommended = true } } },
                new UserQuestion { Id = "q2", Prompt = "Какие разделы?", Header = "Разделы", Selection = "multiple",
                    Options = new List<UserQuestionOption> { new UserQuestionOption { Id = "b", Label = "Шаги" },
                        new UserQuestionOption { Id = "c", Label = "Риски" } } }
            } };
            var command = new UserQuestionAnswerCommand { RunId = "run", QuestionSetId = "set", Answers = new List<UserQuestionAnswer> {
                new UserQuestionAnswer { QuestionId = "q", Skipped = true },
                new UserQuestionAnswer { QuestionId = "q2", OptionIds = new List<string> { "b", "c" }, FreeText = " С примерами " }
            } };
            var text = UserQuestionAnswers.Accept(questions, command);
            AssertEqual("Ответы на вопросы:\n\nВопрос: Какой формат?\nОтвет: Пропущен пользователем — ответ не предоставлен.\n\n" +
                "Вопрос: Какие разделы?\nОтвет: Шаги; Риски; С примерами", text, "mixed answers and skips are readable semantic facts");
            Action<Action> rejects = change => {
                change(); bool rejected = false;
                try { UserQuestionAnswers.Accept(questions, command); } catch (ArgumentException) { rejected = true; }
                AssertTrue(rejected, "invalid skips and stale sets must not be accepted");
            };
            rejects(() => command.Answers[0].Skipped = false);
            command.Answers[0].Skipped = true;
            rejects(() => command.Answers[0].OptionIds.Add("a"));
            command.Answers[0].OptionIds.Clear();
            rejects(() => command.Answers[0].FreeText = "answer");
            command.Answers[0].FreeText = "";
            rejects(() => command.QuestionSetId = "stale");
        }

        private static void PlanDocumentUsesVerifiedNativeRuntime()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"),
                delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                session.Mode = ChatModes.Plan;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName)
                    .Concat(executor.GetControllerTools()).ToList();
                var definition = tools.Single(item =>
                    item.Id == ResourceMutationToolCatalog.Write);
                var runtime = executor.CreateNativeRuntime(session,
                    new[] { definition }, new AppSettings(), ChatModes.Plan, false);
                var call = PlanSourceCall("plan-native-save", "Native plan", "# Native\n", "draft");
                var policy = runtime.Describe(call);
                AssertTrue(policy != null && policy.MayHaveSideEffects &&
                    policy.Policy.Verification == ToolVerification.Tool,
                    "Plan save has one exact verified-write registration");

                var created = ExecuteNative(runtime, call, policy);
                AssertEqual(ToolExecutionOutcome.Ok, created.Outcome,
                    "native Plan save creates the missing plan");
                AssertEqual(ToolDispatchEvidence.MayHaveDispatched,
                    created.Evidence.Dispatch,
                    "native Plan save records its session mutation boundary");
                AssertEqual(ToolEffectEvidence.VerifiedChange,
                    created.Evidence.Effect,
                    "native Plan save verifies the exact active revision");
                AssertEqual((string)JObject.Parse(created.Result.DataJson)["artifactId"],
                    session.ActivePlanDocumentArtifactId,
                    "verified result identifies the exact active Plan artifact");

                session.ActivePlanDocumentArtifactId = "missing";
                var invalidCall = new ToolCall("plan-native-invalid-source", "core.write", "{\"target\":\"plan: Native plan\",\"content\":\"missing header\"}");
                var invalid = ExecuteNative(runtime, invalidCall,
                    runtime.Describe(invalidCall));
                AssertEqual(ToolExecutionOutcome.Error, invalid.Outcome,
                    "ambiguous active state stays a known error");
                AssertEqual(ToolDispatchEvidence.NotDispatched,
                    invalid.Evidence.Dispatch,
                    "semantic rejection occurs before the mutation boundary");
                session.ActivePlanDocumentArtifactId =
                    (string)JObject.Parse(created.Result.DataJson)["artifactId"];

                var artifactCount = session.Artifacts.Count;
                var dryRun = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Native plan", "markdown", "# Preview",
                    "status", "draft"), tools, new AppSettings(),
                    true, true, session);
                AssertTrue(dryRun.Success && session.Artifacts.Count == artifactCount,
                    "native Plan dry-run validates schema without mutating session");
                AssertTrue(runtime.Describe(new ToolCall("wrong-case",
                    "COMMON.PLAN_DOC_SAVE", "{}")) == null,
                    "native Plan ownership has no case alias");
            });
        }

        private static void PlanDocumentPreservesExactMarkdownAndLinearHead()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                session.Mode = ChatModes.Plan;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var originalMarkdown = "\n# Exact plan\n\nKeep trailing Markdown spaces.  \n\n";
                var created = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Exact plan", "markdown", originalMarkdown, "status", "draft"),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(created.Success, "exact plan created");
                var createdData = JObject.Parse(created.DataJson);
                var planId = (string)createdData["planId"];
                var firstId = (string)createdData["artifactId"];
                var first = session.Artifacts.Single(item => item.Id == firstId);
                AssertEqual(originalMarkdown, first.InlineText, "create preserves the complete Markdown payload");

                var updatedMarkdown = "  \n# Exact ready plan\n\nDo not trim this revision.\n\n";
                var updated = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Exact plan",
                    "markdown", updatedMarkdown,
                    "status", "ready"),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(updated.Success, "exact guarded update succeeds");
                var secondId = (string)JObject.Parse(updated.DataJson)["artifactId"];
                var second = session.Artifacts.Single(item => item.Id == secondId);
                AssertEqual(updatedMarkdown, second.InlineText, "update preserves the complete Markdown payload");
                AssertEqual(2, second.Revision, "revision is strictly monotonic");
                AssertEqual(firstId, second.ParentArtifactId, "revision is a linear child of the exact current head");

                var stale = executor.ExecuteManual(PlanWriteCommand(
                    "id", planId,
                    "title", "Exact plan",
                    "markdown", "# stale",
                    "status", "draft"),
                    tools, new AppSettings(), false, false, session);
                AssertEqual("invalid_arguments", stale.ErrorCode,
                    "caller-owned Plan identity is rejected");

                session.Artifacts.Add(new ChatArtifact
                {
                    Id = planId + "_r4_conflict",
                    Kind = ChatArtifactKinds.PlanDocument,
                    Title = second.Title,
                    MimeType = "text/markdown",
                    Revision = 4,
                    ParentArtifactId = second.Id,
                    InlineText = "# conflicting branch",
                    MetadataJson = second.MetadataJson
                });
                var artifactCount = session.Artifacts.Count;
                var conflict = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Exact plan",
                    "markdown", "# must not append",
                    "status", "draft"),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(conflict.Success, "disposable lineage is rebuilt from the document owner before saving: " + conflict.ErrorCode + " " + conflict.Message);
                AssertEqual(artifactCount, session.Artifacts.Count, "the invented revision is replaced by one committed child");
                AssertTrue(!session.Artifacts.Any(item => item.Id == planId + "_r4_conflict"), "unpublished projection cannot become lineage");
                AssertEqual(secondId, session.Artifacts.Single(item => item.Id == session.ActivePlanDocumentArtifactId).ParentArtifactId,
                    "new revision extends the exact committed head");

                var formerHeadId = session.ActivePlanDocumentArtifactId;
                var authorityScope = executor.ResourceAuthority.Scope(session, true);
                var formerPlanHead = executor.ResourceAuthority.Store.GetHead(
                    authorityScope, DocumentArtifactStore.PlanIdentity(session, planId)).Revision;
                var separate = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Dashboard implementation",
                    "markdown", "# Dashboard implementation\n\nIndependent task.\n",
                    "status", "draft"),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(separate.Success, "a different task can start a separate Plan: " +
                    separate.ErrorCode + " " + separate.Message);
                var separateData = JObject.Parse(separate.DataJson);
                AssertTrue(!string.Equals(planId, (string)separateData["planId"], StringComparison.Ordinal),
                    "new Plan has independent identity");
                AssertEqual(1L, (long)separateData["revision"], "new Plan starts at revision one");
                AssertEqual((string)separateData["artifactId"], session.ActivePlanDocumentArtifactId,
                    "new Plan becomes selected");
                AssertTrue(session.Artifacts.Any(item => item.Id == formerHeadId),
                    "previous Plan remains available");
                var retainedPlanHead = executor.ResourceAuthority.Store.GetHead(
                    authorityScope, DocumentArtifactStore.PlanIdentity(session, planId)).Revision;
                AssertEqual(formerPlanHead.Uri, retainedPlanHead.Uri,
                    "previous Plan authority head remains unchanged");
                AssertEqual(formerPlanHead.Revision, retainedPlanHead.Revision,
                    "previous Plan authority revision remains unchanged");
                AssertTrue(executor.ResourceAuthority.Store.GetHead(authorityScope,
                    DocumentArtifactStore.PlanIdentity(session, (string)separateData["planId"])) != null,
                    "new Plan publishes its own authority head");
            });
        }

        private static ChatMessage LinkPlanNote(ChatSession session, ToolInvocation command, ToolRunResult result)
        {
            // Manual calls have no kernel run. Persist a note with the exact links
            // resolved by the transcript, without fabricating a run checkpoint.
            var message = AgentTranscript.CreateLocalResultMessage(command, result);
            session.Messages.Add(message);
            ChatResourceReferenceService.LinkMessageResources(session, session.Messages.Count - 1);
            AssertEqual(1, message.ResourceRefs.Count, "the Plan result links its exact revision");
            var note = new ChatMessage { Id = message.Id, Role = "assistant", Content = result.Message,
                ResourceRefs = message.ResourceRefs };
            session.Messages[session.Messages.Count - 1] = note;
            return note;
        }

        private static void PlanDocumentRestoreAndRemovalStayAppendOnly()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                session.Mode = ChatModes.Plan;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var createCommand = PlanWriteCommand(
                    "title", "Release plan", "markdown", "# Original\n\nKeep this exact body.\n", "status", "draft");
                var created = executor.ExecuteManual(createCommand, tools, new AppSettings(), false, false, session);
                var createdData = JObject.Parse(created.DataJson);
                var planId = (string)createdData["planId"];
                var firstId = (string)createdData["artifactId"];
                LinkPlanNote(session, createCommand, created);

                var updateCommand = PlanWriteCommand(
                    "title", "Release plan v2",
                    "markdown", "# Current\n\nThis will be replaced by restore.\n",
                    "status", "ready");
                updateCommand.Arguments["target"] = "plan: Release plan";
                var updated = executor.ExecuteManual(updateCommand, tools, new AppSettings(), false, false, session);
                var secondId = (string)JObject.Parse(updated.DataJson)["artifactId"];
                LinkPlanNote(session, updateCommand, updated);

                var journal = new ConversationJournal(FixturePaths.Value, "document:" + session.DocumentAuthorityId);
                IConversationStore store = journal;
                store.Commit(session, new ConversationCommit(session.Messages));
                AssertTrue(((IConversationArtifactBodyReader)store).LoadArtifactBody(session, firstId), "read selected original body");
                var first = session.Artifacts.Single(item => item.Id == firstId);
                var firstUri = ChatResourceUri.CreateArtifactRevisionUri(session, first);
                session.Mode = ChatModes.Agent;
                var restoreCommand = PlanLifecycleCommand(session, ResourceMutationToolCatalog.Restore,
                    "version", 1);
                var restored = executor.ExecuteManual(restoreCommand, tools, new AppSettings { AutoConfirmToolActions = true }, false, true, session);
                AssertTrue(restored.Success, "historical Plan revision restores as a new head: " + restored.ErrorCode + " " + restored.Message);
                var restoredData = JObject.Parse(restored.DataJson);
                var thirdId = (string)restoredData["artifactId"];
                var third = session.Artifacts.Single(item => item.Id == thirdId);
                AssertEqual(3, third.Revision, "restore appends the next monotonic revision");
                AssertEqual(secondId, third.ParentArtifactId, "restore remains linear from the current head");
                AssertEqual(first.InlineText, third.InlineText, "restore copies the selected exact body");
                AssertEqual(first.Title, third.Title, "restore copies the selected title");
                AssertEqual(firstId, (string)JObject.Parse(third.MetadataJson)["restoredFromArtifactId"],
                    "restore records exact provenance");
                var authorityScope = executor.ResourceAuthority.Scope(session, true);
                var logicalPlan = DocumentArtifactStore.PlanIdentity(session, planId);
                var logicalHead = executor.ResourceAuthority.Store.GetHead(authorityScope, logicalPlan);
                var logicalMetadata = executor.ResourceAuthority.Revisions.GetRevision(authorityScope, logicalHead.Revision);
                AssertTrue(logicalMetadata.RestoredFrom != null && logicalMetadata.RestoredFrom.Identity.Equals(logicalPlan),
                    "logical restore points to the original logical Plan revision");
                AssertTrue(executor.ResourceAuthority.Revisions.GetRevision(authorityScope, logicalMetadata.RestoredFrom).Dependencies
                    .Any(dependency => dependency.Resource.Uri == firstUri), "restore authority identifies the selected historical snapshot");
                var restoreMessage = LinkPlanNote(session, restoreCommand, restored);
                store.Commit(session, new ConversationCommit(new[] { restoreMessage }));

                var staleDelete = executor.ExecuteManual(PlanLifecycleCommand(session, ResourceMutationToolCatalog.Delete,
                    "id", planId),
                    tools, new AppSettings(), false, false, session);
                AssertEqual("invalid_arguments", staleDelete.ErrorCode,
                    "delete schema rejects caller-owned Plan identity");
                var beforeDeleteArtifactCount = session.Artifacts.Count;
                var pinnedBefore = session.Messages
                    .SelectMany(message => message.ResourceRefs)
                    .Select(reference => reference.Uri)
                    .ToArray();
                var deleteCommand = PlanLifecycleCommand(session, ResourceMutationToolCatalog.Delete);
                var removed = executor.ExecuteManual(deleteCommand,
                    tools, new AppSettings { AutoConfirmToolActions = true }, false, true, session);
                AssertTrue(removed.Success, "guarded Plan removal succeeds");
                var removedData = JObject.Parse(removed.DataJson);
                var tombstoneId = (string)removedData["artifactId"];
                AssertEqual(beforeDeleteArtifactCount + 1, session.Artifacts.Count,
                    "removal appends one artifact without deleting revisions");
                AssertEqual(3, (int)removedData["removedRevisions"], "removal reports affected immutable revisions");
                AssertEqual(3, ((JArray)removedData["referencingMessageIds"]).Count,
                    "removal reports every currently referencing message");
                AssertEqual(string.Empty, session.ActivePlanDocumentArtifactId ?? string.Empty,
                    "removed logical Plan has no active head");
                AssertTrue(PlanDocumentService.IsTombstone(session.Artifacts.Single(item => item.Id == tombstoneId)),
                    "new terminal revision is the removal tombstone");
                AssertTrue(pinnedBefore.SequenceEqual(session.Messages
                    .SelectMany(message => message.ResourceRefs)
                    .Select(reference => reference.Uri)),
                    "removal never rewrites exact historical message references");
                var deleteMessage = LinkPlanNote(session, deleteCommand, removed);
                AssertEqual(deleteMessage.Id, session.Artifacts.Single(item => item.Id == tombstoneId).SourceMessageId,
                    "model-linked tombstone records its exact source message");

                var library = ArtifactLibraryProjectionService.Project(session);
                AssertTrue(!library.Heads.Any(item => item.LogicalId == planId),
                    "removed Plan is absent from new library heads");
                AssertTrue(library.RemovedResourceUris.Contains(firstUri, StringComparer.OrdinalIgnoreCase),
                    "library marks the exact historical revision as removed");
                AssertTrue(ChatResourcePromptIndex.Build(session, 2000).IndexOf(firstUri, StringComparison.OrdinalIgnoreCase) < 0,
                    "removed Plan is not admitted to a new resource working set");

                store.Commit(session, new ConversationCommit(new[] { deleteMessage }));
                journal.Rebuild();
                var loaded = store.Load(session.Id);
                AssertEqual(4, loaded.Artifacts.Count(item => PlanDocumentService.PlanId(item) == planId),
                    "replay retains all three bodies plus the tombstone");
                AssertTrue(loaded.Messages.First().ResourceRefs.Any(reference => reference.Uri == firstUri),
                    "replay retains the original pinned message reference");
                ChatResourceReferenceService.RestoreActivePlanDocumentFromMessages(loaded);
                AssertEqual(string.Empty, loaded.ActivePlanDocumentArtifactId ?? string.Empty,
                    "history projection cannot resurrect a tombstoned Plan");
                ChatResourceReferenceService.PruneUnreachable(loaded);
                AssertTrue(loaded.Artifacts.Any(item => item.Id == tombstoneId),
                    "applicable model-linked tombstone survives reachability pruning");
                AssertTrue(ChatCloneService.CloneArtifactsForMessages(loaded.Artifacts, loaded.Messages)
                    .Any(item => item.Id == tombstoneId), "fork after removal retains its model-linked tombstone");

                var rewound = ChatCloneService.CloneSessionSnapshot(loaded);
                rewound.Messages.RemoveAll(message => message.Id == deleteMessage.Id);
                ChatResourceReferenceService.PruneUnreachable(rewound);
                AssertTrue(rewound.Artifacts.Any(item => item.Id == tombstoneId),
                    "history rewind preserves the document-owned tombstone");
                AssertTrue(string.IsNullOrEmpty(rewound.ActivePlanDocumentArtifactId),
                    "history rewind cannot restore a removed document Plan");
                var fork = ForkSharedJournal(FixturePaths.Value, journal, new ResourceJournal(FixturePaths.Value),
                    loaded, loaded.Messages.Count - 1);
                AssertTrue(fork.Artifacts.Any(item => item.Id == tombstoneId),
                    "fork before removal preserves the document-owned tombstone");
                AssertTrue(string.IsNullOrEmpty(fork.ActivePlanDocumentArtifactId),
                    "fork cannot restore a removed document Plan");

                var manual = ChatCloneService.CloneSessionSnapshot(loaded);
                manual.Artifacts.Single(item => item.Id == tombstoneId).SourceMessageId = null;
                manual.Messages.RemoveAll(message => message.Id == deleteMessage.Id);
                ChatResourceReferenceService.PruneUnreachable(manual);
                AssertTrue(manual.Artifacts.Any(item => item.Id == tombstoneId),
                    "direct UI tombstone remains session-level without a source message");
                AssertEqual(string.Empty, manual.ActivePlanDocumentArtifactId ?? string.Empty,
                    "session-level tombstone prevents historical Plan resurrection");

                var removedRead = executor.ExecuteManual(Command(ResourceToolCatalog.ReadToolId,
                    "target", "plan: " + first.Title, "representation", "text"),
                    tools, new AppSettings(), false, false, loaded);
                AssertEqual("resource_target_not_found", removedRead.ErrorCode,
                    "removed historical target is not resolved or silently moved to another revision");
                var listed = executor.ExecuteManual(Command(ResourceToolCatalog.FindToolId,
                    "query", first.Title, "scope", "conversation"),
                    tools, new AppSettings(), false, false, loaded);
                AssertTrue(listed.Success, "semantic resource find remains available after Plan removal");
                AssertEqual(0, (int)JObject.Parse(listed.DataJson)["total"],
                    "removed Plan revisions and tombstone are absent from discovery");

                loaded.Messages.Add(new ChatMessage { Role = "user", Content = "Keep the remaining context." });
                loaded.Messages.Add(new ChatMessage { Role = "assistant", Content = "Understood." });
                loaded.Messages.Add(new ChatMessage { Role = "user", Content = "Continue without the removed Plan." });
                LlmCompletionDelegate completion = (settings, messages, options, stream, cancellationToken) =>
                    Task.FromResult(CompactionReply(messages,
                        "Plan removal retained."));
                var checkpoint = new ContextCompactionService(completion, executor.ResourceAuthority, executor.Payloads).EnsureWithinBudgetAsync(
                    loaded, new AppSettings(), null, true, null, CancellationToken.None).GetAwaiter().GetResult();
                AssertTrue(checkpoint != null, "compaction checkpoint is created after Plan removal");
                var compactionMessage = loaded.Messages.Last(message =>
                    message.Activity != null && message.Activity.Kind == "compaction");
                AssertTrue(!compactionMessage.ResourceRefs.Any(reference =>
                    string.Equals(reference.Uri, firstUri, StringComparison.OrdinalIgnoreCase)),
                    "removed Plan is not admitted to the compaction checkpoint working set");
            });
        }
    }
}
