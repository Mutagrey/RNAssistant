using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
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
        // Keep this fixture on the production router/resource owners. The older
        // aggregate fixtures intentionally cannot qualify the native composition.
        private sealed class NativeToolFixture
        {
            internal AppDataPaths Paths;
            internal FakeOfficeAdapter Adapter;
            internal ConversationJournalRouter Router;
            internal ConversationJournal Journal;
            internal ResourceJournal Resources;
            internal OfficeToolExecutor Executor;
            internal ChatSession Session;
            internal AppSettings Settings;
        }

        private static void WithNativeToolFixture(Action<NativeToolFixture> test)
        { WithNativeToolFixture("Excel", ".xlsx", test); }

        private static void WithNativeToolFixture(string host, string extension, Action<NativeToolFixture> test)
        { WithNativeToolFixture(host, extension, test, null); }

        private static void WithNativeToolFixture(Action<NativeToolFixture> test,
            Action<FakeOfficeAdapter> configureAdapter)
        { WithNativeToolFixture("Excel", ".xlsx", test, configureAdapter); }

        private static void WithNativeToolFixture(string host, string extension, Action<NativeToolFixture> test,
            Action<FakeOfficeAdapter> configureAdapter, AppSettings profile = null)
        {
            WithOfficeJournalScope(host, extension, (paths, adapter, identities, router, sessions) => {
                configureAdapter?.Invoke(adapter);
                var settings = profile ?? new AppSettings { Model = "native-tool-integration", StreamResponses = false,
                    SmartChatTitles = false, AutoCompressContext = false, AutoConfirmToolActions = true,
                    AgentResponseMode = AgentResponseModes.JsonSchema, ContextWindowOverrideTokens = 65536,
                    MaxAgentFormatRetries = 0, MaxAgentIterations = 12 };
                var resources = new ResourceJournal(paths);
                IConversationStore store = router;
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths),
                    new ToolStore(paths), () => settings, value => settings = value, paths,
                    loadArtifactBody: ((IConversationArtifactBodyReader)store).LoadArtifactBody, resourceAuthorityStore: resources,
                    persistResourceFacts: store.Commit, resourceMutationJournal: resources,
                    resourceOrigin: router.MutationOrigin);
                var session = sessions.CreatePersistentChat("Native tool integration");
                var fixture = new NativeToolFixture { Paths = paths, Adapter = adapter, Router = router,
                    Journal = new ConversationJournal(paths, "document:" + session.DocumentAuthorityId),
                    Resources = resources, Executor = executor, Session = session, Settings = settings };
                try { test(fixture); }
                catch
                {
                    foreach (var message in session.Messages.Where(item => item.ToolName != null && item.Activity == null &&
                        item.AcceptedCallOrigin == null && item.ExecutionProgress != null && !item.ExecutionProgress.IndependentLocalRead))
                    {
                        var text = message.Content ?? string.Empty;
                        Console.WriteLine("native terminal " + message.ToolName + ": " +
                            Newtonsoft.Json.JsonConvert.SerializeObject(message.ExecutionProgress) + " " +
                            text.Substring(0, Math.Min(1400, text.Length)));
                    }
                    throw;
                }
            });
        }

        private static void NativeRunStartObservation()
        {
            WithNativeToolFixture(fixture => {
                var chat = fixture.Session;
                var id = Guid.NewGuid().ToString("N");
                chat.LastRun = new ChatRunRecord { RunId = id, TurnId = id, StartedUtc = DateTime.UtcNow,
                    ModelConfiguration = ChatSettingsResolver.CaptureRunConfiguration(fixture.Settings, chat) };
                using (RunCausalTrace.Begin(fixture.Router, chat))
                    RunNativeToolScript(fixture, Array.Empty<string>(), () =>
                        ModelProtocolWire.WriteAcceptedDecision("finish", "Direct answer.", "Done.",
                            results: Array.Empty<ConversationResultClaim>(), outcome: ConversationOutcome.Completed));
                var history = ((IEventStore)fixture.Router).Read(ConversationMetadata.From(chat), SessionEventReadMode.RequireComplete);
                AssertEqual(id, history.Single(item => item.Type == SessionEventTypes.RunStartedObservation).RunId,
                    "one start observation persisted against the accepted checkpoint");
                AssertEqual(RunLifecycle.Completed, chat.LastRun.KernelState.Summary.Lifecycle, "observation preserves the kernel cursor");
            });
        }

        private static string NativeCall(string name, JObject arguments)
        {
            return ModelProtocolWire.WriteAcceptedCall("Perform the explicitly requested operation.", null,
                new ConversationToolCall { Name = name, Arguments = arguments });
        }

        private static ChatTurnResult RunNativeToolScript(NativeToolFixture fixture,
            IEnumerable<string> responses, Func<string> finish, Action<int, IEnumerable<ChatMessage>> onRequest = null)
        {
            var script = new Queue<string>(responses);
            LlmCompletionDelegate completion = (settings, messages, options, stream, token) =>
            {
                onRequest?.Invoke(script.Count, messages);
                return Task.FromResult(new LlmCompletionResult { Content = script.Count == 0 ? finish() : script.Dequeue() ?? finish() });
            };
            var service = new ConversationRunService(fixture.Adapter, fixture.Executor, fixture.Router, fixture.Router,
                (settings, messages, options, stream, token) => FixtureCompletion(completion, settings, messages, options, stream, token));
            var catalog = OfficeToolCatalog.ForHost(fixture.Adapter.HostName).Concat(fixture.Executor.GetControllerTools()).ToArray();
            return service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Perform the requested test operations.",
                fixture.Session, fixture.Session.Context, fixture.Settings, catalog, null).GetAwaiter().GetResult();
        }

        private static ChatMessage NativeTerminal(NativeToolFixture fixture, string tool)
        {
            return fixture.Session.Messages.Last(message => message.ToolName == tool && message.Activity == null &&
                message.AcceptedCallOrigin == null && message.ExecutionProgress != null);
        }

        private static string NativeUnverifiedFinish(NativeToolFixture fixture, string tool, bool normalReturn)
        {
            var evidence = fixture.Session.Messages.Where(message => message.ToolName == tool && message.Activity == null &&
                message.EvidenceReference != null).Select(message => message.EvidenceReference.Alias).ToArray();
            return ModelProtocolWire.WriteAcceptedDecision("finish", "Report only the retained execution evidence.",
                normalReturn ? "Requested invocations returned normally; their external effects remain unverified." :
                    "The requested effect could not be verified; inspect it before retrying.",
                outcome: normalReturn ? ConversationOutcome.Partial : ConversationOutcome.UnableToComplete,
                results: new[] { new ConversationResultClaim("Requested operation and its effect.", evidence,
                    normalReturn ? ConversationAssessment.PartiallySatisfied : ConversationAssessment.Unverified) });
        }

        private static void AssertNativeToolReceipt(NativeToolFixture fixture, string tool)
        {
            var result = NativeTerminal(fixture, tool);
            AssertTrue(!string.IsNullOrWhiteSpace(result.AuthorityCommitId), "native result links a durable authority outcome");
            var proof = fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, result.RunId, result.ToolCallId);
            AssertTrue(proof != null, "exact chat/run/call resource proof is readable");
            AssertEqual(result.AuthorityCommitId, proof.CommitId, "conversation and resource receipts agree");
            var revision = fixture.Session.Revision;
            fixture.Journal.Rebuild();
            var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
            AssertEqual(revision, restored.Revision, "native rebuild keeps the final conversation revision");
            AssertEqual(RunLifecycle.Completed, restored.LastRun.KernelState.Summary.Lifecycle,
                "the saved run is terminal after native rebuild");
            AssertEqual(proof.Position.Hash,
                fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, result.RunId, result.ToolCallId).Position.Hash,
                "native rebuild keeps the exact immutable effect receipt");
        }

        private static void NativeToolsMacroNormalReturn()
        {
            WithNativeToolFixture(fixture => {
                var result = RunNativeToolScript(fixture, new[] {
                    LoadToolSchemaResponse(VbaToolCatalog.RunMacro),
                    NativeCall(VbaToolCatalog.RunMacro, new JObject { ["macroName"] = "Module1.MigrateApiKey", ["arguments"] = new JArray("value", 2, true) }),
                    NativeCall(VbaToolCatalog.RunMacro, new JObject { ["macroName"] = "Module1.MigrateApiKey", ["arguments"] = new JArray("value", 2, true) }),
                    LoadToolSchemaResponse("excel.inspect"),
                    NativeCall("excel.inspect", new JObject { ["kind"] = "sheets" })
                }, () => NativeUnverifiedFinish(fixture, VbaToolCatalog.RunMacro, true));
                AssertEqual(2, fixture.Adapter.CountVbaCalls(FakeVbaOperation.RunMacro),
                    "two admitted normal-return macro invocations dispatch exactly once each");
                AssertEqual(RunViewLifecycles.Completed, result.RunViewState.Lifecycle, "opaque invocations can finish honestly");
                AssertEqual(2, result.RunViewState.UnknownEffects, "normal return never certifies an external effect");
                AssertEqual("partial", result.RunViewState.ModelOutcome, "unverified macro effects remain explicit");
                AssertNativeToolReceipt(fixture, VbaToolCatalog.RunMacro);
                AssertEqual(2, fixture.Adapter.CountVbaCalls(FakeVbaOperation.RunMacro), "loading and rebuilding cannot replay a macro");
            });
        }

        private static void NativeProviderWrite()
        {
            WithNativeToolFixture(fixture => {
                fixture.Settings.AgentResponseMode = AgentResponseModes.JsonObject;
                fixture.Settings.AutoConfirmToolActions = false;
                var requests = 0;
                var approvals = 0;
                string attempt = null;
                const string tool = "excel.range.write";
                const string args = "{\"kind\":\"value\",\"sheet\":\"Data\",\"address\":\"A1\",\"value\":42}";
                var service = new ConversationRunService(fixture.Adapter, fixture.Executor, fixture.Router, fixture.Router,
                    (settings, messages, options, stream, token) => {
                        requests++;
                        if (requests == 1) return Task.FromResult(new LlmCompletionResult { Content = LoadToolSchemaResponse(tool) });
                        if (requests == 2)
                        {
                            attempt = options.TraceModelAttemptId;
                            return Task.FromResult(LlmResponseParser.ParseCompletionResponse(
                                ProviderReply("Write the requested value.", ProviderFunction(0, tool, args)), options.InspectNativeToolCalls));
                        }
                        var history = messages.Last(item => item.Role == "assistant");
                        var decision = JObject.Parse(history.Content);
                        AssertEqual("execute", (string)decision["action"], "the next request receives a v8 decision");
                        AssertTrue(JToken.DeepEquals(JObject.Parse(args), decision["tool_calls"][0]["arguments"]), "exact arguments reach history");
                        AssertTrue(!history.Content.Contains("provider-0") && decision["tool_calls"][0]["id"] == null, "wire history excludes IDs");
                        return Task.FromResult(new LlmCompletionResult { Content = ScriptedVerifiedFinish(fixture.Session,
                            "The cell was verified.", "Written.", "Write 42.", tool) });
                    });
                var catalog = OfficeToolCatalog.ForHost("Excel").Concat(fixture.Executor.GetControllerTools()).ToArray();
                var result = service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Write 42 to Data!A1.", fixture.Session,
                    fixture.Session.Context, fixture.Settings, catalog, null, (chat, command, registration) => {
                        approvals++;
                        AssertEqual(0, fixture.Adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelWriteApplyOperation),
                            "confirmation precedes dispatch");
                        return Guid.NewGuid().ToString("N");
                    }).GetAwaiter().GetResult();
                AssertEqual(3, requests, "schema load, write and finish without repair");
                AssertEqual(1, approvals, "manual confirmation remains required");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "the ordinary read-back proves the effect");
                AssertNativeToolReceipt(fixture, tool);
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                var call = restored.Messages.Single(item => item.AcceptedCallOrigin != null && item.ToolName == tool);
                AssertEqual(attempt, call.AcceptedCallOrigin.ModelAttemptId, "the journal retains the original attempt");
                AssertTrue(call.ToolCallId != "provider-0" && !string.IsNullOrEmpty(call.ToolCallId), "runtime issues the durable ID");
                AssertEqual(1, fixture.Adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelWriteApplyOperation),
                    "approval and journal rebuild dispatch only once");
            });
        }

        private static void NativeToolsExcelVerified()
        {
            foreach (var autoConfirm in new[] { true, false }) WithNativeToolFixture(fixture => {
                fixture.Settings.AutoConfirmToolActions = autoConfirm;
                fixture.Adapter.SetExcelCellForTest("Data", "A1", "original-input");
                ChatMessage[] finalRequest = null;
                var result = RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = "Excel range: Data!A1",
                        ["representation"] = autoConfirm ? "text" : "table" }),
                    LoadToolSchemaResponse("excel.sheet.add"),
                    NativeCall("excel.sheet.add", new JObject { ["name"] = "NativeReport" }),
                    LoadToolSchemaResponse("excel.range.write"),
                    NativeCall("excel.range.write", new JObject { ["kind"] = "value", ["sheet"] = "NativeReport", ["address"] = "A1", ["value"] = 42 })
                }, () => ScriptedVerifiedFinish(fixture.Session, "Both writes have exact results.", "Created and written.",
                    "Create the report sheet and write A1.", "excel.sheet.add", "excel.range.write"), (remaining, messages) => {
                        if (remaining == 0) finalRequest = messages.ToArray();
                    });
                AssertTrue(finalRequest != null, "the final request was inspected");
                var read = finalRequest.Single(message => message.EvidenceReference?.Alias == "E1");
                AssertContains(read.Content, "previousSnapshot", "prior range is labelled");
                AssertContains(read.Content, "original-input", "the earlier report input survives a workbook edit");
                AssertEqual(0, read.ResourceEvidence.Count, "the historical body grants no current read");
                AssertEqual(1, fixture.Adapter.ExcelSheetRequests.Count(item => item.ToolId == "excel.sheet.add"), "one sheet dispatch");
                AssertEqual(1, fixture.Adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelWriteApplyOperation), "one range dispatch");
                AssertEqual("42", fixture.Adapter.CellValue("NativeReport", "A1"), "typed Excel read-back agrees with live value");
                AssertEqual(2, result.RunViewState.VerifiedWrites, "both verified writes retain their classification");
                AssertNativeToolReceipt(fixture, "excel.range.write");
            });
        }

        private static void NativeToolsExcelUnknownNoReplay()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.BeforeExcelBackendCall = operation => {
                    if (operation == FakeOfficeAdapter.ExcelWriteApplyOperation)
                        fixture.Adapter.ThrowOnExcelBackendOperation = FakeOfficeAdapter.ExcelWriteReadOperation;
                };
                var arguments = new JObject { ["kind"] = "value", ["sheet"] = "Data", ["address"] = "A1", ["value"] = 73 };
                var result = RunNativeToolScript(fixture, new[] {
                    LoadToolSchemaResponse("excel.range.write"), NativeCall("excel.range.write", arguments),
                    NativeCall("excel.range.write", (JObject)arguments.DeepClone()),
                    NativeCall("excel.range.write", new JObject { ["kind"] = "value", ["sheet"] = "Data", ["address"] = "A2", ["value"] = 74 })
                }, () => NativeUnverifiedFinish(fixture, "excel.range.write", false));
                AssertEqual("73", fixture.Adapter.CellValue("Data", "A1"), "first dispatch may have changed the document");
                AssertEqual(1, fixture.Adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelWriteApplyOperation),
                    "neither identical retry nor different arguments bypass a genuine Unknown root");
                AssertEqual(0, result.RunViewState.VerifiedWrites, "unavailable read-back cannot become verified success");
                AssertEqual(1, result.RunViewState.UnknownEffects, "possible effect remains unknown");
                fixture.Adapter.ThrowOnExcelBackendOperation = null;
                fixture.Journal.Rebuild();
                AssertEqual(1, ((IConversationStore)fixture.Router).Load(fixture.Session.Id).LastRun.KernelState.Summary.ToolCounts.WriteUnknown,
                    "native replay preserves the unknown obligation");
                AssertEqual(1, fixture.Adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelWriteApplyOperation), "rebuild performs no dispatch");
            });
        }

        private static void SkillSelectionBetweenOfficeReads()
        {
            WithNativeToolFixture(fixture => {
                fixture.Settings.AgentResponseMode = AgentResponseModes.JsonObject;
                fixture.Adapter.SetVbaModule("Sample", "Sub Main()\nEnd Sub", "StdModule");
                var batch = V8Envelope(
                    V8Call("core.read", new JObject { ["target"] = VbaResourceProvider.ProjectSemanticTarget(fixture.Adapter.DocumentTitle),
                        ["representation"] = "structure" }),
                    V8Call(SkillLoadToolHandler.ToolId, new JObject { ["id"] = "skills.vba.code.editing" }),
                    V8Call("core.read", new JObject { ["target"] = "VBA module: Sample", ["representation"] = "source" }));
                var requests = 0;
                var result = RunNativeToolScript(fixture, new[] { batch }, () => ScriptedVerifiedFinish(fixture.Session,
                    "Both reads completed.", "Read the project and the Sample module.",
                    "Inspect VBA sources.", "core.read", "core.read"), (remaining, messages) => {
                    requests++;
                    if (remaining != 0) return;
                    var body = JObject.Parse(messages.Last().Content);
                    AssertEqual("tool_results", (string)body["type"], "one complete batch reaches the next request");
                    var results = (JArray)body["results"];
                    AssertEqual(3, results.Count, "only real results survive admission");
                    for (var i = 0; i < results.Count; i++)
                    {
                        AssertEqual(i, (int)results[i]["call_index"], "original batch order");
                        AssertEqual("ok", (string)results[i]["status"], (string)results[i]["message"]);
                    }
                    var skill = fixture.Executor.CaptureSkills().Skills.Single(item => item.Id == "skills.vba.code.editing");
                    AssertEqual(1, messages.Count(item => item.Content == "SELECTED_SKILL " + skill.Id + "\n" + skill.BodyMarkdown),
                        "the next request carries the selected instructions exactly once");
                });
                AssertEqual(AgentResponseStatuses.Completed, result.ResponseStatus, result.AssistantText);
                AssertEqual(2, requests, "selection and both reads need one execute decision");
            });
        }

        private static void NativeToolsVbaReplace()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("NativeModule", "Sub Main()\nDebug.Print \"before\"\nEnd Sub", "StdModule");
                var target = "VBA module: NativeModule";
                var result = RunNativeToolScript(fixture, new[] {
                    V8Envelope(
                        V8Call("core.read", new JObject { ["target"] = target, ["representation"] = "source" }),
                        V8Call("core.search", new JObject { ["target"] = target, ["query"] = "before", ["mode"] = "literal", ["matchCase"] = true })),
                    NativeCall("core.replace", new JObject { ["target"] = target, ["query"] = "before", ["replacement"] = "after",
                        ["mode"] = "literal", ["matchCase"] = true, ["expectedMatches"] = 1 })
                }, () => ScriptedVerifiedFinish(fixture.Session, "The exact search snapshot was replaced.", "Source replaced.",
                    "Replace the observed source text.", "core.replace"));
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativeModule"), "after", "routed VBA owner writes the replacement");
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "replace dispatches once");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "verified VBA replacement survives native storage");
                AssertNativeToolReceipt(fixture, "core.replace");
            });
            // The new implicit-count route uses one model tool call, exact preflight,
            // confirmation and the existing verified owner without a search tool call.
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("NativeInline", "Sub Main()\nDebug.Print \"before\"\nEnd Sub", "StdModule");
                var target = "VBA module: NativeInline";
                var result = RunNativeToolScript(fixture, new[] {
                    NativeCall("core.replace", new JObject { ["target"] = target, ["query"] = "before", ["replacement"] = "after",
                        ["mode"] = "literal", ["matchCase"] = true })
                }, () => ScriptedVerifiedFinish(fixture.Session, "Source replaced from exact prepared snapshot.", "Source replaced.",
                    "Replace in the exact target without a separate search.", "core.replace"));
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativeInline"), "after", "inline replace writes one exact source");
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "one inline replacement dispatch");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "inline replacement retains verified write receipt");
            });
        }

        private static void NativeToolsVbaReplacementSearchRecovery()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("RecoveryModule", "Sub Main()\nDebug.Print \"before\"\nEnd Sub", "StdModule");
                var target = "VBA module: RecoveryModule";
                var replace = NativeCall("core.replace", new JObject { ["target"] = target, ["query"] = "before",
                    ["replacement"] = "after", ["matchCase"] = true, ["expectedMatches"] = 1 });
                var result = RunNativeToolScript(fixture, new[] {
                    replace,
                    NativeCall("core.read", new JObject { ["target"] = target, ["representation"] = "source" }),
                    replace,
                    NativeCall("core.search", new JObject { ["target"] = target, ["query"] = "Print", ["matchCase"] = true }),
                    replace,
                    NativeCall("core.search", new JObject { ["target"] = target, ["query"] = "before", ["matchCase"] = true }),
                    replace
                }, () => ScriptedVerifiedFinish(fixture.Session, "The exact search snapshot was replaced.", "Source replaced.",
                    "Replace the observed source text.", "core.replace"));
                var results = fixture.Session.Messages.Where(item => item.ToolName == "core.replace" && item.Activity == null &&
                    item.AcceptedCallOrigin == null && item.ExecutionProgress != null).ToArray();
                AssertEqual("Error,NotDispatched,NotDispatched,Ok",
                    string.Join(",", results.Select(item => item.ExecutionProgress.Outcome)),
                    "only the matching completed search reopens the same rejected request");
                AssertEqual(ToolExecutionOutcome.Ok, NativeTerminal(fixture, "core.read").ExecutionProgress.Outcome,
                    "an actual successful read cannot stand in for search");
                AssertTrue(!results[0].ResourceEvidence.Any(), "a missing search receipt does not attach a source read");
                AssertContains(results[0].Content, "replacement_search_required", "replacement failure names the missing receipt");
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "only one authorized mutation");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "native write remains independently verified");
                AssertContains(fixture.Adapter.GetVbaModuleCode("RecoveryModule"), "after", "replacement reached its pinned source");
            });
        }

        private static void NativeToolsSinglePatch()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("NativePatch", "Sub Main()\nDebug.Print \"before\"\nEnd Sub", "StdModule");
                var target = "VBA module: NativePatch";
                var result = RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = target }),
                    NativeCall("core.patch", new JObject { ["targets"] = new JArray(new JObject {
                        ["target"] = target, ["edits"] = new JArray(new JObject { ["old"] = "before", ["new"] = "after" }) }) })
                }, () => ScriptedVerifiedFinish(fixture.Session, "The prepared source has verified after-state.", "Source patched.",
                    "Patch the observed source.", "core.patch"));
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativePatch"), "after", "single-target patch reaches its typed owner");
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "one patch dispatch");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "the patch aggregate retains verified outcome");
                AssertEqual(1, NativeTerminal(fixture, "core.patch").ResourceEffect.Targets.Count,
                    "the terminal retains its addressed per-target presentation");
                AssertNativeToolReceipt(fixture, "core.patch");
            });
        }

        private static void NativeToolsMultiPatch()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("NativePatchA", "Sub Main()\nDebug.Print \"before-a\"\nEnd Sub", "StdModule");
                fixture.Adapter.SetVbaModule("NativePatchB", "Sub Main()\nDebug.Print \"before-b\"\nEnd Sub", "StdModule");
                var targetA = "VBA module: NativePatchA"; var targetB = "VBA module: NativePatchB";
                JObject Patch(string first, string second) { return new JObject { ["targets"] = new JArray(
                    new JObject { ["target"] = targetA, ["edits"] = new JArray(new JObject { ["old"] = first, ["new"] = first.Replace("before", "after") }) },
                    new JObject { ["target"] = targetB, ["edits"] = new JArray(new JObject { ["old"] = second, ["new"] = second.Replace("before", "after") }) }) }; }
                var result = RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = targetA }),
                    NativeCall("core.patch", Patch("before-a", "before-b")),
                    NativeCall("core.read", new JObject { ["target"] = targetB }),
                    NativeCall("core.patch", Patch("before-a", "before-b"))
                }, () => ScriptedVerifiedFinish(fixture.Session, "Both prepared sources have verified after-state.", "Both sources patched.",
                    "Patch both observed sources.", "core.patch"));
                var terminals = fixture.Session.Messages.Where(item => item.ToolName == "core.patch" && item.Activity == null &&
                    item.AcceptedCallOrigin == null && item.ExecutionProgress != null).ToArray();
                AssertEqual(ToolExecutionOutcome.Error, terminals[0].ExecutionProgress.Outcome, "unobserved second target rejects the package before any write");
                AssertEqual(null, terminals[0].ResourceEffect, "rejected multi-target package retains no mutation effect");
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativePatchA"), "after-a", "first target receives its owner write");
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativePatchB"), "after-b", "second target receives its owner write");
                AssertEqual(2, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "exactly two target dispatches");
                var terminal = NativeTerminal(fixture, "core.patch");
                AssertEqual(2, terminal.ResourceEffect.Targets.Count, "multi-target terminal retains both addressed results");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "the shared run projection counts one accepted patch operation");
                var outcomes = fixture.Journal.LinkedResourceOutcomes(fixture.Session.Id, terminal.RunId, terminal.ToolCallId);
                AssertEqual(2, outcomes.Count, "both exact owner receipts are linked to one accepted call");
                AssertEqual(2, outcomes.Select(item => item.Fact.Call.Origin.TargetOrdinal).Distinct().Count(), "each owner receipt retains its target ordinal");
                var revision = fixture.Session.Revision;
                fixture.Journal.Rebuild();
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(revision, restored.Revision, "multi-owner receipts rebuild without replay");
                AssertEqual(2, fixture.Journal.LinkedResourceOutcomes(fixture.Session.Id, terminal.RunId, terminal.ToolCallId).Count,
                    "rebuild retains every linked owner receipt");
            });
        }

        private static void NativeToolsMixedNoOpPatchKeepsExactReceipt()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("NativeAlready", "Sub Main()\nDebug.Print \"kept\"\nEnd Sub", "StdModule");
                fixture.Adapter.SetVbaModule("NativeChange", "Sub Main()\nDebug.Print \"before\"\nEnd Sub", "StdModule");
                const string unchanged = "VBA module: NativeAlready";
                const string changed = "VBA module: NativeChange";
                var result = RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = unchanged }),
                    NativeCall("core.read", new JObject { ["target"] = changed }),
                    NativeCall("core.patch", new JObject { ["targets"] = PatchTargets(
                        PatchSection(unchanged, EditSet(Edit("kept", "kept"))),
                        PatchSection(changed, EditSet(Edit("before", "after")))) })
                }, () => ScriptedVerifiedFinish(fixture.Session, "One source changed; the other already matched.",
                    "Patched only the source that needed a change.", "Verified both requested source states.", "core.patch"));
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "only the changed source reaches write dispatch");
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativeAlready"), "kept", "the already-correct source is unchanged");
                AssertContains(fixture.Adapter.GetVbaModuleCode("NativeChange"), "after", "the intended source is changed");
                var terminal = NativeTerminal(fixture, "core.patch");
                var targets = terminal.ResourceEffect.Targets;
                AssertEqual(ResourceTargetStatus.Unchanged, targets[0].Status, "the first target is a verified no-op");
                AssertTrue(!targets[0].WriteStarted && targets[0].Effect == null, "no-op has no resource write or owner outcome");
                AssertEqual(ResourceTargetStatus.Changed, targets[1].Status, "the second target is a verified write");
                var receipt = fixture.Journal.LinkedResourceOutcomes(fixture.Session.Id, terminal.RunId, terminal.ToolCallId).Single();
                AssertEqual(1, receipt.Fact.Call.Origin.TargetOrdinal.Value, "the only publication belongs to target ordinal one");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "aggregate counts the verified write once");
                fixture.Journal.Rebuild();
                var reopened = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(RunLifecycle.Completed, reopened.LastRun.KernelState.Summary.Lifecycle, "journal replay accepts this mixed aggregate");
                AssertEqual(receipt.Position.Hash, fixture.Journal.LinkedResourceOutcomes(reopened.Id, terminal.RunId, terminal.ToolCallId).Single().Position.Hash,
                    "replay preserves the exact sole mutation receipt");
            });
        }

        private static void NativeToolsMultiPatchStopsAfterOwnerRejection()
        {
            WithNativeToolFixture(fixture => {
                fixture.Adapter.SetVbaModule("PartialA", "Sub Main()\nDebug.Print \"before-a\"\nEnd Sub", "StdModule");
                fixture.Adapter.SetVbaModule("PartialB", "Sub Main()\nDebug.Print \"before-b\"\nEnd Sub", "StdModule");
                var targetA = "VBA module: PartialA"; var targetB = "VBA module: PartialB";
                fixture.Adapter.BeforeVbaBackendCall = call => {
                    if (call.Operation == FakeVbaOperation.ReplaceModule && fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule) == 2)
                        throw new InvalidOperationException("second target dispatch lost its acknowledgement");
                };
                var patch = new JObject { ["targets"] = new JArray(
                    new JObject { ["target"] = targetA, ["edits"] = new JArray(new JObject { ["old"] = "before-a", ["new"] = "after-a" }) },
                    new JObject { ["target"] = targetB, ["edits"] = new JArray(new JObject { ["old"] = "before-b", ["new"] = "after-b" }) }) };
                RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = targetA }),
                    NativeCall("core.read", new JObject { ["target"] = targetB }),
                    NativeCall("core.patch", patch)
                }, () => NativeUnverifiedFinish(fixture, "core.patch", false));
                AssertContains(fixture.Adapter.GetVbaModuleCode("PartialA"), "after-a", "first target remains verified");
                AssertContains(fixture.Adapter.GetVbaModuleCode("PartialB"), "before-b", "second target was not silently retried");
                var terminal = NativeTerminal(fixture, "core.patch");
                AssertEqual(ToolExecutionOutcome.Error, terminal.ExecutionProgress.Outcome, "partial owner failure remains an error");
                AssertEqual(ResourceTargetStatus.Changed, terminal.ResourceEffect.Targets[0].Status, "first target retains Changed");
                AssertEqual(ResourceTargetStatus.Rejected, terminal.ResourceEffect.Targets[1].Status, "second target retains Rejected after verified no-change");
                var outcomes = fixture.Journal.LinkedResourceOutcomes(fixture.Session.Id, terminal.RunId, terminal.ToolCallId);
                AssertTrue(outcomes.Count >= 1 && outcomes.All(item => item.Fact.Call.Origin.TargetOrdinal.HasValue),
                    "only owner receipts tied to target ordinals are linked");
                var revision = fixture.Session.Revision;
                fixture.Journal.Rebuild();
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(revision, restored.Revision, "partial multi-target terminal rebuilds without replay");
                AssertEqual(2, fixture.Adapter.CountVbaCalls(FakeVbaOperation.ReplaceModule), "rebuild does not dispatch either target again");
            });
        }

        private static void NativeToolsVbaCopyMoveReceipts()
        {
            WithNativeToolFixture(fixture => {
                const string source = "Sub Main()\nDebug.Print \"copy-move\"\nEnd Sub";
                fixture.Adapter.SetVbaModule("CopySource", source, "StdModule");
                var results = new List<ChatTurnResult>();
                results.Add(RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = "VBA module: CopySource" }),
                    LoadToolSchemaResponse(ResourceMutationToolCatalog.Copy),
                    NativeCall(ResourceMutationToolCatalog.Copy, new JObject { ["target"] = "VBA module: CopySource",
                        ["destination"] = "VBA module: CopiedModule" })
                }, () => NativeUnverifiedFinish(fixture, "core.read", false)));
                AssertEqual(source, fixture.Adapter.GetVbaModuleCode("CopySource"), "copy preserves the source module");
                AssertEqual(source, fixture.Adapter.GetVbaModuleCode("CopiedModule"), "copy publishes the exact destination source");
                var copyTerminal = NativeTerminal(fixture, ResourceMutationToolCatalog.Copy);
                var copyOutcome = fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, copyTerminal.RunId, copyTerminal.ToolCallId);
                AssertTrue(copyOutcome != null && copyOutcome.Effect != null && copyOutcome.Effect.Impacts.Count >= 1,
                    "copy retains an exact owner outcome with destination publication evidence");

                results.Add(RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = "VBA module: CopiedModule" }),
                    LoadToolSchemaResponse(ResourceMutationToolCatalog.Move),
                    NativeCall(ResourceMutationToolCatalog.Move, new JObject { ["target"] = "VBA module: CopiedModule",
                        ["destination"] = "VBA module: MovedModule" })
                }, () => NativeUnverifiedFinish(fixture, "core.read", false)));
                AssertTrue(string.IsNullOrEmpty(fixture.Adapter.GetVbaModuleCode("CopiedModule")), "move removes the old destination");
                AssertEqual(source, fixture.Adapter.GetVbaModuleCode("MovedModule"), "move publishes the same source at its destination");
                var moveTerminal = NativeTerminal(fixture, ResourceMutationToolCatalog.Move);
                var moveOutcome = fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, moveTerminal.RunId, moveTerminal.ToolCallId);
                AssertTrue(moveOutcome != null && moveOutcome.Effect != null, "move retains an exact owner outcome");
                var revision = fixture.Session.Revision;
                var copyVbaCalls = fixture.Adapter.CountVbaCalls(FakeVbaOperation.CreateModule);
                var renameVbaCalls = fixture.Adapter.CountVbaCalls(FakeVbaOperation.RenameModule);
                fixture.Journal.Rebuild();
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(revision, restored.Revision, "copy/move receipts rebuild without replay");
                AssertEqual(copyVbaCalls, fixture.Adapter.CountVbaCalls(FakeVbaOperation.CreateModule), "rebuild does not repeat copy");
                AssertEqual(renameVbaCalls, fixture.Adapter.CountVbaCalls(FakeVbaOperation.RenameModule), "rebuild does not repeat move");
                AssertEqual(copyOutcome.CommitId, fixture.Journal.LinkedResourceOutcome(fixture.Session.Id,
                    copyTerminal.RunId, copyTerminal.ToolCallId).CommitId, "copy receipt survives rebuild");
                AssertEqual(moveOutcome.CommitId, fixture.Journal.LinkedResourceOutcome(fixture.Session.Id,
                    moveTerminal.RunId, moveTerminal.ToolCallId).CommitId, "move receipt survives rebuild");
            });
        }

        private static void NativeToolsWordReplaceReceipt()
        {
            WithNativeToolFixture("Word", ".docx", fixture => {
                fixture.Adapter.Write(new RNAssistant.Office.Domains.Word.WordWriteRequest { Mode = "replaceselection",
                    Text = "alpha beta alpha" }, () => { });
                var result = RunNativeToolScript(fixture, new[] {
                    LoadToolSchemaResponse(WordToolIds.ReplaceText),
                    NativeCall(WordToolIds.ReplaceText, new JObject { ["query"] = "alpha", ["replacement"] = "omega",
                        ["scope"] = "main", ["mode"] = "literal", ["replaceAll"] = true, ["maxReplacements"] = 10 })
                }, () => NativeUnverifiedFinish(fixture, WordToolIds.ReplaceText, true));
                AssertEqual("omega beta omega", fixture.Adapter.WordText, "Word owner replaces the bounded live scope");
                AssertEqual(1, fixture.Adapter.WordBackendCalls.Count(item => item == FakeOfficeAdapter.WordReplaceOperation),
                    "Word replace dispatches exactly once");
                var terminal = NativeTerminal(fixture, WordToolIds.ReplaceText);
                AssertEqual(ToolExecutionOutcome.Ok, terminal.ExecutionProgress.Outcome, "Word owner reports verified execution");
                AssertTrue(!string.IsNullOrWhiteSpace(terminal.AuthorityCommitId), "Word terminal retains its exact authority commit");
                var proof = fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, terminal.RunId, terminal.ToolCallId);
                AssertTrue(proof != null, "Word terminal links its existing resource receipt");
                AssertEqual(terminal.AuthorityCommitId, proof.CommitId, "Word conversation and resource receipts agree");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "Word replacement survives the shared run projection");
                var revision = fixture.Session.Revision;
                fixture.Journal.Rebuild();
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(revision, restored.Revision, "Word receipt rebuilds without replay");
                AssertEqual(1, fixture.Adapter.WordBackendCalls.Count(item => item == FakeOfficeAdapter.WordReplaceOperation),
                    "rebuild does not repeat the Word replacement");
                AssertEqual(terminal.AuthorityCommitId, fixture.Journal.LinkedResourceOutcome(fixture.Session.Id,
                    terminal.RunId, terminal.ToolCallId).CommitId, "Word receipt survives rebuild");
            });
        }

        private static void NativeToolsPowerPointReplaceReceipt()
        {
            WithNativeToolFixture("PowerPoint", ".pptx", fixture => {
                var result = RunNativeToolScript(fixture, new[] {
                    LoadToolSchemaResponse(PowerPointToolIds.ReplaceText),
                    NativeCall(PowerPointToolIds.ReplaceText, new JObject { ["query"] = "Revenue", ["replacement"] = "Sales",
                        ["scope"] = "deck", ["mode"] = "literal", ["replaceAll"] = true, ["maxReplacements"] = 10 })
                }, () => NativeUnverifiedFinish(fixture, PowerPointToolIds.ReplaceText, true));
                var text = fixture.Adapter.ReadTextTargets(new RNAssistant.Office.Domains.PowerPoint.PowerPointTextScopeRequest {
                    Scope = "deck", IncludeNotes = true, MaxSlides = 10, MaxShapesPerSlide = 100,
                    MaxTargets = 100, MaxCharacters = 100000 });
                AssertTrue(text.Any(item => item.Text.Contains("Sales")), "PowerPoint owner publishes replacement text");
                AssertTrue(text.All(item => !item.Text.Contains("Revenue")), "PowerPoint owner removes the bounded original matches");
                AssertEqual(1, fixture.Adapter.PowerPointBackendCalls.Count(item => item == FakeOfficeAdapter.PowerPointReplaceOperation),
                    "PowerPoint replace dispatches exactly once");
                var terminal = NativeTerminal(fixture, PowerPointToolIds.ReplaceText);
                AssertEqual(ToolExecutionOutcome.Ok, terminal.ExecutionProgress.Outcome, "PowerPoint owner reports verified execution");
                AssertTrue(!string.IsNullOrWhiteSpace(terminal.AuthorityCommitId), "PowerPoint terminal retains its exact authority commit");
                var proof = fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, terminal.RunId, terminal.ToolCallId);
                AssertTrue(proof != null, "PowerPoint terminal links its existing resource receipt");
                AssertEqual(terminal.AuthorityCommitId, proof.CommitId, "PowerPoint conversation and resource receipts agree");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "PowerPoint replacement survives the shared run projection");
                var revision = fixture.Session.Revision;
                fixture.Journal.Rebuild();
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(revision, restored.Revision, "PowerPoint receipt rebuilds without replay");
                AssertEqual(1, fixture.Adapter.PowerPointBackendCalls.Count(item => item == FakeOfficeAdapter.PowerPointReplaceOperation),
                    "rebuild does not repeat the PowerPoint replacement");
                AssertEqual(terminal.AuthorityCommitId, fixture.Journal.LinkedResourceOutcome(fixture.Session.Id,
                    terminal.RunId, terminal.ToolCallId).CommitId, "PowerPoint receipt survives rebuild");
            });
        }

        private static void NativeToolsPromptCatalogReceipt()
        {
            WithNativeToolFixture(fixture => {
                fixture.Settings.SystemPrompt = "# Prompt\nold\n";
                var result = RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = "prompt: systemPrompt", ["representation"] = "text" }),
                    NativeCall(ResourceMutationToolCatalog.Patch, PatchArguments("prompt: systemPrompt",
                        EditSet(Edit("old", "new", new[] { "# Prompt" }, null))))
                }, () => NativeUnverifiedFinish(fixture, ResourceMutationToolCatalog.Patch, true));
                var promptRef = fixture.Executor.ResourceGateway.ResolveIntentTarget(fixture.Session, "prompt: systemPrompt").Reference;
                var currentPrompt = fixture.Executor.ResourceGateway.ReadWhole(fixture.Session, promptRef, "text").Result.Text;
                AssertEqual("# Prompt\nnew\n", currentPrompt, "prompt owner publishes the exact edited value");
                var terminal = NativeTerminal(fixture, ResourceMutationToolCatalog.Patch);
                AssertEqual(ToolExecutionOutcome.Ok, terminal.ExecutionProgress.Outcome, "prompt mutation reports verified execution");
                AssertTrue(!string.IsNullOrWhiteSpace(terminal.AuthorityCommitId), "prompt terminal retains its exact authority commit");
                var proof = fixture.Journal.LinkedResourceOutcome(fixture.Session.Id, terminal.RunId, terminal.ToolCallId);
                AssertTrue(proof != null, "prompt terminal links its catalog resource receipt");
                AssertEqual(terminal.AuthorityCommitId, proof.CommitId, "prompt conversation and catalog receipts agree");
                AssertEqual(1, result.RunViewState.VerifiedWrites, "prompt save survives the shared run projection");
                var revision = fixture.Session.Revision;
                fixture.Journal.Rebuild();
                var restored = ((IConversationStore)fixture.Router).Load(fixture.Session.Id);
                AssertEqual(revision, restored.Revision, "prompt receipt rebuilds without replay");
                AssertEqual(terminal.AuthorityCommitId, fixture.Journal.LinkedResourceOutcome(fixture.Session.Id,
                    terminal.RunId, terminal.ToolCallId).CommitId, "prompt receipt survives rebuild");
            });
        }

        private static void NativeToolsVbaDeleteRestore()
        {
            WithNativeToolFixture(fixture => {
                const string source = "Sub Main()\nDebug.Print \"restore me\"\nEnd Sub";
                fixture.Adapter.SetVbaModule("NativeRestore", source, "StdModule");
                var target = "VBA module: NativeRestore";
                RunNativeToolScript(fixture, new[] {
                    NativeCall("core.read", new JObject { ["target"] = target }),
                    LoadToolSchemaResponse(ResourceMutationToolCatalog.Delete),
                    NativeCall(ResourceMutationToolCatalog.Delete, new JObject { ["target"] = target })
                }, () => ScriptedVerifiedFinish(fixture.Session, "Deletion has exact verified absence.", "Source removed.",
                    "Delete the observed source.", ResourceMutationToolCatalog.Delete));
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.DeleteModule), "delete dispatches once");
                AssertEqual(string.Empty, fixture.Adapter.GetVbaModuleCode("NativeRestore"), "verified deletion removes the component");
                AssertNativeToolReceipt(fixture, ResourceMutationToolCatalog.Delete);

                var backup = new VbaJournalStore(fixture.Paths).List(fixture.Session.Host, fixture.Session.DocumentKey)
                    .Where(item => item.ModuleName == "NativeRestore").OrderByDescending(item => item.CreatedUtc).First();
                var backupTarget = VbaResourceProvider.BackupSemanticTarget(backup);
                var restored = RunNativeToolScript(fixture, new[] {
                    LoadToolSchemaResponse(ResourceMutationToolCatalog.Restore),
                    NativeCall(ResourceMutationToolCatalog.Restore, new JObject { ["target"] = backupTarget })
                }, () => ScriptedVerifiedFinish(fixture.Session, "The exact retained source was restored.", "Source restored.",
                    "Restore the selected backup.", ResourceMutationToolCatalog.Restore));
                AssertEqual(source, fixture.Adapter.GetVbaModuleCode("NativeRestore"), "explicit restore reuses the pinned backup bytes");
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.CreateModule), "restore creates the component once");
                AssertEqual(1, restored.RunViewState.VerifiedWrites, "restore retains its verified native outcome");
                AssertNativeToolReceipt(fixture, ResourceMutationToolCatalog.Restore);
                AssertEqual(1, fixture.Adapter.CountVbaCalls(FakeVbaOperation.CreateModule), "rebuild cannot repeat restore");
            });
        }
    }
}
