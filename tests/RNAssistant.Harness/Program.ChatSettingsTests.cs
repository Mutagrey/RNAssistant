using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void ChatSettingsUseSessionModelWithoutMutatingGlobalSettings()
        {
            var settings = new AppSettings { Model = "global-model" };
            settings.CustomHeaders["X-Test"] = "before";
            var session = new ChatSession { Model = "  chat-model  " };

            var effective = ChatSettingsResolver.Resolve(settings, session);

            AssertEqual("chat-model", effective.Model, "effective chat model");
            AssertEqual("global-model", settings.Model, "global model");
            effective.CustomHeaders["X-Test"] = "after";
            AssertEqual("before", settings.CustomHeaders["X-Test"], "settings clone");

            session.Model = " ";
            effective = ChatSettingsResolver.Resolve(settings, session);
            AssertEqual("global-model", effective.Model, "blank chat model fallback");
            session.FormatVersion = ChatSession.CurrentFormatVersion;
            session.Mode = ChatModes.Agent;
            session.LastRun = new ChatRunRecord { Status = "running", ModelConfiguration = new ModelRunMetadata { Model = "accepted-model" } };
            var refused = false;
            try { ChatSettingsResolver.RequireEditablePreferences(session); } catch (InvalidOperationException) { refused = true; }
            AssertTrue(refused, "the common preference policy refuses an active run");
            session.LastRun.Status = "completed";
            ChatSettingsResolver.RequireEditablePreferences(session);
            session.Model = "next-model";
            AssertEqual("accepted-model", ChatSettingsResolver.ResolveAcceptedRun(settings, session).Model,
                "same-run continuation uses its recorded model independently of future preferences");
            AssertEqual("global-model", settings.Model, "accepted-run resolution also leaves applied settings intact");
        }

        private static void AcceptedRunConfigurationIsCapturedAndValidated()
        {
            var settings = new AppSettings {
                BaseUrl = "http://127.0.0.1:11434/v1", Model = "accepted-model",
                AgentResponseMode = AgentResponseModes.JsonSchema,
                SystemPromptRole = "developer", ReasoningRequestMode = ReasoningRequestModes.EnableThinking };
            var session = new ChatSession { Model = "accepted-model", ReasoningEnabled = true };
            var metadata = ChatSettingsResolver.CaptureRunConfiguration(settings, session);
            session.LastRun = new ChatRunRecord { Status = "running", ModelConfiguration = metadata };

            AssertEqual("accepted-model", metadata.Model, "new Office runs record their effective model");
            AssertTrue(!string.IsNullOrEmpty(metadata.EndpointSha256), "new Office runs record their endpoint identity");
            AssertTrue(metadata.ContextWindowTokens > 0, "new Office runs record their context budget");
            AssertEqual(settings.AgentResponseMode, metadata.AgentResponseMode, "accepted response mode");
            AssertEqual(settings.SystemPromptRole, metadata.SystemPromptRole, "accepted system prompt role");
            AssertEqual(settings.ReasoningRequestMode, metadata.ReasoningRequestMode, "accepted reasoning request mode");
            AssertEqual(true, metadata.ReasoningEnabled, "accepted reasoning state");
            metadata.Digest = "digest-a";

            var resolved = ChatSettingsResolver.ResolveAcceptedRun(settings.Clone(), session);
            AssertEqual("accepted-model", resolved.Model, "continuation resolves the accepted model");
            ChatSettingsResolver.ValidateAcceptedRun(session, resolved, "digest-a");

            var changed = settings.Clone();
            changed.Model = "changed-model";
            var refused = false;
            try { ChatSettingsResolver.ValidateAcceptedRun(session, changed); }
            catch (InvalidOperationException) { refused = true; }
            AssertTrue(refused, "a continuation cannot silently replace the accepted model");

            refused = false;
            try { ChatSettingsResolver.ValidateAcceptedRun(session, resolved, "digest-b"); }
            catch (InvalidOperationException) { refused = true; }
            AssertTrue(refused, "a continuation cannot replace the accepted model digest");

            var legacy = new ChatSession { Model = "legacy-model" };
            AssertEqual("legacy-model", ChatSettingsResolver.ResolveAcceptedRun(new AppSettings { Model = "global-model" }, legacy).Model,
                "legacy Office continuations fall back to the persisted chat model");
        }

        private static void OfficeRunRecordsAcceptedConfiguration()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var settings = new AppSettings {
                    BaseUrl = "http://127.0.0.1:11434/v1", Model = "accepted-run-model",
                    AgentResponseMode = AgentResponseModes.JsonSchema,
                    SystemPromptRole = "developer", ReasoningRequestMode = ReasoningRequestModes.EnableThinking };
                var session = NewSession(adapter);
                session.Mode = ChatModes.Agent;
                session.ReasoningEnabled = true;
                var service = CreateConversationRunService(adapter, executor,
                    (modelSettings, messages, options, stream, token) => Task.FromResult(new LlmCompletionResult {
                        Content = ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                            "Answer the request.", "Ответ.", results: new ConversationResultClaim[0],
                            outcome: ConversationOutcome.Completed) }));
                service.ExecuteAsync(ChatModes.Agent, "Ответь одним предложением.", session,
                    NewContext(adapter), settings, new ToolCatalogEntry[0], null).GetAwaiter().GetResult();
                var metadata = session.LastRun.ModelConfiguration;
                AssertEqual("accepted-run-model", metadata.Model, "Office records the effective accepted model");
                AssertEqual(settings.AgentResponseMode, metadata.AgentResponseMode, "Office records the accepted response mode");
                AssertEqual(settings.SystemPromptRole, metadata.SystemPromptRole, "Office records the accepted system role");
                AssertEqual(settings.ReasoningRequestMode, metadata.ReasoningRequestMode, "Office records the accepted reasoning mode");
                AssertEqual(true, metadata.ReasoningEnabled, "Office records the accepted reasoning state");
                ChatSettingsResolver.ValidateAcceptedRun(session, settings);
            });
        }

        private static void PromptResourcesReadPublishedTemplates()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var original = "\ufeff# Published prompt\r\n" + new string('ж', 40000) + "😀";
                var settings = new AppSettings { SystemPrompt = original, PlanSystemPrompt = string.Empty };
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths),
                    () => settings, value => settings = value, paths);
                executor.CaptureCatalogs();
                var session = NewSession(adapter);
                var tools = executor.GetControllerTools().ToList();
                var native = executor.CreateNativeRuntime(session, tools, new AppSettings(), ChatModes.Agent, false, manualRun: true);
                Func<string, ToolExecutionRecord> read = target => ExecutePromptNative(native, ResourceToolCatalog.ReadToolId, new JObject { ["target"] = target });
                var retired = new ToolCall("retired", "common.prompts_read", "{\"includeDefaults\":true}");
                AssertTrue(tools.All(item => item.Id != retired.Name) && native.Describe(retired) == null &&
                    !NativeToolRuntimeAdapter.Owns(retired.Name), "old prompt reader has no catalog entry, binding or alias");
                string error;
                AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(retired, out error), "old direct-settings reads cannot replay as current model evidence");
                var found = ExecutePromptNative(native, ResourceToolCatalog.FindToolId, new JObject { ["scope"] = "catalogs", ["query"] = "systemPrompt" });
                AssertEqual(ToolExecutionOutcome.Ok, found.Outcome, "published prompt discovery succeeds");
                var targets = ((JArray)JObject.Parse(found.Result.DataJson)["items"]).Select(item => (string)item["target"]).ToList();
                AssertTrue(targets.Contains("prompt: systemPrompt") && targets.Contains("prompt default: systemPrompt"), "current and default have distinct semantic targets");
                AssertTrue(!found.Result.DataJson.Contains("Published prompt") && !found.Result.DataJson.Contains("rna://"), "discovery exposes neither bodies nor runtime plumbing");
                var fields = executor.ResourceGateway.List(session, "catalog", "prompt", null, 50).Items;
                AssertEqual(string.Join(",", PromptSettingsService.TemplateKeys.OrderBy(key => key)),
                    string.Join(",", fields.Select(item => item.Title).OrderBy(key => key)), "only the editable prompt keys are discoverable");
                AssertTrue(fields.All(item => item.Payload == null), "listing prompt fields never hydrates their bodies");
                var first = read("prompt: systemPrompt");
                AssertEqual(ToolExecutionOutcome.Ok, first.Outcome, "current prompt reads through the generic resource handler");
                AssertEqual(original, (string)JObject.Parse(first.Result.DataJson)["text"], "complete Unicode/BOM/CRLF text survives exact internal paging");
                var defaults = read("prompt default: systemPrompt");
                AssertEqual(new AppSettings().SystemPrompt, (string)JObject.Parse(defaults.Result.DataJson)["text"], "defaults come from the committed builtin publication");
                AssertEqual(string.Empty, (string)JObject.Parse(read("prompt: planSystemPrompt").Result.DataJson)["text"], "an empty published prompt stays empty");
                AssertEqual(settings.SystemPromptRole, (string)JObject.Parse(read("prompt: systemPromptRole").Result.DataJson)["text"], "role remains a separate exact value");
                AssertEqual(original, settings.SystemPrompt, "reading defaults does not reset or activate them");
                var evidence = first.ResourceEvidence.Single();
                var defaultEvidence = defaults.ResourceEvidence.Single();
                var scope = CatalogPublicationService.ScopeId;
                AssertTrue(evidence.Complete && evidence.Payload != null && evidence.Dependencies.Single().Resource.Uri == "rna://catalog/prompts",
                    "prompt evidence retains exact source and its publication dependency");
                var reducer = new EvidenceStateReducer();
                AssertEqual(EvidenceState.Current, reducer.Reduce(evidence, executor.ResourceAuthority.CaptureMany(new[] { scope })).State, "original prompt evidence is current");
                var revised = original.Replace("Published prompt", "Revised prompt");
                var saved = executor.ExecuteManual(Command("core.patch", "targets", PatchTargets(
                        PatchSection("prompt: systemPrompt", EditSet(
                            Edit("Published prompt", "Revised prompt"))))),
                    tools, new AppSettings(), false, true, session);
                AssertTrue(saved.Success, "guarded core.patch publishes the replacement: " + saved.Message);
                AssertEqual(EvidenceState.Superseded, reducer.Reduce(evidence, executor.ResourceAuthority.CaptureMany(new[] { scope })).State, "saving invalidates prior prompt evidence through the shared reducer");
                AssertEqual(EvidenceState.Current, reducer.Reduce(defaultEvidence, executor.ResourceAuthority.CaptureMany(new[] { scope })).State, "editing current prompts does not replace builtin defaults");
                AssertEqual(original.Substring(0, 64), executor.ResourceGateway.Read(session, new ResourceReadRequest {
                    Reference = evidence.Resource, Representation = "text", MaxChars = 64 }).Result.Text, "historical prompt remains exact after save");
                settings.SystemPrompt = "UNPUBLISHED";
                AssertEqual(revised, (string)JObject.Parse(read("prompt: systemPrompt").Result.DataJson)["text"], "mutable settings cannot bypass publication");
                AssertEqual(0, adapter.VbaBackendCalls.Count, "prompt inspection never discovers live Office/VBA");
            });
        }

        private static void PromptResourcesFailClosed()
        {
            foreach (var scenario in new[] { "prompts", "prompt-defaults", "oversized", "missing-value" })
                WithTempPaths(paths =>
                {
                    var adapter = FakeOfficeAdapter.ForHost("Word");
                    var settings = new AppSettings();
                    if (scenario == "oversized") settings.SystemPrompt = new string('x', 100001);
                    if (scenario == "missing-value") settings.SystemPrompt = null;
                    var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths),
                        () => settings, value => settings = value, paths);
                    executor.CaptureCatalogs();
                    var session = NewSession(adapter);
                    var native = executor.CreateNativeRuntime(session, executor.GetControllerTools().ToList(), new AppSettings(), ChatModes.Agent, false, manualRun: true);
                    var scope = CatalogPublicationService.ScopeId;
                    var kind = scenario == "prompt-defaults" ? CatalogPublicationService.PromptDefaultsKind : "prompts";
                    var root = executor.ResourceAuthority.Store.GetHead(scope, new ResourceIdentity(ResourceUri.Create("catalog", kind))).Revision;
                    if (scenario == "prompts" || scenario == "prompt-defaults")
                    {
                        var payload = ((IResourceRevisionStore)executor.ResourceAuthority.Store).GetRevision(scope, root).Payload;
                        File.WriteAllText(executor.Payloads.PathFor(payload.Sha256), "corrupt");
                    }
                    var generation = executor.ResourceAuthority.CaptureMany(new[] { scope }).Get(scope).Generation;
                    var read = ExecutePromptNative(native, ResourceToolCatalog.ReadToolId,
                        new JObject { ["target"] = kind == "prompts" ? "prompt: systemPrompt" : "prompt default: systemPrompt" });
                    if (scenario == "oversized")
                    {
                        AssertEqual(ToolExecutionOutcome.Ok, read.Outcome, "large prompt source is readable within the context budget");
                        AssertEqual(100001, (int)JObject.Parse(read.Result.DataJson)["totalCharacters"], "complete source extent is preserved");
                        return;
                    }
                    AssertEqual(ToolExecutionOutcome.Error, read.Outcome, "unavailable prompt fails closed: " + scenario);
                    var expected = scenario == "missing-value" ? "RESOURCE_SNAPSHOT_UNAVAILABLE" : "RESOURCE_SNAPSHOT_INTEGRITY";
                    AssertEqual(expected, (string)JObject.Parse(read.Result.DataJson)["code"], "typed prompt snapshot failure: " + scenario);
                    AssertEqual(0, read.ResourceEvidence.Count, "no fabricated evidence on prompt failure");
                    AssertEqual(generation, executor.ResourceAuthority.CaptureMany(new[] { scope }).Get(scope).Generation, "read failure cannot heal or republish authority");
                    var unknown = ExecutePromptNative(native, ResourceToolCatalog.ReadToolId, new JObject { ["target"] = "prompt: apiKey" });
                    AssertEqual(ToolExecutionOutcome.Error, unknown.Outcome, "non-template settings cannot become prompt resources");
                });
        }

        private static void PromptSavePreservesGlobalModel()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var settings = new AppSettings
                {
                    Model = "global-model",
                    SystemPrompt = "# Prompt\nold\n"
                };
                var executor = new OfficeToolExecutor(
                    adapter,
                    new VbaJournalStore(paths),
                    new SkillStore(paths),
                    new ToolStore(paths),
                    () => settings.Clone(),
                    value => settings = value.Clone(),
                    paths);
                executor.CaptureCatalogs();
                var session = NewSession(adapter);
                var pending = PrepareVbaNative(executor, session,
                    Command("core.patch", "targets", PatchTargets(
                        PatchSection("prompt: systemPrompt", EditSet(
                            Edit("old", "new", new[] { "# Prompt" }, null))))));
                AssertEqual(ToolExecutionOutcome.AwaitingConfirmation,
                    pending.Record.Outcome,
                    "prompt source edit waits for confirmation");
                var completed = ConfirmVbaNative(pending);
                AssertEqual(ToolExecutionOutcome.Ok, completed.Outcome,
                    "confirmed prompt source edit succeeds");
                AssertEqual("# Prompt\nnew\n", settings.SystemPrompt,
                    "published prompt source is updated");
                AssertEqual("global-model", settings.Model,
                    "prompt save does not copy the per-chat model into global settings");

                string error;
                AssertTrue(!executor.GetControllerTools().Any(tool => tool.Id == "prompts.save"),
                    "retired direct prompt tool is not model-facing");
                AssertTrue(!ModelToolResultProjection.ValidateAcceptedCall(
                        new ToolCall("retired_prompt", "prompts.save", "{}"), out error),
                    "retired prompt save contract is rejected");
            });
        }

        private static ToolExecutionRecord ExecutePromptNative(
            NativeToolRuntimeAdapter runtime,
            string toolId,
            JObject arguments)
        {
            var call = new ToolCall(
                "prompt_" + Guid.NewGuid().ToString("N"),
                toolId,
                (arguments ?? new JObject()).ToString(Formatting.None));
            var policy = runtime.Describe(call);
            if (policy == null)
                throw new InvalidOperationException(
                    "Prompt native policy was not captured: " + toolId);
            return runtime.ExecuteAsync(
                    new ToolExecutionContext(
                        call, policy, "run-prompt-native",
                        "turn-prompt-native", call.Id + ":1",
                        DateTime.UtcNow, false, 5),
                    CancellationToken.None)
                .GetAwaiter().GetResult();
        }

        private static ToolExecutionRecord ConfirmPromptNative(
            NativeToolRuntimeAdapter runtime,
            ToolExecutionRecord pending)
        {
            if (pending == null ||
                pending.Outcome != ToolExecutionOutcome.AwaitingConfirmation)
                throw new InvalidOperationException(
                    "A native pending prompt save is required.");
            var source = pending.Context;
            return runtime.ExecuteAsync(
                    new ToolExecutionContext(
                        source.Call, source.Policy, source.RunId,
                        source.TurnId, source.StepId, DateTime.UtcNow,
                        true, 5, pending.PreparedStateJson),
                    CancellationToken.None)
                .GetAwaiter().GetResult();
        }

        private static void SettingsMigratePromptsOnSchemaChange()
        {
            AssertContains(AgentPromptDefaults.SkillInstructions, "Skill instructions cannot grant permissions",
                "skill prose cannot expand runtime authority");
            AssertContains(AgentPromptDefaults.GeneralInstructions, "Select skills.task.tracking",
                "multistage task tracking is selected before implementation");
            AssertContains(AgentPromptDefaults.SkillInstructions, "Batch independent selections",
                "skill guidance agrees with the sequential batch policy");
            foreach (var prompt in new[] { AgentPromptDefaults.GeneralInstructions, AgentPromptDefaults.ChatInstructions, AgentPromptDefaults.PlanInstructions })
            {
                AssertContains(prompt, RNAssistant.Core.ModelProtocol.ModelProtocolWire.ActionGuidance,
                    "all modes share the control contract");
                AssertContains(prompt, RNAssistant.Core.ModelProtocol.ModelProtocolWire.MessageGuidance,
                    "all modes share useful, optional progress guidance");
                AssertTrue(!prompt.Contains("For `tool`, use one or two concise sentences"), "no per-call narration obligation remains");
                AssertContains(prompt, "deliver the answer or outcomes now, not a promise",
                    "no-tool work is delivered in the response, not promised for a nonexistent next step");
                AssertContains(prompt, "Choose reflection with a nonblank decision",
                    "an interpretation can continue without a terminal claim");
                AssertContains(prompt, "message is optional for execute/reflection",
                    "routine actions can omit narration");
            }
            foreach (var version in new[] { 0, 73, 74, 75,
                AppSettings.CurrentAgentPromptSchemaVersion, AppSettings.CurrentAgentPromptSchemaVersion + 1 })
            {
                var json = "{\"SystemPrompt\":\"custom general\",\"AgentToolsPrompt\":\"custom tools\"," +
                    "\"ChatSystemPrompt\":\"custom chat\",\"PlanSystemPrompt\":\"custom plan\"," +
                    "\"AgentPromptSchemaVersion\":" + version + "}";
                var settings = JsonConvert.DeserializeObject<AppSettings>(json);
                settings.NormalizeAgentPrompts();
                AssertEqual(AppSettings.CurrentAgentPromptSchemaVersion, settings.AgentPromptSchemaVersion,
                    "normalization selects the active built-in schema");
                var preservesCustom = version >= 74 && version <= AppSettings.CurrentAgentPromptSchemaVersion;
                AssertEqual(preservesCustom ? "custom tools" : AgentPromptDefaults.ToolInstructions,
                    settings.AgentToolsPrompt, "tool guidance migration preserves user templates");
                AssertEqual(preservesCustom ? "custom general" : AgentPromptDefaults.GeneralInstructions,
                    settings.SystemPrompt, "only an unchanged schema retains a custom prompt");
                AssertEqual(preservesCustom ? "custom chat" : AgentPromptDefaults.ChatInstructions,
                    settings.ChatSystemPrompt, "Chat prompt follows the same migration");
                AssertEqual(preservesCustom ? "custom plan" : AgentPromptDefaults.PlanInstructions,
                    settings.PlanSystemPrompt, "Plan prompt follows the same migration");
            }
        }

        private static void SettingsPromptMigrationArchivesStoredText()
        {
            WithTempPaths(paths =>
            {
                var service = new SettingsService(paths);
                var legacy = new AppSettings
                {
                    AgentPromptSchemaVersion = 12,
                    SystemPrompt = "custom general", ChatSystemPrompt = "custom chat",
                    PlanSystemPrompt = "custom plan", ContextCompactionPrompt = "custom compaction",
                    ChatTitlePrompt = "custom title", AttachmentAnalysisPrompt = "custom media", Model = "before"
                };
                new JsonFileStore().Save(paths.SettingsFile, legacy);
                var originalFile = File.ReadAllText(paths.SettingsFile);
                var loaded = service.Load();
                AssertEqual(AgentPromptDefaults.GeneralInstructions, loaded.SystemPrompt, "load uses current built-in Agent prompt");
                AssertEqual(new AppSettings().ContextCompactionPrompt, loaded.ContextCompactionPrompt,
                    "helper prompts are migrated too");
                AssertEqual(originalFile, File.ReadAllText(paths.SettingsFile), "load leaves the durable source available until save");
                loaded.Model = "after";
                service.Save(loaded);
                var saved = service.Load();
                AssertEqual("after", saved.Model, "unrelated controls survive prompt migration");
                AssertEqual(AppSettings.CurrentAgentPromptSchemaVersion, saved.AgentPromptSchemaVersion,
                    "save persists the migrated schema");
                var directory = Path.Combine(paths.Root, "prompt-backups");
                var backups = Directory.GetFiles(directory, "prompts-v12-*.json");
                AssertEqual(1, backups.Length, "one recovery copy is written before migration");
                var backup = JObject.Parse(File.ReadAllText(backups[0]));
                AssertEqual("custom general", backup.Value<string>("SystemPrompt"), "previous Agent text is recoverable");
                AssertEqual("custom compaction", backup.Value<string>("ContextCompactionPrompt"),
                    "previous helper text is recoverable");
                service.Save(saved);
                AssertEqual(1, Directory.GetFiles(directory, "*.json").Length, "later saves do not duplicate the backup");
            });

            WithTempPaths(paths =>
            {
                var legacy = new AppSettings { AgentPromptSchemaVersion = 73,
                    SystemPrompt = "OLD_PUBLISHED_PROMPT" };
                new JsonFileStore().Save(paths.SettingsFile, legacy);
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var oldSource = new AppSettings { SystemPrompt = legacy.SystemPrompt };
                var oldExecutor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), () => oldSource, value => oldSource = value, paths);
                var oldPublication = oldExecutor.GetPromptLibrary().Publication;
                var service = new SettingsService(paths);
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), service.Load, service.Save, paths);
                AssertTrue(service.HasPendingPromptSchemaMigration(), "old durable schema requires publication migration");
                var request = new RNAssistant.Office.Contracts.SaveSettingsPayload {
                    Settings = RNAssistant.Office.Contracts.SettingsControlsDto.From(service.Load()),
                    ExpectedPromptPublication = oldPublication };
                AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() =>
                    executor.SaveSettingsControls(service.Load(), request, null, service.Save)).ErrorCode,
                    "old publication and normalized settings reproduce the save refusal");
                executor.MigratePromptSchemaIfNeeded(service.HasPromptMigrationEvidence,
                    () => service.Save(service.Load()));
                AssertTrue(!service.HasPendingPromptSchemaMigration(), "migration persists the current prompt schema");
                var published = executor.GetPromptLibrary().Publication;
                AssertTrue(published.Revision != oldPublication.Revision, "new built-in prompts replace the stale publication");
                AssertEqual(new AppSettings().SystemPrompt,
                    PromptSettingsService.ApplyPublishedTemplates(service.Load(), executor.CaptureCatalogs().PromptsJson).SystemPrompt,
                    "the model receives current instructions after migration");
                request.ExpectedPromptPublication = published;
                executor.SaveSettingsControls(service.Load(), request, null, service.Save);
                AssertEqual(1, Directory.GetFiles(Path.Combine(paths.Root, "prompt-backups"), "*.json").Length,
                    "previous custom prompt is archived once");
            });

            WithTempPaths(paths =>
            {
                var previous = AgentPromptDefaults.SkillInstructions.Replace(AgentSkillPromptPolicy.Selection,
                    "Select a missing skill by exact id; core.skills.load must be the only call in its response. Its complete instructions and compatible tools arrive in the next request.");
                var previousPlan = AgentPromptDefaults.PlanInstructions.Replace(AgentPromptDefaults.InspectionGuidance,
                    "After unknown, inspect the affected current state and continue feasible authorized work; uncertainty alone is not a reason to stop or ask the user to verify it.");
                var legacy = new AppSettings { AgentPromptSchemaVersion = 74, AgentSkillsPrompt = previous,
                    PlanSystemPrompt = previousPlan, SystemPrompt = "CUSTOM_GENERAL" };
                new JsonFileStore().Save(paths.SettingsFile, legacy);
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var oldSource = new AppSettings { SystemPrompt = legacy.SystemPrompt, AgentSkillsPrompt = previous, PlanSystemPrompt = previousPlan };
                var oldExecutor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), () => oldSource, value => oldSource = value, paths);
                var oldPublication = oldExecutor.GetPromptLibrary().Publication;
                var service = new SettingsService(paths);
                service.Save(service.Load());
                AssertEqual("CUSTOM_GENERAL", service.Load().SystemPrompt, "v74 keeps custom templates");
                AssertEqual(AgentPromptDefaults.PlanInstructions, service.Load().PlanSystemPrompt, "v74 upgrades inspection guidance");
                AssertEqual(AgentPromptDefaults.SkillInstructions, service.Load().AgentSkillsPrompt, "v74 upgrades shipped selection guidance");
                AssertTrue(!service.HasPendingPromptSchemaMigration(), "unrelated settings save persisted the new marker");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), service.Load, service.Save, paths);
                executor.MigratePromptSchemaIfNeeded(service.HasPromptMigrationEvidence,
                    () => service.Save(service.Load()));
                AssertTrue(executor.GetPromptLibrary().Publication.Revision != oldPublication.Revision,
                    "archived old prompts identify a stale publication after the marker was already saved");
                AssertEqual(1, Directory.GetFiles(Path.Combine(paths.Root, "prompt-backups"), "*.json").Length,
                    "publication repair does not create a second backup");
            });

            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var oldSource = new AppSettings { SystemPrompt = "UNRELATED_PUBLISHED_PROMPT" };
                var oldExecutor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), () => oldSource, value => oldSource = value, paths);
                var oldPublication = oldExecutor.GetPromptLibrary().Publication;
                var service = new SettingsService(paths);
                service.Save(new AppSettings());
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), service.Load, service.Save, paths);
                executor.MigratePromptSchemaIfNeeded(service.HasPromptMigrationEvidence,
                    () => service.Save(service.Load()));
                AssertEqual(oldPublication.Revision, executor.GetPromptLibrary().Publication.Revision,
                    "unrelated publication drift without migration evidence is not silently overwritten");
            });
        }

        private static void SettingsProtectionGuardIncludesNativeHistory()
        {
            WithTempPaths(paths =>
            {
                var service = new SettingsService(paths);
                var original = service.Load();
                var journal = new ConversationJournal(paths, "document:protection-guard", StorageProtector.None);
                journal.CreateChat("create", "chat", "Protected root", ConversationRunPolicy.For(ChatModes.Agent));
                AssertTrue(!File.Exists(paths.HistorySecretFile),
                    "native journal fixture starts without a history secret");
                var proposed = original.Clone();
                proposed.HistoryIntegrityMode = HistoryIntegrityModes.HmacSha256;
                proposed.HistoryEncryptionMode = HistoryEncryptionModes.Aes256CbcHmacSha256;
                proposed.HistoryKeySource = HistoryKeySources.CustomSecret;
                var error = RuntimeThrows<InvalidOperationException>(() =>
                    service.Save(proposed, null, "native-history-secret-123"));
                AssertContains(error.Message, "cannot change", "nonempty storage-v2 blocks a protection change");
                AssertEqual(original.HistoryIntegrityMode, service.Load().HistoryIntegrityMode,
                    "refused protection change leaves settings unchanged");
                AssertTrue(!File.Exists(paths.HistorySecretFile),
                    "refused protection change leaves its secret unpublished");
            });
        }

        private static void BuiltInPromptGuidanceUsesRuntimeIdsAndToolResultV1()
        {
            var skills = BuiltInSkillProvider.GetSkills(FakeOfficeAdapter.ForHost("Excel"));
            var authoring = skills.Single(skill => skill.Id == "skills.prompt.authoring").BodyMarkdown;
            AssertContains(authoring, "Each call contains only exact `name` and root object `arguments`",
                "prompt authoring keeps the model call wire free of runtime IDs");
            AssertContains(authoring, "Runtime assigns call IDs after validation and owns execution outcomes",
                "prompt authoring assigns identity and outcomes to runtime");
            AssertContains(authoring, "SystemPrompt` owns universal operating order",
                "prompt authoring separates universal lifecycle from domain guidance");
            AssertContains(authoring, "exact input/output details in tool descriptions",
                "prompt authoring keeps schemas and tool semantics authoritative");
            AssertTrue(authoring.IndexOf("Each call needs a unique id", StringComparison.OrdinalIgnoreCase) < 0,
                "R31 model-owned identity guidance cannot return");
            var htmlAuthoring = skills.Single(skill => skill.Id == "skills.html.workspace.authoring").BodyMarkdown;
            AssertContains(htmlAuthoring, "exact decoded strings",
                "HTML authoring preserves model-provided source text exactly");
            AssertContains(htmlAuthoring, "shared response contract for JSON escaping",
                "HTML authoring delegates transport escaping to the shared contract");
            AssertContains(AgentPromptDefaults.StructuredResponseContract, "never strip or pre-unescape a backslash",
                "the shared contract forbids a second source unescape");
            AssertContains(htmlAuthoring, "echarts.getInstanceByDom(node) || echarts.init(node)",
                "HTML authoring avoids duplicate bundled chart instances");
            AssertContains(htmlAuthoring, "Do not invent globals, copy bundles",
                "HTML authoring rejects unsupported or duplicate vendor runtimes");
            AssertContains(htmlAuthoring, "do not also call `excel.chat.chart.create` for the same data",
                "HTML authoring keeps ECharts workspace and chat-chart artifacts from duplicating one visual");
            AssertContains(htmlAuthoring, "with root `target`/`content`",
                "HTML writes put semantic properties directly at the schema root");
            foreach (var file in new[] { "`index.html`", "`styles.css`", "`app.js`" })
                AssertContains(htmlAuthoring, file, "substantial HTML workspaces split responsibilities");
            AssertContains(htmlAuthoring, "lists it read-only under Dependencies",
                "HTML authoring exposes runtime-owned dependencies");
            AssertContains(htmlAuthoring, "`XLSX` (SheetJS CE 0.20.3 full browser build)",
                "HTML authoring advertises the offline spreadsheet reader");
            AssertContains(htmlAuthoring, "`html.assets.list` only when",
                "HTML authoring discovers reusable packages on demand");
            AssertContains(htmlAuthoring, "`html.assets.publish`",
                "HTML authoring can save explicitly requested reusable source");
            AssertContains(htmlAuthoring, "bind `view=raw`",
                "HTML authoring connects uploaded spreadsheets to the binary resource plane");
            AssertContains(htmlAuthoring, "ResizeObserver",
                "HTML authoring resizes charts with their containers");
            AssertContains(htmlAuthoring, "CSS custom properties",
                "HTML authoring defines a coherent interface system");
            AssertContains(htmlAuthoring, "native buttons/selects/inputs",
                "HTML authoring requires accessible controls");
            AssertContains(htmlAuthoring, "inspect those sources first",
                "source-backed HTML inspects workbook and VBA prerequisites first");
            AssertContains(htmlAuthoring, "Never replace a rich implementation with a simplified placeholder",
                "HTML validation repair preserves the requested implementation");
            AssertContains(htmlAuthoring, "bindings have exact view/coverage evidence",
                "HTML guidance requires exact binding evidence");
            AssertContains(htmlAuthoring, "claimed refresh has bounded read-back plus visible render evidence",
                "HTML guidance requires read-back and visible render evidence");
            AssertContains(htmlAuthoring, "read a supported complete representation with `core.read`, then call `html.data.bind`",
                "source-backed HTML establishes its binding from a complete read");
            AssertContains(htmlAuthoring, "Use exact saved binding names",
                "HTML page code uses the saved data contract");
            AssertContains(htmlAuthoring, "declared column keys, bounded batches and explicit loading/error states",
                "HTML guidance requires bounded data delivery and visible failures");
            AssertContains(htmlAuthoring, "Refresh observes canonical source authority without rewriting workspace history",
                "HTML refresh does not create a duplicate durable source");
            AssertContains(htmlAuthoring, "visible render evidence",
                "HTML guidance requires proof that refreshed JSON reached the page");
            AssertContains(htmlAuthoring, "Resource-bound pages require a resource host or an exact exported resource bundle",
                "HTML guidance distinguishes bound data from a standalone page");
            AssertContains(htmlAuthoring, "preflight has zero errors",
                "HTML definition of done includes static validation");
            AssertContains(htmlAuthoring, "Static preflight does not prove browser execution",
                "HTML guidance distinguishes static and runtime evidence");
            AssertContains(htmlAuthoring, "do not invent unrelated widgets or decorative filler",
                "HTML guidance rejects invented template filler");
            AssertTrue(htmlAuthoring.IndexOf("KPI", StringComparison.OrdinalIgnoreCase) < 0,
                "HTML guidance does not prescribe a KPI dashboard layout");
            AssertTrue(htmlAuthoring.IndexOf("card", StringComparison.OrdinalIgnoreCase) < 0,
                "HTML guidance does not prescribe card-based layouts");
            AssertTrue(htmlAuthoring.IndexOf("dashboard.js", StringComparison.OrdinalIgnoreCase) < 0,
                "HTML guidance does not prescribe dashboard-specific file names");
            var skillAuthoring = skills.Single(skill => skill.Id == "skills.skill.authoring").BodyMarkdown;
            AssertContains(skillAuthoring, "author the skill last",
                "a requested reusable skill follows the verified primary solution");
            AssertContains(skillAuthoring, "Do not invent a skill",
                "skill authoring is not an unsolicited substitute for execution");
            var taskTracking = skills.Single(skill => skill.Id == "skills.task.tracking").BodyMarkdown;
            AssertContains(taskTracking, "multiple deliverables or dependent stages",
                "task tracking retains the actual requested stages");
            AssertContains(taskTracking, "Skip it for a short single-step answer",
                "task tracking does not require a list for every answer");
            AssertContains(taskTracking, "Saving a plan requires no source read or edit",
                "planning is not coupled to source admission");
            AssertContains(taskTracking, "A terminal response neither closes the list nor completes its steps",
                "task tracking preserves independent plan and conversation outcomes");
            foreach (var skill in skills)
                AssertTrue(skill.BodyMarkdown.IndexOf("TOOL_RESULT ok=true", StringComparison.OrdinalIgnoreCase) < 0,
                    skill.Id + " does not teach the removed result success flag");
            AssertContains(authoring, "`tool_results` with `status=ok` does not by itself prove an applied effect",
                "prompt authoring preserves the typed result and effect contract");
            AssertContains(taskTracking, "Statuses assess evidence; closing does not prove effects",
                "task tracking assesses evidence without duplicating the shared result contract");
            var defaults = new AppSettings();
            foreach (var prompt in new[] { defaults.SystemPrompt, defaults.ChatSystemPrompt, defaults.PlanSystemPrompt })
            {
                AssertContains(prompt, "Each tool result supplies an outcome and result data",
                    "every mode explains how to interpret the result");
                AssertContains(prompt, "`status` is exactly `ok`, `error`, or `unknown`", "no extra model-facing result states");
                AssertContains(prompt, "does not by itself prove an applied effect", "defaults require actual effect evidence");
                AssertContains(prompt,
                    "Use returned semantic targets to address resources; do not construct internal identifiers",
                    "all modes address resources without inventing runtime identity");
                AssertTrue(prompt.IndexOf("ok=true", StringComparison.OrdinalIgnoreCase) < 0, "defaults do not teach the legacy success flag");
            }
            AssertContains(defaults.SystemPrompt, "Identify the result, constraints and completion check",
                "Agent begins by establishing deliverables and evidence");
            AssertContains(defaults.SystemPrompt, "Reuse current source; inspect missing dependencies",
                "Agent checks missing dependencies before construction");
            AssertContains(defaults.SystemPrompt, "only when requested and after the primary solution works",
                "Agent follows source, deliverable, verification and reuse dependency order");
            AssertContains(defaults.SystemPrompt, "Verify proportionately; reuse complete current read-back",
                "Agent selects useful verification from context");
            AssertContains(defaults.SystemPrompt, "Task List status is an assessment, not effect proof or a finish gate",
                "saved planning state is advisory");
            AssertContains(taskTracking, "Saving a plan requires no source read or edit",
                "Agent does not perform bookkeeping to bypass a gate");
            AssertContains(defaults.SystemPrompt, "Keep each failed intended change pending",
                "tool and protocol errors cannot be reported as completed work");
            AssertContains(defaults.SystemPrompt, "without dropping requirements or replacing working behavior with a placeholder",
                "Agent does not degrade an artifact to bypass validation");
            AssertContains(taskTracking, "keep a concise Task List after bounded discovery",
                "tracking preserves multiple deliverables after initial discovery");
            AssertContains(defaults.AgentToolsPrompt, "missing or invalidated source; reuse included current after-state",
                "planning does not force repeated loading or duplicate artifacts");
            AssertContains(taskTracking, "Revise goal/stages as understanding or user direction changes",
                "tool policy permits reasoned replanning");
            AssertContains(defaults.ContextCompactionPrompt, "Callable schemas and selected skill bodies are supplied separately",
                "compaction does not copy instructions or teach a redundant reload");
            AssertContains(defaults.SystemPrompt, "Do not stop at setup or an offer to continue",
                "unfinished work continues instead of forcing a terminal decision");
            AssertContains(defaults.AgentToolsPrompt, "exact operations, root arguments and result semantics",
                "tool arguments are supplied at the schema root");
            AssertContains(defaults.AgentToolsPrompt, "Skills own domain workflow",
                "tool policy defines authority between skill guidance and schemas");
            AssertContains(defaults.AgentSkillsPrompt, "Select missing skills by exact id with core.skills.load",
                "Agent selects and loads applicable skills before domain mutation");
        }

        private static void BuiltInSkillReferencesResolveToCatalogs()
        {
            var inventory = CaptureCapabilityInventory();
            var toolIds = new HashSet<string>(inventory.UniqueTools, StringComparer.Ordinal);
            var skillIds = new HashSet<string>(inventory.UniqueSkills, StringComparer.Ordinal);
            Action<string, string> assertReferences = (owner, text) =>
            {
                foreach (Match match in Regex.Matches(text ?? string.Empty,
                    @"(?<!RN\.)\b(?:common|core|skills|resources|html|files|vba|office|js|tools|prompts|task|plan|web|plugins|excel|word|powerpoint|outlook)\.[a-z0-9_]+(?:\.[a-z0-9_]+)*\b",
                    RegexOptions.CultureInvariant))
                {
                    var following = text.Substring(match.Index + match.Length);
                    if (following.StartsWith(".*", StringComparison.Ordinal) || following.StartsWith("*", StringComparison.Ordinal))
                        continue;
                    AssertTrue(toolIds.Contains(match.Value) || skillIds.Contains(match.Value),
                        owner + " references cataloged capability " + match.Value);
                }
            };
            var definitions = new[] { "Excel", "Word", "PowerPoint", "Outlook" }
                .SelectMany(host => BuiltInSkillProvider.GetSkills(FakeOfficeAdapter.ForHost(host)))
                .Concat(WorkspaceSkillProvider.GetSkills()).ToArray();
            foreach (var skill in definitions)
            {
                AssertTrue(skill.Id.StartsWith("skills.", StringComparison.Ordinal) &&
                    !skill.Id.StartsWith("skills.skills.", StringComparison.Ordinal), "one skills namespace: " + skill.Id);
                AssertTrue(!string.IsNullOrWhiteSpace(skill.Description), skill.Id + " has a description");
                AssertTrue(!string.IsNullOrWhiteSpace(skill.BodyMarkdown), skill.Id + " has a body");
                AssertTrue(skill.BodyMarkdown.IndexOf("TOOL_RESULT ok=true", StringComparison.OrdinalIgnoreCase) < 0,
                    skill.Id + " does not teach the retired result flag");
                assertReferences(skill.Id, skill.BodyMarkdown);
            }
            var root = FindHarnessRepositoryRoot();
            // Fake Word/PowerPoint/Outlook host skills are minimal: inspect the shipped instructions too.
            foreach (var relativePath in new[]
            {
                "src/RNAssistant.Core/Models/AppSettings.cs",
                "src/RNAssistant.Office/Services/ExcelBuiltInSkillProvider.cs",
                "src/RNAssistant.OfficeHosts/WordAdapter.cs",
                "src/RNAssistant.OfficeHosts/PowerPointAdapter.cs",
                "src/RNAssistant.OfficeHosts/OutlookAdapter.cs"
            })
            {
                var source = File.ReadAllText(Path.Combine(root,
                    relativePath.Replace('/', Path.DirectorySeparatorChar)));
                assertReferences(relativePath, source);
                if (relativePath.EndsWith("AppSettings.cs", StringComparison.Ordinal)) continue;
                AssertContains(source, "## Definition of done", relativePath + " defines evidence-based completion");
                AssertContains(source, "Exact loaded tool schemas remain authoritative",
                    relativePath + " keeps argument authority in current schemas");
            }
        }

        private static void SettingsNormalizeInvalidNumericValues()
        {
            AssertEqual(1600, JsonConvert.DeserializeObject<AppSettings>("{}").DesktopWindowWidth,
                "older settings without a width use the new Desktop default");
            var settings = new AppSettings
            {
                Temperature = double.NaN,
                TopP = double.PositiveInfinity,
                UiFontScale = double.NegativeInfinity,
                DesktopWindowWidth = -1
            };
            settings.NormalizeSamplingAndUiValues();
            AssertEqual(0.2, settings.Temperature, "non-finite temperature uses the default");
            AssertEqual(1.0, settings.TopP, "non-finite top-p uses the default");
            AssertEqual(1.0, settings.UiFontScale, "non-finite UI scale uses the default");
            AssertEqual(1600, settings.DesktopWindowWidth, "invalid Desktop width uses the default");

            settings.Temperature = 10;
            settings.UiFontScale = 10;
            settings.DesktopWindowWidth = int.MaxValue;
            settings.NormalizeSamplingAndUiValues();
            AssertEqual(2.0, settings.Temperature, "temperature is clamped to the supported endpoint range");
            AssertEqual(1.30, settings.UiFontScale, "UI scale is clamped to the rendered range");
            AssertEqual(3840, settings.DesktopWindowWidth, "Desktop width is clamped to the supported range");

            settings.DesktopWindowWidth = 500;
            settings.NormalizeSamplingAndUiValues();
            AssertEqual(900, settings.DesktopWindowWidth, "Desktop width respects the minimum form size");

            settings.DesktopWindowWidth = 1450;
            var controls = RNAssistant.Office.Contracts.SettingsControlsDto.From(settings);
            AssertEqual(1450, controls.ApplyTo(new AppSettings()).DesktopWindowWidth,
                "Desktop width survives settings bridge projection and save");
        }
    }
}
