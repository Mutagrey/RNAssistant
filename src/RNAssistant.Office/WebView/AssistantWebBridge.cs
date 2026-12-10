using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Diagnostics;
using RNAssistant.Office.Services;

namespace RNAssistant.Office.WebView
{
    public sealed partial class AssistantWebBridge : IDisposable
    {
        private AssistantController _controller;
        private readonly WorkspaceApplicationService _workspaces;
        private readonly Action<string> _postMessageJson;
        private readonly BridgeRequestCancellationRegistry _cancellations;
        private readonly string _bridgeToken;
        private readonly object _hostSwitchSync = new object();
        private int _requestsInFlight;
        private bool _hostSwitchPending;
        private bool _disposed;
        private readonly TaskCompletionSource<bool> _requestsDrained =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _sourceWorkDrained =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _resourceChangesSync = new object();
        private readonly Dictionary<string, ResourceChangedMessage> _resourceChanges = new Dictionary<string, ResourceChangedMessage>();
        private readonly Timer _resourceChangesTimer;
        private bool _resourceChangesDisposed;
        public Action<string, string, bool> MailboxNavigationRequested { get; set; }
        public Func<string, Task<OfficeHostChatResponse>> OfficeHostChatRequested { get; set; }
        public Func<string, Task<OfficeHostChatResponse>> OfficeChatSelectionRequested { get; set; }
        internal Func<string> ReadClipboardText { get; set; }
        private IBrowserPageHost _externalBrowser;
        internal Task<Action> PauseBrowserRunAsync(string chatId, string pauseId)
        { return Task.Run(() => _agentCommunication.PauseForUser(chatId, pauseId)); }
        public IBrowserPageHost Browser
        {
            get { return _externalBrowser; }
            set { _externalBrowser = value; _controller.SetExternalBrowserReadSource(value as IBrowserReadSource); }
        }

        public bool HostSwitchPending
        {
            get { lock (_hostSwitchSync) return _hostSwitchPending; }
        }

        public Task RequestsDrained { get { return DrainRequestsAsync(); } }
        private async Task DrainRequestsAsync()
        {
            await _requestsDrained.Task.ConfigureAwait(false);
            await _sourceWorkDrained.Task.ConfigureAwait(false);
            await _controller.InboxWorkersDrained.ConfigureAwait(false);
        }

        public void RebindController(AssistantController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            lock (_hostSwitchSync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(AssistantWebBridge));
                if (!_hostSwitchPending || _requestsInFlight != 1)
                    throw new InvalidOperationException("Office host switch is not exclusive.");
                _controller.ModelRequestDiagnostics -= ReportModelRequestDiagnostics;
                _controller.ResourceAuthorityChanged -= ReportResourceChanged;
                _agentCommunication.Unregister("office");
                _controller.SetExternalBrowserReadSource(null);
                _controller = controller;
                ConfigureAgentCommunication();
                _controller.ModelRequestDiagnostics += ReportModelRequestDiagnostics;
                _controller.ResourceAuthorityChanged += ReportResourceChanged;
            }
            lock (_resourceChangesSync) _resourceChanges.Clear();
        }

        public AssistantWebBridge(AssistantController controller, Action<string> postMessageJson)
            : this(controller, postMessageJson, new WorkspaceApplicationService(controller.StoragePaths))
        { }

        public AssistantWebBridge(AssistantController controller, Action<string> postMessageJson,
            WorkspaceApplicationService workspaces)
        {
            _controller = controller;
            _agentCommunication = new RNAssistant.Application.Conversations.AgentCommunicationService(
                () => new RNAssistant.Core.Storage.SettingsService(_controller.StoragePaths).Load().MaxCollaborationAgents);
            ConfigureAgentCommunication();
            _workspaces = workspaces ?? throw new ArgumentNullException(nameof(workspaces));
            _postMessageJson = postMessageJson;
            _cancellations = new BridgeRequestCancellationRegistry();
            _bridgeToken = Guid.NewGuid().ToString("N");
            _resourceChangesTimer = new Timer(ignored => FlushResourceChanges(), null, Timeout.Infinite, Timeout.Infinite);
            _controller.ModelRequestDiagnostics += ReportModelRequestDiagnostics;
            _controller.ResourceAuthorityChanged += ReportResourceChanged;
        }

        private ChatDraftsResponse ReadChatDrafts()
        {
            var records = new ProtectedChatDraftStore(_controller.StoragePaths).Load();
            var attachments = new AttachmentStore(_controller.StoragePaths);
            var result = new ChatDraftsResponse { Drafts = new List<ChatDraftView>() };
            foreach (var record in records)
            {
                var view = new ChatDraftView { Draft = record, Attachments = new List<ChatDraftAttachmentView>() };
                if (record.Owner == "office" || record.Owner == "workspace")
                {
                    foreach (var id in record.ResourceDraftIds)
                    {
                        try
                        {
                            foreach (var attachment in attachments.LoadDrafts(new[] { id },
                                record.Owner == "office" ? record.ChatId : record.SessionId))
                            {
                                var projected = ChatDraftAttachmentView.From(attachment);
                                if (attachment.VisualSelectionSource != null)
                                {
                                    var annotation = HtmlVisualSelectionPolicy.ReadAnnotation(attachments.ReadBytes(attachment));
                                    if (annotation.AnnotationNumber > 0) projected.VisualAnnotation = annotation;
                                    string sourceOwner, sourceId; int sourceRevision;
                                    if (ChatResourceUri.TryParseArtifactRevision(attachment.VisualSelectionSource,
                                        out sourceOwner, out sourceId, out sourceRevision))
                                    {
                                        projected.VisualSourceArtifactId = sourceId;
                                        projected.VisualSourceRevision = sourceRevision;
                                    }
                                    else
                                    {
                                        ResourceAddress address;
                                        if (attachment.VisualSelectionSource.IsExact &&
                                            ResourceUri.TryParse(attachment.VisualSelectionSource.Uri, out address) &&
                                            address.Provider == "plugin" && address.Segments.Count == 3 &&
                                            address.Segments[1] == "release" && attachment.VisualSelectionSource.Revision == "1")
                                        {
                                            projected.VisualSourceArtifactId = address.Segments[2];
                                            projected.VisualSourceRevision = 1;
                                        }
                                    }
                                }
                                view.Attachments.Add(projected);
                            }
                        }
                        catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException)
                        { view.AttachmentError = "Часть вложений черновика недоступна; проверьте их перед отправкой."; }
                    }
                }
                result.Drafts.Add(view);
            }
            return result;
        }

        public Task<string> HandleMessageAsync(string requestJson)
        {
            try
            {
                var request = JsonConvert.DeserializeObject<BridgeRequest>(requestJson);
                if (request == null) throw new InvalidOperationException("WebView bridge request is missing.");
                return HandleMessageAsync(request);
            }
            catch (Exception ex)
            {
                RuntimeLog.Error("WebView bridge request envelope failed.", ex);
                return Task.FromResult(SerializeFailure(null, "WebView transport failed.",
                    ex.Message, "bridge_transport_failed", true));
            }
        }

        internal async Task<string> HandleMessageAsync(BridgeRequest request)
        {
            string id = null;
            CancellationTokenSource cancellationSource = null;
            AssistantController followUpController = null;
            bool registered = false;
            try
            {
                if (request == null) throw new InvalidOperationException("WebView bridge request is missing.");
                id = request.Id;
                if (request.ContractVersion != BridgeOperationCatalog.Version)
                    return SerializeFailure(id, "WebView bridge contract mismatch. Reload the panel.",
                        "The UI and host must use the same bridge contract.", "bridge_contract_mismatch", false);
                var operation = BridgeOperationCatalog.Resolve(request.Type);
                var type = operation.Id;
                if (type != BridgeOperationId.Init && !string.Equals(request.BridgeToken, _bridgeToken, StringComparison.Ordinal))
                    throw new InvalidOperationException("Invalid WebView bridge token.");
                lock (_hostSwitchSync)
                {
                    if (_disposed) throw new OperationCanceledException("Bridge is closing.");
                    if (WindowHost?.Snapshot.State.Visibility == HostWindowVisibility.ShuttingDown && type != BridgeOperationId.GetHostWindowState)
                        throw new OperationCanceledException("Window session is closing.");
                    var independentOfBinding = type == BridgeOperationId.ReportClientTiming ||
                        type == BridgeOperationId.GetHostWindowState || type == BridgeOperationId.HostWindowCommand;
                    var needsExclusiveBinding = type == BridgeOperationId.CreateOfficeHostChat ||
                        type == BridgeOperationId.ClearRuntimeData;
                    if (!independentOfBinding && (_hostSwitchPending || (needsExclusiveBinding && _requestsInFlight != 0)))
                        throw new BridgeSwitchBusyException();
                    // Keep the optional addressed read on the captured controller's lifetime.
                    if (type == BridgeOperationId.GetChatFollowUp) followUpController = _controller;
                    else if (!independentOfBinding)
                    {
                        _requestsInFlight++;
                        registered = true;
                    }
                    if (needsExclusiveBinding) _hostSwitchPending = true;
                }
                var timer = Stopwatch.StartNew();
                var stageTimings = new List<BridgeStageTimingDto>();
                Action<string, long> reportStage = (name, elapsedMs) =>
                    stageTimings.Add(new BridgeStageTimingDto { Name = name, ElapsedMs = elapsedMs });
                var payload = request.Payload ?? JValue.CreateNull();
                object responsePayload;
                if (type == BridgeOperationId.CancelRequest)
                {
                    responsePayload = new CancellationResponse
                    {
                        Cancelled = _cancellations.Cancel(Payload<CancelRequestPayload>(payload).RequestId)
                    };
                    return Success(id, responsePayload);
                }
                if (type == BridgeOperationId.CancelChatRun)
                {
                    var cancelRun = Payload<CancelChatRunPayload>(payload);
                    responsePayload = new CancellationResponse
                    {
                        Cancelled = _controller.CancelChatRun(cancelRun.ChatId, cancelRun.RunId)
                    };
                    return Success(id, responsePayload);
                }

                try { cancellationSource = _cancellations.Create(id, operation); }
                catch (ObjectDisposedException) { throw new OperationCanceledException("Bridge is closing."); }
                var cancellationToken = cancellationSource == null ? CancellationToken.None : cancellationSource.Token;

                responsePayload = await DispatchAsync(id, type, payload, cancellationToken,
                    followUpController, timer, reportStage).ConfigureAwait(false);

                var handleMs = timer.ElapsedMilliseconds;
                var serialized = Success(id, responsePayload);
                var serializeMs = timer.ElapsedMilliseconds - handleMs;
                var slowChatResponse = (type == BridgeOperationId.Init &&
                        handleMs + serializeMs >= 500) ||
                    ((handleMs + serializeMs >= 250) && (type == BridgeOperationId.SubmitChatInput ||
                        type == BridgeOperationId.GetChatState ||
                        type == BridgeOperationId.SelectChat || type == BridgeOperationId.ListChats ||
                        type == BridgeOperationId.GetProjectChat || type == BridgeOperationId.GetProjectChats ||
                        type == BridgeOperationId.SubmitProjectChat));
                if (slowChatResponse)
                {
                    RuntimeLog.Info("Bridge response timing: type=" + type + ", handle=" + handleMs +
                        "ms, serialize=" + serializeMs + "ms, chars=" + serialized.Length + ".");
                    try
                    {
                        _postMessageJson?.Invoke(JsonConvert.SerializeObject(new BridgeTimingMessage
                        {
                            Type = "bridgeTiming",
                            Payload = new BridgeTimingDto { RequestId = id, Operation = type.ToString(),
                                HandleMs = handleMs, SerializeMs = serializeMs, ResponseChars = serialized.Length,
                                Stages = stageTimings.Count == 0 ? null : stageTimings.ToArray() }
                        }));
                    }
                    catch { /* Timing is advisory; it cannot fail the chat response. */ }
                }
                return serialized;
            }
            catch (OperationCanceledException ex)
            {
                return SerializeFailure(id, "Request cancelled.",
                    string.IsNullOrWhiteSpace(ex.Message) ? "Request cancelled." : ex.Message,
                    "bridge_request_cancelled", false, true);
            }
            catch (BridgeSwitchBusyException ex)
            {
                return SerializeFailure(id, ex.Message, ex.Message, "bridge_switch_busy", false);
            }
            catch (ChatStorageLockTimeoutException)
            {
                const string message = "Хранилище чата занято другой операцией. Дождитесь её завершения и обновите состояние чата.";
                return SerializeFailure(id, message, message, "chat_storage_busy", false);
            }
            catch (LegacyChatImportException ex)
            { return SerializeFailure(id, ex.Message, ex.Message, ex.Code, false); }
            catch (ChatSessionNotFoundException ex)
            { return SerializeFailure(id, ex.Message, ex.Message, "chat_session_not_found", false); }
            catch (WorkspaceApplicationException ex)
            { return SerializeFailure(id, ex.Message, ex.Message, ex.Code, false); }
            catch (PluginException ex)
            { return SerializeFailure(id, ex.Message, ex.Message, ex.Code, false); }
            catch (WorkspaceFileException ex)
            { return SerializeFailure(id, ex.Message, ex.Message, ex.Code, false); }
            catch (TabularProjectException ex)
            { return SerializeFailure(id, ex.Message, ex.Message, ex.Code, false); }
            catch (Exception ex)
            {
                RuntimeLog.Error("WebView bridge request failed.", ex);
                return SerializeFailure(id, ex.Message,
                    "Request failed. See the local runtime log for details.",
                    "bridge_request_failed", false);
            }
            finally
            {
                _cancellations.Release(id, cancellationSource);
                if (registered)
                {
                    lock (_hostSwitchSync)
                    {
                        _requestsInFlight--;
                        if (_requestsInFlight == 0) _hostSwitchPending = false;
                        if (_disposed && _requestsInFlight == 0) _requestsDrained.TrySetResult(true);
                    }
                }
            }
        }

        private async Task<object> DispatchAsync(string id, BridgeOperationId type, JToken payload,
            CancellationToken cancellationToken, AssistantController followUpController, Stopwatch timer,
            Action<string, long> reportStage)
        {
            Task<object> Workspace<T>(Func<T, object> execute) where T : class, new()
            {
                var request = Payload<T>(payload);
                return RunBridgeWorkAsync(() => execute(request), cancellationToken);
            }

            switch (type)
            {
                case BridgeOperationId.BrowserCommand:
                    if (Browser == null) throw new InvalidOperationException("Локальный Browser недоступен на этом host.");
                    return await Browser.ExecuteAsync(Payload<BrowserCommandPayload>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CaptureBrowserScreenshot:
                    var screenshots = Browser as IBrowserScreenshotSource;
                    var media = Browser as IBrowserMediaSource;
                    if (screenshots == null || media == null) throw new InvalidOperationException("Снимок Browser недоступен на этом host.");
                    var screenshotRequest = Payload<BrowserScreenshotRequest>(payload);
                    var screenshot = await screenshots.CaptureScreenshotAsync(screenshotRequest, cancellationToken).ConfigureAwait(false);
                    return await RunBridgeWorkAsync(() => _controller.OpenBrowserScreenshot(screenshotRequest, screenshot,
                        () => media.IsCaptureCurrent(screenshot), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CloseBrowserScreenshot:
                    return _controller.CloseBrowserScreenshot(Payload<BrowserScreenshotRequest>(payload));
                case BridgeOperationId.CreateBrowserChat:
                    return await RunBridgeWorkAsync(() => _controller.CreateBrowserChat(Payload<BrowserResolveRequest>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.StageBrowserVisualSelection:
                    var annotations = Browser as IBrowserAnnotationSource;
                    if (annotations == null) throw new InvalidOperationException("Аннотации Browser недоступны на этом host.");
                    var annotationRequest = Payload<BrowserAnnotationRequest>(payload);
                    var annotationCapture = await annotations.CaptureAnnotationAsync(annotationRequest, cancellationToken).ConfigureAwait(false);
                    return await RunBridgeWorkAsync(() => new ChatResourceDraftResponse { Resource =
                        annotationCapture.Owner.Kind == BrowserOwnerKind.Document ? _controller.StageBrowserVisualSelection(annotationCapture, annotationRequest) :
                            Plugins.StageBrowserVisualSelection(annotationCapture, annotationRequest) }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetHostWindowState:
                    if (WindowHost == null) throw new InvalidOperationException("This host does not support window commands.");
                    return WindowHost.Snapshot;
                case BridgeOperationId.HostWindowCommand:
                    if (WindowHost == null) throw new InvalidOperationException("This host does not support window commands.");
                    return await WindowHost.ExecuteAsync(Payload<HostWindowCommandPayload>(payload), id).ConfigureAwait(false);
                case BridgeOperationId.ReadClipboardText:
                    // Clipboard access runs on the WebView message thread (STA).
                    if (ReadClipboardText == null) throw new InvalidOperationException("Буфер обмена недоступен на этом host.");
                    return new ClipboardTextResponse { Text = ReadClipboardText() };
                case BridgeOperationId.GetPlugins: case BridgeOperationId.GetPluginIcons: case BridgeOperationId.SavePluginIcon:
                case BridgeOperationId.DeletePluginIcon: case BridgeOperationId.DrawPluginIcon: case BridgeOperationId.UpdatePluginAppearance:
                case BridgeOperationId.CreatePlugin: case BridgeOperationId.ConnectPlugin:
                case BridgeOperationId.GetPluginSourceState: case BridgeOperationId.CheckPlugin:
                case BridgeOperationId.OpenPlugin:
                case BridgeOperationId.ClosePlugin: case BridgeOperationId.DisablePlugin:
                case BridgeOperationId.GetRemovedPlugins: case BridgeOperationId.RemovePlugin: case BridgeOperationId.RestorePlugin:
                case BridgeOperationId.GetPluginChat:
                case BridgeOperationId.GetPluginVendors: case BridgeOperationId.ImportPluginVendor: case BridgeOperationId.ResolveHtmlVendor:
                case BridgeOperationId.GetProjectChats: case BridgeOperationId.ReadProjectMarkdownGraph:
                case BridgeOperationId.ConnectProjectWorkspace: case BridgeOperationId.CreateProjectWorkspace:
                case BridgeOperationId.CreateProjectChat: case BridgeOperationId.ForkProjectChat: case BridgeOperationId.GetProjectChat:
                case BridgeOperationId.GetPreviousProjectChatMessages: case BridgeOperationId.GetProjectToolResultPresentation:
                case BridgeOperationId.DeleteProjectChatMessage:
                case BridgeOperationId.SetProjectChatModel:
                case BridgeOperationId.RenameProjectChat: case BridgeOperationId.DeleteProjectChat: case BridgeOperationId.DeleteProjectHistory:
                case BridgeOperationId.SubmitProjectChat: case BridgeOperationId.UpdateProjectChatInput:
                case BridgeOperationId.ResolveProjectChat: case BridgeOperationId.CancelProjectChat:
                    return await HandlePluginAsync(id, type, payload, cancellationToken, reportStage).ConfigureAwait(false);
                case BridgeOperationId.GetWorkspaceState:
                    return await RunBridgeWorkAsync(_workspaces.ReadState, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.OpenWorkspace:
                    return await Workspace<OpenWorkspaceRequest>(_workspaces.OpenWorkspace).ConfigureAwait(false);
                case BridgeOperationId.CreateTabularProject:
                    return await Workspace<CreateTabularProjectRequest>(_workspaces.CreateTabularProject).ConfigureAwait(false);
                case BridgeOperationId.OpenTabularProject:
                    return await Workspace<WorkspaceProjectPathRequest>(_workspaces.OpenTabularProject).ConfigureAwait(false);
                case BridgeOperationId.ReconcileWorkspaceFile:
                    return await Workspace<WorkspaceProjectPathRequest>(_workspaces.ReconcileFile).ConfigureAwait(false);
                case BridgeOperationId.SaveTabularProjectSources:
                    return await Workspace<SaveTabularProjectSourcesRequest>(_workspaces.SaveTabularProjectSources).ConfigureAwait(false);
                case BridgeOperationId.SaveTabularProjectDraft:
                    return await Workspace<SaveTabularProjectDraftRequest>(_workspaces.SaveTabularProjectDraft).ConfigureAwait(false);
                case BridgeOperationId.ListTabularProjectDrafts:
                    return await Workspace<WorkspaceSelectedProjectRequest>(request => _workspaces.ListTabularProjectDrafts(request, cancellationToken)).ConfigureAwait(false);
                case BridgeOperationId.OpenTabularProjectDraft:
                    return await Workspace<OpenTabularProjectDraftRequest>(request => _workspaces.OpenTabularProjectDraft(request, cancellationToken)).ConfigureAwait(false);
                case BridgeOperationId.ListTabularProjectTemplates:
                    return await Workspace<ListTabularProjectTemplatesRequest>(request => _workspaces.ListTabularProjectTemplates(request, cancellationToken)).ConfigureAwait(false);
                case BridgeOperationId.OpenTabularProjectTemplate:
                    return await Workspace<OpenTabularProjectTemplateRequest>(request => _workspaces.OpenTabularProjectTemplate(request, cancellationToken)).ConfigureAwait(false);
                case BridgeOperationId.ReadTabularProjectDictionary:
                    return await Workspace<WorkspaceSelectedProjectRequest>(request => _workspaces.ReadTabularProjectDictionary(request, cancellationToken)).ConfigureAwait(false);
                case BridgeOperationId.PrepareWorkspaceSources:
                    return await Workspace<PrepareWorkspaceSourcesRequest>(_workspaces.PrepareSources).ConfigureAwait(false);
                case BridgeOperationId.BrowseWorkspaceFiles:
                    return await Workspace<BrowseWorkspaceFilesRequest>(request => _workspaces.BrowseFiles(request, cancellationToken)).ConfigureAwait(false);
                case BridgeOperationId.GetWorkspaceSourceQueue:
                    return _workspaces.ReadSourceQueue(Payload<WorkspaceSourcePageRequest>(payload));
                case BridgeOperationId.ControlWorkspaceSourceQueue:
                    return _workspaces.ControlSourceQueue(Payload<WorkspaceSourceControlRequest>(payload));
                case BridgeOperationId.ReportClientTiming:
                    var clientTiming = Payload<ClientTimingPayload>(payload);
                    if ((string.Equals(clientTiming.Kind, "startup", StringComparison.Ordinal) ||
                            string.Equals(clientTiming.Kind, "chatResponse", StringComparison.Ordinal) ||
                            string.Equals(clientTiming.Kind, "chatNavigation", StringComparison.Ordinal) ||
                            string.Equals(clientTiming.Kind, "skillSource", StringComparison.Ordinal)) &&
                        clientTiming.BridgeMs >= 0 && clientTiming.BridgeMs <= 600000 &&
                        clientTiming.QueueMs >= 0 && clientTiming.QueueMs <= 600000 &&
                        clientTiming.RenderMs >= 0 && clientTiming.RenderMs <= 600000 &&
                        clientTiming.Messages >= 0 && clientTiming.Messages <= 100000 &&
                        clientTiming.QueueMs + clientTiming.BridgeMs + clientTiming.RenderMs >=
                            (string.Equals(clientTiming.Kind, "startup", StringComparison.Ordinal) ? 500 : 250))
                        RuntimeLog.Info("WebView render timing: kind=" + clientTiming.Kind +
                            ", queue=" + clientTiming.QueueMs + "ms, bridge=" + clientTiming.BridgeMs + "ms, render=" +
                            clientTiming.RenderMs + "ms, messages=" + clientTiming.Messages + ".");
                    return null;
                case BridgeOperationId.Init:
                    RuntimeLog.Info("Bridge init started.");
                    return await RunBridgeWorkAsync(
                        () => Bootstrap(_controller.Initialize(includeChatState: false)),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ListChats:
                    return await RunBridgeWorkAsync(
                        () => _controller.ListChats(),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetChatDrafts:
                    return await RunBridgeWorkAsync(() => ReadChatDrafts(), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveChatDraft:
                    var chatDraft = Payload<ChatInputDraft>(payload);
                    return await RunBridgeWorkAsync(() => {
                        new ProtectedChatDraftStore(_controller.StoragePaths).Save(chatDraft);
                        return new ChatDraftSavedResponse { Saved = true };
                    }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetChatState:
                    var getChat = Payload<ChatPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.GetChatDetail(getChat.ChatId, reportStage),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetChatFollowUp:
                    var followUp = Payload<ChatFollowUpRequest>(payload);
                    return await Task.Run(() => followUpController.GetChatFollowUpAsync(followUp, cancellationToken),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetPreviousChatMessages:
                    var previousMessages = Payload<ChatMessagePagePayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.GetPreviousChatMessages(
                            previousMessages.ChatId, previousMessages.BeforeIndex),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetChatTrajectory:
                    var trajectoryRequest = Payload<ChatTrajectoryRequest>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.GetChatTrajectory(trajectoryRequest, cancellationToken),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ExportChatTrajectory:
                    return await _controller.ExportChatTrajectoryAsync(Payload<ChatTrajectoryExportRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetChatEventPayload:
                    var chatEventPayload = Payload<ChatEventPayloadRequest>(payload);
                    return await _controller.GetChatEventPayloadAsync(chatEventPayload, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CreateChat:
                    var createChat = Payload<CreateChatPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.CreateChat(createChat.Title), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CreateDocumentChat:
                    var createDocumentChat = Payload<CreateDocumentChatPayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.CreateDocumentChat(
                        createDocumentChat.Title,
                        createDocumentChat.Host,
                        createDocumentChat.DocumentKey,
                        createDocumentChat.DocumentTitle,
                        createDocumentChat.DocumentPath), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SelectChat:
                    return await SelectChatAsync(id, Payload<ChatPayload>(payload).ChatId, timer, reportStage, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.OpenDocument:
                    var openRequest = Payload<OpenDocumentPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.OpenDocument(openRequest.ChatId, openRequest.ConfirmedPath), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.OpenFolder:
                    var folderRequest = Payload<OpenFolderPayload>(payload);
                    if (new[] { folderRequest.WorkspaceId, folderRequest.ChatId, folderRequest.DocumentKey }
                        .Count(value => !string.IsNullOrWhiteSpace(value)) != 1)
                        throw new InvalidOperationException("Укажите один чат, документ или проект.");
                    return await RunBridgeWorkAsync(() => _controller.OpenFolder(folderRequest), cancellationToken)
                        .ConfigureAwait(false);
                case BridgeOperationId.ActivateDocument:
                    return await RunBridgeWorkAsync(
                        () => _controller.ActivateDocument(Payload<DocumentPayload>(payload).DocumentKey), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.AttachOutlookMailbox:
                    var mailbox = Payload<OutlookMailboxNavigationPayload>(payload);
                    if (MailboxNavigationRequested == null || string.IsNullOrWhiteSpace(mailbox.DocumentKey) ||
                        !mailbox.DocumentKey.StartsWith("outlook-mailbox:", StringComparison.Ordinal))
                        throw new InvalidOperationException("Outlook mailbox navigation is unavailable.");
                    MailboxNavigationRequested(mailbox.DocumentKey, mailbox.ChatId, mailbox.CreateNew);
                    return new OutlookMailboxNavigationResponse { Scheduled = true };
                case BridgeOperationId.CreateOfficeHostChat:
                    return await CreateOfficeHostChatAsync(Payload<OfficeHostChatPayload>(payload).Host, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.DeleteDocument:
                    var deleteDocument = Payload<DocumentPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.DeleteDocument(deleteDocument.Host, deleteDocument.DocumentKey), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.RenameChat:
                    var renameChat = Payload<RenameChatPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.RenameChat(renameChat.ChatId, renameChat.Title), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ChangeChatGroup:
                    var groupRequest = Payload<RNAssistant.Application.Contracts.ChangeChatGroupRequest>(payload);
                    return await RunBridgeWorkAsync(() => string.IsNullOrEmpty(groupRequest.WorkspaceId)
                        ? _controller.ChangeChatGroup(groupRequest) : Plugins.ChangeChatGroup(groupRequest), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SetChatModel:
                    var setChatModel = Payload<SetChatModelPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.SetChatModel(setChatModel.ChatId, setChatModel.Model), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SetChatMode:
                    var setChatMode = Payload<SetChatModePayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.SetChatMode(setChatMode.ChatId, setChatMode.Mode), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SetChatMutationPolicy:
                    var setChatPolicy = Payload<SetChatMutationPolicyPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.SetChatMutationPolicy(setChatPolicy.ChatId, setChatPolicy.MutationPolicy), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SetChatReasoning:
                    var setChatReasoning = Payload<SetChatReasoningPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.SetChatReasoning(setChatReasoning.ChatId, setChatReasoning.Enabled == true), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ClearChat:
                    return await RunBridgeWorkAsync(
                        () => _controller.ClearChat(Payload<ChatPayload>(payload).ChatId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CompactChatContext:
                    var compactChat = Payload<ChatPayload>(payload);
                    return await _controller.CompactChatContextAsync(
                        compactChat.ChatId,
                        (phase, message, activity) => ReportProgress(id, compactChat.ChatId, string.Empty, phase, message, activity),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.DeleteChat:
                    var deletedChatId = Payload<ChatPayload>(payload).ChatId;
                    return await RunBridgeWorkAsync(() => {
                        var result = _controller.DeleteChat(deletedChatId);
                        new ProtectedChatDraftStore(_controller.StoragePaths).DeleteOffice(deletedChatId);
                        return result;
                    }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetRecoverableAgentWaits:
                    return await RunBridgeWorkAsync(() => RecoverableAgentWaits(Payload<AgentRecoveryQuery>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ResumeAgentWaits:
                    return await RunBridgeWorkAsync(() => ResumeAgentWaits(Payload<AgentRecoveryCommand>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CancelAgentWait:
                    return await RunBridgeWorkAsync(() => CancelAgentWait(Payload<AgentWaitCancelCommand>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetActiveChatRuns:
                    return new ActiveChatRunsResponse { Runs = _controller.ActiveChatRuns()
                        .Concat(Plugins == null ? new RNAssistant.Application.Conversations.ConversationActiveSnapshot[0] : Plugins.Conversations.ActiveChatRuns())
                        .OrderBy(item => item.StartedUtc).Select(item => new ActiveChatRunDto {
                            Source = item.WorkspaceId == null ? "office" : "workspace", WorkspaceId = item.WorkspaceId,
                            SessionId = item.ChatId, RunId = item.RunId, Title = item.Title,
                            ScopeTitle = item.ScopeTitle, Phase = item.Phase, StartedUtc = item.StartedUtc }).ToArray() };
                case BridgeOperationId.StopActiveChatRun:
                    var stopRun = Payload<StopActiveChatRunRequest>(payload);
                    if (string.IsNullOrWhiteSpace(stopRun.SessionId) || string.IsNullOrWhiteSpace(stopRun.RunId) ||
                        stopRun.Source != "office" && stopRun.Source != "workspace" ||
                        stopRun.Source == "workspace" && string.IsNullOrWhiteSpace(stopRun.WorkspaceId) ||
                        stopRun.Source == "office" && stopRun.WorkspaceId != null)
                        throw new ArgumentException("An exact conversation and run are required.");
                    return await RunBridgeWorkAsync(() => new StopActiveChatRunResponse {
                        Requested = stopRun.Source == "office" ? _controller.StopActiveChatRun(stopRun.SessionId, stopRun.RunId) :
                            Plugins != null && Plugins.Conversations.StopActiveChatRun(stopRun.WorkspaceId, stopRun.SessionId, stopRun.RunId)
                    }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.StopChatInbox:
                    var stopInbox = Payload<StopChatInboxRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.StopChatInbox(stopInbox.ChatId, stopInbox.StopId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetChatInbox:
                    var inboxRequest = Payload<ChatInboxRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.GetChatInbox(
                        inboxRequest.ChatId, inboxRequest.ReceiptOperationIds), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SubmitChatInput:
                    var inboxInput = Payload<SubmitChatInputPayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.SubmitChatInput(inboxInput,
                        (nextRun, phase, message, activity) => ReportInboxProgress(inboxInput.ChatId, nextRun, phase, message, activity),
                        ReportChatState), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.EditChatInput:
                case BridgeOperationId.RemoveChatInput:
                case BridgeOperationId.SteerChatInput:
                    var inboxUpdate = Payload<UpdateChatInputPayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.UpdateChatInput(inboxUpdate,
                        type == BridgeOperationId.RemoveChatInput ? "remove" : type == BridgeOperationId.SteerChatInput ? "steer" : "edit",
                        (nextRun, phase, message, activity) => ReportInboxProgress(inboxUpdate.ChatId, nextRun, phase, message, activity),
                        ReportChatState), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ResumeChatInbox:
                    var inboxChat = Payload<ChatPayload>(payload).ChatId;
                    return await RunBridgeWorkAsync(() => _controller.ResumeChatInbox(inboxChat,
                        (nextRun, phase, message, activity) => ReportInboxProgress(inboxChat, nextRun, phase, message, activity),
                        ReportChatState), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.BeginChatResourceUpload:
                    return _controller.BeginChatResourceUpload(Payload<ResourceUploadOpenRequest>(payload), cancellationToken);
                case BridgeOperationId.CompleteChatResourceUpload:
                    return await _controller.CompleteChatResourceUploadAsync(Payload<ResourceUploadLeaseRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CancelChatResourceUpload:
                    return _controller.CancelChatResourceUpload(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.DiscardChatResourceDraft:
                    var discardResource = Payload<DiscardChatResourceDraftPayload>(payload);
                    return _controller.DiscardChatResourceDraft(discardResource.ChatId, discardResource.Id, discardResource.WorkspaceId);
                case BridgeOperationId.DeleteMessage:
                    var deleteMessage = Payload<MessageActionPayload>(payload);
                    return _controller.DeleteMessage(deleteMessage.Id, deleteMessage.Index ?? -1, deleteMessage.ChatId);
                case BridgeOperationId.ForkChat:
                    var forkChat = Payload<MessageActionPayload>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.ForkChat(forkChat.Id, forkChat.Index ?? -1, forkChat.ChatId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.EditMessage:
                    var editMessage = Payload<EditMessagePayload>(payload);
                    var editRunId = Guid.NewGuid().ToString("N");
                    return await _controller.EditMessageAsync(
                        editMessage.Text,
                        editMessage.Id,
                        editMessage.Index ?? -1,
                        editMessage.ChatId,
                        (phase, message, activity) => ReportProgress(id, editMessage.ChatId, editRunId, phase, message, activity),
                        ReportChatState,
                        cancellationToken,
                        editRunId,
                        (chatId, messageId) => ReportProgress(id, chatId, editRunId, null, null, null, messageId));
                case BridgeOperationId.UpdateMessageActivityData:
                    var updateActivityData = Payload<UpdateMessageActivityDataPayload>(payload);
                    return _controller.UpdateMessageActivityData(
                        updateActivityData.MessageId,
                        updateActivityData.DataJson,
                        updateActivityData.ChatId);
                case BridgeOperationId.GetSettings:
                    return _controller.GetSettings();
                case BridgeOperationId.ResolveLocalLocator:
                    return await RunBridgeWorkAsync(() => ResolveBrowserLocator(Payload<BrowserResolveRequest>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.QueryNavigationSuggestions:
                    return await RunBridgeWorkAsync(() => BrowserSuggestions(Payload<BrowserSuggestionRequest>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetBrowserVersionState:
                    return await RunBridgeWorkAsync(() => ReadBrowserVersionState(Payload<BrowserVersionRequest>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetHtmlProjectDefinition:
                    return await RunBridgeWorkAsync(() => Plugins.HtmlProjects.GetDefinition(Payload<HtmlProjectDefinitionRequest>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SetHtmlProjectDefinition:
                    return await RunBridgeWorkAsync(() => Plugins.HtmlProjects.SetDefinition(Payload<HtmlProjectDefinitionRequest>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetBrowserVersions:
                    return await RunBridgeWorkAsync(() => ReadBrowserVersions(Payload<BrowserVersionRequest>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CompareBrowserSources:
                    return await RunBridgeWorkAsync(() => BrowserComparison(Payload<BrowserSourceComparisonRequest>(payload)), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.BrowserVersionCommand:
                    return await RunBridgeWorkAsync(() => WriteBrowserVersion(Payload<BrowserVersionCommand>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadBrowserSource:
                    return await RunBridgeWorkAsync(() => BrowserSource(Payload<BrowserSourceRequest>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetCasHealth:
                    return await RunBridgeWorkAsync(_controller.GetCasHealth, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ListLegacyChats:
                    var legacyChats = Payload<LegacyRecoveryListRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ListLegacyChats(legacyChats, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadLegacyTranscript:
                    var legacyTranscript = Payload<LegacyTranscriptRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadLegacyTranscript(legacyTranscript, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ListLegacyPlugins:
                    var legacyPlugins = Payload<LegacyRecoveryListRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ListLegacyPlugins(legacyPlugins, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ImportLegacyChat:
                    var importChat = Payload<LegacyChatImportRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ImportLegacyChat(importChat, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.StartLegacyChatMigration:
                    return _controller.StartLegacyChatMigration();
                case BridgeOperationId.GetLegacyChatMigrationStatus:
                    return _controller.GetLegacyChatMigrationStatus();
                case BridgeOperationId.CancelLegacyChatMigration:
                    return _controller.CancelLegacyChatMigration();
                case BridgeOperationId.GetLegacyChatImport:
                    var readChatImport = Payload<LegacyChatImportReadRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.GetLegacyChatImport(readChatImport, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ImportLegacyPlugin:
                    var importPlugin = Payload<PluginLegacyImportRequest>(payload);
                    return await RunBridgeWorkAsync(() =>
                    {
                        if (Plugins == null) throw new PluginException("plugins_unavailable", "Plugin host is unavailable.");
                        return Plugins.ImportLegacyRegistration(importPlugin);
                    }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetLegacyPluginImport:
                    var readPluginImport = Payload<PluginLegacyImportRequest>(payload);
                    return await RunBridgeWorkAsync(() =>
                    {
                        if (Plugins == null) throw new PluginException("plugins_unavailable", "Plugin host is unavailable.");
                        return Plugins.ReadLegacyRegistrationImport(readPluginImport, cancellationToken);
                    }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReconnectLegacyPlugin:
                    var legacyReconnect = Payload<LegacyPluginReconnectRequest>(payload);
                    return await RunBridgeWorkAsync(() =>
                    {
                        if (Plugins == null) throw new PluginException("plugins_unavailable", "Plugin host is unavailable.");
                        var source = _controller.ResolveLegacyPluginSource(legacyReconnect, cancellationToken);
                        return Plugins.Connect(new PluginConnectRequest { RootPath = source.SourceRoot,
                            ExpectedPluginId = source.PluginId, ExpectedSourceWorkspaceId = source.SourceWorkspaceId });
                    }, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ListDiagnosticLogs:
                    return await RunBridgeWorkAsync(() => _controller.ListDiagnosticLogs(cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadDiagnosticLog:
                    var logRead = Payload<DiagnosticLogReadRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadDiagnosticLog(logRead, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ClearDiagnosticLog:
                    var logClear = Payload<DiagnosticLogFileRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ClearDiagnosticLog(logClear), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.DeleteDiagnosticLog:
                    var logDelete = Payload<DiagnosticLogFileRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.DeleteDiagnosticLog(logDelete), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ClearDiagnosticLogs:
                    return await RunBridgeWorkAsync(_controller.ClearDiagnosticLogs, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.PruneDiagnosticLogs:
                    return await RunBridgeWorkAsync(_controller.PruneDiagnosticLogs, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveDiagnosticLogOptions:
                    var logOptions = Payload<DiagnosticLogOptionsDto>(payload);
                    return await RunBridgeWorkAsync(() => _controller.SaveDiagnosticLogOptions(logOptions), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CollectCasGarbage:
                    return await RunBridgeWorkAsync(_controller.CollectCasGarbage, cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CreateApplicationBackup:
                    var backupRequest = Payload<ApplicationBackupRequest>(payload);
                    return await RunBridgeWorkAsync(() =>
                        _controller.CreateApplicationBackup(backupRequest), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.RestoreApplicationBackup:
                    var restoreRequest = Payload<ApplicationRestoreRequest>(payload);
                    return await RunBridgeWorkAsync(() =>
                        _controller.RestoreApplicationBackup(restoreRequest), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetModelCatalog:
                    var modelCatalog = Payload<ModelCatalogPayload>(payload);
                    return await Task.Run(() => _controller.GetModelCatalogAsync(
                        modelCatalog, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveSettings:
                    return _controller.SaveSettings(payload.ToObject<SaveSettingsPayload>(JsonSerializer.Create(
                        new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error })), cancellationToken);
                case BridgeOperationId.ReadPromptSource:
                    return await _controller.ReadPromptSourceAsync(Payload<PromptSourceReadRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.BeginPromptMutationUpload:
                    return _controller.BeginPromptMutationUpload(Payload<PromptMutationUploadRequest>(payload), cancellationToken);
                case BridgeOperationId.CancelPromptMutationUpload:
                    return _controller.CancelPromptMutationUpload(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.GetModelDiagnosticScenarios:
                    return _controller.GetModelDiagnosticScenarios();
                case BridgeOperationId.RunModelDiagnostic:
                    return await _controller.RunModelDiagnosticAsync(Payload<RunModelDiagnosticRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ClearRuntimeData:
                    // The exclusive bridge binding remains held until all storage owners
                    // are reset. Never run recursive directory deletion on WebView's STA.
                    var cleared = await RunBridgeWorkAsync(() =>
                    {
                        _workspaces.EnsureNoSourceWork();
                        var initialized = _controller.ClearRuntimeData();
                        _workspaces.Reset();
                        Plugins?.ResetAfterRuntimeDataClear();
                        return initialized;
                    }, cancellationToken).ConfigureAwait(false);
                    return Bootstrap(cleared);
                case BridgeOperationId.GetTools:
                    return await RunBridgeWorkAsync(() => _controller.GetTools(), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetToolDocumentation:
                    return await _controller.GetToolDocumentationAsync(
                        Payload<ToolLibraryDocumentationRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveTools:
                    return await _controller.SaveToolsAsync(Payload<ToolMutationWriteRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadToolSource:
                    return await _controller.ReadToolSourceAsync(Payload<ToolSourceReadRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.BeginToolMutationUpload:
                    return _controller.BeginToolMutationUpload(Payload<ToolMutationUploadRequest>(payload), cancellationToken);
                case BridgeOperationId.CancelToolMutationUpload:
                    return _controller.CancelToolMutationUpload(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.InstallVbaTool:
                    var installVbaTool = Payload<VbaToolPackagePayload>(payload);
                    return _controller.InstallVbaTool(installVbaTool.Id, installVbaTool.DryRun);
                case BridgeOperationId.UninstallVbaTool:
                    return _controller.UninstallVbaTool(Payload<VbaToolPackagePayload>(payload).Id);
                case BridgeOperationId.GetSkills:
                    return await RunBridgeWorkAsync(() => _controller.GetSkills(), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveSkills:
                    return await _controller.SaveSkillsAsync(Payload<SkillMutationWriteRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.BeginSkillMutationUpload:
                    return _controller.BeginSkillMutationUpload(Payload<SkillMutationUploadRequest>(payload), cancellationToken);
                case BridgeOperationId.CancelSkillMutationUpload:
                    return _controller.CancelSkillMutationUpload(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.ReadSkillSource:
                    return await _controller.ReadSkillSourceAsync(Payload<SkillSourceReadRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveSkillReference:
                    return await _controller.SaveSkillReferenceAsync(Payload<SkillMutationWriteRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.DeleteSkillReference:
                    var deleteSkillReference = Payload<SkillReferencePayload>(payload);
                    return _controller.DeleteSkillReference(
                        deleteSkillReference);
                case BridgeOperationId.RunTool:
                    var runTool = Payload<RunToolPayload>(payload);
                    var runArguments = ToArguments(runTool.Arguments);
                    return await RunBridgeWorkAsync(
                        () => _controller.RunTool(
                            runTool.ToolId,
                            runArguments,
                            runTool.DryRun,
                            runTool.ChatId,
                            (phase, message) => ReportProgress(id, phase, message),
                            cancellationToken, runTool.SourceGuard),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ConfirmAgentTool:
                    var confirmAgentTool = Payload<PendingAgentToolPayload>(payload);
                    var confirmRunId = _controller.GetChatState(confirmAgentTool.ChatId).RunViewState?.RunId;
                    if (string.IsNullOrWhiteSpace(confirmRunId))
                        throw new InvalidOperationException("Pending confirmation run is unavailable.");
                    return await Task.Run(() => _controller.ConfirmAgentToolAsync(
                            confirmAgentTool.PendingId,
                            confirmAgentTool.ChatId,
                            (phase, message, activity) => ReportProgress(id, confirmAgentTool.ChatId, confirmRunId, phase, message, activity),
                            cancellationToken,
                            confirmRunId,
                            ReportChatState),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CancelAgentTool:
                    var cancelAgentTool = Payload<PendingAgentToolPayload>(payload);
                    return _controller.CancelAgentTool(cancelAgentTool.PendingId, cancelAgentTool.ChatId);
                case BridgeOperationId.GetVbaProject:
                    return _controller.GetVbaProject();
                case BridgeOperationId.GetVbaModule:
                    return await _controller.GetVbaModuleAsync(Payload<VbaEditorReadRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetVbaMutations:
                    return _controller.GetVbaMutations(Payload<VbaMutationQueryPayload>(payload));
                case BridgeOperationId.GetToolResultPresentation:
                    return await RunBridgeWorkAsync(
                        () => _controller.ReadToolResultPresentation(Payload<ToolResultPresentationRequest>(payload)),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetRunChanges:
                    return await RunBridgeWorkAsync(
                        () => _controller.ReadRunChanges(Payload<RunChangesRequest>(payload)),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetVbaMutationDetail:
                    return _controller.GetVbaMutationDetail(
                        Payload<VbaMutationDetailPayload>(payload).MutationId);
                case BridgeOperationId.SaveVbaModule:
                    return await _controller.SaveVbaModuleAsync(Payload<VbaModulePayload>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CreateVbaModule:
                    return await _controller.CreateVbaModuleAsync(Payload<VbaCreateModulePayload>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.BeginVbaModuleUpload:
                    return _controller.BeginVbaModuleUpload(Payload<VbaEditorUploadRequest>(payload), cancellationToken);
                case BridgeOperationId.CancelVbaModuleUpload:
                    return _controller.CancelVbaModuleUpload(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.DeleteVbaModule:
                    var deleteVbaModule = Payload<VbaDeleteModulePayload>(payload);
                    return _controller.DeleteVbaModule(deleteVbaModule.ModuleName);
                case BridgeOperationId.RestoreVbaBackup:
                    var restoreVba = Payload<RestoreVbaBackupPayload>(payload);
                    return _controller.RestoreVbaBackup(restoreVba.BackupId, restoreVba.ModuleName);
                case BridgeOperationId.RunVbaMacro:
                    return _controller.RunVbaMacro(
                        Payload<RunVbaMacroPayload>(payload).MacroName,
                        cancellationToken);
                case BridgeOperationId.ResourceDataOpen:
                    return _controller.OpenResourceData(Payload<ResourceDataOpenRequest>(payload), cancellationToken);
                case BridgeOperationId.ResourceDataClose:
                    return _controller.CloseResourceData(Payload<ResourceDataCloseRequest>(payload));
                case BridgeOperationId.GetHtmlWorkspace:
                    return _controller.GetHtmlWorkspace(Payload<ChatPayload>(payload).ChatId);
                case BridgeOperationId.ReadHtmlWorkspaceSource:
                    return await _controller.ReadHtmlWorkspaceSourceAsync(Payload<HtmlWorkspaceSourceRequest>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.SaveHtmlWorkspaceFile:
                    return _controller.SaveHtmlWorkspaceFile(
                        payload.ToObject<HtmlWorkspaceFilePayload>(JsonSerializer.Create(
                            new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error })), cancellationToken);
                case BridgeOperationId.SaveHtmlWorkspaceData:
                    return _controller.SaveHtmlWorkspaceData(
                        payload.ToObject<HtmlWorkspaceDataPayload>(JsonSerializer.Create(
                            new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error })), cancellationToken);
                case BridgeOperationId.BeginHtmlWorkspaceMutationUpload:
                    return _controller.BeginHtmlWorkspaceMutationUpload(Payload<HtmlWorkspaceMutationUploadRequest>(payload), cancellationToken);
                case BridgeOperationId.CancelHtmlWorkspaceMutationUpload:
                    return _controller.CancelHtmlWorkspaceMutationUpload(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.ListArtifactCatalog:
                    var catalogQuery = Payload<ArtifactCatalogRequest>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ListArtifactCatalog(catalogQuery, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetArtifactLibraryPage:
                    var libraryPage = Payload<ArtifactLibraryPageRequest>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.GetArtifactLibraryPage(libraryPage), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetArtifactLibraryHistory:
                    var libraryHistory = Payload<ArtifactLibraryHistoryRequest>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.GetArtifactLibraryHistory(libraryHistory), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.PrepareBrowserHtmlExport:
                    return await RunBridgeWorkAsync(() => _controller.PrepareBrowserHtmlExport(Payload<BrowserProjectTransferRequest>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ExportBrowserProject:
                    return await RunBridgeWorkAsync(() => _controller.ExportBrowserProject(Payload<BrowserProjectTransferRequest>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CopyBrowserProject:
                    return await RunBridgeWorkAsync(() => _controller.CopyBrowserProject(Payload<BrowserProjectTransferRequest>(payload), cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CloseBrowserProjectTransfer:
                    return _controller.CloseBrowserProjectTransfer(Payload<BrowserProjectTransferRequest>(payload));
                case BridgeOperationId.ExportArtifact:
                    return _controller.ExportArtifact(Payload<ArtifactTransferRequest>(payload), cancellationToken);
                case BridgeOperationId.CreateHtmlProjectFromArtifact:
                    var htmlProjectImport = Payload<HtmlProjectImportRequest>(payload);
                    return await RunBridgeWorkAsync(
                        () => _controller.CreateHtmlProjectFromArtifact(htmlProjectImport, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.CopyArtifact:
                    return _controller.CopyArtifact(Payload<ArtifactTransferRequest>(payload), cancellationToken);
                case BridgeOperationId.BeginArtifactImport:
                    return _controller.BeginArtifactImport(Payload<ResourceUploadOpenRequest>(payload), cancellationToken);
                case BridgeOperationId.ImportArtifact:
                    return _controller.ImportArtifact(Payload<ArtifactTransferRequest>(payload), cancellationToken);
                case BridgeOperationId.CloseArtifactTransfer:
                    return _controller.CloseArtifactTransfer(Payload<ResourceUploadLeaseRequest>(payload));
                case BridgeOperationId.ChangeArtifactLink:
                    return _controller.ChangeArtifactLink(Payload<ArtifactLinkChangeRequest>(payload));
                case BridgeOperationId.DeleteDocumentArtifact:
                    return _controller.DeleteDocumentArtifact(Payload<ArtifactDeleteRequest>(payload));
                case BridgeOperationId.AnalyzeMarkdown:
                    var markdownAnalysis = Payload<MarkdownAnalysisRequest>(payload);
                    return await RunBridgeWorkAsync(
                        () => ArtifactViewerService.AnalyzeMarkdown(markdownAnalysis, cancellationToken), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactMarkdownGraph:
                    var markdownGraph = Payload<ArtifactResourcePayload>(payload);
                    return await RunBridgeWorkAsync(() =>
                        _controller.ReadArtifactMarkdownGraph(markdownGraph.ChatId,
                            markdownGraph.DocumentId, markdownGraph.ResourceUri, cancellationToken),
                        cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactViewerPage:
                    var artifactViewerPage = Payload<ArtifactViewerPagePayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadArtifactViewerPage(
                        artifactViewerPage.ChatId,
                        artifactViewerPage.ResourceUri,
                        artifactViewerPage.Cursor, cancellationToken, artifactViewerPage.DocumentId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactImage:
                    var artifactImage = Payload<ArtifactImageViewerPayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadArtifactImage(
                        artifactImage.ChatId,
                        artifactImage.ResourceUri, cancellationToken, artifactImage.DocumentId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactImageThumbnail:
                    var artifactImageThumbnail = Payload<ArtifactImageThumbnailPayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadArtifactImageThumbnail(
                        artifactImageThumbnail.ChatId,
                        artifactImageThumbnail.ResourceUri, cancellationToken, artifactImageThumbnail.DocumentId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactPdfInfo:
                    var artifactPdf = Payload<ArtifactPdfViewerPayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadArtifactPdfInfo(
                        artifactPdf.ChatId,
                        artifactPdf.ResourceUri, artifactPdf.DocumentId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactPdfPage:
                    var artifactPdfPage = Payload<ArtifactPdfPagePayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadArtifactPdfPage(
                        artifactPdfPage.ChatId,
                        artifactPdfPage.ResourceUri,
                        artifactPdfPage.PageIndex, cancellationToken, artifactPdfPage.DocumentId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ReadArtifactPdfThumbnail:
                    var artifactPdfThumbnail = Payload<ArtifactPdfPagePayload>(payload);
                    return await RunBridgeWorkAsync(() => _controller.ReadArtifactPdfThumbnail(
                        artifactPdfThumbnail.ChatId,
                        artifactPdfThumbnail.ResourceUri,
                        artifactPdfThumbnail.PageIndex, cancellationToken, artifactPdfThumbnail.DocumentId), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.ImportUploadedHtmlToWorkspace:
                    var htmlImport = Payload<HtmlWorkspaceImportPayload>(payload);
                    return _controller.ImportUploadedHtmlToWorkspace(htmlImport);
                case BridgeOperationId.DeleteHtmlWorkspaceFile:
                    var deleteHtmlFile = Payload<HtmlWorkspaceDeleteFilePayload>(payload);
                    return _controller.DeleteHtmlWorkspaceFile(deleteHtmlFile);
                case BridgeOperationId.DeleteHtmlWorkspaceData:
                    var deleteHtmlData = Payload<HtmlWorkspaceDeleteDataPayload>(payload);
                    return _controller.DeleteHtmlWorkspaceData(deleteHtmlData);
                case BridgeOperationId.SetActiveHtmlWorkspaceFile:
                    var htmlActive = Payload<HtmlWorkspaceActiveFilePayload>(payload);
                    return _controller.SetActiveHtmlWorkspaceFile(htmlActive);
                case BridgeOperationId.RestoreHtmlWorkspaceSnapshot:
                    var htmlRestore = Payload<HtmlWorkspaceRestorePayload>(payload);
                    return _controller.RestoreHtmlWorkspaceSnapshot(htmlRestore);
                case BridgeOperationId.RedoHtmlWorkspaceSnapshot:
                    var htmlRedo = Payload<HtmlWorkspaceRestorePayload>(payload);
                    return _controller.RedoHtmlWorkspaceSnapshot(htmlRedo);
                case BridgeOperationId.GetContext:
                    return _controller.GetContext(Payload<ChatPayload>(payload).ChatId);
                case BridgeOperationId.GetModelContext:
                    return await _controller.GetModelContextAsync(Payload<ModelContextQuery>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.GetModelContextPayload:
                    return await _controller.GetModelContextPayloadAsync(Payload<ModelContextPayloadQuery>(payload), cancellationToken).ConfigureAwait(false);
                case BridgeOperationId.InspectModelContextPreview:
                    var modelPreview = Payload<PromptContextInspectorPayload>(payload);
                    return _controller.InspectPromptContext(modelPreview.ChatId, modelPreview.Text,
                        modelPreview.ResourceDraftIds, true, true);
                case BridgeOperationId.InspectPromptContext:
                    var inspectContext = Payload<PromptContextInspectorPayload>(payload);
                    return _controller.InspectPromptContext(
                        inspectContext.ChatId,
                        inspectContext.Text,
                        inspectContext.ResourceDraftIds,
                        inspectContext.IncludeRaw);
                case BridgeOperationId.GetAgentArsenal:
                    return _controller.GetAgentArsenal(Payload<AgentArsenalPayload>(payload));
                case BridgeOperationId.StageSelectionInput:
                    var stagedSelection = Payload<SelectionContextPayload>(payload);
                    return _controller.StageSelectionInput(stagedSelection.Mode, stagedSelection.ChatId);
                case BridgeOperationId.AddSelectionContext:
                    var selectionContext = Payload<SelectionContextPayload>(payload);
                    return _controller.AddSelectionContextFromBridge(selectionContext.Mode, selectionContext.ChatId);
                case BridgeOperationId.AddTextContext:
                    var textContext = Payload<TextContextPayload>(payload);
                    return _controller.AddTextContext(
                        textContext.Role,
                        textContext.Kind,
                        textContext.Title,
                        textContext.Reference,
                        textContext.Text,
                        textContext.DetailsJson,
                        textContext.ChatId);
                case BridgeOperationId.RemoveContextItem:
                    var removeContextItem = Payload<RemoveContextItemPayload>(payload);
                    return _controller.RemoveContextItem(removeContextItem.Id, removeContextItem.ChatId);
                case BridgeOperationId.ClearContext:
                    return _controller.ClearContext(Payload<ChatPayload>(payload).ChatId);
                case BridgeOperationId.QuickAction:
                    return await _controller.RunQuickActionAsync(Payload<QuickActionPayload>(payload).Action);
                default:
                    throw new InvalidOperationException("Unknown bridge message: " + type);
            }
        }

        private async Task<object> SelectChatAsync(string id, string chatId, Stopwatch timer,
            Action<string, long> reportStage, CancellationToken cancellationToken)
        {
            if (OfficeChatSelectionRequested == null)
                return await RunBridgeWorkAsync(
                    () => _controller.SelectChat(chatId, shell => ReportChatSelection(id, shell), reportStage),
                    cancellationToken).ConfigureAwait(false);
            // Selecting a chat on the bound document does not replace the
            // controller or the document session captured by an active run.
            var currentDocumentStartMs = timer.ElapsedMilliseconds;
            var currentDocumentChat = await RunBridgeWorkAsync(
                () => _controller.TrySelectCurrentDocumentChat(chatId),
                cancellationToken).ConfigureAwait(false);
            reportStage("currentDocument", timer.ElapsedMilliseconds - currentDocumentStartMs);
            if (currentDocumentChat != null) return currentDocumentChat;
            lock (_hostSwitchSync)
            {
                if (_disposed) throw new OperationCanceledException("Bridge is closing.");
                if (_hostSwitchPending || _requestsInFlight != 1)
                    throw new BridgeSwitchBusyException();
                _hostSwitchPending = true;
            }
            var hostSwitchStartMs = timer.ElapsedMilliseconds;
            var selectedOfficeChat = await Task.Run(() => OfficeChatSelectionRequested(
                chatId), cancellationToken).ConfigureAwait(false);
            reportStage("hostSwitch", timer.ElapsedMilliseconds - hostSwitchStartMs);
            if (selectedOfficeChat == null || selectedOfficeChat.ChatId != chatId ||
                string.IsNullOrWhiteSpace(selectedOfficeChat.Host) ||
                (selectedOfficeChat.State == null && selectedOfficeChat.Init == null))
                throw new InvalidOperationException("Office chat selection did not verify the target binding.");
            return VerifyHostChat(selectedOfficeChat, "Office chat selection did not verify the target binding.");
        }

        private async Task<OfficeHostChatResponse> CreateOfficeHostChatAsync(string host, CancellationToken cancellationToken)
        {
            if (OfficeHostChatRequested == null || !IsSupportedOfficeHost(host))
                throw new InvalidOperationException("Office host chat creation is unavailable.");
            var createdHostChat = await Task.Run(() => OfficeHostChatRequested(host),
                cancellationToken).ConfigureAwait(false);
            if (createdHostChat == null || string.IsNullOrWhiteSpace(createdHostChat.ChatId) ||
                !string.Equals(createdHostChat.Host, host, StringComparison.Ordinal))
                throw new InvalidOperationException("Office host chat creation returned no verified chat.");
            return VerifyHostChat(createdHostChat);
        }

        private static OfficeHostChatResponse VerifyHostChat(OfficeHostChatResponse chat, string selectionError = null)
        {
            if (chat.State != null && chat.State.ActiveChatId != chat.ChatId)
                throw new InvalidOperationException(selectionError ?? "Office host chat state does not match the created chat.");
            if (chat.Init != null && (chat.Init.Host != chat.Host || chat.Init.ActiveChatId != chat.ChatId))
                throw new InvalidOperationException(selectionError ?? "Office host binding does not match the created chat.");
            return chat;
        }

        private static bool IsSupportedOfficeHost(string host)
        {
            return string.Equals(host, "Excel", StringComparison.Ordinal) ||
                string.Equals(host, "Word", StringComparison.Ordinal) ||
                string.Equals(host, "PowerPoint", StringComparison.Ordinal) ||
                string.Equals(host, "Outlook", StringComparison.Ordinal);
        }

        private BridgeBootstrapResponse Bootstrap(InitResponse response)
        {
            if (response == null) throw new InvalidOperationException("Application initialization returned no state.");
            response.OfficeHostChatAvailable = OfficeHostChatRequested != null;
            return new BridgeBootstrapResponse { BridgeToken = _bridgeToken, Init = response, HostWindow = WindowHost?.Snapshot,
                BrowserAvailable = Browser != null };
        }

        public void Dispose()
        {
            Browser = null;
            WindowHost = null;
            _agentCommunication.Clear();
            lock (_hostSwitchSync)
            {
                if (_disposed) return;
                _disposed = true;
                if (_requestsInFlight == 0) _requestsDrained.TrySetResult(true);
            }
            _controller.StopInboxWorkers();
            _controller.ModelRequestDiagnostics -= ReportModelRequestDiagnostics;
            if (Plugins != null) Plugins.VersionChanged -= ReportBrowserVersionChanged;
            if (Plugins?.Conversations != null)
                Plugins.Conversations.ModelRequestDiagnostics -= ReportModelRequestDiagnostics;
            _controller.ResourceAuthorityChanged -= ReportResourceChanged;
            lock (_resourceChangesSync)
            {
                _resourceChangesDisposed = true;
                _resourceChanges.Clear();
                _resourceChangesTimer.Dispose();
            }
            _cancellations.Dispose();
            _ = DrainWorkspaceSourcesAsync();
        }

        private async Task DrainWorkspaceSourcesAsync()
        {
            try { await Task.Run(_workspaces.CloseAsync).ConfigureAwait(false); _sourceWorkDrained.TrySetResult(true); }
            catch (Exception error) { _sourceWorkDrained.TrySetException(error); }
        }

        private sealed class BridgeSwitchBusyException : InvalidOperationException
        {
            public BridgeSwitchBusyException()
                : base("Дождитесь завершения текущего запроса и повторите переключение.")
            {
            }
        }

        private static string Success(string id, object payload)
        {
            return Serialize(new BridgeResponse
            {
                Id = id,
                Ok = true,
                Payload = payload ?? JValue.CreateNull()
            });
        }

        private static string Serialize(BridgeResponse response)
        {
            return JsonConvert.SerializeObject(response);
        }

        internal static string SerializeFailure(string id, string error, string detail,
            string errorCode, bool transportFailure, bool cancelled = false)
        {
            return Serialize(new BridgeResponse
            {
                Id = id,
                Ok = false,
                Error = error,
                ErrorDetail = detail,
                ErrorCode = errorCode,
                TransportFailure = transportFailure ? (bool?)true : null,
                Cancelled = cancelled ? (bool?)true : null
            });
        }

        private static Task<T> RunBridgeWorkAsync<T>(Func<T> work, CancellationToken cancellationToken)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            cancellationToken.ThrowIfCancellationRequested();
            return Task.Run(work, cancellationToken);
        }

        private void ReportProgress(string id, string phase, string message)
        {
            ReportProgress(id, null, null, phase, message, null);
        }

        private void ReportInboxProgress(string chatId, string runId, string phase, string message, ChatActivity activity)
        { ReportProgress("inbox:" + chatId, chatId, runId, phase, message, activity); }

        private void ReportProgress(string id, string phase, string message, ChatActivity activity)
        {
            ReportProgress(id, null, activity == null ? null : activity.RunId, phase, message, activity);
        }

        private void ReportProgress(string id, string chatId, string runId, string phase, string message, ChatActivity activity,
            string editedMessageId = null)
        {
            if (_postMessageJson == null)
            {
                return;
            }

            _postMessageJson(JsonConvert.SerializeObject(new ProgressMessage
            {
                Type = "progress",
                Id = id,
                Payload = new ProgressPayload
                {
                    ChatId = chatId,
                    RunId = runId,
                    Phase = phase,
                    Message = message,
                    EditedMessageId = editedMessageId,
                    Activity = activity?.ModelProgress == null ? activity : null,
                    ModelProgress = activity?.ModelProgress
                }
            }));
        }

        private void ReportResourceChanged(object sender, ResourceAuthorityChangedEventArgs change)
        {
            if (_postMessageJson == null || change == null) return;
            ResourceChangedMessage[] overflow = null;
            lock (_resourceChangesSync)
            {
                if (_resourceChangesDisposed) return;
                var scope = change.ScopeId.ToString();
                ResourceChangedMessage pending;
                if (!_resourceChanges.TryGetValue(scope, out pending))
                {
                    if (_resourceChanges.Count >= 16) { overflow = _resourceChanges.Values.ToArray(); _resourceChanges.Clear(); }
                    pending = new ResourceChangedMessage { Scope = scope, Resources = new string[0] };
                    if (_resourceChanges.Count == 0) _resourceChangesTimer.Change(100, Timeout.Infinite);
                    _resourceChanges.Add(scope, pending);
                }
                var resources = pending.Resources.Concat(change.AffectedResources.Select(item => item.Uri)).Distinct().Take(65).ToArray();
                pending.AllInScope |= resources.Length > 64;
                pending.Resources = pending.AllInScope ? new string[0] : resources;
                if (change.Generation >= pending.Generation) { pending.Generation = change.Generation; pending.CommitId = change.CommitId; }
            }
            if (overflow != null) PostResourceChanges(overflow);
        }

        private void FlushResourceChanges()
        {
            ResourceChangedMessage[] messages;
            lock (_resourceChangesSync)
            {
                if (_resourceChangesDisposed) return;
                messages = _resourceChanges.Values.ToArray(); _resourceChanges.Clear();
            }
            PostResourceChanges(messages);
        }

        private void PostResourceChanges(IEnumerable<ResourceChangedMessage> messages)
        {
            foreach (var message in messages)
                try { BrowserResourcesChanged?.Invoke(message); _postMessageJson(JsonConvert.SerializeObject(message)); }
                catch { /* Advisory only; fresh requests still capture shared authority. */ }
        }

        private void ReportModelRequestDiagnostics(LlmRequestDiagnosticUpdate update)
        {
            if (_postMessageJson == null || update == null)
            {
                return;
            }

            _postMessageJson(JsonConvert.SerializeObject(new ModelRequestDiagnosticsMessage
            {
                Type = "modelDiagnostics",
                Payload = ModelRequestDiagnosticsDto.From(update)
            }));
        }

        private void ReportChatState(ChatStateResponse state)
        {
            if (_postMessageJson == null)
            {
                return;
            }

            _postMessageJson(JsonConvert.SerializeObject(new ChatStateMessage
            {
                Type = "chatState",
                Scope = state != null && state.Messages != null ? "full" : "catalog",
                Payload = state
            }));
        }

        private void ReportChatSelection(string requestId, ChatStateResponse shell)
        {
            if (_postMessageJson == null || shell == null) return;
            _postMessageJson(JsonConvert.SerializeObject(new ChatStateMessage
            {
                Type = "chatState", Id = requestId, Scope = "selection", Payload = shell
            }));
        }

        private static T Payload<T>(JToken payload) where T : class, new()
        {
            return payload == null ? new T() : (payload.ToObject<T>() ?? new T());
        }

        private static Dictionary<string, object> ToArguments(IDictionary<string, object> arguments)
        {
            return ToolArgumentNormalizer.NormalizeDictionary(arguments);
        }
    }
}
