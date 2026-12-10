using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Tools;
using RNAssistant.Office;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void TaskListRetriesAfterStateRepair()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var close = new JObject { ["action"] = "close", ["outcome"] = "completed" };
                var responses = new Queue<string>(new[] {
                    V8Envelope(V8Call("core.tools.read", new JObject { ["id"] = TaskListToolCatalog.SetToolId })),
                    V8Envelope(V8Call(TaskListToolCatalog.SetToolId, close)),
                    V8Envelope(V8Call(TaskListToolCatalog.SetToolId, new JObject {
                        ["action"] = "save", ["goal"] = "Track the outcome",
                        ["steps"] = new JArray(new JObject { ["text"] = "Review", ["status"] = "completed" }) })),
                    V8Envelope(V8Call(TaskListToolCatalog.SetToolId, close))
                });
                var session = NewSession(adapter);
                var result = CreateConversationRunService(adapter, executor, (settings, messages, options, stream, token) =>
                {
                    var content = responses.Count > 0 ? responses.Dequeue() :
                        ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                            "The requested review is saved and closed.", "Review recorded.",
                            results: new[] { new ConversationResultClaim("Review recorded and closed.",
                                new[] { session.Messages.Last(message => message.RunId == session.LastRun.RunId &&
                                    message.ToolName == TaskListToolCatalog.SetToolId && message.Activity == null &&
                                    message.ExecutionProgress?.Outcome == ToolExecutionOutcome.Ok &&
                                    message.EvidenceReference != null).EvidenceReference.Alias },
                                ConversationAssessment.Satisfied) }, outcome: ConversationOutcome.Completed);
                    return Task.FromResult(new LlmCompletionResult { Content = content });
                })
                    .ExecuteAsync(ChatModes.Agent, "Record the completed review.", session, NewContext(adapter), new AppSettings { MaxAgentIterations = 6 },
                        OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), null)
                    .GetAwaiter().GetResult();
                AssertEqual(AgentResponseStatuses.Completed, result.ResponseStatus, "corrected Task List turn completes: " + result.AssistantText);
                AssertEqual(2, result.RunViewState.VerifiedWrites, "save and retried close both execute with verified effects");
                AssertEqual(1, result.RunViewState.FailedCalls, "the original missing-list refusal stays visible");
                AssertTrue(string.IsNullOrEmpty(session.ActiveTaskListArtifactId), "identical close succeeds after creation");
                AssertEqual(2, session.Artifacts.Count(item => item.Kind == ChatArtifactKinds.TaskList),
                    "only the requested save and close append revisions");
            });
        }

        private static void TaskListCrudCreatesRevisionsAndClosesCleanly()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                AssertTrue(tools.Any(tool => tool.Id == TaskListToolCatalog.SetToolId), "task-list semantic set exposed to Agent");
                AssertTrue(NativeToolRuntimeAdapter.Owns(
                    TaskListToolCatalog.SetToolId),
                    "task-list tools use the native ToolRuntime");
                var taskPolicy = tools.Single(tool =>
                    tool.Id == TaskListToolCatalog.SetToolId).Policy;
                AssertTrue(taskPolicy != null &&
                    taskPolicy.Effect == ToolEffect.Write &&
                    taskPolicy.Verification == ToolVerification.Tool &&
                    !taskPolicy.RequiresConfirmation &&
                    taskPolicy.AllowedModes.SequenceEqual(
                        new[] { "agent", "plan" }),
                    "task-list carries exact source-owned mode policy");
                var legacyPlanIds = new[] { "common.plan_create", "common.plan_update", "common.plan_delete", "common.plan_read" };
                AssertTrue(tools.All(tool => !legacyPlanIds.Contains(tool.Id, StringComparer.OrdinalIgnoreCase)), "legacy plan tools are removed");
                AssertTrue(tools.All(tool => tool.Id != "task.list.create" &&
                    tool.Id != "task.list.update" &&
                    tool.Id != "task.list.close"),
                    "replaced Task List lifecycle ids are absent");
                var planningSkill = BuiltInSkillProvider.GetSkills(adapter).Single(skill => skill.Id == "skills.task.tracking");
                AssertContains(planningSkill.BodyMarkdown, TaskListToolCatalog.SetToolId, "tracking skill explains semantic set");
                AssertContains(planningSkill.BodyMarkdown, "action=update_statuses",
                    "tracking skill selects status-only updates");
                string contractError;
                AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(
                    new ToolCall("old-task-list", "task.list.update", "{}"),
                    out contractError),
                    "pre-11O2 Task List calls require an explicit new chat/reset");
                var create = Command(
                    TaskListToolCatalog.SetToolId,
                    "action", "save",
                    "goal", "Prepare workbook report",
                    "steps", new JArray(
                        new JObject { ["text"] = "Inspect source data", ["status"] = "in_progress" },
                        new JObject { ["text"] = "Write the report", ["status"] = "pending" },
                        new JObject { ["text"] = "Verify the report", ["status"] = "pending" }));

                var created = executor.ExecuteManual(create, tools, new AppSettings(), false, false, session);
                AssertTrue(created.Success, "plan create succeeds");
                var createdData = JObject.Parse(created.DataJson);
                var planId = (string)createdData["taskList"]["id"];
                var firstArtifactId = (string)createdData["artifactId"];
                var firstStepIds = createdData["taskList"]["steps"]
                    .Select(step => (string)step["id"]).ToArray();
                AssertTrue(!string.IsNullOrWhiteSpace(planId), "stable plan id returned");
                AssertTrue(firstStepIds.All(id => !string.IsNullOrWhiteSpace(id)),
                    "runtime generates every stable step id");
                AssertEqual(firstArtifactId, session.ActiveTaskListArtifactId, "created task list becomes active");
                AssertEqual(1, session.Artifacts.Count(item => item.Kind == ChatArtifactKinds.TaskList), "first task-list revision stored");

                var createMessage = AgentTranscript.CreateRunningToolMessage(session, create, null, null);
                session.Messages.Add(createMessage);
                AgentTranscript.CompleteToolActivityMessage(session, createMessage, create, created, null, null);
                ChatResourceReferenceService.LinkMessageResources(session, 0);
                AssertTrue(ReferencesArtifact(session, createMessage, firstArtifactId), "created plan linked to tool result message");
                var projectionCommand = Command(TaskListToolCatalog.SetToolId);
                projectionCommand.ToolCallId = "task-list-projection";
                var projectedCreate = ModelToolResultProjection.Project(
                    AgentJsonProtocol.CreateToolResultMessage(
                        projectionCommand,
                        RNAssistant.Core.Tools.Contracts.ToolResult.Ok(
                            created.Message, created.DataJson)));
                AssertTrue(projectedCreate.Content.IndexOf("artifactId", StringComparison.Ordinal) < 0 &&
                    projectedCreate.Content.IndexOf(planId, StringComparison.Ordinal) < 0 &&
                    firstStepIds.All(id => projectedCreate.Content.IndexOf(id, StringComparison.Ordinal) < 0) &&
                    projectedCreate.Content.IndexOf("Prepare workbook report", StringComparison.Ordinal) >= 0,
                    "model Task List result omits runtime list, artifact, revision, and step ids");

                var update = Command(TaskListToolCatalog.SetToolId,
                    "action", "save",
                    "goal", "Prepare workbook report",
                    "steps", new JArray(
                        new JObject { ["text"] = "Inspect source data", ["status"] = "completed" },
                        new JObject { ["text"] = "Write the report", ["status"] = "in_progress" },
                        new JObject { ["text"] = "Verify the report", ["status"] = "pending" }));
                var updated = executor.ExecuteManual(update, tools, new AppSettings(), false, false, session);
                AssertTrue(updated.Success, "complete semantic task-list save succeeds");
                var updatedData = JObject.Parse(updated.DataJson);
                var secondArtifactId = (string)updatedData["artifactId"];
                AssertEqual(2L, (long)updatedData["revision"], "plan revision increments");
                AssertTrue(firstStepIds.SequenceEqual(updatedData["taskList"]["steps"]
                    .Select(step => (string)step["id"])),
                    "runtime preserves step identity across semantic saves");
                AssertEqual(firstArtifactId, session.Artifacts.Single(item => item.Id == secondArtifactId).ParentArtifactId, "revision parent linked");
                AssertEqual(secondArtifactId, session.ActiveTaskListArtifactId, "updated revision becomes active");

                var updateMessage = AgentTranscript.CreateRunningToolMessage(session, update, null, null);
                session.Messages.Add(updateMessage);
                AgentTranscript.CompleteToolActivityMessage(session, updateMessage, update, updated, null, null);
                ChatResourceReferenceService.LinkMessageResources(session, 1);
                AssertTrue(ReferencesArtifact(session, updateMessage, secondArtifactId), "updated plan linked to tool result message");

                var updatedArtifact = session.Artifacts.Single(item => item.Id == secondArtifactId);
                var planUri = ArtifactUri(session, updatedArtifact);
                var read = ReadResource(new ResourceGatewayService(), session, planUri, "text", null, 32000).Result;
                AssertContains(read.Text, "Prepare workbook report", "active plan revision reads through resources");
                var removedRead = executor.ExecuteManual(Command("common.plan_read"), tools, new AppSettings(), false, false, session);
                AssertEqual("unknown_tool", removedRead.ErrorCode, "legacy plan id stays unknown");

                executor.MutateChatResources(session, new ChatResourceMutationIntent(ChatResourceMutationKind.DeleteMessage, updateMessage.Id), () => {
                    session.Messages.Remove(updateMessage);
                    ChatResourceReferenceService.RestoreActiveTaskListFromMessages(session);
                    ChatResourceReferenceService.PruneUnreachable(session);
                    return true;
                });
                AssertEqual(firstArtifactId, session.ActiveTaskListArtifactId, "history rewind restores prior task-list revision");
                AssertTrue(session.Artifacts.All(item => item.Id != secondArtifactId), "future plan revision pruned");

                var completedSteps = new JArray(
                    new JObject { ["text"] = "Inspect source data", ["status"] = "completed" },
                    new JObject { ["text"] = "Write the report", ["status"] = "completed" },
                    new JObject { ["text"] = "Verify the report", ["status"] = "completed" });
                var finalUpdate = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "save", "goal", "Prepare workbook report",
                    "steps", completedSteps), tools, new AppSettings(), false, false, session);
                AssertTrue(finalUpdate.Success, "final task-list update succeeds");
                var closed = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "close", "outcome", "completed"), tools, new AppSettings(), false, false, session);
                AssertTrue(closed.Success, "task-list close succeeds");
                AssertTrue(string.IsNullOrWhiteSpace(session.ActiveTaskListArtifactId), "closed task list is hidden");
                AssertTrue(session.Artifacts.Count(item => item.Kind == ChatArtifactKinds.TaskList) >= 3, "closed task-list history remains stored");
            });
        }

        private static void TaskListCrudRejectsAmbiguousSteps()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                var result = executor.ExecuteManual(
                    Command(
                        TaskListToolCatalog.SetToolId,
                        "action", "save",
                        "goal", "Invalid duplicate plan",
                        "steps", new JArray(
                            new JObject { ["id"] = "caller-owned", ["text"] = "First" },
                            new JObject { ["text"] = "Second" },
                            new JObject { ["text"] = "Third" })),
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(),
                    new AppSettings(),
                    false,
                    false,
                    session);

                AssertTrue(!result.Success, "caller-owned task step id rejected");
                AssertEqual("invalid_arguments", result.ErrorCode,
                    "task-list semantic schema rejects internal identity");
                AssertEqual(0, session.Artifacts.Count, "invalid plan not stored");
            });
        }

        private static void TaskListPreservesProgressAndStages()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var session = NewSession(adapter);
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var created = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "save", "goal", "Repair dashboard",
                    "steps", new JArray(
                        new JObject { ["text"] = "Inspect sources", ["status"] = "completed", ["note"] = "JS already handles zoom." },
                        new JObject { ["text"] = "Fix script", ["status"] = "in_progress" },
                        new JObject { ["text"] = "Verify output" })),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(created.Success, "plan needs no complete-source binding");
                var firstSteps = JObject.Parse(created.DataJson)["taskList"]["steps"];
                var firstBody = session.Artifacts.Last().InlineText;
                var revised = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "save", "goal", "Restore visible slider", "reason", "Source review identifies missing CSS; no JS edit needed.",
                    "steps", new JArray(
                        new JObject { ["text"] = "Verify output" },
                        new JObject { ["text"] = "Fix styles", ["status"] = "in_progress" },
                        new JObject { ["text"] = "Inspect sources" })),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(revised.Success, "goal, order and stages can be revised together");
                var revisedData = JObject.Parse(revised.DataJson);
                var steps = revisedData["taskList"]["steps"];
                AssertEqual("agent_assessment", (string)revisedData["statusSource"], "plan updates are not claims of file effects");
                AssertEqual((string)firstSteps[2]["id"], (string)steps[0]["id"], "reordered stage retains identity");
                AssertEqual((string)firstSteps[0]["id"], (string)steps[2]["id"], "completed stage retains identity");
                AssertEqual("completed", (string)steps[2]["status"], "progress follows stage, not its former index");
                AssertEqual("JS already handles zoom.", (string)steps[2]["note"], "assessment follows the unchanged stage");
                AssertTrue((string)steps[1]["id"] != (string)firstSteps[1]["id"], "rewritten stage gets a new identity");
                AssertEqual(firstBody, session.Artifacts.First().InlineText, "replanning leaves prior revision intact");

                var count = session.Artifacts.Count;
                var invalid = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "update_statuses", "updates", new JArray(
                        new JObject { ["index"] = 2, ["status"] = "completed" },
                        new JObject { ["index"] = 2, ["status"] = "pending" })),
                    tools, new AppSettings(), false, false, session);
                AssertEqual("task_list_status_updates_invalid", (string)JObject.Parse(invalid.DataJson)["code"],
                    "ambiguous indexes still reject before mutation");
                AssertEqual(count, session.Artifacts.Count, "invalid updates are atomic");
                var current = JObject.Parse(invalid.DataJson)["currentTaskList"];
                AssertEqual("Restore visible slider", (string)current["goal"], "recovery returns current goal");
                AssertTrue(current["id"] == null && current["steps"].All(step => step["id"] == null), "recovery omits runtime identities");

                var progress = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "update_statuses", "updates", new JArray(
                        new JObject { ["index"] = 1, ["status"] = "in_progress" },
                        new JObject { ["index"] = 2, ["status"] = "in_progress", ["note"] = "Reviewing styles and output together." })),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(progress.Success, "agent can track concurrent stages without repeating goal");
                var finished = executor.ExecuteManual(Command(TaskListToolCatalog.SetToolId,
                    "action", "close", "outcome", "completed", "reason", "Outcome is satisfied; no script edit needed.",
                    "updates", new JArray(new JObject { ["index"] = 2, ["status"] = "completed", ["note"] = "Changed CSS only." })),
                    tools, new AppSettings(), false, false, session);
                AssertTrue(finished.Success, "agent assessment can close without mechanically completing every stage");
                var terminal = JObject.Parse(finished.DataJson)["taskList"];
                AssertEqual("in_progress", (string)terminal["steps"][0]["status"], "close does not fabricate completion for unmentioned stages");
                AssertEqual("Changed CSS only.", (string)terminal["steps"][1]["note"], "explicit outcome notes survive close");
                AssertTrue(string.IsNullOrEmpty(session.ActiveTaskListArtifactId), "explicit close archives the list");
            });
        }

        private static void TaskListUsesVerifiedNativeRuntime()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"),
                delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
            {
                var session = NewSession(adapter);
                var tools = OfficeToolCatalog.ForHost(adapter.HostName)
                    .Concat(executor.GetControllerTools()).ToList();
                var definitions = tools.Where(tool =>
                    TaskListToolCatalog.Owns(tool.Id)).ToArray();
                var runtime = executor.CreateNativeRuntime(session,
                    definitions, new AppSettings(), ChatModes.Agent, false);
                var call = new ToolCall("task-list-native-save",
                    TaskListToolCatalog.SetToolId,
                    "{\"action\":\"save\",\"goal\":\"Native tracking\",\"steps\":[" +
                    "{\"text\":\"First\",\"status\":\"in_progress\"}," +
                    "{\"text\":\"Second\"}," +
                    "{\"text\":\"Third\"}]}");
                var policy = runtime.Describe(call);
                AssertTrue(policy != null && policy.MayHaveSideEffects &&
                    policy.Policy.Verification == ToolVerification.Tool,
                    "Task List set has one exact verified-write registration");

                var created = ExecuteNative(runtime, call, policy);
                AssertEqual(ToolExecutionOutcome.Ok, created.Outcome,
                    "native Task List save creates the missing list");
                AssertEqual(ToolDispatchEvidence.MayHaveDispatched,
                    created.Evidence.Dispatch,
                    "native Task List save records its session mutation boundary");
                AssertEqual(ToolEffectEvidence.VerifiedChange,
                    created.Evidence.Effect,
                    "native Task List save verifies the exact active revision");
                var createdData = JObject.Parse(created.Result.DataJson);
                AssertEqual((string)createdData["artifactId"],
                    session.ActiveTaskListArtifactId,
                    "verified result identifies the exact active Task List artifact");

                var invalidCloseCall = new ToolCall("task-list-native-invalid-close",
                    TaskListToolCatalog.SetToolId,
                    "{\"action\":\"close\",\"outcome\":\"completed\",\"updates\":[{\"index\":4,\"status\":\"completed\"}]}");
                var invalidClose = ExecuteNative(runtime, invalidCloseCall,
                    runtime.Describe(invalidCloseCall));
                AssertEqual(ToolExecutionOutcome.Error, invalidClose.Outcome,
                    "invalid index stays a known error");
                AssertEqual(ToolDispatchEvidence.NotDispatched,
                    invalidClose.Evidence.Dispatch,
                    "invalid index rejects before the mutation boundary");
                var invalidCloseRecovery =
                    invalidClose.Recovery?.ModelProjection();
                AssertEqual("RejectedNoEffect",
                    (string)invalidCloseRecovery?["failureKind"],
                    "invalid close certifies no chat-state effect");
                AssertEqual("Replan",
                    (string)invalidCloseRecovery?["retryPolicy"],
                    "invalid close asks the model to correct the task state");

                var artifactCount = session.Artifacts.Count;
                var dryRun = executor.ExecuteManual(Command(
                    TaskListToolCatalog.SetToolId,
                    "action", "save", "goal", "Preview",
                    "steps", new JArray(
                        new JObject { ["text"] = "First" },
                        new JObject { ["text"] = "Second" },
                        new JObject { ["text"] = "Third" })),
                    tools, new AppSettings(),
                    true, true, session);
                AssertTrue(dryRun.Success && session.Artifacts.Count == artifactCount,
                    "native Task List dry-run validates schema without mutation");

                var updateCall = new ToolCall("task-list-native-update",
                    TaskListToolCatalog.SetToolId,
                    "{\"action\":\"update_statuses\",\"goal\":\"Native tracking\",\"updates\":[" +
                    "{\"index\":1,\"status\":\"completed\"}," +
                    "{\"index\":2,\"status\":\"completed\"}," +
                    "{\"index\":3,\"status\":\"completed\"}]}");
                var updated = ExecuteNative(runtime, updateCall,
                    runtime.Describe(updateCall));
                AssertEqual(ToolEffectEvidence.VerifiedChange,
                    updated.Evidence.Effect,
                    "native status-only update verifies its appended revision");

                var closeCall = new ToolCall("task-list-native-close",
                    TaskListToolCatalog.SetToolId,
                    "{\"action\":\"close\",\"outcome\":\"completed\"}");
                var closed = ExecuteNative(runtime, closeCall,
                    runtime.Describe(closeCall));
                AssertEqual(ToolExecutionOutcome.Ok, closed.Outcome,
                    "native Task List close succeeds");
                AssertEqual(ToolEffectEvidence.VerifiedChange,
                    closed.Evidence.Effect,
                    "native Task List close verifies its terminal revision");
                AssertTrue(string.IsNullOrWhiteSpace(
                    session.ActiveTaskListArtifactId),
                    "native close verifies the cleared active pointer");
                AssertTrue(runtime.Describe(new ToolCall("wrong-case",
                    "COMMON.TASK_LIST_SET", "{}")) == null,
                    "native Task List ownership has no case alias");
            });
        }
    }
}
