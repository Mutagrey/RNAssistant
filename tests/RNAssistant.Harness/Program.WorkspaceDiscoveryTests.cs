using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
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
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Runtime;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void WorkspaceSkipsInvalidToolContribution()
        {
            WithTempPaths(paths =>
            {
                var workspace = new WorkspaceStore(paths).Open(Path.Combine(paths.Root, "invalid-tool"));
                var valid = PackageTool("fixture.valid", ToolExposure.Direct, "fixture.valid.v1");
                var invalid = PackageTool("fixture.invalid", ToolExposure.Direct, "fixture.invalid.v1");
                invalid.ArgumentSchemaJson = "{\"type\":\"object\",\"properties\":{\"entry.Path\":{\"type\":\"string\"}},\"required\":[],\"additionalProperties\":false}";
                Func<WorkspaceDescriptor, ChatSession, IReadOnlyList<WorkspaceToolContribution>> contributions =
                    (_, __) => new[] {
                        new WorkspaceToolContribution { Entry = valid, Handler = new DiscoveryFixtureRead(() => { }) },
                        new WorkspaceToolContribution { Entry = invalid, Handler = new DiscoveryFixtureRead(() => { }) }
                    };
                using (var service = new WorkspaceConversationService(paths, extraTools: contributions))
                {
                    var ids = service.AvailableToolIds(workspace);
                    AssertTrue(ids.Contains("fixture.valid"), "one malformed package schema does not break the remaining catalog");
                    AssertTrue(!ids.Contains("fixture.invalid"), "malformed package schema is not registered");
                }
            });
        }

        private static void WorkspaceDiscoveryAdmitsAndRestoresExactTools()
        {
            WithTempPaths(paths =>
            {
                var journal = new ConversationJournalRouter(paths, (host, key) => "workspace:" + key);
                var conversations = (IConversationStore)journal;
                var probe = new TcpListener(IPAddress.Loopback, 0);
                probe.Start(); var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
                using (var listener = new HttpListener())
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45)))
                {
                    listener.Prefixes.Add("http://127.0.0.1:" + port + "/"); listener.Start();
                    var requests = new List<JObject>();
                    string sessionId = null;
                    var server = Task.Run(async () =>
                    {
                        try
                        {
                            for (var index = 0; index < 5; index++)
                            {
                                var context = await listener.GetContextAsync().ConfigureAwait(false);
                                using (var reader = new StreamReader(context.Request.InputStream))
                                    requests.Add(JObject.Parse(await reader.ReadToEndAsync().ConfigureAwait(false)));
                                string content;
                                if (index == 0)
                                    content = new ConversationResponse(ConversationResponse.ExecuteAction,
                                        "Discover exact capabilities.", "Inspect the catalog.", calls: new[] {
                                            new ConversationToolCall { Name = CapabilityToolCatalog.SearchToolId,
                                                Arguments = new JObject { ["query"] = "fixture" } },
                                            new ConversationToolCall { Name = CapabilityToolCatalog.ReadToolId,
                                                Arguments = new JObject { ["id"] = "fixture.extra" } },
                                            new ConversationToolCall { Name = CapabilityToolCatalog.ReadToolId,
                                                Arguments = new JObject { ["id"] = "fixture.special" } }
                                        }).ToJson();
                                else if (index == 1)
                                    content = new ConversationResponse(ConversationResponse.ExecuteAction,
                                        "Use the admitted exact tool.", "Read the fixture.", calls: new[] {
                                            new ConversationToolCall { Name = "fixture.extra", Arguments = new JObject() }
                                        }).ToJson();
                                else if (index == 2)
                                    content = ScriptedVerifiedFinish(conversations.Load(sessionId),
                                        "Report the completed inspection.", "Inspected.", "The read completed.",
                                        CapabilityToolCatalog.SearchToolId, CapabilityToolCatalog.ReadToolId,
                                        CapabilityToolCatalog.ReadToolId, "fixture.extra");
                                else
                                    content = ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                                        "Answer from accepted history.", "History inspected.", results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed);
                                var response = new JObject { ["choices"] = new JArray(new JObject {
                                    ["message"] = new JObject { ["content"] = "{\"response\":" + content + "}" } }) };
                                var bytes = Encoding.UTF8.GetBytes(response.ToString(Newtonsoft.Json.Formatting.None));
                                context.Response.ContentType = "application/json";
                                context.Response.ContentLength64 = bytes.Length;
                                await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                                context.Response.Close();
                            }
                        }
                        catch (HttpListenerException) { }
                        catch (ObjectDisposedException) { }
                    });
                    try
                    {
                        var workspace = new WorkspaceStore(paths).Open(Path.Combine(paths.Root, "discovery"));
                        var settings = new AppSettings { BaseUrl = "http://127.0.0.1:" + port, Model = "test-model",
                            StreamResponses = false, AutoCompressContext = false, SmartChatTitles = false,
                            AgentResponseMode = AgentResponseModes.JsonSchema, ContextWindowOverrideTokens = 32768 };
                        var profile = CallableToolProfile.Explicit("discovery-fixture", new[] {
                            CapabilityToolCatalog.SearchToolId, CapabilityToolCatalog.ReadToolId,
                            "core.find", "core.read", "core.skills.load" });
                        var binding = "fixture.v1"; var executions = 0;
                        Func<WorkspaceDescriptor, ChatSession, IReadOnlyList<WorkspaceToolContribution>> contributions = (_, capturedSession) => new[] {
                            new WorkspaceToolContribution { Entry = PackageTool("fixture.extra", ToolExposure.Direct, binding),
                                Handler = new DiscoveryFixtureRead(() => executions++) },
                            new WorkspaceToolContribution { Entry = PackageTool("fixture.special", ToolExposure.Skill),
                                Handler = new DiscoveryFixtureRead(() => { throw new InvalidOperationException("Skill-only tool must stay hidden."); }) }
                        };
                        for (var turn = 0; turn < 3; turn++)
                        {
                            if (turn == 2) binding = "fixture.v2";
                            using (var service = new WorkspaceConversationService(paths, extraTools: contributions, toolProfile: profile))
                            {
                                if (turn == 0) sessionId = service.CreateSession(workspace, "Discovery").Id;
                                var result = service.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest {
                                    SessionId = sessionId, Message = "Inspect the fixture", Mode = ChatModes.Agent
                                }, settings, () => "test-key", cancellationToken: timeout.Token).GetAwaiter().GetResult();
                                AssertEqual(RunLifecycle.Completed, result.Summary.Lifecycle, "workspace discovery turn completes: " + turn);
                            }
                        }
                        server.GetAwaiter().GetResult();
                        AssertEqual(5, requests.Count, "bounded discovery, execution, restart and drift requests");
                        Func<int, string, bool> offered = (index, id) => ((JContainer)requests[index]["response_format"]["json_schema"]["schema"])
                            .DescendantsAndSelf().OfType<JValue>().Any(value => value.Type == JTokenType.String && (string)value == id);
                        AssertTrue(!offered(0, "fixture.extra"), "optional schema is absent before discovery");
                        AssertTrue(offered(1, "fixture.extra"), "successful exact read admits schema on the next request");
                        AssertTrue(requests[1]["messages"].ToString().Contains("schemaInRequest"), "shared projection removes duplicate admitted schema");
                        var readReceipts = requests[1]["messages"].SelectMany(message =>
                            (ModelProtocolWire.ReadServiceMessage(new ChatMessage { Content = (string)message["content"], ProtocolMessage = true },
                                "tool_results")?["results"] as JArray ?? new JArray()).OfType<JObject>())
                            .Where(result => (string)result["name"] == CapabilityToolCatalog.ReadToolId).ToArray();
                        AssertEqual(2, readReceipts.Length, "both schema reads have model receipts");
                        AssertTrue(readReceipts.All(result => result["data"]["loaded"] == null && result["data"]["revision"] == null),
                            "runtime pins and loaded flags never become model selection authority");
                        AssertTrue(offered(3, "fixture.extra"), "exact admission survives reopening and the next turn");
                        AssertTrue(!offered(4, "fixture.extra"), "binding drift invalidates admission before dispatch");
                        AssertTrue(requests[4]["messages"].Any(message =>
                            (string)ModelProtocolWire.ReadServiceMessage(new ChatMessage { Content = (string)message["content"], ProtocolMessage = true },
                                "tool_pack_state")?["stage"] == "restore"), "drift is explicit");
                        AssertTrue(Enumerable.Range(0, 5).All(index => !offered(index, "fixture.special")), "schema read cannot admit skill-only tools");
                        AssertEqual(1, executions, "restart and drift never replay effects");
                        var session = conversations.Load(sessionId);
                        AssertEqual(1, ((IEventStore)journal).Read(ConversationMetadata.From(session), SessionEventReadMode.RequireComplete)
                            .Count(item => item.Type == SessionEventTypes.ToolPackExtensionAccepted), "one canonical admission event");
                    }
                    finally { listener.Stop(); }
                }
            });
        }

        private static void WorkspacePatchWireMatchesNativeLimit(bool strict)
        {
            WithTempPaths(paths => {
                var workspaceStore = new WorkspaceStore(paths);
                var workspace = workspaceStore.Open(Path.Combine(paths.Root, "patch-capacity"));
                var resources = new ResourceJournal(paths);
                var files = new WorkspaceFileService(paths, resources, resources, resources);
                var scope = new ResourceAuthorityScopeId("workspace", workspace.WorkspaceId);
                var a = Path.Combine(workspace.RootPath, "a.txt");
                var b = Path.Combine(workspace.RootPath, "b.txt");
                File.WriteAllText(a, "old-a");
                File.WriteAllText(b, "untouched");
                var journal = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                IConversationStore chats = journal;
                var chat = workspaceStore.CreateSession(chats, workspace, "Oversized patch");
                var profile = CallableToolProfile.Explicit("patch-limit", new[] { ResourceMutationToolCatalog.Patch });
                var generation = resources.Capture(scope).Generation;
                JObject captured = null;
                RunWorkspaceFileScript(paths, workspace, journal, resources, files, chat, profile, request => {
                    captured = captured ?? request;
                    return NativeCall(ResourceMutationToolCatalog.Patch, new JObject {
                        ["targets"] = PatchTargets(PatchSection("a.txt", EditSet(Edit("old-a", "bad"))),
                            PatchSection("b.txt", EditSet(Edit("untouched", "bad")))) });
                }, strict);
                AssertTrue(captured != null, "capture the actual request containing the exposed Workspace tool");
                JObject arguments;
                if (strict)
                {
                    var schema = (JContainer)captured["response_format"]["json_schema"]["schema"];
                    arguments = (JObject)schema.DescendantsAndSelf().OfType<JObject>().Single(option =>
                        (string)option.SelectToken("properties.name.const") == ResourceMutationToolCatalog.Patch)
                        .SelectToken("properties.arguments");
                }
                else
                {
                    var runtime = captured["messages"].Select(item => (string)item["content"])
                        .Single(item => item.StartsWith(RuntimeContextPrompt.Header, StringComparison.Ordinal));
                    const string start = "### core.patch\n```json\n";
                    var marker = runtime.IndexOf(start, StringComparison.Ordinal);
                    AssertTrue(marker >= 0, "core.patch is actually callable in the JSON-object request");
                    var begin = marker + start.Length;
                    arguments = JObject.Parse(runtime.Substring(begin, runtime.IndexOf("\n```", begin, StringComparison.Ordinal) - begin));
                }
                AssertEqual(1, (int)arguments.SelectToken("properties.targets.maxItems"), "wire capacity equals native Workspace capacity");
                AssertEqual(100, (int)arguments.SelectToken("properties.targets.items.properties.edits.maxItems"),
                    "the per-target edit capacity stays unchanged");
                AssertTrue(!chats.Load(chat.Id).Messages.Any(item => item.AcceptedCallOrigin != null && item.ToolName == ResourceMutationToolCatalog.Patch),
                    "a two-target legacy model reply never reaches tool preparation");
                AssertEqual(generation, resources.Capture(scope).Generation, "oversized model reply creates no publication");
                AssertEqual("old-a", File.ReadAllText(a), "oversized call does not write the first file");
                AssertEqual("untouched", File.ReadAllText(b), "oversized call does not write the second file");
                var former = ResourceMutationToolCatalog.GetTools().Single(entry => entry.Id == ResourceMutationToolCatalog.Patch);
                var formerRevision = ToolPackSnapshot.RegistrationRevision(new ToolDescriptor(former.Id, former.Description,
                    former.ArgumentSchemaJson, former.Exposure, former.ContractVersion), former.Policy, former.Binding);
                var current = chat.LastContextReceipt.Arsenal.Tools.Single(entry => entry.Id == former.Id);
                AssertTrue(current.Revision != formerRevision, "an approval for the wider schema has a different registration");
            });
        }

        private sealed class CountingContextStore : IConversationContextStore
        {
            private readonly IConversationContextStore _inner;
            internal int Restores;
            internal Action BeforeRestore;
            internal CountingContextStore(IConversationContextStore inner) { _inner = inner; }
            public ContextWorkingSet RestoreWorkingSet(ChatSession session, IReadOnlyList<ChatMessage> active, int workingBudget, CancellationToken token)
            {
                AssertTrue(token.CanBeCanceled, "Stop reaches context restoration");
                Restores++;
                BeforeRestore?.Invoke();
                return _inner.RestoreWorkingSet(session, active, workingBudget, token);
            }
        }

        private static void WorkspaceStopDuringContext()
        {
            WithTempPaths(paths => {
                var store = new WorkspaceStore(paths);
                var workspace = store.Open(Path.Combine(paths.Root, "stop-context"));
                var resources = new ResourceJournal(paths);
                var files = new WorkspaceFileService(paths, resources, resources, resources);
                var journal = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                var actor = store.CreateSession(journal, workspace, "Stop");
                using (var stop = new CancellationTokenSource())
                {
                    var context = new CountingContextStore(journal) { BeforeRestore = stop.Cancel };
                    var calls = 0;
                    var run = RunWorkspaceFileScript(paths, workspace, journal, resources, files, actor,
                        CallableToolProfile.Explicit("stop", new[] { "core.read" }),
                        request => { calls++; throw new InvalidOperationException("HTTP after Stop"); },
                        contextStore: context, stop: stop.Token);
                    AssertEqual(1, context.Restores, "Stop occurred inside preparation");
                    AssertEqual(0, calls, "no provider request after Stop");
                    AssertEqual(RunLifecycle.Cancelled, run.Summary.Lifecycle, "Stop during restore");
                }
            });
        }

        private static void WorkspaceInspectUncertainWrites()
        {
            foreach (var scenario in new[] { "patch", "replace", "missing", "truncated" })
            WithTempPaths(paths => {
                var missing = scenario == "missing";
                var manual = missing || scenario == "truncated";
                var tool = scenario == "patch" ? ResourceMutationToolCatalog.Patch : ResourceMutationToolCatalog.Replace;
                var diagnostics = new List<LlmRequestDiagnosticUpdate>();
                var store = new WorkspaceStore(paths);
                var workspace = store.Open(Path.Combine(paths.Root, "inspection"));
                var resources = new ResourceJournal(paths);
                var files = new WorkspaceFileService(paths, resources, resources, resources);
                var journal = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                IConversationStore chats = journal;
                var actor = store.CreateSession(chats, workspace, "Inspect");
                var context = new CountingContextStore(journal);
                var path = Path.Combine(workspace.RootPath, "a.txt");
                File.WriteAllText(path, "old");
                var writes = 0;
                files.FaultPoint = stage => {
                    if (stage != "after-dispatch") return;
                    writes++;
                    if (missing) File.Delete(path);
                    if (scenario == "truncated") File.WriteAllText(path, new string('x', 300000));
                    throw new IOException("lost read-back");
                };
                var edit = tool == ResourceMutationToolCatalog.Patch
                    ? PatchArguments("a.txt", EditSet(Edit("old", "new")))
                    : new JObject { ["target"] = "a.txt", ["query"] = "old", ["replacement"] = "new" };
                var profile = CallableToolProfile.Explicit("inspect", new[] { "core.read", tool });
                var requests = 0;
                var run = RunWorkspaceFileScript(paths, workspace, journal, resources, files, actor, profile, request => {
                    requests++;
                    if (requests == 1) return NativeCall("core.read", new JObject { ["target"] = "a.txt" });
                    if (requests == 2) return NativeCall(tool, edit);
                    var uncertain = chats.Load(actor.Id).Messages.Single(item => item.ToolName == tool &&
                        item.ExecutionProgress?.Outcome == ToolExecutionOutcome.Unknown);
                    var prompt = request["messages"].ToString();
                    if (manual)
                        AssertContains(prompt, "manual verification", "incomplete inspection has a concrete exit");
                    else
                    {
                        AssertContains(prompt, "current_state_observed", "the owner inspected the exact write");
                        AssertTrue(uncertain.ResourceEvidence.Any(uncertain.ExecutionProgress.Recovery.MatchesInspection),
                            "the receipt pins the observed file");
                        AssertTrue(request["messages"].Any(message => {
                            var content = (string)message["content"];
                            return content != null && content.Contains("\"type\":\"resource_observation\"") &&
                                (string)JObject.Parse(content)["text"] == "new";
                        }), "the next request receives the current file body");
                    }
                    return ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                        "Report the uncertain write.", manual ? "Verify a.txt manually." : "Current contents observed. The original write remains uncertain.",
                        results: new[] { new ConversationResultClaim("The edit remains uncertain.",
                            new[] { uncertain.EvidenceReference.Alias }, ConversationAssessment.Unverified) },
                        outcome: ConversationOutcome.UnableToComplete);
                }, tool == ResourceMutationToolCatalog.Patch, diagnostics.Add, context);
                AssertEqual(requests, context.Restores, "one bounded restore per ordinary request");
                var afterWrite = diagnostics.First(update => update.ContextPreparation?.PreviousWork?.LastMutation == tool);
                var dto = RNAssistant.Office.Contracts.ModelRequestDiagnosticsDto.From(afterWrite);
                AssertTrue(dto.ChatId == actor.Id && !string.IsNullOrEmpty(dto.StepId) && dto.StepAttempt == 1,
                    "diagnostics belong to the exact model attempt");
                AssertEqual("Unknown", dto.ContextPreparation.LastEffect, "diagnostics preserve unknown verification");
                AssertEqual(1, dto.ContextPreparation.ToolCount.Value, "one tool before this request");
                AssertEqual(RunLifecycle.Completed, run.Summary.Lifecycle, tool + " " + run.Summary.Reason + " " + run.Summary.AssistantMessage);
                AssertEqual(3, requests, "read, write and finish without a model-directed inspection");
                AssertEqual(1, writes, "one physical write");
                if (missing) AssertTrue(!File.Exists(path), "inspection does not recreate the missing file");
                else if (!manual) AssertEqual("new", File.ReadAllText(path), "actual content survived");
                AssertEqual(0, resources.Unresolved().Count, "the file owner inspected the pending attempt");
                AssertEqual(ExecutionHealth.Unknown, run.Summary.ExecutionHealth, "inspection preserves uncertainty");
                journal.Rebuild();
                var restored = chats.Load(actor.Id);
                var tracker = new AgentProgressTracker();
                tracker.Restore(WorkspaceConversationService.RestoreAcceptedHistory(restored, new ChatBlobStore(paths), true));
                AssertEqual(manual, tracker.InspectionRequired, "only the matching fresh observation satisfies inspection");
                AssertEqual(manual, tracker.RequiresManualInspection, "incomplete inspection requires manual verification after rebuild");
                AssertEqual(1, restored.Messages.Count(item => item.ToolName == tool &&
                    item.ExecutionProgress?.Outcome == ToolExecutionOutcome.Unknown), "the original terminal stays unknown");
            });
        }

        private static void WorkspaceContinueAfterBlockedInspection()
        {
            WithTempPaths(paths => {
                var store = new WorkspaceStore(paths);
                var workspace = store.Open(Path.Combine(paths.Root, "blocked-inspection"));
                var resources = new ResourceJournal(paths);
                var files = new WorkspaceFileService(paths, resources, resources, resources);
                var journal = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                IConversationStore chats = journal;
                var actor = store.CreateSession(chats, workspace, "Independent work");
                var path = Path.Combine(workspace.RootPath, "a.txt");
                File.WriteAllText(path, "old\nprivate-before-image");
                File.WriteAllText(Path.Combine(workspace.RootPath, "b.txt"), "independent-file-body");
                var writes = 0;
                files.FaultPoint = stage => {
                    if (stage != "after-dispatch") return;
                    writes++;
                    FailNextInspectionPublication(resources);
                    throw new IOException("lost read-back");
                };
                var profile = CallableToolProfile.Explicit("inspect", new[] { "core.read", "core.patch" });
                var patch = NativeCall("core.patch", PatchArguments("a.txt", EditSet(Edit("old", "new"))));
                var requests = 0;
                var run = RunWorkspaceFileScript(paths, workspace, journal, resources, files, actor, profile, request => {
                    var prompt = request["messages"].ToString();
                    switch (++requests)
                    {
                        case 1: return NativeCall("core.read", new JObject { ["target"] = "a.txt" });
                        case 2:
                            AssertContains(prompt, "private-before-image", "the original source was delivered");
                            return patch;
                        case 3:
                            AssertTrue(!prompt.Contains("private-before-image"), "blocked source is no longer current");
                            return NativeCall("core.read", new JObject { ["target"] = "b.txt" });
                        case 4:
                            AssertContains(prompt, "independent-file-body", "independent work can continue");
                            return patch;
                    }
                    var terminals = chats.Load(actor.Id).Messages.Where(item => item.EvidenceReference != null && item.Activity != null);
                    var uncertain = terminals.Single(item => item.ExecutionProgress?.Outcome == ToolExecutionOutcome.Unknown);
                    var independent = terminals.Last(item => item.Activity.ToolId == "core.read");
                    if (requests == 6) AssertContains(prompt, "inspection_required", "independent work cannot verify the write");
                    if (requests == 7) AssertContains(prompt, "contradictory_assessment", "partial finish must also describe the write honestly");
                    return ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction, "Report both files.",
                        requests < 7 ? "Updated A." : "Verify A manually. B was read.",
                        results: new[] {
                            new ConversationResultClaim("Update A", new[] { uncertain.EvidenceReference.Alias },
                                requests < 7 ? ConversationAssessment.Satisfied : ConversationAssessment.Unverified),
                            new ConversationResultClaim("Read B", new[] { independent.EvidenceReference.Alias },
                                requests == 6 ? ConversationAssessment.Unverified : ConversationAssessment.Satisfied)
                        }, outcome: requests == 5 ? ConversationOutcome.Completed : ConversationOutcome.Partial);
                });
                AssertEqual(7, requests, "only the honest partial finish is accepted");
                AssertEqual(RunLifecycle.Completed, run.Summary.Lifecycle, "independent work can finish");
                AssertEqual(ExecutionHealth.Unknown, run.Summary.ExecutionHealth, "the patch remains uncertain");
                AssertEqual(1, writes, "no replay");
                AssertEqual("new\nprivate-before-image", File.ReadAllText(path), "one physical edit");
                journal.Rebuild();
                var reopened = new WorkspaceFileService(paths);
                var pending = resources.Unresolved().Single();
                AssertEqual("inspection_changed", RuntimeThrows<WorkspaceFileException>(() =>
                    reopened.InspectModelText(workspace, "a.txt", 16384, CancellationToken.None, "unrelated-attempt")).Code,
                    "an unrelated attempt cannot resolve a pending write");
                AssertEqual(pending.AttemptId, resources.Unresolved().Single().AttemptId, "the same attempt remains pending");
                AssertEqual("unresolved_previous_effect", RuntimeThrows<WorkspaceFileException>(() =>
                    reopened.ReadText(workspace, "a.txt")).Code, "pending file remains blocked after reopen");
                AssertEqual("independent-file-body", reopened.ReadText(workspace, "b.txt").Text, "independent file remains available");
            });
        }

        private static void WorkspacePatchAcrossExcerpts()
        {
            WithTempPaths(paths => {
                var store = new WorkspaceStore(paths);
                var workspace = store.Open(Path.Combine(paths.Root, "patch-windows"));
                var resources = new ResourceJournal(paths);
                var files = new WorkspaceFileService(paths, resources, resources, resources);
                var journal = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                var actor = store.CreateSession(journal, workspace, "Patch excerpts");
                var path = Path.Combine(workspace.RootPath, "large.txt");
                var prefix = string.Concat(Enumerable.Repeat("padding\n", WorkspaceFileService.MaximumTextBytes / 8)) +
                    new string('x', 8191) + "🙂 "; // The pair straddles a byte-offset conversion block.
                var gap = new string('я', 160) + "🙂 ";
                File.WriteAllText(path, prefix + "first" + gap + "last");
                var writes = 0;
                files.FaultPoint = stage => { if (stage == "after-dispatch") writes++; };
                string ReadWindow(int start) => NativeCall("core.read", new JObject {
                    ["target"] = "large.txt", ["startChar"] = start, ["charCount"] = 128 });
                var script = new Queue<string>(new[] {
                    ReadWindow(prefix.Length - 3), ReadWindow(prefix.Length + "first".Length + gap.Length - 3),
                    NativeCall("core.patch", PatchArguments("large.txt", EditSet(Edit("last", "конец"), Edit("first", "начало"))))
                });
                var profile = CallableToolProfile.Explicit("windows", new[] { "core.read", "core.patch" });
                var run = RunWorkspaceFileScript(paths, workspace, journal, resources, files, actor, profile, request =>
                    script.Count > 0 ? script.Dequeue() : ScriptedVerifiedFinish(((IConversationStore)journal).Load(actor.Id),
                        "Both excerpts edited.", "Done.", "Verified both edits.", "core.patch"), reopenForApproval: true);
                AssertEqual(RunLifecycle.Completed, run.Summary.Lifecycle, "approval restores both excerpts");
                AssertEqual(1, writes, "both edits share one physical write");
                AssertTrue(File.ReadAllText(path) == prefix + "начало" + gap + "конец", "UTF-8 offsets preserve the gap");
            });
        }

        private static void WorkspacePatchAndReplaceReceipts(bool strict)
        {
            WithTempPaths(paths => {
                var store = new WorkspaceStore(paths);
                var workspace = store.Open(Path.Combine(paths.Root, "patch-receipts"));
                var resources = new ResourceJournal(paths);
                var files = new WorkspaceFileService(paths, resources, resources, resources);
                var journal = new ConversationJournal(paths, "workspace:" + workspace.WorkspaceId);
                IConversationStore chats = journal;
                var actor = store.CreateSession(chats, workspace, "File edits");
                var path = Path.Combine(workspace.RootPath, "a.txt");
                File.WriteAllText(path, "old-a\nold-b");
                const string patch = ResourceMutationToolCatalog.Patch;
                const string replace = ResourceMutationToolCatalog.Replace;
                var diagnostics = new List<LlmRequestDiagnosticUpdate>();
                var profile = CallableToolProfile.Explicit("file-edits", new[] { "core.read", patch, replace });
                var script = new Queue<string>(new[] {
                    NativeCall("core.read", new JObject { ["target"] = "a.txt" }),
                    NativeCall(patch, PatchArguments("a.txt", EditSet(Edit("old-a", "new-a"), Edit("old-b", "new-b")))),
                    NativeCall(replace, new JObject { ["target"] = "a.txt", ["query"] = "new-b", ["replacement"] = "replaced-b" })
                });
                var requests = 0;
                var run = RunWorkspaceFileScript(paths, workspace, journal, resources, files, actor, profile, request => {
                    requests++;
                    if (requests == 3) AssertEqual("new-a\nnew-b", File.ReadAllText(path), "both edits were written before replacement");
                    return script.Count > 0 ? script.Dequeue() : ScriptedVerifiedFinish(chats.Load(actor.Id),
                        "Report both file edits.", "Updated both lines.", "Verified patch and replacement.", patch, replace);
                }, strict, diagnostics.Add);
                foreach (var tool in new[] { patch, replace })
                {
                    var timing = diagnostics.First(update => update.ContextPreparation?.PreviousWork?.LastMutation == tool)
                        .ContextPreparation.PreviousWork;
                    AssertTrue(timing.ReadBackMs >= 0 && timing.ReadBackMs <= timing.ToolMs, tool + " measures actual read-back inside execution");
                }
                AssertEqual(RunLifecycle.Completed, run.Summary.Lifecycle, "both operations complete");
                AssertEqual("new-a\nreplaced-b", File.ReadAllText(path), "patch and replace reached the file owner");
                AssertEqual(4, requests, "read, patch, replace, finish need no recovery turn");
                journal.Rebuild();
                var restored = chats.Load(actor.Id);
                foreach (var tool in new[] { patch, replace })
                {
                    var terminal = restored.Messages.Single(item => item.ToolName == tool &&
                        item.Activity == null && item.AcceptedCallOrigin == null && item.ExecutionProgress != null);
                    var receipt = journal.LinkedResourceOutcome(restored.Id, terminal.RunId, terminal.ToolCallId);
                    AssertTrue(receipt != null && receipt.CommitId == terminal.AuthorityCommitId,
                        tool + " keeps its exact source publication linked to the accepted call after rebuild");
                    AssertEqual(tool == patch ? (int?)0 : null, receipt.Fact.Call.Origin.TargetOrdinal,
                        "only patch carries a target ordinal");
                }
            });
        }

        private sealed class DiscoveryFixtureRead : IReadOnlyToolHandler
        {
            private readonly Action _execute;
            internal DiscoveryFixtureRead(Action execute) { _execute = execute; }
            public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested(); _execute();
                return Task.FromResult(new ToolHandlerResult(ToolResult.Ok("Read complete.", "{\"complete\":true}"), ToolEffectEvidence.None));
            }
        }
    }
}
