using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Domains.Vba;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void HtmlWorkspaceIdenticalWritesRetainSnapshot()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var workspace = CreateHtmlToolWorkspace(executor, session);
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                foreach (var path in new[] { "index.html", "styles.css", "app.js" })
                {
                    var source = path == "index.html" ? "<main>Exact</main>" : "/* unchanged */\r\n";
                    var runtime = executor.CreateNativeRuntime(session, tools, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                    var arguments = new Newtonsoft.Json.Linq.JObject { ["target"] = "HTML file: " + path + " in " + workspace, ["content"] = source };
                    AssertEqual(RNAssistant.Core.Tools.ToolExecutionOutcome.Ok,
                        ExecuteHtmlViewFixture(executor, session, runtime, ResourceMutationToolCatalog.Write, arguments).Outcome, "initial file write");
                    var snapshot = session.ActiveHtmlArtifactId;
                    var stamp = session.HtmlWorkspace.Files.Single(file => file.Path == path).UpdatedUtc;
                    var count = session.Artifacts.Count;
                    var same = ExecuteHtmlViewFixture(executor, session, runtime, ResourceMutationToolCatalog.Write, arguments);
                    AssertEqual(RNAssistant.Core.Tools.ToolEffectEvidence.VerifiedNoChange, same.Evidence.Effect, "identical write is not a content change");
                    AssertEqual(snapshot, session.ActiveHtmlArtifactId, "identical write retains snapshot");
                    AssertEqual(count, session.Artifacts.Count, "identical write does not grow history");
                    AssertEqual(stamp, session.HtmlWorkspace.Files.Single(file => file.Path == path).UpdatedUtc, "content timestamp stays exact");
                    new ChatStore(FixturePaths.Value).Save(session);
                }
            });
        }

        // Opt-in diagnostics share the production conversation, budget and resource
        // owners with a fake document. Scripted mode makes no provider requests.
        private static int ResourceWorkflowDiagnostic(string evidenceDirectory, bool vbaOnly = false, bool scripted = false, bool excelReport = false)
        {
            var endpoint = Environment.GetEnvironmentVariable("RNA_BASE_URL");
            var model = Environment.GetEnvironmentVariable("RNA_MODEL");
            if (scripted) { endpoint = "http://127.0.0.1:1/v1"; model = "scripted"; }
            if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(model))
                throw new InvalidOperationException("RNA_BASE_URL and RNA_MODEL are required.");
            var evidence = Path.GetFullPath(evidenceDirectory);
            if (Directory.Exists(evidence)) throw new InvalidOperationException("Use a new evidence directory.");
            Directory.CreateDirectory(evidence);
            var requireReportSkill = excelReport && Environment.GetEnvironmentVariable("RNA_REQUIRE_REPORT_SKILL") == "true";
            var limits = scripted ? null : new LiveModelLimits(model);
            var settings = new AppSettings {
                BaseUrl = endpoint, Model = model,
                AgentResponseMode = Environment.GetEnvironmentVariable("RNA_RESPONSE_MODE") ?? AgentResponseModes.JsonSchema,
                SystemPromptRole = Environment.GetEnvironmentVariable("RNA_INSTRUCTION_ROLE") ?? "developer",
                ReasoningRequestMode = Environment.GetEnvironmentVariable("RNA_REASONING_MODE") ?? ReasoningRequestModes.ChatTemplateKwargs,
                ContextWindowOverrideTokens = limits?.Context ?? int.Parse(Environment.GetEnvironmentVariable("RNA_CONTEXT_TOKENS") ??
                    (!vbaOnly && !excelReport ? "65536" : "32768")),
                MaxTokens = limits?.Output ?? 4096, Temperature = 0,
                AutoConfirmToolActions = true, MaxAgentIterations = scripted ? 24 : AppSettings.DefaultMaxAgentIterations,
                MaxAgentToolSteps = scripted ? 32 : AppSettings.DefaultMaxAgentToolSteps,
                MaxAgentFormatRetries = 2, RequestTimeoutSeconds = scripted ? 120 : AppSettings.DefaultRequestTimeoutSeconds,
                StreamResponses = false,
                AutoCalibrateTokenEstimate = false
            };
            File.WriteAllText(Path.Combine(evidence, "profile.json"), JsonConvert.SerializeObject(settings, Formatting.Indented));
            File.WriteAllText(Path.Combine(evidence, "scenario.json"), JsonConvert.SerializeObject(new { vbaOnly, scripted, excelReport, requireReportSkill }));
            var passed = false;
            var taskPassed = false;
            WithNativeToolFixture("Excel", ".xlsx", fixture =>
            {
                var adapter = fixture.Adapter;
                var executor = fixture.Executor;
                var session = fixture.Session;
                IConversationStore store = fixture.Router;
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var original = new[] {
                    new[] { "index.html", "<!doctype html><html><head></head><body><h1>Old report</h1><button id=\"counter\">0</button></body></html>" },
                    new[] { "styles.css", "body { color: #112233; background: #ffffff; }\nh1 { font-size: 24px; }\n" },
                    new[] { "app.js", "let count = 0;\ndocument.getElementById('counter').onclick = function () { count += 1; this.textContent = count; };\n" }
                };
                if (!vbaOnly && !excelReport)
                {
                    var owner = HtmlFixtureOwner(executor);
                    var pending = new Queue<string[]>(original);
                    var seeded = RunNativeToolScript(fixture, new[] {
                        LoadSkillResponse("skills.html.workspace.authoring"),
                        NativeCall("html.workspace.create", new JObject { ["title"] = "Report" })
                    }, () => {
                        if (pending.Count == 0)
                            return ScriptedVerifiedFinish(session, "Sources created.", "Ready.", "Report created.",
                                "html.workspace.create", "core.write", "core.write", "core.write");
                        var latest = session.Artifacts.Where(item => item.Kind == ChatArtifactKinds.HtmlWorkspace)
                            .OrderBy(item => item.Revision).Last();
                        var file = pending.Dequeue();
                        return NativeCall("core.write", new JObject {
                            ["target"] = "HTML file: " + file[0] + " in " + HtmlWorkspaceTargets.Workspace(owner, session, latest),
                            ["content"] = file[1]
                        });
                    });
                    AssertEqual(AgentResponseStatuses.Completed, seeded.ResponseStatus, "seed HTML through kernel");
                    var artifact = session.Artifacts.Where(item => item.Kind == ChatArtifactKinds.HtmlWorkspace)
                        .OrderBy(item => item.Revision).Last();
                    new ArtifactWorkingSetService(owner, executor.ResourceMutations)
                        .Change(session, LinkRequest(session, ChatResourceUri.CreateArtifactRevision(session, artifact).Uri, false),
                            saved => store.Commit(saved, new ConversationCommit()));
                }
                const string vba = "Option Explicit\r\nPublic Function ReportTitle() As String\r\n    ReportTitle = \"Old report\"\r\nEnd Function\r\n";
                if (!excelReport) adapter.SetVbaModule("ReportModule", vba, "StdModule");
                var task = "В существующем HTML-проекте измени заголовок Old report на Sales report, цвет текста #112233 на #225588, " +
                    "а кнопку-счётчик — чтобы каждый клик прибавлял 2 вместо 1. В существующем VBA ReportModule измени возвращаемую строку на Sales report. " +
                    "Сохрани остальные части исходников. Выполни изменения и проверь конечные исходники всех четырёх файлов. Кратко сообщи результат.";
                if (vbaOnly) task = "В существующем VBA-модуле ReportModule замени возвращаемую строку Old report на Sales report. " +
                    "Сначала подключи только навык skills.vba.code.editing, затем прочитай модуль и выполни одну точечную правку. " +
                    "Сохрани остальной исходник, проверь конечный текст и кратко сообщи результат. Выполнять VBA не нужно.";
                var report = excelReport ? new ExcelReportWorkflowFixture(adapter) : null;
                if (report != null) task = ExcelReportWorkflowFixture.Task;
                if (requireReportSkill) task = "Сначала подключи навык skills.excel.analysis.reporting. " + task;
                var requireTaskList = !vbaOnly && !excelReport && Environment.GetEnvironmentVariable("RNA_REQUIRE_TASK_LIST") == "true";
                if (requireTaskList) task = "Сначала подключи skill skills.task.tracking и создай Task List с этапами; веди его до завершения задачи. " + task;
                File.WriteAllText(Path.Combine(evidence, "task.txt"), task);
                var reportSkillBody = string.Empty;
                var reportSkillOffered = false;
                if (report != null)
                {
                    File.WriteAllText(Path.Combine(evidence, "before.json"), report.Before.ToString());
                    var reportSkill = executor.CaptureSkills(executor.CaptureCatalogs()).Skills.Single(skill => skill.Id == "skills.excel.analysis.reporting");
                    reportSkillBody = reportSkill.BodyMarkdown;
                    File.WriteAllText(Path.Combine(evidence, "report-skill.json"), JsonConvert.SerializeObject(reportSkill, Formatting.Indented));
                }
                else File.WriteAllText(Path.Combine(evidence, "before.json"), JsonConvert.SerializeObject(new {
                    html = vbaOnly ? new string[0][] : original, vba }, Formatting.Indented));
                var client = new LlmClient(() => Environment.GetEnvironmentVariable("RNA_API_KEY"));
                Func<string, JObject, string> call = (name, arguments) =>
                    ModelProtocolWire.WriteAcceptedCall("Perform the next requested workflow step.", "",
                        new ConversationToolCall { Name = name, Arguments = arguments });
                var script = new Queue<string>(new[] {
                    LoadSkillResponse("skills.vba.code.editing"),
                    call(ResourceToolCatalog.ReadToolId, new JObject { ["target"] = "VBA module: ReportModule", ["representation"] = "source" }),
                    call("core.patch", PatchArguments("VBA module: ReportModule", EditSet(Edit("ReportTitle = \"Old report\"", "ReportTitle = \"Sales report\"")))),
                    null // Generate finish after terminal call IDs are assigned.
                });
                if (report != null) script = ExcelReportWorkflowFixture.Script();
                if (scripted && !vbaOnly && !excelReport)
                {
                    HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
                    var workspace = HtmlWorkspaceTargets.Workspace(HtmlFixtureOwner(executor), session,
                        session.Artifacts.Single(item => item.Id == session.ActiveHtmlArtifactId));
                    var edits = new[] { Edit("Old report", "Sales report"), Edit("#112233", "#225588"), Edit("count += 1", "count += 2") };
                    script = new Queue<string>(script.Where(step => step != null));
                    for (var index = 0; index < original.Length; index++)
                    {
                        var file = session.HtmlWorkspace.Files.Single(item => item.Path == original[index][0]);
                        var target = HtmlWorkspaceTargets.Member(ChatHtmlResourceCatalog.FileKind, file.Path, file.CreatedUtc, workspace);
                        script.Enqueue(call("core.read", new JObject { ["target"] = target }));
                        script.Enqueue(call("core.patch", PatchArguments(target, EditSet(edits[index]))));
                    }
                    script.Enqueue(null);
                }
                var requests = 0;
                LlmCompletionDelegate complete = async (config, messages, options, stream, token) => {
                    var number = ++requests;
                    if (report != null) reportSkillOffered |=
                        session.LastRun.SelectedSkills.Any(skill => skill.Id == "skills.excel.analysis.reporting") &&
                        messages.Any(message => message.Role == config.SystemPromptRole &&
                            (message.Content ?? string.Empty).Contains(reportSkillBody));
                    File.WriteAllText(Path.Combine(evidence, "request-" + number + ".json"), JsonConvert.SerializeObject(messages, Formatting.Indented));
                    File.WriteAllText(Path.Combine(evidence, "context-" + number + ".json"), JsonConvert.SerializeObject(options.TraceContextReceipt ?? session.LastContextReceipt, Formatting.Indented));
                    var helper = options.TracePurpose == "context_compaction";
                    File.WriteAllText(Path.Combine(evidence, "budget-" + number + ".json"), JsonConvert.SerializeObject(new {
                        purpose = options.TracePurpose,
                        input = ModelContextBudget.InputBudgetTokens(config),
                        options = ModelContextBudget.EstimateRequestOptionsTokens(options, config),
                        repair = helper ? 0 : ModelProtocolClient.EstimateFormatRepairOverheadTokens(config),
                        continuation = helper ? 0 : ModelContextBudget.ContinuationReserveTokens(config)
                    }));
                    Console.WriteLine("MODEL request " + number);
                    LlmCompletionResult response;
                    if (scripted)
                    {
                        AssertTrue(options.TracePurpose != "context_compaction", "scripted workflow must fit without compaction");
                        if (vbaOnly && number == 2) AssertEqual(1, session.LastRun.SelectedSkills.Count,
                            "minimal VBA skill must fit the explicit profile; see retained load result");
                        AssertTrue(script.Count > 0, "scripted workflow must not need protocol repair or compaction");
                        var scriptedResponse = script.Dequeue();
                        if (scriptedResponse == null && !vbaOnly && !excelReport)
                            scriptedResponse = ScriptedVerifiedFinish(session, "All four edits verified.", "Sources updated.",
                                "Updated the report.", "core.patch", "core.patch", "core.patch", "core.patch");
                        if (scriptedResponse == null)
                            scriptedResponse = report == null
                                ? ScriptedVerifiedFinish(session, "The module patch completed with read-back.",
                                    "Исходник исправлен и проверен; выполнение VBA не проверялось.",
                                    "VBA module source was updated.", "core.patch")
                                : ScriptedVerifiedFinish(session, "The report steps and final read completed.",
                                    "Создан и проверен отчёт. Реальный Excel и внешний вид диаграммы не проверялись.",
                                    "The requested report was created and read back.",
                                    "core.read", "core.read", "excel.sheet.add",
                                    "excel.range.write", "excel.table.add", "excel.range.format", "excel.chart.upsert");
                        response = new LlmCompletionResult { Content = scriptedResponse };
                    }
                    else
                    {
                        var priorSink = options.TraceSink;
                        options.TraceSink = record => {
                            priorSink?.Invoke(record);
                            if (record.PayloadUtf8Bytes != null)
                                File.WriteAllBytes(Path.Combine(evidence, "http-" + number + "-" + record.Type + ".json"), record.PayloadUtf8Bytes);
                        };
                        try { response = await client.CompleteAsync(config, messages, options, stream, token).ConfigureAwait(false); }
                        finally { options.TraceSink = priorSink; }
                    }
                    File.WriteAllText(Path.Combine(evidence, "response-" + number + ".json"), JsonConvert.SerializeObject(response, Formatting.Indented));
                    Console.WriteLine(response.Content);
                    return response;
                };
                try
                {
                    using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(scripted ? 8 : 60)))
                    {
                        // Scripted replies are domain JSON; live replies already use the negotiated wire envelope.
                        // Do not send live responses through FixtureCompletion, which wraps scripted schema replies.
                        LlmCompletionDelegate transport = complete;
                        if (scripted)
                            transport = (config, messages, options, stream, token) =>
                                FixtureCompletion(complete, config, messages, options, stream, token);
                        var service = new ConversationRunService(adapter, executor, store, fixture.Router,
                            transport, new ContextCompactionService(transport));
                        var result = service.ExecuteWithApprovalsAsync(ChatModes.Agent, task, session, session.Context, settings,
                            tools, (kind, text, activity) => { if (activity != null) Console.WriteLine(activity.ToolId + ": " + activity.ResultMessage); },
                            cancellationToken: deadline.Token).GetAwaiter().GetResult();
                        File.WriteAllText(Path.Combine(evidence, "result.json"), JsonConvert.SerializeObject(result, Formatting.Indented));
                        passed = result.ResponseStatus == AgentResponseStatuses.Completed && result.RunViewState.ModelOutcome == "completed";
                    }
                    fixture.Journal.Rebuild();
                    var restored = store.Load(session.Id);
                    passed &= restored.Revision == session.Revision && restored.LastRun.RunId == session.LastRun.RunId &&
                        restored.LastRun.KernelState.Summary.Lifecycle == RunLifecycle.Completed &&
                        restored.LastRun.KernelState.Summary.ToolCounts.WriteUnknown == 0;
                    if (!vbaOnly && !excelReport)
                        HtmlWorkspaceEditorResourceService.RefreshSelected(restored, HtmlFixtureOwner(executor));
                    var expected = new[] { original[0][1].Replace("Old report", "Sales report"),
                        original[1][1].Replace("#112233", "#225588"), original[2][1].Replace("count += 1", "count += 2") };
                    var actual = restored.HtmlWorkspace.Files;
                    foreach (var file in actual.Where(item => original.Any(source => source[0] == item.Path)))
                        File.WriteAllText(Path.Combine(evidence, "after-" + file.Path), file.Content);
                    if (report != null) passed &= report.Checks().Values.All(value => value);
                    else passed &= (vbaOnly || actual.Count == original.Length && original.Select((file, index) => actual.Single(item => item.Path == file[0]).Content == expected[index]).All(value => value)) &&
                        adapter.GetVbaModuleCode("ReportModule") == vba.Replace("Old report", "Sales report");
                    if (vbaOnly) passed &= adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule) == 1 &&
                        session.LastRun.SelectedSkills.Count == 1 && session.LastRun.SelectedSkills[0].Id == "skills.vba.code.editing";
                    if (requireTaskList) passed &= session.LastRun.SelectedSkills.Any(skill => skill.Id == "skills.task.tracking") &&
                        session.Artifacts.Any(artifact => artifact.Kind == ChatArtifactKinds.TaskList);
                    taskPassed = passed;
                    if (requireReportSkill) passed &= reportSkillOffered;
                }
                catch (Exception ex) { taskPassed = passed = false; File.WriteAllText(Path.Combine(evidence, "error.txt"), ex.ToString()); Console.WriteLine(ex.Message); }
                finally
                {
                    File.WriteAllText(Path.Combine(evidence, "session.json"), JsonConvert.SerializeObject(session, Formatting.Indented));
                    if (report != null)
                    {
                        File.WriteAllText(Path.Combine(evidence, "after-workbook.json"), adapter.ExcelWorkbookStateForTest().ToString());
                        File.WriteAllText(Path.Combine(evidence, "report-checks.json"), JsonConvert.SerializeObject(report.Checks(), Formatting.Indented));
                    }
                    else File.WriteAllText(Path.Combine(evidence, "after-vba.txt"), adapter.GetVbaModuleCode("ReportModule"));
                    foreach (var file in Directory.EnumerateFiles(FixturePaths.Value.Root, "*", SearchOption.AllDirectories))
                    {
                        var destination = Path.Combine(evidence, "store", file.Substring(FixturePaths.Value.Root.Length).TrimStart(Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(file, destination);
                    }
                    File.WriteAllText(Path.Combine(evidence, "acceptance.json"), JsonConvert.SerializeObject(new {
                        passed, taskPassed, requests, scripted, excelReport, requireReportSkill, reportSkillOffered,
                        vbaWrites = adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule) }));
                }
            }, null, settings);
            Console.WriteLine("Workflow acceptance: " + passed);
            return passed ? 0 : 1;
        }
    }
}
