using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        // A live tool publishes through the executor's journal. ChatStore's
        // legacy artifact store cannot project that journal's exact head.
        private static DocumentArtifactStore HtmlFixtureOwner(OfficeToolExecutor executor)
        {
            return new DocumentArtifactStore(executor.ResourceAuthority.Store,
                executor.ResourceAuthority.Revisions, executor.ResourceAuthority.Payloads);
        }

        private static string CreateHtmlToolWorkspace(OfficeToolExecutor executor, ChatSession session)
        {
            var created = executor.ExecuteManual(Command("html.workspace.create", "title", "Tool fixture"),
                executor.GetControllerTools().ToList(), new AppSettings { AutoConfirmToolActions = true }, false, true, session);
            AssertTrue(created.Success, "explicit HTML fixture created: " + created.Message);
            var store = new ChatStore(FixturePaths.Value);
            var artifact = session.Artifacts.Last(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
            var owner = HtmlFixtureOwner(executor);
            var target = HtmlWorkspaceTargets.Workspace(owner, session, artifact);
            new ArtifactWorkingSetService(owner, executor.ResourceMutations)
                .Change(session, LinkRequest(session, ChatResourceUri.CreateArtifactRevision(session, artifact).Uri, false), store.Save);
            return target;
        }

        private static HtmlWorkspaceDataBinding BindOfficeSourceToHtml(OfficeToolExecutor executor, ChatSession session,
            string name, string target, string view)
        {
            var workspace = CreateHtmlToolWorkspace(executor, session);
            var bind = Command(HtmlWorkspaceToolCatalog.BindDataToolId,
                "workspace", workspace, "name", name, "target", target, "view", view, "policy", "head");
            var bound = executor.ExecuteManual(bind, executor.GetControllerTools().ToList(), new AppSettings(), false, false, session);
            AssertTrue(bound.Success, "HTML binds " + target + ": " + bound.Message);
            HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
            var binding = session.HtmlWorkspace.DataSources.Single(item => item.Name == name).Binding;
            AssertEqual("head", binding.Policy, "the saved binding follows the live source");
            AssertEqual(view, binding.View, "the saved binding uses the requested view");
            return binding;
        }

        private static ToolExecutionRecord ExecuteHtmlViewFixture(OfficeToolExecutor executor, ChatSession session,
            RNAssistant.Office.Runtime.NativeToolRuntimeAdapter runtime, string toolId, JObject arguments)
        {
            var result = ExecuteHtmlNative(runtime, toolId, arguments);
            HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
            return result;
        }

        private static void HtmlWorkspaceUsesExactNativeOwnership()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"),
                delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
                {
                    var session = NewSession(adapter);
                    var workspace = CreateHtmlToolWorkspace(executor, session);
                    var definitions = executor.GetControllerTools()
                        .Where(tool => HtmlWorkspaceToolCatalog.Owns(tool.Id))
                        .ToList();
                    AssertEqual(7, definitions.Count,
                        "semantic HTML workspace family is registered");
                    foreach (var definition in definitions)
                    {
                        AssertTrue(definition.Policy != null,
                            definition.Id + " owns an exact typed policy");
                        var catalogRead = definition.Id == HtmlWorkspaceToolCatalog.ListAssetsToolId;
                        AssertEqual(catalogRead ? ToolEffect.Read : ToolEffect.Write, definition.Policy.Effect,
                            definition.Id + " effect policy");
                        AssertEqual(catalogRead ? ToolVerification.None : ToolVerification.Tool,
                            definition.Policy.Verification,
                            definition.Id + " verification policy");
                        AssertEqual("agent",
                            string.Join(",", definition.Policy.AllowedModes),
                            definition.Id + " is Agent-only");
                    }
                    var writeFileSchema = JObject.Parse(executor.GetControllerTools().Single(definition =>
                        definition.Id == ResourceMutationToolCatalog.Write).ArgumentSchemaJson);
                    string nestedArgumentsError;
                    AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject
                        {
                            ["target"] = "HTML file: index.html in " + workspace,
                            ["content"] = "<main>root</main>",
                            ["arguments"] = new JObject
                            {
                                ["target"] = "HTML file: index.html in " + workspace,
                                ["content"] = "<main>nested</main>"
                            }
                        }, writeFileSchema, false, out nestedArgumentsError),
                        "HTML write rejects a second arguments wrapper");
                    AssertContains(nestedArgumentsError,
                        "$ contains unsupported property arguments",
                        "HTML write reports the exact repairable wrapper error");
                    var bindDefinition = definitions.Single(definition =>
                        definition.Id == HtmlWorkspaceToolCatalog.BindDataToolId);
                    AssertContains(bindDefinition.Description,
                        "RN.resources.open(name)",
                        "HTML bind describes its bounded resource API");
                    var bindSchema = JObject.Parse(bindDefinition.ArgumentSchemaJson);
                    AssertTrue(bindSchema["properties"]["target"] != null &&
                        bindSchema["properties"]["transform"] == null,
                        "HTML binding selects a resource view, not a second transform pipeline");
                    string bindError;
                    AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                        ["workspace"] = workspace, ["name"] = "sales", ["target"] = "attachment: records.json",
                        ["view"] = "table", ["path"] = "$.records"
                    }, bindSchema, false, out bindError), "HTML binding admits an explicit structural path");
                    AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                        ["workspace"] = workspace, ["name"] = "sales", ["target"] = "attachment: records.json",
                        ["view"] = "table", ["path"] = "$[*]"
                    }, bindSchema, false, out bindError), "HTML binding rejects wildcard structural paths before execution");
                    AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                        ["workspace"] = workspace, ["name"] = "sales", ["target"] = "attachment: records.json",
                        ["view"] = "records", ["path"] = "$.records"
                    }, bindSchema, false, out bindError), "new HTML bindings expose only table");
                    AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                        ["workspace"] = workspace, ["name"] = "sales", ["target"] = "attachment: records.json",
                        ["view"] = "text", ["path"] = "$.records"
                    }, bindSchema, false, out bindError), "HTML binding rejects structural selectors on complete views");
                    AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                        ["workspace"] = workspace, ["name"] = "page", ["target"] = "File: report.pdf",
                        ["view"] = "render-page", ["pageIndex"] = 0
                    }, bindSchema, false, out bindError), "HTML binding admits an explicit page index");
                    AssertEqual(@"^\$(?:\.[A-Za-z_][A-Za-z0-9_]*)*$",
                        (string)ToolSchemaSupport.ForStructuredOutput(bindSchema)
                            .SelectToken("anyOf[1].properties.path.pattern"),
                        "structured model schema retains the path constraint");
                    var invalidPattern = (JObject)bindSchema.DeepClone();
                    invalidPattern.SelectToken("anyOf[1].properties.path.pattern").Replace("[");
                    JObject ignoredSchema;
                    AssertTrue(!ToolSchemaSupport.TryParse(new ToolCatalogEntry {
                        Id = "test.invalid_pattern", ArgumentSchemaJson = invalidPattern.ToString(Formatting.None)
                    }, out ignoredSchema, out bindError), "invalid schema patterns fail catalog admission");

                    var allTools = OfficeToolCatalog.ForHost(adapter.HostName)
                        .Concat(executor.GetControllerTools()).ToList();
                    var runtime = executor.CreateNativeRuntime(
                        session, allTools, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                    foreach (var definition in definitions)
                    {
                        AssertTrue(runtime.Describe(new ToolCall(
                                "exact_" + definition.Name,
                                definition.Id, "{}")) != null,
                            definition.Id + " has an exact native binding");
                        AssertTrue(runtime.Describe(new ToolCall(
                                "alias_" + definition.Name,
                                definition.Id.ToUpperInvariant(), "{}")) == null,
                            definition.Id + " has no case alias");
                    }

                    var searchBinding = ExecuteHtmlViewFixture(executor, session, runtime,
                        HtmlWorkspaceToolCatalog.BindDataToolId,
                        new JObject { ["workspace"] = workspace, ["name"] = "search", ["target"] = "Excel search scope: sheet 'Data'",
                            ["view"] = "table", ["path"] = "$" });
                    AssertEqual(ToolExecutionOutcome.Error, searchBinding.Outcome,
                        "Excel search evidence is not accepted as tabular source data");
                    AssertContains(searchBinding.Result.Message, "Excel range, table, or name",
                        "search binding failure gives the exact recovery route");
                    AssertEqual(ToolFailureKind.RejectedNoEffect,
                        searchBinding.Recovery.FailureKind,
                        "invalid HTML binding certifies no workspace effect");
                    AssertEqual(ToolRetryPolicy.Replan,
                        searchBinding.Recovery.RetryPolicy,
                        "invalid HTML binding requires a different semantic target");

                    adapter.AddExcelTableForTest(
                        "Data", "A1:B4", "Sales", true, string.Empty);
                    var advertised = executor.ResourceGateway.Find(
                        session, "Sales", "all").Items
                        .First(item => item.Type == "Excel table");
                    AssertTrue(advertised.Representations.Contains("table") &&
                        !advertised.Representations.Contains("records"),
                        "model discovery advertises one structural view");
                    var tableBinding = ExecuteHtmlViewFixture(executor, session, runtime,
                        HtmlWorkspaceToolCatalog.BindDataToolId,
                        new JObject { ["workspace"] = workspace, ["name"] = "table-sales",
                            ["target"] = "Excel table: Sales",
                            ["view"] = "table" });
                    AssertEqual(ToolExecutionOutcome.Ok, tableBinding.Outcome,
                        "HTML binding applies an Office target's canonical record view");
                    AssertEqual("$.values", session.HtmlWorkspace.DataSources
                            .Single(item => item.Name == "table-sales").Binding.ViewPath,
                        "HTML binding persists the runtime-selected canonical path");

                    var upsert = ExecuteHtmlViewFixture(executor, session, runtime,
                        ResourceMutationToolCatalog.Write,
                        new JObject
                        {
                            ["target"] = "HTML file: index.html in " + workspace,
                            ["content"] = "<main>native</main>"
                        });
                    AssertEqual(ToolExecutionOutcome.Ok, upsert.Outcome,
                        "native HTML upsert succeeds");
                    AssertEqual(ToolDispatchEvidence.MayHaveDispatched,
                        upsert.Evidence.Dispatch,
                        "HTML upsert marks dispatch before session mutation");
                    AssertEqual(ToolEffectEvidence.VerifiedChange,
                        upsert.Evidence.Effect,
                        "HTML upsert reports verified change");
                    AssertTrue(upsert.Result.Message.IndexOf("SHA-256",
                            StringComparison.OrdinalIgnoreCase) < 0,
                        "HTML write does not put a runtime content hash in the visible result");
                    var upsertData = JObject.Parse(upsert.Result.DataJson);
                    var durableReferences = new[] { upsertData["artifactRef"] }
                        .Concat((JArray)upsertData["members"]);
                    var resultReferences = upsert.Result.Resources;
                    AssertTrue(resultReferences.Count > 0 &&
                        resultReferences.All(reference => reference.IsExact),
                        "HTML mutation references remain revision-pinned after preflight");
                    AssertTrue(durableReferences.All(expected => resultReferences.Any(reference =>
                            reference.Uri == (string)expected["uri"] &&
                            reference.Revision == (string)expected["revision"])),
                        "terminal result retains all durable workspace and member references");
                    AssertTrue(upsertData["preflight"] != null,
                        "HTML write runs static preflight automatically");

                    var projectedInvocation = new ToolInvocation
                    {
                        ToolCallId = "html_projection",
                        ToolId = ResourceMutationToolCatalog.Write
                    };
                    var projected = ModelToolResultProjection.Project(
                        AgentJsonProtocol.CreateToolResultMessage(
                            projectedInvocation, upsert.Result,
                            ToolResultRoles.Tool));
                    AssertContains(projected.Content, "index.html",
                        "HTML model result retains the semantic path");
                    AssertTrue(projected.Content.IndexOf("rna://",
                            StringComparison.Ordinal) < 0 &&
                        projected.Content.IndexOf("artifactId",
                            StringComparison.Ordinal) < 0 &&
                        projected.Content.IndexOf("revisionArtifactId",
                            StringComparison.Ordinal) < 0 &&
                        projected.Content.IndexOf("contentSha256",
                            StringComparison.Ordinal) < 0 &&
                        projected.Content.IndexOf("sourceTool",
                            StringComparison.Ordinal) < 0,
                        "HTML model result hides URI, revision, hash, and source identity");

                    string contractError;
                    AssertTrue(ModelToolResultProjection.ValidateAcceptedCall(
                            new ToolCall("html_current",
                                ResourceMutationToolCatalog.Write,
                                "{\"target\":\"HTML file: index.html in HTML workspace: Test\",\"content\":\"ok\"}"),
                            out contractError),
                        "current semantic HTML write is replayable");
                    AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(
                            new ToolCall("html_old",
                                "html.workspace.upsert.file", "{}"),
                            out contractError),
                        "retired HTML upsert requires reset");
                    AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(
                            new ToolCall("html_runtime_arg",
                                ResourceMutationToolCatalog.Write,
                                "{\"target\":\"HTML file: index.html in HTML workspace: Test\",\"content\":\"ok\",\"uri\":\"rna://runtime\"}"),
                            out contractError),
                        "HTML history rejects runtime-owned arguments");
                    AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(
                            new ToolCall("html_nested_read",
                                HtmlWorkspaceToolCatalog.BindDataToolId,
                                "{\"name\":\"sales\",\"sourceTool\":\"excel.read_range\"}"),
                            out contractError),
                        "HTML history rejects nested source execution");

                    var sourceArtifact = new ChatArtifact { Kind = ChatArtifactKinds.File, Title = "native-sales.json",
                        MimeType = "application/json", InlineText = "[{\"sales\":120}]" };
                    session.Artifacts.Add(sourceArtifact);
                    var target = executor.ResourceGateway.Find(session, "native-sales.json", "conversation").Items.Single().Target;
                    var bind = ExecuteHtmlViewFixture(executor, session, runtime, HtmlWorkspaceToolCatalog.BindDataToolId,
                        new JObject { ["workspace"] = workspace, ["name"] = "sales", ["target"] = target, ["view"] = "text", ["policy"] = "head" });
                    AssertEqual(ToolExecutionOutcome.Ok, bind.Outcome, "native canonical binding succeeds: " + bind.Result.Message + " " + bind.Result.DataJson);
                    AssertEqual(ToolEffectEvidence.VerifiedChange, bind.Evidence.Effect, "binding change is verified");
                    var binding = session.HtmlWorkspace.DataSources.Single(item => item.Name == "sales").Binding;
                    AssertContains(binding.Resource.Uri, sourceArtifact.Id, "binding points to resource, not a tool result");
                    AssertTrue(runtime.Describe(new ToolCall("retired-refresh", HtmlWorkspaceToolCatalog.RefreshDataToolId, "{}")) == null,
                        "retired refresh has no runtime binding");
                });
        }

        private static void HtmlWorkspacePatchDiagnosticsAreBounded()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var workspace = CreateHtmlToolWorkspace(executor, session);
                var tools = executor.GetControllerTools().ToList();
                var owner = HtmlFixtureOwner(executor);
                var metadata = ConversationMetadata.From(session);
                var logical = HtmlWorkspaceIdentity.LogicalId(session.ActiveHtmlArtifactId);
                var target = "HTML file: app.js in " + workspace;
                Func<ResourceRef> head = () => owner.CurrentHtmlSnapshot(metadata, logical);
                Func<ResourceRef, string> read = exact => executor.ResourceGateway.ReadWhole(session, exact, ResourceRepresentations.Source).Result.Text;
                Func<string, string, RNAssistant.Office.Contracts.ToolRunResult> write = (path, content) => executor.ExecuteManual(
                    Command("core.write", "target", "HTML file: " + path + " in " + workspace, "content", content), tools,
                    new AppSettings { AutoConfirmToolActions = true }, false, false, session);
                Func<string, TextPatch, ToolExecutionRecord> patch = (path, body) =>
                {
                    var pending = PrepareVbaNative(executor, session, Command("core.patch", "targets", PatchTargets(PatchSection("HTML file: " + path + " in " + workspace, body))));
                    var result = pending.Record.Outcome == ToolExecutionOutcome.AwaitingConfirmation ? ConfirmVbaNative(pending) : pending.Record;
                    HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                    return result;
                };
                var source = "const first = 1;\nconst second = 2;\r\nconst third = 3;";
                AssertTrue(write("app.js", source).Success, "mixed-newline HTML member is created through core.write");
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                var revision = session.ActiveHtmlArtifactId;
                var before = head();
                var original = executor.ResourceGateway.ResolveIntentTarget(session, target, true).Reference;
                AssertEqual(source, read(original), "original bytes are visible through the exact owner");
                var checkpoint = SaveHtmlCheckpoint(owner, session, "original-source");
                AssertEqual(before.Uri, checkpoint.ContentReference.Uri, "the saved version pins the original root");
                var versionState = owner.HtmlVersionState(metadata, logical).StateRevision;
                var failed = patch("app.js", MergeEdits(LineHunk("const first = 1;", "const first = 4;"), LineHunk("const missing = 9;", "const missing = 10;")));
                AssertEqual(ToolExecutionOutcome.Error, failed.Outcome, "missing second hunk refuses the whole file");
                AssertTrue(!failed.MayHaveDispatched && session.ActiveHtmlArtifactId == revision, "failed preparation cannot publish the earlier hunk");
                AssertEqual(before.Uri, head().Uri, "a refused hunk never advances the document head");
                var diagnostic = JsonConvert.DeserializeObject<PatchBatchResult>(failed.Result.DataJson).Targets.Single().Diagnostic;
                AssertEqual("context_not_found", diagnostic.Code, "stable common diagnostic code");
                AssertEqual(2, diagnostic.Edit.Value, "the failed hunk is identified inside its target");
                AssertEqual("read_target", diagnostic.NextAction, "the model gets a bounded correction action");
                AssertTrue(!failed.Result.DataJson.Contains(source), "failure does not inject the whole source into the result");
                var corrected = patch("app.js", MergeEdits(LineHunk("const first = 1;", "const first = 4;"), LineHunk("const second = 2;", "const second = 20;")));
                AssertEqual(ToolExecutionOutcome.Ok, corrected.Outcome, "corrected original-snapshot hunks apply");
                var expected = source.Replace("first = 1", "first = 4").Replace("second = 2", "second = 20");
                var current = executor.ResourceGateway.ResolveIntentTarget(session, target, true).Reference;
                AssertTrue(head().Uri != before.Uri, "a verified edit advances the working root");
                AssertEqual(expected, read(current), "mixed EOLs and EOF remain exact in the new publication");
                var file = HtmlWorkspaceEditorResourceService.Metadata(session).Files.Single(item => item.Path == "app.js");
                AssertEqual(current.Uri, file.Source.Uri, "selected view exposes the new exact member");
                AssertEqual(expected, session.HtmlWorkspace.Files.Single(item => item.Path == "app.js").Content,
                    "the existing refresh projects the new publication");
                AssertEqual(source, read(original), "old exact member still reads the original bytes");
                AssertEqual(versionState, owner.HtmlVersionState(metadata, logical).StateRevision,
                    "working edits never implicitly save or retarget checkpoints");
                var sameRevision = session.ActiveHtmlArtifactId;
                var unchangedHead = head();
                var unchanged = patch("app.js", LineHunk("const first = 4;", "const first = 4;"));
                AssertEqual(ResourceTargetStatus.Unchanged, unchanged.ResourceEffect.Targets.Single().Status, "no-op is explicit");
                AssertEqual(sameRevision, session.ActiveHtmlArtifactId, "no-op preserves the selected view");
                AssertEqual(unchangedHead.Uri, head().Uri, "no-op creates no workspace revision");
                AssertTrue(write("duplicate.js", "// a\r\n// b\n// a\r// b").Success, "repeated-line source");
                var ambiguous = patch("duplicate.js", EditSet(Edit("// a", "// c")));
                var audit = Environment.GetEnvironmentVariable("RNA_PATCH_RESULT_AUDIT");
                if (!string.IsNullOrEmpty(audit)) { System.IO.Directory.CreateDirectory(audit); System.IO.File.WriteAllText(System.IO.Path.Combine(audit, "ambiguity.json"), ambiguous.Result.DataJson); }
                var ambiguity = JsonConvert.DeserializeObject<PatchBatchResult>(ambiguous.Result.DataJson).Targets.Single().Diagnostic;
                AssertEqual("ambiguous_context", ambiguity.Code, "repeated literal fragments remain ambiguous across mixed EOLs");
                AssertTrue(ambiguity.Candidates.Count >= 2 && ambiguity.Candidates.Count <= 5, "diagnostic exposes bounded candidates");
                AssertTrue(write("large.js", string.Concat(Enumerable.Repeat("// source line\n", 900))).Success, "large source");
                var missingLarge = patch("large.js", LineHunk("// absent", "// new"));
                AssertTrue(missingLarge.Outcome == ToolExecutionOutcome.Error && missingLarge.Result.DataJson.Length < 4000,
                    "large-source failure stays bounded and does not materialize recovery prose");
                var oldJson = PrepareVbaNative(executor, session, Command("core.patch", "target", "HTML file: app.js", "patch", new JArray()));
                AssertTrue(oldJson.Record.Outcome == ToolExecutionOutcome.Error && !oldJson.Record.MayHaveDispatched,
                    "retired JSON patch format has no fallback");
            });
        }

        private static void HtmlWorkspaceBatchedWritesUsePerCallOperationIdentity()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"),
                delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
                {
                    var session = NewSession(adapter);
                    var workspace = CreateHtmlToolWorkspace(executor, session);
                    var definitions = OfficeToolCatalog.ForHost(adapter.HostName)
                        .Concat(executor.GetControllerTools()).ToList();
                    var runtime = executor.CreateNativeRuntime(
                        session, definitions, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                    Func<string, string, string, ToolExecutionRecord> write = delegate(string callId, string path, string content)
                    {
                        var call = new ToolCall(callId, ResourceMutationToolCatalog.Write,
                            new JObject { ["target"] = "HTML file: " + path + " in " + workspace, ["content"] = content }.ToString(Formatting.None));
                        return runtime.ExecuteAsync(new ToolExecutionContext(
                                call, runtime.Describe(call), "html_batch_run", "html_batch_turn",
                                "html_batch_step", DateTime.UtcNow, false, 4), CancellationToken.None)
                            .GetAwaiter().GetResult();
                    };

                    var first = write("html_batch_styles", "styles.css", "body { color: #123456; }");
                    var second = write("html_batch_app", "app.js", "window.ready = true;");
                    AssertEqual(ToolExecutionOutcome.Ok, first.Outcome, "first same-step HTML write succeeds: " + first.Message);
                    AssertEqual(ToolExecutionOutcome.Ok, second.Outcome, "second same-step HTML write is not treated as a replay");
                    HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
                    AssertEqual(2, session.HtmlWorkspace.Files.Count, "both files are retained in one workspace");
                    AssertTrue(session.HtmlWorkspace.Files.Any(item => item.Path == "styles.css" && item.Content.Contains("#123456")),
                        "CSS content is present");
                    AssertTrue(session.HtmlWorkspace.Files.Any(item => item.Path == "app.js" && item.Content.Contains("ready")),
                        "JS content is present");
                    var scope = executor.ResourceAuthority.Scope(session, true);
                    var operationHeads = executor.ResourceAuthority.Store.Capture(scope).Heads.Values
                        .Count(head => head.Identity.Uri.IndexOf("/html_operation_", StringComparison.Ordinal) >= 0);
                    AssertEqual(3, operationHeads, "each same-step HTML write publishes its own operation receipt");
                });
        }

        private static void HtmlWorkspaceReplacementRequiresCurrentSource()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"),
                delegate(OfficeToolExecutor executor, FakeOfficeAdapter adapter)
                {
                    var session = NewSession(adapter);
                    var workspace = CreateHtmlToolWorkspace(executor, session);
                    var definitions = OfficeToolCatalog.ForHost(adapter.HostName)
                        .Concat(executor.GetControllerTools()).ToList();
                    var runtime = executor.CreateNativeRuntime(
                        session, definitions, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                    var created = ExecuteHtmlViewFixture(executor, session, runtime,
                        ResourceMutationToolCatalog.Write,
                        new JObject { ["target"] = "HTML file: index.html in " + workspace, ["content"] = "<main>first</main>" });
                    AssertEqual(ToolExecutionOutcome.Ok, created.Outcome,
                        "initial HTML file is created");
                    AssertContains(created.Result.Message, "Current files (1): index.html",
                        "next model step receives the saved workspace inventory");

                    Func<string, string, IList<ResourceEvidence>, ToolExecutionRecord> replace =
                        delegate(string step, string content, IList<ResourceEvidence> evidence)
                        {
                            var callId = "html_replace_" + step;
                            var call = new ToolCall(callId, ResourceMutationToolCatalog.Write,
                                new JObject { ["target"] = "HTML file: index.html in " + workspace, ["content"] = content }
                                    .ToString(Formatting.None));
                            session.Messages.Add(new ChatMessage
                            {
                                Id = "accepted_" + step,
                                Role = "assistant",
                                RunId = "html_guard_run",
                                ToolCallId = callId,
                                AcceptedCallOrigin = new AcceptedToolCallOrigin(step, "attempt_" + step, 0),
                                ResourceEvidence = (evidence ?? new List<ResourceEvidence>()).ToList()
                            });
                            var result = runtime.ExecuteAsync(new ToolExecutionContext(
                                    call, runtime.Describe(call), "html_guard_run", "html_guard_turn",
                                    step, DateTime.UtcNow, false, 4), CancellationToken.None)
                                .GetAwaiter().GetResult();
                            HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
                            return result;
                        };

                    var original = session.ActiveHtmlArtifactId;
                    var unseen = replace("unseen", "<main>unseen</main>", null);
                    AssertEqual(ToolExecutionOutcome.Error, unseen.Outcome,
                        "unobserved replacement is rejected");
                    AssertEqual("<main>first</main>", session.HtmlWorkspace.Files.Single().Content,
                        "rejected replacement keeps exact source");
                    AssertEqual(original, session.ActiveHtmlArtifactId,
                        "rejected replacement creates no HTML revision");

                    var gateway = executor.ResourceGateway;
                    var recoveryTarget = gateway.ResolveIntentTarget(session, unseen.Recovery.SemanticTarget);
                    AssertEqual("<main>first</main>", gateway.ReadWhole(session, recoveryTarget.Reference, "source").Result.Text,
                        "source guard recovery advertises a readable exact member target");
                    var member = gateway.List(session, "chat", ChatHtmlResourceCatalog.FileKind,
                        null, 10).Items.Single(item => item.Title == "index.html");
                    var read = gateway.Read(session, new ResourceReadRequest
                    {
                        Reference = member.Reference,
                        Representation = ResourceRepresentations.Source,
                        MaxChars = 32000
                    }).Result;
                    var observed = gateway.Evidence(session, read).ToList();
                    AssertEqual(ToolExecutionOutcome.Ok,
                        replace("observed", "<main>second</main>", observed).Outcome,
                        "replacement after current complete source read succeeds");
                    AssertEqual("<main>second</main>", session.HtmlWorkspace.Files.Single().Content,
                        "observed replacement changes source");
                    AssertEqual(ToolExecutionOutcome.Error,
                        replace("stale", "<main>stale</main>", observed).Outcome,
                        "earlier source evidence cannot overwrite a later revision");
                    AssertEqual("<main>second</main>", session.HtmlWorkspace.Files.Single().Content,
                        "stale replacement keeps the newer source");

                    member = gateway.List(session, "chat", ChatHtmlResourceCatalog.FileKind,
                        null, 10).Items.Single(item => item.Title == "index.html");
                    read = gateway.Read(session, new ResourceReadRequest
                    {
                        Reference = member.Reference,
                        Representation = ResourceRepresentations.Source,
                        MaxChars = 32000
                    }).Result;
                    var currentEvidence = gateway.Evidence(session, read).Single();
                    var sourceLength = session.HtmlWorkspace.Files.Single().Content.Length;
                    var prefix = new ResourceEvidence("prefix", currentEvidence.ScopeId,
                        currentEvidence.Resource, ResourceRepresentations.Source,
                        new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: 0, end: 8),
                        false, currentEvidence.AuthorityGeneration,
                        contentSha256: currentEvidence.ContentSha256);
                    var suffix = new ResourceEvidence("suffix", currentEvidence.ScopeId,
                        currentEvidence.Resource, ResourceRepresentations.Source,
                        new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: 8, end: sourceLength),
                        true, currentEvidence.AuthorityGeneration,
                        contentSha256: currentEvidence.ContentSha256);
                    AssertEqual(ToolExecutionOutcome.Error,
                        replace("partial", "<main>partial</main>", new[] { suffix }).Outcome,
                        "final source chunk alone does not authorize full replacement");
                    AssertEqual(ToolExecutionOutcome.Ok,
                        replace("chunked", "<main>third</main>", new[] { prefix, suffix }).Outcome,
                        "contiguous source chunks from one current revision authorize replacement");

                    member = gateway.List(session, "chat", ChatHtmlResourceCatalog.FileKind,
                        null, 10).Items.Single(item => item.Title == "index.html");
                    read = gateway.Read(session, new ResourceReadRequest
                    {
                        Reference = member.Reference,
                        Representation = ResourceRepresentations.Source,
                        MaxChars = 32000
                    }).Result;
                    var earlierInput = gateway.Evidence(session, read).ToList();
                    session.Messages.Add(new ChatMessage { Role = "assistant",
                        RunId = "html_guard_run", ToolCallId = "later-read-step",
                        AcceptedCallOrigin = new AcceptedToolCallOrigin("later-read-step", "attempt", 0),
                        ResourceEvidence = earlierInput });
                    executor.MutateLocalResources(session, HtmlWorkspaceToolCatalog.WriteFileToolId,
                        null, () => HtmlWorkspaceToolService.UpsertFile(session, "app.js", "script", "run();", false));
                    AssertEqual(ToolExecutionOutcome.Ok,
                        replace("carried", "<main>fourth</main>", earlierInput).Outcome,
                        "same-run complete source stays usable after an unrelated file changes the workspace root");
                    AssertEqual("<main>fourth</main>", session.HtmlWorkspace.Files.Single(item => item.Path == "index.html").Content,
                        "carried observation replaces only its matching file");
                    member = gateway.List(session, "chat", ChatHtmlResourceCatalog.FileKind,
                        null, 10).Items.Single(item => item.Title == "index.html");
                    read = gateway.Read(session, new ResourceReadRequest
                    {
                        Reference = member.Reference,
                        Representation = ResourceRepresentations.Source,
                        MaxChars = 32000
                    }).Result;
                    session.Messages.Add(new ChatMessage { Role = "assistant",
                        RunId = "another-run", ToolCallId = "foreign-read-step",
                        AcceptedCallOrigin = new AcceptedToolCallOrigin("foreign-read-step", "attempt", 0),
                        ResourceEvidence = gateway.Evidence(session, read).ToList() });
                    AssertEqual(ToolExecutionOutcome.Error,
                        replace("foreign", "<main>fifth</main>", null).Outcome,
                        "a source observation from another run cannot authorize replacement");
                });
        }

        private static void HtmlWorkspaceVisibleSourceReadAuthorizesNextWrite()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var settings = new AppSettings { AutoConfirmToolActions = true, ContextWindowOverrideTokens = 64000 };
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), () => settings,
                    value => settings = value, paths);
                var session = NewSession(adapter);
                session.Mode = ChatModes.Agent;
                session.LastRun = new ChatRunRecord { RunId = "html-visible-run",
                    TurnId = "html-visible-turn", ResponseProtocolVersion = ConversationResponse.ProtocolVersion };
                executor.MutateLocalResources(session, HtmlWorkspaceToolCatalog.WriteFileToolId,
                    null, () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<main>before</main>", true));
                var catalogs = executor.CaptureCatalogs();
                var tools = ConversationRunService.PrepareToolsForRun(executor.GetHostTools()
                    .Concat(executor.GetControllerTools()).Concat(executor.CapturePublishedGlobalTools(catalogs)));
                var skills = executor.CaptureSkills(catalogs);
                var runtime = executor.CreateNativeRuntime(session, tools, settings, "agent", false, manualRun: true);
                var target = executor.ResourceGateway.Find(session, "index.html", "html").Items
                    .Single(item => item.Type == "HTML file").Target;
                var readCall = new ToolCall("html-visible-read", ResourceToolCatalog.ReadToolId,
                    new JObject { ["target"] = target, ["representation"] = "source" }.ToString(Formatting.None));
                var read = runtime.ExecuteAsync(new ToolExecutionContext(readCall, runtime.Describe(readCall),
                    session.LastRun.RunId, session.LastRun.TurnId, "read-step", DateTime.UtcNow, false, 4),
                    CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolExecutionOutcome.Ok, read.Outcome, "exact current HTML source is read");
                var args = new Dictionary<string, object> { ["target"] = target, ["representation"] = "source" };
                var acceptedRead = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                    Id = readCall.Id, Name = readCall.Name, Arguments = args }, "Read source.",
                    "Read the current HTML source.", null,
                    settings.ToolResultRole, new AcceptedToolCallOrigin("read-step", "read-attempt", 0));
                acceptedRead.RunId = session.LastRun.RunId;
                var invocation = new ToolInvocation { ToolId = readCall.Name, ToolCallId = readCall.Id,
                    Arguments = args };
                var acceptedResult = AgentJsonProtocol.CreateToolResultMessage(invocation,
                    new ToolResultMaterialization(read.Result, resourceEvidence: read.ResourceEvidence),
                    settings.ToolResultRole);
                acceptedResult.RunId = session.LastRun.RunId;
                session.Messages.Add(new ChatMessage { Role = "user", Content = "Update the HTML page." });
                session.Messages.Add(acceptedRead);
                session.Messages.Add(acceptedResult);
                var store = new ChatStore(paths);
                store.Save(session);
                using (var model = ConversationModelSession.CreateAsync(adapter, null, null,
                    EventStore(store), ChatModes.Agent, "Update the HTML page.", session,
                    NewContext(adapter), settings, tools, skills.Skills, null, false, null,
                    CancellationToken.None, executor.ResourceAuthority, executor.Payloads,
                    () => skills, catalogs.Authority.Generation).GetAwaiter().GetResult())
                {
                    var request = model.CreateRequest("write-step",
                        new ModelProtocolCallContext(new string[0]));
                    AssertTrue(request.AcceptedMessages.Any(item => item.ToolCallId == readCall.Id &&
                        item.ResourceEvidence.Any(evidence => evidence.View == ResourceRepresentations.Source)),
                        "complete read remains visible in the next model input");
                    const string writeId = "html-visible-write";
                    model.AppendAcceptedResponse(new[] { ConversationRunProjection.CreateToolCallMessage(new AgentToolCall { Id = writeId,
                        Name = ResourceMutationToolCatalog.Write,
                        Arguments = new Dictionary<string, object> { ["target"] = target,
                            ["content"] = "<main>after</main>" } }, "Update page.",
                        "Update the observed HTML source.", null, ToolResultRoles.User,
                        new AcceptedToolCallOrigin("write-step", "write-attempt", 0)) });
                    var accepted = session.Messages.Last();
                    accepted.RunId = session.LastRun.RunId;
                    AssertTrue(accepted.ResourceEvidence.Any(evidence =>
                        evidence.View == ResourceRepresentations.Source),
                        "accepted write keeps source evidence from its exact model request");
                    var writeCall = new ToolCall(writeId, ResourceMutationToolCatalog.Write,
                        new JObject { ["target"] = target, ["content"] = "<main>after</main>" }
                            .ToString(Formatting.None));
                    var written = runtime.ExecuteAsync(new ToolExecutionContext(writeCall,
                        runtime.Describe(writeCall), session.LastRun.RunId, session.LastRun.TurnId,
                        "write-step", DateTime.UtcNow, false, 4), CancellationToken.None)
                        .GetAwaiter().GetResult();
                    AssertEqual(ToolExecutionOutcome.Ok, written.Outcome,
                        "visible complete source authorizes replacement without another read: " + written.Message);
                }
            });
        }

        private static void AppendAcceptedHtmlSource(
            ChatSession session,
            string runId,
            string callId,
            string toolId,
            JObject arguments,
            RNAssistant.Core.Tools.Contracts.ToolResult result)
        {
            session.LastRun = new ChatRunRecord
            {
                RunId = runId,
                TurnId = runId + "_turn",
                ResponseProtocolVersion = ConversationResponse.ProtocolVersion
            };
            var values = JsonConvert.DeserializeObject<Dictionary<string, object>>(
                (arguments ?? new JObject()).ToString(Formatting.None));
            var call = ConversationRunProjection.CreateToolCallMessage(
                new AgentToolCall
                {
                    Id = callId,
                    Name = toolId,
                    Arguments = values
                }, "Read source.", "Read the current source.", null, ToolResultRoles.User,
                new AcceptedToolCallOrigin("source_step", "source_attempt", 0));
            call.RunId = runId;
            session.Messages.Add(call);
            var invocation = new ToolInvocation
            {
                ToolId = toolId,
                ToolCallId = callId,
                Arguments = values
            };
            var acceptedResult = AgentJsonProtocol.CreateToolResultMessage(
                invocation, result, ToolResultRoles.User);
            acceptedResult.RunId = runId;
            session.Messages.Add(acceptedResult);
        }

        private static void HtmlDataBindingExposesReadableSource()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var workspace = CreateHtmlToolWorkspace(executor, session);
                var definitions = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var runtime = executor.CreateNativeRuntime(session, definitions, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                const string json = "[{\"year\":2026,\"value\":42}]";
                var saved = ExecuteHtmlViewFixture(executor, session, runtime, HtmlWorkspaceToolCatalog.WriteDataToolId,
                    new JObject { ["workspace"] = workspace, ["name"] = "dashboardData", ["json"] = json });
                AssertEqual(ToolExecutionOutcome.Ok, saved.Outcome, "JSON publication succeeds: " + saved.Result.Message);
                var data = JObject.Parse(saved.Result.DataJson);
                var sourceTarget = (string)data["binding"]?["sourceTarget"];
                var oldWorkspaceTarget = executor.ResourceGateway.Find(session, null, "all").Items
                    .Single(item => item.Type == "HTML workspace").Target;
                var oldWorkspaceSnapshot = executor.ResourceGateway.Find(session, null, "all").Items
                    .Single(item => item.Type == "HTML workspace").SnapshotTarget;
                var oldMemberSnapshot = executor.ResourceGateway.Find(session, null, "html").Items
                    .Single(item => item.Type == "HTML data").SnapshotTarget;
                AssertTrue(!string.IsNullOrWhiteSpace(sourceTarget), "write returns a readable source target without rediscovery");
                AssertEqual("text", (string)data["binding"]["view"], "write describes the actual automatic binding view");
                AssertContains(saved.Result.Message, "no additional bind", "write prevents redundant self-binding");
                var memberTarget = (string)((JArray)data["members"]).Single(item => (string)item["memberType"] == "data")["target"];
                var sourceRead = ExecuteHtmlViewFixture(executor, session, runtime, ResourceToolCatalog.ReadToolId,
                    new JObject { ["target"] = sourceTarget, ["representation"] = "text" });
                AssertEqual(ToolExecutionOutcome.Ok, sourceRead.Outcome, "created source resolves immediately");
                AssertEqual(json, (string)JObject.Parse(sourceRead.Result.DataJson)["text"], "read returns the actual JSON, not binding metadata");

                ExecuteHtmlViewFixture(executor, session, runtime, ResourceMutationToolCatalog.Write,
                    new JObject { ["target"] = "HTML file: index.html in " + workspace, ["content"] = "<main>Dashboard</main>" });
                var promptIndex = ChatResourcePromptIndex.Build(session, 4000);
                var latestSnapshot = executor.ResourceGateway.Find(session, null, "all").Items
                    .Single(item => item.Type == "HTML workspace").SnapshotTarget;
                AssertTrue(promptIndex.Contains(latestSnapshot) && !promptIndex.Contains(oldWorkspaceSnapshot),
                    "saved artifact index identifies the latest observed snapshot without claiming a live head");
                var bindingRead = ExecuteHtmlViewFixture(executor, session, runtime, ResourceToolCatalog.ReadToolId,
                    new JObject { ["target"] = memberTarget, ["representation"] = "text" });
                AssertEqual(ToolExecutionOutcome.Ok, bindingRead.Outcome, "member target survives an unrelated HTML write");
                var info = JObject.Parse((string)JObject.Parse(bindingRead.Result.DataJson)["text"]);
                AssertEqual(sourceTarget, (string)info["sourceTarget"], "binding read exposes the same readable source");
                AssertTrue(!info.ToString().Contains("rna://") && info["revision"] == null, "binding metadata keeps exact authority runtime-only");
                var projected = ModelToolResultProjection.Project(AgentJsonProtocol.CreateToolResultMessage(
                    new ToolInvocation { ToolCallId = "binding-read", ToolId = ResourceToolCatalog.ReadToolId },
                    bindingRead.Result, ToolResultRoles.Tool));
                AssertContains(projected.Content, sourceTarget, "source target reaches model result projection");

                var workspaceTarget = executor.ResourceGateway.Find(session, null, "all").Items
                    .Single(item => item.Type == "HTML workspace").Target;
                AssertTrue(executor.ResourceGateway.Find(session, null, "html").Items.Any(item => item.Target == workspaceTarget),
                    "HTML scope includes the document-owned workspace root advertised by guidance");
                var structure = ExecuteHtmlViewFixture(executor, session, runtime, ResourceToolCatalog.ReadToolId,
                    new JObject { ["target"] = workspaceTarget, ["representation"] = "structure" });
                AssertEqual(ToolExecutionOutcome.Ok, structure.Outcome, "workspace structure remains readable");
                var manifest = JObject.Parse((string)JObject.Parse(structure.Result.DataJson)["text"]);
                AssertTrue(!manifest.ToString().Contains("rna://"), "model manifest has semantic targets, not opaque references");
                var currentMemberTarget = executor.ResourceGateway.Find(session, null, "html").Items
                    .Single(item => item.Type == "HTML data").Target;
                AssertEqual(memberTarget, currentMemberTarget, "the working member target survives a sibling write");
                AssertTrue(oldMemberSnapshot != executor.ResourceGateway.Find(session, null, "html").Items
                    .Single(item => item.Type == "HTML data").SnapshotTarget,
                    "explicit snapshot target identifies each retained workspace revision");
                AssertTrue(((JArray)manifest["members"]).Any(item => (string)item["target"] == currentMemberTarget),
                    "manifest supplies directly readable member targets");

                foreach (var wrongTarget in new[] { memberTarget, workspaceTarget })
                {
                    var previousHead = session.ActiveHtmlArtifactId;
                    var wrong = ExecuteHtmlViewFixture(executor, session, runtime, HtmlWorkspaceToolCatalog.BindDataToolId,
                        new JObject { ["workspace"] = workspace, ["name"] = "dashboardData", ["target"] = wrongTarget, ["view"] = "text" });
                    AssertEqual(ToolExecutionOutcome.Error, wrong.Outcome, "workspace/binding metadata cannot replace source values");
                    AssertEqual(previousHead, session.ActiveHtmlArtifactId, "invalid binding retains the working data source");
                    var table = ExecuteHtmlViewFixture(executor, session, runtime, ResourceToolCatalog.ReadToolId,
                        new JObject { ["target"] = wrongTarget, ["representation"] = "table" });
                    AssertContains(table.Result.Message, "sourceTarget", "wrong structural read gives an actionable source route");
                }

                var bindArgs = new JObject { ["workspace"] = workspace, ["name"] = "dashboardData", ["target"] = sourceTarget, ["view"] = "table" };
                var rebound = ExecuteHtmlViewFixture(executor, session, runtime, HtmlWorkspaceToolCatalog.BindDataToolId, bindArgs);
                AssertEqual(ToolExecutionOutcome.Ok, rebound.Outcome, "explicit source can be rebound as table");
                var historicalBinding = ExecuteHtmlViewFixture(executor, session, runtime, ResourceToolCatalog.ReadToolId,
                    new JObject { ["target"] = oldMemberSnapshot, ["representation"] = "text" });
                AssertEqual(ToolExecutionOutcome.Ok, historicalBinding.Outcome, "historical binding remains readable after rebind");
                AssertEqual("text", (string)JObject.Parse((string)JObject.Parse(historicalBinding.Result.DataJson)["text"])["view"],
                    "historical member does not borrow the current binding view");
                var binding = session.HtmlWorkspace.DataSources.Single().Binding;
                using (var plane = new ResourceDataPlaneService(executor.ResourceGateway))
                {
                    var opened = plane.Open(session, "binding-test", binding.Resource, binding.View, binding.ViewPath);
                    var batch = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(opened.LeaseId, 0, 500, CancellationToken.None)));
                    AssertEqual(42, (int)batch["rows"][0]["value"], "HTML data plane returns actual bound records");
                    plane.Close(session.Id, "binding-test", opened.LeaseId);
                }
                var head = session.ActiveHtmlArtifactId;
                var repeated = ExecuteHtmlViewFixture(executor, session, runtime, HtmlWorkspaceToolCatalog.BindDataToolId, bindArgs);
                AssertEqual(ToolEffectEvidence.VerifiedNoChange, repeated.Evidence.Effect, "identical rebind is an explicit no-op");
                AssertEqual(head, session.ActiveHtmlArtifactId, "identical rebind does not create another workspace revision");
            });
        }

        private static ToolExecutionRecord ExecuteHtmlNative(
            RNAssistant.Office.Runtime.NativeToolRuntimeAdapter runtime,
            string toolId,
            JObject arguments)
        {
            var call = new ToolCall(Guid.NewGuid().ToString("N"), toolId,
                (arguments ?? new JObject()).ToString(Formatting.None));
            var policy = runtime.Describe(call);
            return runtime.ExecuteAsync(new ToolExecutionContext(
                    call, policy, "html_run", "html_turn",
                    Guid.NewGuid().ToString("N"), DateTime.UtcNow,
                    false, 4), CancellationToken.None)
                .GetAwaiter().GetResult();
        }
    }
}
