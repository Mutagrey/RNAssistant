using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Agent;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;
using RNAssistant.Runtime;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        // Fixture pixels test the real CAS/provider/Workspace/wire path, not native
        // WebView2 capture or privacy qualification (which remains unavailable).
        private sealed class HarnessBrowserMediaSource : HarnessBrowserReadSource, IBrowserMediaSource, IBrowserActionSource, IBrowserInspectionSource
        {
            internal static readonly byte[] Pixels = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a6XkAAAAASUVORK5CYII=");
            internal bool Current = true, Privacy = true;
            internal int Actions;
            internal ResourceDescriptor Download;
            internal Func<BrowserCompletedDownload, ResourceDescriptor> PublishDownload;
            public Task<BrowserMediaCapture> ReadMediaAsync(BrowserPageHandle target, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(new BrowserMediaCapture { CaptureRevision = "fixture-capture", Page = target, Png = Pixels, CapturedUtc = DateTime.UtcNow,
                    Title = "Viewport fixture", SourceAddress = "/", Width = 1, Height = 1, ViewportRevision = 1,
                    ControlRevision = 1, CssWidth = 1, CssHeight = 1, DeviceScale = 1, Zoom = 1, PrivacyVerified = Privacy });
            }
            public bool IsCaptureCurrent(BrowserMediaCapture capture) { return Current && capture.Page.Matches(Target); }
            public async Task<BrowserInspection> InspectAsync(BrowserPageHandle target, string region, bool includeImage, CancellationToken token)
            {
                return new BrowserInspection { Observation = await ReadAsync(target, token),
                    Info = new BrowserReadInfo { Region = region ?? "Viewport", SemanticInputAvailable = true,
                        Download = Download == null ? null : new BrowserDownloadInfo { State = BrowserDownloadState.Completed, FileName = Download.Title } },
                    Download = Download,
                    Media = includeImage ? await ReadMediaAsync(target, token) : null };
            }
            public Task<bool> MatchConditionAsync(BrowserPageHandle target, string region, BrowserCondition condition, CancellationToken token)
            { return Task.FromResult(false); }
            public Task PrepareAsync(BrowserPageHandle target, string revision, string id, BrowserActionRequest request, CancellationToken token)
            {
                AssertEqual("fixture-capture", revision, "native coordinates pin the delivered viewport revision");
                PublishDownload = request.PublishDownload;
                return Task.CompletedTask;
            }
            public async Task<BrowserActionResult> ActAsync(BrowserPageHandle target, string id, Action dispatch, CancellationToken token, bool navigation = false)
            {
                dispatch();
                Actions++;
                return new BrowserActionResult { Effect = BrowserActionEffect.ObservedAfterInput, Code = "postcondition_not_met",
                    Inspection = await InspectAsync(target, null, true, token) };
            }
            public void PresentResult(BrowserPageHandle target, string id, BrowserActionEffect effect) { }
            public void BlockActions(BrowserPageHandle target) { }
        }

        private static void BrowserWorkspaceMediaWire()
        {
            foreach (var vision in new[] { true, false }) WithTempPaths(paths =>
            {
                var conversations = (IConversationStore)new ConversationJournalRouter(paths, (host, key) => "workspace:" + key);
                var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
                var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
                using (var listener = new HttpListener())
                {
                    listener.Prefixes.Add("http://127.0.0.1:" + port + "/"); listener.Start();
                    var requests = new List<JObject>(); string chatId = null;
                    var server = Task.Run(async () => {
                        try {
                            for (var i = 0; i < (vision ? 5 : 3); i++) {
                                var context = await listener.GetContextAsync().ConfigureAwait(false);
                                using (var reader = new StreamReader(context.Request.InputStream))
                                    requests.Add(JObject.Parse(await reader.ReadToEndAsync().ConfigureAwait(false)));
                                var content = i == 0 ? new ConversationResponse(ConversationResponse.ExecuteAction,
                                    "Inspect the local page viewport.", null, calls: new[] { new ConversationToolCall {
                                        Name = "core.read", Arguments = new JObject { ["type"] = "browser",
                                            ["target"] = ExternalBrowserResourceProvider.Target, ["representation"] = vision ? "inspect" : "media" } } }).ToJson()
                                    : i == 1 && vision ? new ConversationResponse(ConversationResponse.ExecuteAction,
                                        "Click the observed point once.", null, calls: new[] { new ConversationToolCall {
                                            Name = "browser.click", Arguments = new JObject { ["target"] = ExternalBrowserResourceProvider.Target,
                                                ["point"] = new JObject { ["x"] = 0, ["y"] = 0 },
                                                ["expect"] = new JObject { ["kind"] = "text", ["value"] = "Missing state" } } } }).ToJson()
                                    : i == 2 && vision ? ModelProtocolWire.WriteAcceptedDecision("reflection",
                                        "Reassess the current page after the unmet condition.", "", "Use the latest image to report the observed state.")
                                    : i == 3 && vision ? ScriptedVerifiedFinish(conversations.Load(chatId),
                                        "Report the inspected viewport.", "Viewport inspected.", "Read the viewport.", "core.read")
                                    : ModelProtocolWire.WriteAcceptedDecision(ConversationResponse.FinishAction,
                                        "Report the request status.", vision ? "Hello again." : "Viewport media unavailable.",
                                        results: i == 1 ? new[] { new ConversationResultClaim("Inspect the viewport", new[] { "E1" }, ConversationAssessment.NotSatisfied) } : new ConversationResultClaim[0],
                                        outcome: i == 1 ? ConversationOutcome.UnableToComplete : ConversationOutcome.Completed);
                                await SteeringReply(context, content).ConfigureAwait(false);
                            }
                        } catch (HttpListenerException) { } catch (ObjectDisposedException) { }
                    });
                    try {
                        var workspace = new WorkspaceStore(paths).Open(Path.Combine(paths.Root, "plugin-source"));
                        var source = new HarnessBrowserMediaSource();
                        var browser = new BrowserCapabilityService(() => source);
                        var settings = new AppSettings { BaseUrl = "http://127.0.0.1:" + port, Model = "fixture-model",
                            StreamResponses = false, AutoCompressContext = false, SmartChatTitles = false,
                            AgentResponseMode = AgentResponseModes.JsonObject, AutoConfirmToolActions = true,
                            MaxConsecutiveReflections = 1,
                            ModelImageSupportOverrides = new Dictionary<string, bool?> { ["fixture-model"] = vision } };
                        var profile = CallableToolProfile.Explicit("browser-media-fixture",
                            CallableToolProfile.CoreIds.Concat(new[] { ExternalBrowserToolHandler.Click }));
                        using (var service = new WorkspaceConversationService(paths, isPluginSourceWorkspace: _ => true,
                            toolProfile: profile, browserCapabilities: browser)) {
                            chatId = service.CreateSession(workspace, "Browser media").Id;
                            source.Target = new BrowserPageHandle(chatId, "native-fixture", 1, browserTabId: "fixture-tab",
                                ownerScope: new BrowserOwnerScope { Kind = BrowserOwnerKind.Workspace, ScopeId = workspace.WorkspaceId, ChatId = chatId });
                            var run = service.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest { SessionId = chatId,
                                Message = "Inspect the Browser viewport." }, settings, () => "", cancellationToken: new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token).GetAwaiter().GetResult();
                            AssertEqual(RunLifecycle.Completed, run.Summary.Lifecycle, "standalone plugin-source Browser run completes");
                        }
                        using (var restarted = new WorkspaceConversationService(paths, isPluginSourceWorkspace: _ => true,
                            browserCapabilities: browser)) {
                            restarted.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest { SessionId = chatId,
                                Message = "Hello again" }, settings, () => "", cancellationToken: new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token).GetAwaiter().GetResult();
                        }
                        AssertTrue(server.Wait(5000), "real model requests drained");
                        var second = requests[1].ToString();
                        AssertEqual(vision, second.Contains("data:image/png;base64," + Convert.ToBase64String(HarnessBrowserMediaSource.Pixels)),
                            "actual next model wire receives exact CAS pixels only for a vision model");
                        if (vision) AssertTrue(second.Contains("Browser observation: ") && second.Contains("delivered image"),
                            "wire exposes the semantic retained observation target and image coordinate space");
                        AssertTrue(!requests[0].ToString().Contains("data:image/") && !requests.Last().ToString().Contains("data:image/"),
                            "pixels are absent before explicit read and after restart");
                        if (vision)
                        {
                            var clicked = requests[2]["messages"].FirstOrDefault(item => item["content"]?.Type == JTokenType.String &&
                                ((string)item["content"]).Contains("\"name\":\"browser.click\""));
                            AssertEqual(1, source.Actions, "one qualified action consumes the delivered inspect image: " + (string)clicked?["content"]);
                            AssertTrue(requests[2].ToString().Contains("postcondition_not_met"), "postcondition failure survives delivery");
                            AssertEqual(1, requests[2].SelectTokens("$..image_url.url").Count(), "after-action pixels are sent exactly once");
                            AssertEqual(1, requests[3].SelectTokens("$..image_url.url").Count(),
                                "reflection rehydrates only the latest still-current Browser image");
                        }
                        if (!vision) AssertTrue(requests[1]["messages"].Any(item => item["content"]?.Type == JTokenType.String &&
                            ((string)item["content"]).Contains("\"loaded\":false")) && second.Contains("resource_media_unavailable") && !second.Contains("data:image/"),
                            "non-vision media returns explicit unavailable instead of loaded success");
                        var saved = conversations.Load(chatId);
                        var read = saved.Messages.Single(message => message.Activity?.ToolId == "core.read").Activity;
                        AssertEqual(vision, read.ResultSummary?.HydratedForNextModelStep == true,
                            "replayed activity reports only media prepared for the configured model");
                        AssertEqual(vision, saved.Messages.Where(message => message.Role == "assistant").Any(message =>
                            message.ResourceEvidence.Any(evidence => evidence.View == "media")), "only the response to delivered image pixels receives media evidence");
                        AssertTrue(!saved.Messages.Last(message => message.Role == "assistant").ResourceEvidence.Any(evidence => evidence.View == "media"),
                            "released images do not grant evidence in the next run");
                        AssertTrue(saved.Messages.Where(message => (message.Content ?? "").StartsWith(ResourceMediaMessages.Prefix))
                            .All(message => message.ExcludeFromModelContext && message.Attachments.Count == 0),
                            "one-shot hydration is released durably without deleting CAS observations");
                    } finally { listener.Stop(); server.GetAwaiter().GetResult(); }
                }
            });
        }

        private static void BrowserWorkspaceUpload()
        {
            WithTempPaths(paths => {
                var session = new ChatSession { Host = "Workspace", WorkspaceId = "fixture-workspace" };
                var upload = JournalUpload(paths, session, "sample.txt", "original bytes");
                var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { upload } };
                LinkJournalUpload(paths, session, message);
                var source = new HarnessBrowserActionSource { Target = new BrowserPageHandle(session.Id, "page", 1) };
                var resources = new ResourceJournal(paths);
                var contribution = new BrowserCapabilityService(() => source).ForOwner(ExternalBrowserResourceProvider.Owner(session),
                    session, new AppSettings(), "run", null, resources, resources, resources, new ChatBlobStore(paths));
                var readCall = new ToolCall("read", "core.read", "{}");
                var readContext = new ToolExecutionContext(readCall, new ToolPolicySnapshot(readCall.Name, "test", ResourceReadToolHandler.Policy),
                    "run", "turn", "read-step", DateTime.UtcNow, false, 1);
                var observed = contribution.ResourceRead.ExecuteAsync(new ToolHandlerContext(readContext, new Dictionary<string, object> {
                    ["target"] = source.Target.Target, ["representation"] = "text" }), CancellationToken.None).GetAwaiter().GetResult();
                session.Messages.Add(new ChatMessage { Role = "tool", RunId = "run", ToolName = readCall.Name, ResourceEvidence = observed.ResourceEvidence.ToList() });
                var call = new ToolCall("upload", "browser.upload", "{}");
                var entry = contribution.Tools.Single(item => item.Entry.Id == call.Name);
                var execution = new ToolExecutionContext(call, new ToolPolicySnapshot(call.Name, "test", entry.Entry.Policy),
                    "run", "turn", "upload-step", DateTime.UtcNow, false, 1);
                session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ToolCallId = call.Id,
                    AcceptedCallOrigin = new AcceptedToolCallOrigin(execution.StepId, "attempt", 0), ResourceEvidence = observed.ResourceEvidence.ToList() });
                var arguments = new Dictionary<string, object> { ["target"] = source.Target.Target, ["name"] = "File",
                    ["files"] = new[] { ChatMessageAttachmentService.Target(message, upload) } };
                var handler = (ExternalBrowserToolHandler)entry.Handler;
                var prepared = handler.PrepareAsync(new ToolHandlerContext(execution, arguments), CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolResultStatus.Ok, prepared.Result.Status, "accepted Workspace attachment prepares: " + prepared.Result.Message);
                var file = source.LastRequest.UploadFiles.Single();
                AssertEqual(upload.FileName, file.Name, "the browser receives the original file name");
                AssertEqual("original bytes", System.Text.Encoding.UTF8.GetString(file.Bytes), "the browser receives the verified original bytes");
                Func<ToolHandlerResult> execute = () => handler.ExecuteAsync(new ToolHandlerContext(execution, arguments, prepared.PreparedStateJson),
                    CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolResultStatus.Ok, execute().Result.Status, "exact Workspace attachment passes the dispatch guard");
                session.Messages.Remove(message);
                AssertEqual(ToolResultStatus.Error, execute().Result.Status, "a removed message binding refuses dispatch");
                var replacement = JournalUpload(paths, session, upload.FileName, "replacement");
                replacement.CreatedUtc = upload.CreatedUtc;
                LinkJournalUpload(paths, session, new ChatMessage { Role = "user", CreatedUtc = message.CreatedUtc,
                    Attachments = new List<ChatAttachment> { replacement } });
                AssertEqual(ToolResultStatus.Error, execute().Result.Status, "the same display target cannot substitute another exact file");
                AssertEqual(1, source.Dispatches, "only the current attachment reached the renderer");
            });
        }

        private static void BrowserMediaProvenance()
        {
            WithTempPaths(paths => {
                var session = new ChatSession { Host = "Workspace", WorkspaceId = "fixture-workspace" };
                var owner = new BrowserOwnerScope { Kind = BrowserOwnerKind.Workspace, ScopeId = session.WorkspaceId, ChatId = session.Id };
                var source = new HarnessBrowserMediaSource { Target = new BrowserPageHandle(session.Id, "fixture-page", 1,
                    browserTabId: "fixture-tab", ownerScope: owner) };
                IReadOnlyList<ChatAttachment> attachments = null;
                var resources = new ResourceJournal(paths);
                var payloads = new ChatBlobStore(paths);
                Func<string, ToolHandlerResult> read = target => {
                    var contribution = new BrowserCapabilityService(() => source).ForOwner(owner, session, new AppSettings(),
                        "run", (_, media) => attachments = media, resources, resources, resources, payloads);
                    var call = new ToolCall(Guid.NewGuid().ToString("N"), "core.read", "{}");
                    var context = new ToolExecutionContext(call, new ToolPolicySnapshot(call.Name, "test", ResourceReadToolHandler.Policy),
                        "run", "turn", "step", DateTime.UtcNow, false, 1);
                    return contribution.ResourceRead.ExecuteAsync(new ToolHandlerContext(context, new Dictionary<string, object> {
                        ["type"] = "browser", ["target"] = target, ["representation"] = "media" }), CancellationToken.None).GetAwaiter().GetResult();
                };
                source.Privacy = false;
                AssertTrue(read(source.Target.Target).Result.DataJson.Contains("browser_capture_invalid"), "unverified privacy refuses media");
                source.Privacy = true; source.Current = false;
                AssertTrue(read(source.Target.Target).Result.DataJson.Contains("browser_document_stale"), "changed viewport refuses media");
                source.Current = true;
                var captured = read(source.Target.Target);
                AssertEqual(ToolResultStatus.Ok, captured.Result.Status, "qualified fixture capture retained");
                var gateway = new ResourceGatewayService(null, null, null,
                    authority: new ResourceAuthorityService(resources, resources, resources, payloads), externalBrowser: () => source);
                var action = new ExternalBrowserToolHandler(session, () => source, null, gateway);
                Func<string, IReadOnlyList<ResourceEvidence>, object, ToolPreparationResult> prepare = (run, evidence, expect) => {
                    var call = new ToolCall(Guid.NewGuid().ToString("N"), "browser.click", "{}");
                    session.Messages.Add(new ChatMessage { Role = "assistant", RunId = run, ToolCallId = call.Id,
                        AcceptedCallOrigin = new AcceptedToolCallOrigin("point", "attempt", 0), ResourceEvidence = evidence.ToList() });
                    var execution = new ToolExecutionContext(call, new ToolPolicySnapshot(call.Name, "test", ResourceReadToolHandler.Policy), run, "turn", "point", DateTime.UtcNow, false, 1);
                    return action.PrepareAsync(new ToolHandlerContext(execution, new Dictionary<string, object> { ["target"] = source.Target.Target,
                        ["point"] = new { x = 0, y = 0 }, ["expect"] = expect }), CancellationToken.None).GetAwaiter().GetResult();
                };
                session.Messages.Add(new ChatMessage { Role = "tool", ToolName = "core.read", RunId = "run", ResourceEvidence = captured.ResourceEvidence.ToList() });
                var pointPreparation = prepare("run", captured.ResourceEvidence, new { kind = "download" });
                AssertEqual(ToolResultStatus.Ok, pointPreparation.Result.Status, "delivered media from this run admits coordinate preparation: " + pointPreparation.Result.Message);
                AssertTrue(source.PublishDownload != null, "download preparation pins the existing conversation publisher");
                AssertTrue(prepare("foreign-run", captured.ResourceEvidence, new { kind = "download" }).Result.Status != ToolResultStatus.Ok, "foreign run pixels never admit coordinates");
                AssertTrue(prepare("run", new ResourceEvidence[0], new { kind = "download" }).Result.Status != ToolResultStatus.Ok, "omitted pixels never admit coordinates");
                var savedTarget = (string)JObject.Parse(captured.Result.DataJson)["snapshotTarget"];
                AssertTrue(!read(savedTarget).ResourceEvidence.SelectMany(item => item.Dependencies).Any(item => item.Kind == "immutable-snapshot"),
                    "retained media reads never reissue a live coordinate grant");
                var completed = new BrowserCompletedDownload { Id = Guid.NewGuid().ToString("N"), CompletedUtc = DateTime.UtcNow,
                    FileName = "fixture.txt", Bytes = System.Text.Encoding.UTF8.GetBytes("completed download") };
                var live = new ResourceRef(ResourceUri.Create("browser", session.Id, source.Target.SessionId), null);
                source.Download = source.PublishDownload(completed);
                var inspection = gateway.ReadBrowser(session, live, ResourceRepresentations.Inspect, null,
                    new BrowserCondition { Kind = BrowserConditionKind.Text, Value = "unseen", TimeoutMs = 0 }, false, CancellationToken.None);
                AssertTrue(inspection.Result.Browser.TimedOut == true && inspection.Result.Browser.ConditionMatched == false &&
                    inspection.Result.Text != null, "a Browser wait deadline returns a fresh observation");
                AssertEqual(source.Download.SnapshotTarget, inspection.Result.Browser.Download.Target, "inspection reports the published target");
                source.Target = null; attachments = null;
                var late = new BrowserCompletedDownload { Id = Guid.NewGuid().ToString("N"), CompletedUtc = completed.CompletedUtc.AddTicks(1),
                    FileName = "late.txt", Bytes = System.Text.Encoding.UTF8.GetBytes("completed as the tab closed") };
                var published = source.PublishDownload(late);
                var download = gateway.ResolveIntentTarget(session, published.SnapshotTarget).Descriptor.Reference;
                var raw = gateway.Read(session, new ResourceReadRequest { Reference = download, Representation = ResourceRepresentations.Raw });
                AssertTrue(payloads.ReadBytes(raw.Result.Binary.Payload.ToBlobReference()).SequenceEqual(late.Bytes),
                    "a native completion already bound to this chat publishes without a live page or a subsequent read");
                AssertEqual(download.Uri, source.PublishDownload(late).Reference.Uri, "repeating the same publication keeps the exact resource");
                AssertEqual(ToolResultStatus.Ok, read(savedTarget).Result.Status, "historical pixels remain readable after native close and provider recreation");
                AssertTrue(new AttachmentStore(paths).ReadBytes(attachments.Single()).SequenceEqual(HarnessBrowserMediaSource.Pixels),
                    "retained observation rehydrates exact CAS bytes");
            });
        }
    }
}
