using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Services;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void ContextCompositionMaterializesSelectedSkillOnce()
        {
            var skill = PackageSkill("fixture.materialization");
            skill.BodyMarkdown = "UNIQUE_SKILL_BODY\r\nKeep exact \"quotes\" and C:\\source.\n";
            skill.Publication = new ResourceRef(ResourceUri.Create("catalog", "p3-skills"), "revision-one");
            var exact = SkillPublicationService.SkillResource(skill);
            var other = new ResourceRef(ResourceUri.Create("catalog", "p3-skills", "other", "body"), "revision-one");
            var scope = SkillPublicationService.ScopeId;
            var resources = new ResourceAuthoritySnapshotSet(new[] { new ResourceAuthoritySnapshot(scope, 1, "publish", 0,
                new[] { ResourceHeadState.Known(skill.Publication, 1) }) });
            var skills = new SkillCatalogSnapshot(new[] { skill });
            var pack = PackageTools(); var catalog = new ToolCatalogEntry[0];
            var session = PackageSession();
            SkillTaskService.Select(session, skill.Id, skills, pack, "load");
            var surface = SkillTaskService.Compile(session, skills, pack, catalog, catalog, "step", new AppSettings());
            var authority = new ModelAuthoritySnapshot(resources, pack.Generation, skills, null, 1);
            foreach (var variant in new[] { "exact", "partial", "other", "different-text", "not-selected" })
            {
                var body = variant == "different-text" ? skill.BodyMarkdown + "additional data" : skill.BodyMarkdown;
                var result = ContinuityResult("read-skill", "core.read", RNAssistant.Core.Tools.Contracts.ToolResult.Ok("Read skill",
                    new JObject { ["type"] = "skill", ["target"] = skill.Id, ["representation"] = "text", ["text"] = body,
                        ["complete"] = variant != "partial", ["coverage"] = JObject.FromObject(variant == "partial" ?
                            new ResourceCoverage(ResourceCoverageKinds.LineRange, start: 1, end: 2) : ResourceCoverage.Whole()) }.ToString()), ToolResultRoles.User);
                result.ResourceEvidence.Add(new ResourceEvidence("skill-read", scope, variant == "other" ? other : exact,
                    ResourceRepresentations.Text, variant == "partial" ? new ResourceCoverage(ResourceCoverageKinds.LineRange, start: 1, end: 2) : ResourceCoverage.Whole(),
                    variant != "partial", 1, dependencies: new[] { new ResourceDependency(skill.Publication,
                        ResourceRepresentations.Text, ResourceCoverage.Whole(), "catalog-publication") }, immutable: true));
                var call = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall { Id = "read-skill", Name = "core.read",
                    Arguments = new Dictionary<string, object> { ["target"] = skill.Id } }, "Read", "Read the skill source.", null, ToolResultRoles.User, FixtureCallOrigin("read-skill"));
                var durable = result.Content;
                var snapshot = new ModelContextCompiler().Compile(authority, new ChatMessage[0], new[] { call, result }, null,
                    catalog, new AppSettings(), 20000, skillSurface: variant == "not-selected" ? null : surface);
                var visible = snapshot.Messages.Single(message => message.ToolName == "core.read" && message.AcceptedCallOrigin == null);
                ToolResultWireReadResult wire; string error;
                AssertTrue(ToolResultHistoryReader.TryRead(visible, out wire, out error), "causal result stays valid: " + error);
                AssertEqual(durable, result.Content, "durable skill read is unchanged");
                AssertEqual(ToolResultRoles.User, visible.Role, "skill result uses the current history transport");
                AssertEqual("read-skill", wire.ToolCallId, "skill result stays paired with its call");
                if (variant == "exact")
                {
                    AssertTrue(wire.Data["text"] == null && (bool?)wire.Data["bodyIncluded"] == false, "only the repeated full body is removed");
                    AssertEqual(skill.Id, (string)wire.Data["retainedAt"]["id"], "receipt points to admitted skill");
                    AssertEqual(1, snapshot.Messages.Count(m => (m.Content ?? "").Contains("UNIQUE_SKILL_BODY")), "one exact materialization");
                    var entry = snapshot.Receipt.Messages.Single(m => m.SourceMessageId == result.Id);
                    var selected = snapshot.Receipt.Messages.Single(m => m.SourceMessageId == entry.RetainedAtMessageId);
                    AssertTrue(entry.EvidenceLinks.All(link => link.BodyIncludedInMessage == false), "receipt never claims omitted bytes");
                    AssertTrue(selected.EvidenceLinks.All(link => link.BodyIncludedInMessage == true), "selected body carries exact provenance");
                    AssertEqual(exact.Uri, selected.EvidenceLinks.Single().Resource.Uri, "provenance identifies the same skill source");
                    AssertEqual("skill-read", snapshot.DeliveredObservations.Single().EvidenceId,
                        "the exact body included as a selected instruction retains its read evidence");
                }
                else AssertEqual(body, (string)wire.Data["text"], "partial, foreign, changed and unselected bodies remain available");
            }
        }

        private static void CallableProfilesPreserveSkillSurface()
        {
            var read = PackageTool("fixture.read", ToolExposure.Direct);
            var write = PackageTool("fixture.write", ToolExposure.Direct, "fixture.write.v2");
            write.Policy = new ToolPolicy(ToolEffect.Write, ToolVerification.Tool, true, false,
                new[] { "agent" });
            var special = PackageTool();
            var catalog = new[] { write, special, read };
            var pack = PackageTools(catalog);
            var one = PackageSkill("fixture.one", write.Id, special.Id);
            var two = PackageSkill("fixture.two", special.Id);
            var skills = new SkillCatalogSnapshot(new[] { one, two });
            var requestedIds = new List<string> { read.Id, special.Id, "unavailable" };
            var narrow = CallableToolProfile.Explicit("fixture-minimal", requestedIds);
            requestedIds.Add(write.Id);
            AssertEqual(read.Id, narrow.Select(catalog).Single().Id,
                "profile captures its IDs and cannot expose skill-only or missing tools");
            AssertEqual(2, narrow.Select(catalog, new[] { write.Id, write.Id, special.Id }).Count,
                "explicit admission cannot duplicate schemas or bypass skill selection");

            foreach (var profile in new[] { narrow, CallableToolProfile.AllDirect("workspace-direct") })
            {
                var session = PackageSession();
                var direct = profile.Select(catalog);
                // Independent baseline: the previous Office core / workspace all-catalog inputs.
                var previousDirect = profile == narrow ? new[] { read } : catalog;
                Func<IReadOnlyList<ToolCatalogEntry>, SkillRequestSurface> compile = input =>
                    SkillTaskService.Compile(session, skills, pack, catalog, input, "step", new AppSettings());
                var initial = compile(direct);
                AssertEqual(compile(previousDirect).Arsenal.ToolFingerprint, initial.Arsenal.ToolFingerprint,
                    profile.Id + " preserves initial exact registrations");
                SkillTaskService.Select(session, one.Id, skills, pack, "load-one");
                SkillTaskService.Select(session, two.Id, skills, pack, "load-two");
                var selected = compile(direct);
                AssertEqual(compile(previousDirect).Arsenal.ToolFingerprint, selected.Arsenal.ToolFingerprint,
                    profile.Id + " preserves loaded descriptor/policy/binding revisions");
                AssertEqual(3, selected.Tools.Count, "shared dependencies and direct tools appear once");
                AssertEqual(2, selected.Arsenal.Tools.Single(tool => tool.Id == special.Id).Skills.Count,
                    "both skill owners survive deduplication");
                AssertTrue(ReferenceEquals(write, selected.Tools.Single(tool => tool.Id == write.Id)),
                    "selection does not rewrite the policy or binding");
                AssertEqual(pack.Find(write.Id).Revision,
                    selected.Arsenal.Tools.Single(tool => tool.Id == write.Id).Revision,
                    "receipt pins the original mutation registration");
                session.LastRun.SelectedSkills.Clear();
                AssertEqual(initial.Arsenal.ToolFingerprint, compile(direct).Arsenal.ToolFingerprint,
                    "removing selections returns to the profile without losing direct tools");
                AssertEqual(3, selected.Tools.Count, "prior request remains unchanged after removal");
            }
        }

        private static void SkillAdmissionUsesCompleteBudgetOnly()
        {
            foreach (var format in new[] { AgentResponseModes.JsonObject, AgentResponseModes.JsonSchema })
            {
                var settings = new AppSettings { AgentResponseMode = format, ContextWindowOverrideTokens = 32768, MaxTokens = 4096 };
                var skill = PackageSkill("fixture.large"); skill.Package = null;
                var limit = ModelContextBudget.InputBudgetTokens(settings);
                skill.BodyMarkdown = "Instruction. ";
                while (ModelContextBudget.EstimateTextTokens(skill.BodyMarkdown, settings) <= limit / 2 + 100)
                    skill.BodyMarkdown += new string('x', 512);
                var skills = new SkillCatalogSnapshot(new[] { skill });
                var catalog = new[] { PackageTool("fixture.read", ToolExposure.Direct) };
                var pack = PackageTools(catalog); var session = PackageSession();
                Func<IReadOnlyList<SelectedSkill>, ArsenalSkill, string> admit = (candidate, pending) => {
                    var surface = SkillTaskService.Compile(session, skills, pack, catalog, catalog, "step", settings, candidate);
                    var preparation = new ModelRequestPreparation(settings, surface.Tools,
                        new ModelProtocolCallContext(new[] { catalog[0].Id }), (messages, tools, schema) => messages);
                    var authority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new ResourceAuthoritySnapshot[0]),
                        pack.Generation, skills, null, session.Revision);
                    var required = new[] { new ChatMessage { Role = "developer", Content = "Follow instructions." } };
                    try {
                        var snapshot = new ModelContextCompiler().Compile(authority, required, new ChatMessage[0], null,
                            catalog, settings, preparation.MessageBudget(required), skillSurface: surface);
                        return preparation.EstimateAdmittedTokens(snapshot.Messages) <= limit ? null : "Full request overflow";
                    } catch (PromptBudgetExceededException) { return "Full request overflow"; }
                };
                SkillTaskService.Select(session, skill.Id, skills, pack, "load", admit);
                AssertEqual(1, session.LastRun.SelectedSkills.Count, "fitting skill above half budget is accepted");
                var previous = session.LastRun.SelectedSkills;
                SkillTaskService.Select(session, skill.Id, skills, pack, "same", admit);
                AssertTrue(ReferenceEquals(previous, session.LastRun.SelectedSkills), "identical selection remains stable");
                RuntimeThrows<InvalidOperationException>(() => SkillTaskService.Select(session, skill.Id, skills, pack, "refused", (candidate, pending) => "Full request overflow"));
                AssertTrue(ReferenceEquals(previous, session.LastRun.SelectedSkills), "refusal preserves selection");
            }
        }

        private static void SkillPreviewKeepsPendingCalls()
        {
            var authority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new ResourceAuthoritySnapshot[0]),
                "pack", new SkillCatalogSnapshot(null), null, 1);
            var settings = new AppSettings { AgentResponseMode = AgentResponseModes.JsonObject };
            var selected = ContinuityResult("load", SkillLoadToolHandler.ToolId,
                RNAssistant.Core.Tools.Contracts.ToolResult.Ok("Selected for the next request."));
            var attempt = Guid.NewGuid().ToString("N");
            ChatMessage Proposal(string id, string name, int index)
            {
                var call = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall { Id = id, Name = name },
                    "", "Select a skill and inspect the sources.", null, ToolResultRoles.User,
                    FixtureCallOrigin("step", attempt, index, 3));
                call.RunId = selected.RunId;
                return call;
            }
            var calls = new[] { Proposal("load", SkillLoadToolHandler.ToolId, 0),
                Proposal("read", "core.read", 1), Proposal("search", "core.search", 2) };
            var facts = calls.Concat(new[] { selected }).ToArray();
            var compiler = new ModelContextCompiler();
            ModelContextSnapshot Preview(int budget) => compiler.Compile(authority, new ChatMessage[0], facts, null,
                new ToolCatalogEntry[0], settings, budget);
            var preview = Preview(20000);
            AssertEqual(4, preview.Messages.Count, "three proposals and only the staged result");
            foreach (var call in calls)
                AssertEqual(call.Content, preview.Messages.Single(message => message.Id == call.Id).Content,
                    "each pending or completed proposal keeps its decision");
            AssertEqual(0, preview.DeliveredObservations.Count, "pending reads confer no authority");
            AssertEqual(0, preview.Receipt.ExcludedUnavailable, "pending reads have no missing historical body");
            RuntimeThrows<PromptBudgetExceededException>(() => Preview(preview.Receipt.EstimatedTokens - 1));
            RuntimeThrows<InvalidOperationException>(() => ModelReferenceProjection.Project(preview.Messages));
        }

        private static void ModelRequestPreparationBindsSnapshotAndBudget()
        {
            var read = PackageTool("fixture.read", ToolExposure.Direct);
            var edit = PackageTool();
            var tools = new[] { read, edit };
            var skill = PackageSkill("fixture.edit", edit.Id);
            var skills = new SkillCatalogSnapshot(new[] { skill });
            var session = PackageSession();
            var pack = PackageTools(tools);
            SkillTaskService.Select(session, skill.Id, skills, pack, "load");
            var snapshot = CompilePackage(session, skills, pack, tools);
            var settings = new AppSettings { AgentResponseMode = AgentResponseModes.JsonSchema,
                ContextWindowOverrideTokens = 32768, MaxTokens = 4096 };
            var context = new ModelProtocolCallContext(tools.Select(tool => tool.Id));
            Func<IReadOnlyList<ChatMessage>, IReadOnlyList<ToolCatalogEntry>, string, IReadOnlyList<ChatMessage>> projection =
                (messages, exposed, schema) => messages.Select(message => new ChatMessage {
                    Role = message.Role, Content = (message.Content ?? "").Replace("inline-schema", "") }).ToArray();
            var preparation = new ModelRequestPreparation(settings, tools, context, projection);
            var request = preparation.CreateRequest(snapshot, tools, notice => snapshot.Messages);
            AssertTrue(ReferenceEquals(request.Options, preparation.Options), "dispatch uses admitted schema options");
            AssertTrue(request.CallableTools.Any(tool => tool.Id == edit.Id), "selected skill is in the actual request");
            var wire = ModelProtocolWire.ProjectGuidance(request.ProjectJsonSchemaMessages(request.AcceptedMessages));
            AssertEqual(ModelContextBudget.EstimateAdmittedRequestTokens(wire, request.Options, settings,
                ModelProtocolClient.EstimateFormatRepairOverheadTokens(settings), ModelContextBudget.ContinuationReserveTokens(settings)),
                preparation.EstimateAdmittedTokens(snapshot.Messages), "admission counts the exact dispatched projection");
            var required = new[] { new ChatMessage { Role = "developer", Content = ModelProtocolWire.ActionGuidance + " inline-schema" } };
            var strictBudget = preparation.MessageBudget(required);
            AssertTrue(preparation.ProjectMessages(required)[0].Content != required[0].Content, "strict transport projects only wire messages");
            AssertContains(required[0].Content, "inline-schema", "full fallback prompt is retained");
            var stale = new ModelRequestPreparation(settings, new[] { read }, context, projection);
            RuntimeThrows<InvalidOperationException>(() => stale.CreateRequest(snapshot, tools, notice => snapshot.Messages));
            request.Options.ResponseFormat = LlmResponseFormats.JsonObject;
            AssertEqual(required[0].Content, preparation.ProjectMessages(required)[0].Content, "fallback preserves the complete prompt");
            request.Options.ResponseSchemaName = null;
            request.Options.ResponseSchemaJson = null;
            AssertTrue(preparation.MessageBudget(required) > strictBudget, "json_object releases strict schema budget");
        }

        private static void VisualizationSkillAutomaticPreviewGuidance()
        {
            var visual = WorkspaceSkillProvider.GetSkills().Single(skill => skill.Id == ChatVisualizationSkillProvider.Id);
            AssertEqual("1.0.3", visual.Version, "static preview and isolated script guidance has its own skill version");
            AssertContains(visual.BodyMarkdown, "static preview with scripts disabled",
                "completed HTML preview is described as automatic and static");
            AssertContains(visual.BodyMarkdown, "separate isolated native Browser page",
                "user scripts require explicit isolated Play execution");
            AssertTrue(!visual.BodyMarkdown.Contains("HTML still requires Play", StringComparison.Ordinal),
                "visual guidance does not require an extra Play step");
            AssertContains(AgentPromptDefaults.GeneralInstructions, "Play executes its scripts only in an isolated Browser page",
                "the common agent prompt matches static preview and isolated execution");
        }

        private static void BuiltInSkillPackagesLoadForEveryOfficeHost()
        {
            var visual = WorkspaceSkillProvider.GetSkills().Single(skill => skill.Id == ChatVisualizationSkillProvider.Id);
            AssertEqual("Common", visual.Host, "visual answers are host-neutral");
            AssertEqual(0, visual.Package.RequiredTools.Count, "visual answers need no mutation capability");
            var pluginAuthoring = WorkspaceSkillProvider.GetSkills().Single(skill => skill.Id == WorkspaceSkillProvider.PluginId);
            AssertTrue(pluginAuthoring.BodyMarkdown.Contains(VisualAnnotationSourceWorkflow.Common),
                "plugin source authoring includes the shared annotation-to-source procedure");
            var mutations = ResourceMutationToolCatalog.GetTools().ToDictionary(tool => tool.Id);
            foreach (var skill in WorkspaceSkillProvider.GetSkills())
                foreach (var dependency in skill.Package.RequiredTools.Concat(skill.Package.OptionalTools))
                    if (mutations.TryGetValue(dependency.Id, out var mutation))
                        AssertEqual(mutation.ContractVersion, dependency.ContractVersion, skill.Id + " admits " + dependency.Id);

            var pluginCatalog = new SkillCatalogSnapshot(new[] { pluginAuthoring });
            var fileTools = pluginAuthoring.Package.RequiredTools.Select(item =>
                mutations.TryGetValue(item.Id, out var mutation) ? mutation : PackageTool(item.Id)).ToArray();
            var withoutPlugins = SkillTaskService.Select(PackageSession(), pluginAuthoring.Id,
                pluginCatalog, PackageTools(fileTools), "plugin-without-capabilities");
            AssertContains(withoutPlugins.Reason, "package validation", "missing check has explicit fallback");
            AssertContains(withoutPlugins.Reason, "activation is unavailable", "missing apply has explicit fallback");
            var withPlugins = fileTools.Concat(new[] { PackageTool("plugins.check"), PackageTool("plugins.apply") }).ToArray();
            var pluginSession = PackageSession();
            SkillTaskService.Select(pluginSession, pluginAuthoring.Id, pluginCatalog,
                PackageTools(withPlugins), "plugin-with-capabilities");
            var pluginSurface = SkillTaskService.Compile(pluginSession, pluginCatalog, PackageTools(withPlugins),
                withPlugins, fileTools, "plugin-next-step", new AppSettings());
            AssertTrue(pluginSurface.Tools.Any(tool => tool.Id == "plugins.check") &&
                pluginSurface.Tools.Any(tool => tool.Id == "plugins.apply"),
                "plugin skill admits available validation and activation on the next request");

            foreach (var host in new[] { "Excel", "Word", "PowerPoint", "Outlook" })
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost(host);
                var settings = new AppSettings();
                var executor = new RNAssistant.Office.Tools.OfficeToolExecutor(adapter,
                    new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths),
                    () => settings, value => settings = value, paths);
                var publication = executor.CaptureCatalogs();
                var skills = executor.CaptureSkills(publication);
                var tools = new ToolCatalogService(adapter, executor).GetPublishedVisibleTools(publication.Tools);
                var pack = new ToolPackSnapshot("host-skills", ChatModes.Agent, host, tools.Select(tool =>
                    ToolPackSnapshot.Capture(new ToolDescriptor(tool.Id, tool.Description,
                        tool.ArgumentSchemaJson, tool.Exposure, tool.ContractVersion), tool.Policy, tool.Binding)));
                AssertTrue(skills.Skills.Any(skill => skill.Host == host), host + " publishes its host skill");
                var hostVisual = skills.Skills.Single(skill => skill.Id == ChatVisualizationSkillProvider.Id);
                AssertEqual(visual.BodyMarkdown, hostVisual.BodyMarkdown, "Office and workspace use one visualization definition");
                AssertEqual(0, hostVisual.Package.RequiredTools.Count, "Office visualization is instruction-only");
                AssertTrue(skills.Skills.Single(skill => skill.Id == "skills.html.workspace.authoring")
                    .BodyMarkdown.Contains(VisualAnnotationSourceWorkflow.Common),
                    host + " HTML authoring includes the same annotation-to-source procedure");
                if (host == "Outlook")
                    AssertTrue(!skills.Skills.Any(skill => skill.Id == "skills.vba.code.editing" ||
                        skill.Id == "skills.vba.userform.authoring" || skill.Id == "skills.tool.authoring"),
                        "Outlook does not advertise unsupported VBA source or package authoring");
                foreach (var skill in skills.Skills.Where(item => item.BuiltIn))
                {
                    foreach (var dependency in skill.Package.RequiredTools)
                        AssertTrue(pack.Find(dependency.Id) != null,
                            host + " skill " + skill.Id + " requires available tool " + dependency.Id);
                    var session = NewSession(adapter);
                    session.LastRun = new ChatRunRecord { RunId = "host-skill", TurnId = "host-skill",
                        StartedUtc = DateTime.UtcNow, ConversationPolicy = ConversationRunPolicy.For(ChatModes.Agent) };
                    var selected = SkillTaskService.Select(session, skill.Id, skills, pack, "load");
                    AssertEqual(skill.Id, selected.Id, host + " can select its advertised skill " + skill.Id);
                    AssertTrue(selected.Tools.All(id => tools.Any(tool => tool.Id == id)),
                        host + " selection binds only its published tools: " + skill.Id);
                    var advertisedOperations = skill.Id == "skills.word.document.editing"
                        ? new[] { "word.text.write", "word.text.format", "word.table.add", "word.comment.add" }
                        : skill.Id == "skills.powerpoint.deck.building"
                        ? new[] { "powerpoint.slide.add", "powerpoint.text.set", "powerpoint.object.add", "powerpoint.slide.move" }
                        : skill.Id == "skills.outlook.email.assistant"
                        ? new[] { "outlook.draft.create", "outlook.mail.update", "outlook.archive.index" }
                        : new string[0];
                    if (advertisedOperations.Length > 0)
                    {
                        var initial = CallableToolPack.Create(ChatModes.Agent, host, "host-skill", tools);
                        var surface = SkillTaskService.Compile(session, skills, pack, tools, initial.Tools,
                            "host-authoring-step", settings);
                        foreach (var id in advertisedOperations)
                            AssertTrue(surface.Tools.Any(tool => tool.Id == id),
                                skill.Id + " exposes its advertised operation from bootstrap: " + id);
                    }
                    if (skill.Id == "skills.excel.analysis.reporting")
                    {
                        var initial = CallableToolPack.Create(ChatModes.Agent, host, "host-skill", tools);
                        var surface = SkillTaskService.Compile(session, skills, pack, tools, initial.Tools,
                            "report-step", settings);
                        foreach (var id in new[] { "excel.sheet.add", "excel.range.write", "excel.table.add",
                            "excel.range.format", "excel.chart.upsert", "excel.chat.chart.create" })
                            AssertTrue(surface.Tools.Any(tool => tool.Id == id),
                                "report skill supplies its workflow tools from the minimal bootstrap: " + id);
                    }
                }
            });
        }

        private static ToolCatalogEntry PackageTool(string id = "fixture.special", ToolExposure exposure = ToolExposure.Skill,
            string binding = "fixture.handler")
        {
            return new ToolCatalogEntry { Id = id, Name = id, Description = "Fixture operation", BuiltIn = true,
                Exposure = exposure, Policy = new ToolPolicy(ToolEffect.Read, ToolVerification.None, false, true, new[] { "agent", "plan" }),
                Binding = new ToolBinding(binding) };
        }

        private static ToolPackSnapshot PackageTools(params ToolCatalogEntry[] catalog)
        {
            return new ToolPackSnapshot("fixture", "agent", "Common", catalog.Select(tool => ToolPackSnapshot.Capture(
                new ToolDescriptor(tool.Id, tool.Description, tool.ArgumentSchemaJson, tool.Exposure, tool.ContractVersion), tool.Policy, tool.Binding)));
        }

        private static SkillDefinition PackageSkill(string id = "fixture.skill", params string[] dependencies)
        {
            return new SkillDefinition { Id = id, Name = id, Description = "Fixture procedure", BodyMarkdown = "Complete immutable rules for " + id,
                Package = new SkillPackageManifest { PackageId = "fixture.package", RequiredTools = dependencies.Select(tool => new SkillToolDependency { Id = tool }).ToList() } };
        }

        private static ChatSession PackageSession()
        {
            var session = NewSession(FakeOfficeAdapter.ForHost("Word"));
            session.Mode = "agent";
            session.LastRun = new ChatRunRecord { RunId = "run", TurnId = "run", StartedUtc = DateTime.UtcNow,
                ConversationPolicy = ConversationRunPolicy.For("agent") };
            return session;
        }

        private static ModelContextSnapshot CompilePackage(ChatSession session, SkillCatalogSnapshot skills,
            ToolPackSnapshot pack, ToolCatalogEntry[] catalog, int budget = 20000, string step = "step")
        {
            var surface = SkillTaskService.Compile(session, skills, pack, catalog, catalog, step, new AppSettings());
            var authority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new ResourceAuthoritySnapshot[0]),
                pack.Generation, skills, null, session.Revision);
            return new ModelContextCompiler().Compile(authority, new ChatMessage[0], new ChatMessage[0], null,
                catalog, new AppSettings(), budget, skillSurface: surface);
        }

        private static void SkillPackagesSelectionAndBudget()
        {
            var core = PackageTool("fixture.read", ToolExposure.Direct);
            var helper = PackageTool(); var catalog = new[] { core, helper }; var pack = PackageTools(catalog);
            var one = PackageSkill("fixture.one", helper.Id); var two = PackageSkill("fixture.two", helper.Id);
            var plain = PackageSkill("fixture.instructions"); plain.Package = null;
            var skills = new SkillCatalogSnapshot(new[] { one, two, plain }); var session = PackageSession();
            var initial = CompilePackage(session, skills, pack, catalog);
            AssertEqual(1, initial.Receipt.Arsenal.Tools.Count, "S02 specialized schema hidden initially");
            // Reading bytes or even a successful resource frame does not mutate task selection.
            session.Messages.Add(new ChatMessage { Role = "user", Content = one.BodyMarkdown, ProtocolMessage = true, ToolName = "core.read" });
            AssertEqual(0, CompilePackage(session, skills, pack, catalog).Receipt.Arsenal.Selected.Count, "S12 source is not selection");
            SkillTaskService.Select(session, plain.Id, skills, pack, "load-plain");
            AssertEqual(1, CompilePackage(session, skills, pack, catalog).Receipt.Arsenal.Tools.Count, "S01 instruction-only loads");
            SkillTaskService.Select(session, one.Id, skills, pack, "load-one");
            SkillTaskService.Select(session, two.Id, skills, pack, "load-two");
            SkillTaskService.Select(session, one.Id, skills, pack, "load-again");
            AssertEqual(3, session.LastRun.SelectedSkills.Count, "idempotent selection");
            var next = CompilePackage(session, skills, pack, catalog);
            AssertEqual(2, next.Receipt.Arsenal.Tools.Count, "S03/S05 shared tool appears once");
            AssertEqual(2, next.Receipt.Arsenal.Tools.Single(tool => tool.Id == helper.Id).Skills.Count, "S28 both relationships retained");
            AssertTrue(next.Messages.Any(item => item.Content.Contains(one.BodyMarkdown)), "S13 complete instructions without old load frame");
            AssertEqual(1, initial.Receipt.Arsenal.Tools.Count, "S04 previous request remains frozen");
            RuntimeThrows<PromptBudgetExceededException>(() => CompilePackage(session, skills, pack, catalog, 1));
            AssertEqual(3, session.LastRun.SelectedSkills.Count, "S14 budget refusal does not remove selection");
            var previous = session.LastRun;
            session.LastRun = new ChatRunRecord { RunId = "new-run", ConversationPolicy = ConversationRunPolicy.For("agent"),
                SelectedSkills = SkillTaskService.CopySelections(previous) };
            AssertEqual(2, CompilePackage(session, skills, pack, catalog).Receipt.Arsenal.Tools.Count, "S22 new turn retains procedures");
            session.LastRun.SelectedSkills.Single(item => item.Id == one.Id).Tools[0].Revision = "changed";
            AssertTrue(previous.SelectedSkills.Single(item => item.Id == one.Id).Tools[0].Revision != "changed",
                "carried pins do not mutate the previous run");
            session.LastRun.SelectedSkills.Clear();
            AssertEqual(3, previous.SelectedSkills.Count, "explicit removal is local to the current selection");
        }

        private static void SkillPackagesDependencyFailures()
        {
            var tool = PackageTool(); var catalog = new[] { tool }; var pack = PackageTools(catalog);
            var good = PackageSkill("fixture.good", tool.Id); var missing = PackageSkill("fixture.missing", "fixture.absent");
            var optional = PackageSkill("fixture.optional");
            optional.Package.OptionalTools.Add(new SkillToolDependency { Id = "fixture.absent", Fallback = "Report unavailable; do not claim validation." });
            var incompatible = PackageSkill("fixture.incompatible", tool.Id);
            incompatible.Package.RequiredTools[0].ContractVersion = "2";
            var skills = new SkillCatalogSnapshot(new[] { good, missing, optional, incompatible }); var session = PackageSession();
            RuntimeThrows<InvalidOperationException>(() => SkillTaskService.Select(session, missing.Id, skills, pack, "missing"));
            RuntimeThrows<InvalidOperationException>(() => SkillTaskService.Select(session, incompatible.Id, skills, pack, "version"));
            AssertEqual(0, session.LastRun.SelectedSkills.Count, "S06/S09 missing or incompatible dependencies never partially select");
            var surface = SkillTaskService.Compile(session, skills, pack, catalog, catalog, "step", new AppSettings());
            var discovery = new JObject { ["id"] = tool.Id, ["loadSkill"] = new JArray(good.Id, incompatible.Id) };
            AssertEqual(good.Id, surface.ProjectCapability(discovery)["loadSkill"].Values<string>().Single(),
                "only compatible packages can supply a skill tool");
            AssertEqual(2, discovery["loadSkill"].Count(), "request availability never mutates retained discovery");
            AssertTrue(surface.ProjectCapability(new JObject { ["id"] = optional.Id, ["kind"] = "skill" })["unavailableReason"] == null,
                "optional dependencies preserve availability");
            var loaded = SkillTaskService.Select(session, optional.Id, skills, pack, "optional");
            AssertTrue(loaded.Reason.Contains("Report unavailable"), "S07 optional fallback is explicit");
            SkillTaskService.Select(session, good.Id, skills, pack, "good");
            var replacement = PackageTool(binding: "replacement"); var updated = PackageTools(replacement);
            var suspended = CompilePackage(session, skills, updated, new[] { replacement });
            AssertEqual("unavailable", suspended.Receipt.Arsenal.Selected.Single(item => item.Id == good.Id).Status, "S10 update suspends pin");
            AssertEqual(0, suspended.Receipt.Arsenal.Tools.Count, "suspended binding is not exposed");
            var conflicting = PackageSkill("fixture.conflict", tool.Id);
            var all = new SkillCatalogSnapshot(new[] { good, conflicting, optional });
            RuntimeThrows<InvalidOperationException>(() => SkillTaskService.Select(session, conflicting.Id, all, updated, "conflict"));
            AssertTrue(session.LastRun.SelectedSkills.All(item => item.Id != conflicting.Id), "S08 no last-wins conflict");
            optional.Package.OptionalTools[0].Fallback = null;
            AssertTrue(SkillTaskService.Validate(optional.Package) != null, "fallback is mandatory");
            RuntimeThrows<InvalidOperationException>(() => PackageTools(tool, PackageTool()));
            var revoked = CompilePackage(session, new SkillCatalogSnapshot(new[] { optional }), pack, catalog);
            AssertEqual("unavailable", revoked.Receipt.Arsenal.Selected.Single(item => item.Id == good.Id).Status, "S11 revoked skill suspended");
        }

        private static async Task SkillPackagesExactDispatch()
        {
            var tool = PackageTool(); var load = SkillLoadToolHandler.Entry(); var catalog = new[] { tool, load };
            var pack = PackageTools(catalog); var skill = PackageSkill("fixture.skill", tool.Id);
            var skills = new SkillCatalogSnapshot(new[] { skill }); var session = PackageSession();
            var registry = new ToolHandlerRegistry(); var probe = new PackageProbeHandler();
            registry.Register(pack.Find(tool.Id), probe);
            registry.Register(pack.Find(load.Id), new SkillLoadToolHandler(session, () => skills, () => pack, new AppSettings(), (candidate, preview) => {
                var surface = SkillTaskService.Compile(session, skills, pack, catalog, new[] { load }, "admission", new AppSettings(), candidate);
                new ModelContextCompiler().Compile(new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new ResourceAuthoritySnapshot[0]),
                    pack.Revision, skills, null, session.Revision), new ChatMessage[0], new[] { preview }, null, catalog,
                    new AppSettings(), 100000, skillSurface: surface);
                return null;
            }));
            var currentPack = pack;
            var runtime = new ToolRuntime(registry, "agent", false, true,
                dispatchGuard: context => SkillTaskService.CheckDispatch(session, context, currentPack),
                admissionRevision: command => SkillTaskService.AdmissionRevision(session, command, currentPack));
            session.LastContextReceipt = CompilePackage(session, skills, pack, catalog).Receipt;
            var loadIdentity = new ToolCall("load-stamp", load.Id, "{\"id\":\"fixture.skill\"}");
            var initialLoadStamp = SkillTaskService.AdmissionRevision(session, loadIdentity, pack);
            Func<string, string, ToolExecutionContext> call = (id, arguments) => {
                var command = new ToolCall(Guid.NewGuid().ToString("N"), id, arguments);
                return new ToolExecutionContext(command, runtime.Describe(command), "run", "run", "step", DateTime.UtcNow, false, 5);
            };
            var unbound = await new SkillLoadToolHandler(session, () => skills, () => pack, new AppSettings())
                .ExecuteAsync(new ToolHandlerContext(call(load.Id, "{}"),
                    new Dictionary<string, object> { ["id"] = skill.Id }), CancellationToken.None);
            AssertEqual("Error", unbound.Result.Status.ToString(), "loader without complete admission refuses selection");
            AssertEqual(0, session.LastRun.SelectedSkills.Count, "missing admission changes no selection");
            var guessed = await runtime.ExecuteAsync(call(tool.Id, "{}"), CancellationToken.None);
            AssertTrue(!guessed.MayHaveDispatched && probe.Calls == 0, "S02 guessed call refused");
            AssertEqual(ToolRetryPolicy.Replan, guessed.Recovery.RetryPolicy, "admission failure is replannable");
            var tracker = new AgentProgressTracker();
            var failedProgress = JsonConvert.DeserializeObject<ToolExecutionProgress>(JsonConvert.SerializeObject(ToolExecutionProgress.Capture(guessed)));
            tracker.Observe(guessed.Context.Call, failedProgress, guessed.Message, null, null);
            string reason, message; int delay;
            var retry = call(tool.Id, "{}");
            AssertTrue(!tracker.CanDispatch(retry.Call, out reason, out message, out delay, retry.Policy), "new call ID cannot erase unchanged admission failure");
            var selected = await runtime.ExecuteAsync(call(load.Id, "{\"id\":\"fixture.skill\"}"), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, selected.Outcome, "S03 canonical loader");
            await runtime.ExecuteAsync(call(tool.Id, "{}"), CancellationToken.None);
            AssertEqual(0, probe.Calls, "S04 same-response call remains forbidden after loader");
            session.LastContextReceipt = CompilePackage(session, skills, pack, catalog).Receipt;
            retry = call(tool.Id, "{}");
            AssertTrue(tracker.CanDispatch(retry.Call, out reason, out message, out delay, retry.Policy), "newly admitted contract satisfies recovery");
            var selectedLoadStamp = SkillTaskService.AdmissionRevision(session, loadIdentity, pack);
            AssertTrue(selectedLoadStamp != initialLoadStamp, "changed selected set can release a prior load refusal");
            var unrelated = PackageTools(catalog.Concat(new[] { PackageTool("fixture.unrelated", ToolExposure.Direct, "other") }).ToArray());
            AssertEqual(null, SkillTaskService.CheckPublishedBindings(session, retry, unrelated,
                new SkillCatalogSnapshot(new[] { skill, PackageSkill("fixture.unrelated") })), "unrelated publication does not revoke exact call");
            AssertEqual(selectedLoadStamp, SkillTaskService.AdmissionRevision(session, loadIdentity, unrelated),
                "unrelated publication cannot release a rejected load");
            var changedSkill = PackageSkill("fixture.skill", tool.Id); changedSkill.BodyMarkdown += " changed rule";
            AssertTrue(SkillTaskService.CheckPublishedBindings(session, retry, pack, new SkillCatalogSnapshot(new[] { changedSkill })) != null,
                "used skill instruction revision remains pinned");
            await runtime.ExecuteAsync(call(tool.Id, "{}"), CancellationToken.None);
            AssertEqual(1, probe.Calls, "next request dispatches exact handler");
            currentPack = PackageTools(PackageTool(binding: "replacement"), load);
            var changed = await runtime.ExecuteAsync(call(tool.Id, "{}"), CancellationToken.None);
            AssertTrue(!changed.MayHaveDispatched && probe.Calls == 1, "S10/S11 rebind refused before dispatch");
            tracker.Observe(retry.Call, new ToolExecutionProgress(ToolExecutionOutcome.Unknown), "unknown", null, null);
            var rebound = call(tool.Id, "{}");
            AssertTrue(!tracker.CanDispatch(rebound.Call, out reason, out message, out delay, rebound.Policy), "rebinding never clears unknown effects");
            currentPack = pack;
            var original = call(tool.Id, "{}");
            var origin = new RNAssistant.Core.Persistence.AgentRunState(new RunSummary("run", "run", RunLifecycle.AwaitingConfirmation,
                new ToolCounts(), 1, 1, "", "confirmation_required",
                new PendingConfirmation("pending", original.Call, original.Policy, "step", 1)), new AgentRunLimits(5, 5));
            Func<ToolCall, string, string, bool, ToolExecutionContext> resumed = (accepted, turn, step, confirmed) =>
                new ToolExecutionContext(accepted, original.Policy, "new-invocation", turn, step, DateTime.UtcNow, confirmed, 4);
            AssertEqual(null, SkillTaskService.CheckDispatch(session, resumed(original.Call, "run", "step", true), pack, origin),
                "exact approved call retains its originating request across invocation ids");
            foreach (var invalid in new[] {
                resumed(original.Call, "other-task", "step", true), resumed(original.Call, "run", "other-step", true),
                resumed(original.Call, "run", "step", false),
                resumed(new ToolCall("other-call", tool.Id, "{}"), "run", "step", true),
                resumed(new ToolCall(original.Call.Id, tool.Id, "{\"changed\":true}"), "run", "step", true) })
                AssertTrue(SkillTaskService.CheckDispatch(session, invalid, pack, origin) != null, "confirmation origin cannot authorize another call");
            AssertTrue(SkillTaskService.CheckDispatch(session, resumed(original.Call, "run", "step", true),
                PackageTools(PackageTool(binding: "replacement"), load), origin) != null, "approved origin does not bypass binding revocation");
            await runtime.ExecuteAsync(call(load.Id, "{\"id\":\"fixture.skill\",\"action\":\"remove\"}"), CancellationToken.None);
            AssertEqual(0, session.LastRun.SelectedSkills.Count, "explicit removal uses same task transition");
        }

        private sealed class PackageProbeHandler : IReadOnlyToolHandler
        {
            public int Calls;
            public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken token)
            { Calls++; return Task.FromResult(new ToolHandlerResult(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read", "{}"))); }
        }

        private static void SkillPackagesRestartAndSupportingFiles()
        {
            WithTempPaths(paths =>
            {
                var store = new SkillStore(paths); var skill = store.SaveOne(PackageSkill("fixture.saved", "fixture.special"));
                string error; SkillReferenceMetadata reference;
                AssertTrue(store.TrySaveReference(skill, "scripts/check.py", "print('not executed')", out reference, out error), "script stored inertly: " + error);
                skill = store.Load().Single();
                AssertTrue(store.TrySaveReference(skill, "assets/template.json", "{\"total\":0}", out reference, out error), "template stored: " + error);
                skill = store.Load().Single();
                AssertEqual(2, skill.References.Count, "supporting files share package revisions");
                AssertEqual("fixture.special", skill.Package.RequiredTools.Single().Id, "manifest survives authoring storage");
                AssertEqual(SkillRevision.Compute(skill), SkillPackageSource.Capture(skill).Revision, "immutable package includes dependencies");
                AssertTrue(!SkillStore.TryNormalizeReferencePath("scripts/../escape.py", out error), "S24 traversal refused");
                var pack = PackageTools(PackageTool()); var catalog = new[] { PackageTool() }; var skills = new SkillCatalogSnapshot(new[] { skill });
                var session = PackageSession(); SkillTaskService.Select(session, skill.Id, skills, pack, "load");
                session.LastContextReceipt = CompilePackage(session, skills, pack, catalog).Receipt;
                new ChatStore(paths).Save(session);
                var restored = new ChatStore(paths).Load(session.Host, session.DocumentKey, session.Id);
                AssertEqual(skill.Id, restored.LastRun.SelectedSkills.Single().Id, "S15 run.changed replays selection");
                restored.LastRun = new ChatRunRecord { RunId = "follow-up", ConversationPolicy = ConversationRunPolicy.For("agent"),
                    SelectedSkills = SkillTaskService.CopySelections(restored.LastRun) };
                new ChatStore(paths).Save(restored);
                restored = new ChatStore(paths).Load(session.Host, session.DocumentKey, session.Id);
                var recompiled = CompilePackage(restored, skills, pack, catalog);
                AssertTrue(recompiled.Messages.Any(item => item.Content.Contains(skill.BodyMarkdown)), "S13/S15 complete exact instructions rehydrated with no load frame");
                AssertEqual("follow-up", recompiled.Receipt.Arsenal.RunId, "new request rebuilds authority for the carried selection");
                var view = AgentArsenalProjection.Build(restored, recompiled.Receipt.Arsenal, skills.Metadata, null);
                AssertEqual("selected", view.Selected.Single().Status, "S27/S31 UI projects restored selection");
                AssertEqual(1, restored.LastRun.SelectedSkills.Count, "opening arsenal is inert");
                skill.BodyMarkdown = "Republished instructions";
                var changed = CompilePackage(restored, new SkillCatalogSnapshot(new[] { skill }), pack, catalog);
                AssertEqual("unavailable", changed.Receipt.Arsenal.Selected.Single().Status, "new publication suspends the carried pin");
                AssertTrue(!changed.Messages.Any(item => item.Content.Contains(skill.BodyMarkdown)), "changed instructions are not silently adopted");
            });
        }
    }
}
