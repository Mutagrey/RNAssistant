using RNAssistant.Application.Contracts;
using RNAssistant.Core.Tools;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;

namespace RNAssistant.Office
{
    public sealed partial class AssistantController
    {
        private readonly AppDataPaths _paths;
        private readonly SettingsService _settingsService;
        private readonly ChatStore _legacyChatStore;
        private readonly LegacyChatMigrationService _legacyChatMigration;
        private readonly ConversationJournalRouter _conversationRouter;
        private readonly DocumentAuthorityRegistry _documentAuthorityRegistry;
        internal IBrowserReadSource BrowserReadSource { get; private set; }
        internal WorkspaceFileService WorkspaceFiles { get; private set; }
        internal void SetExternalBrowserReadSource(IBrowserReadSource source) { BrowserReadSource = source; }
        internal RNAssistant.Core.Storage.AppDataPaths StoragePaths { get; }
        internal IReadOnlyList<RNAssistant.Application.Conversations.ConversationActiveSnapshot> ActiveChatRuns()
        { return new RNAssistant.Application.Conversations.ConversationActiveSnapshot[0]; }
        internal RNAssistant.Application.Conversations.AgentCommunicationService AgentCommunication { get; private set; }
        internal Func<string, string, Action<string, string, string, ChatActivity>, Action<ChatStateResponse>,
            RNAssistant.Application.Conversations.AgentConversationEndpoint> AgentEndpointFactory { get; set; }
        private Action<string, string, string, string, ChatActivity> _agentProgress;
        private Action<ChatStateResponse> _agentChanged;
        internal void ConfigureAgentCommunication(RNAssistant.Application.Conversations.AgentCommunicationService service,
            Action<string, string, string, string, ChatActivity> progress = null, Action<ChatStateResponse> changed = null)
        { AgentCommunication = service; _agentProgress = progress; _agentChanged = changed; }
        internal RNAssistant.Application.Conversations.AgentConversationEndpoint AgentEndpoint(string chatId, string viewId,
            Action<string, string, string, ChatActivity> progress, Action<ChatStateResponse> changed)
        { return AgentEndpointFactory?.Invoke(chatId, viewId, progress ?? ((run, phase, text, activity) => _agentProgress?.Invoke(chatId, run, phase, text, activity)), changed ?? _agentChanged) ??
            throw new NotSupportedException("Office endpoint requires the real controller."); }
        internal bool StopActiveChatRun(string chatId, string runId) { return false; }
        public AssistantController() : this(RNAssistant.Core.Storage.AppDataPaths.CreateDefault()) { }
        public AssistantController(RNAssistant.Core.Storage.AppDataPaths paths)
        {
            StoragePaths = paths;
            _paths = paths;
            _settingsService = new SettingsService(paths);
            _legacyChatStore = new ChatStore(paths, _settingsService.LoadStorageProtector);
            _documentAuthorityRegistry = new DocumentAuthorityRegistry(paths);
            _conversationRouter = new ConversationJournalRouter(paths,
                (host, key) => throw new NotSupportedException("The archive fixture requires its exact persisted scope."),
                _settingsService.LoadStorageProtector());
            _legacyChatMigration = new LegacyChatMigrationService(paths, _legacyChatStore,
                _conversationRouter, _documentAuthorityRegistry);
            _diagnosticLogs = new DiagnosticLogStore(paths.Root);
            var resources = new ResourceJournal(paths);
            WorkspaceFiles = new WorkspaceFileService(paths, resources, resources, resources);
        }
        internal event Action<LlmRequestDiagnosticUpdate> ModelRequestDiagnostics;
        public void PublishModelDiagnostics(LlmRequestDiagnosticUpdate update) { ModelRequestDiagnostics?.Invoke(update); }
        public Task InboxWorkersDrained { get { return Task.CompletedTask; } }
        public void StopInboxWorkers() { }
        public ChatResourceDraftResponse StageSelectionInput(string mode, string chatId) { return new ChatResourceDraftResponse(); }
        internal ChatAttachment StageBrowserVisualSelection(BrowserAnnotationCapture capture, BrowserAnnotationRequest request)
        { return new ChatAttachment(); }
        internal ChatStateResponse CreateBrowserChat(BrowserResolveRequest request) { throw new NotSupportedException(); }
        internal ArtifactTransferDownload OpenBrowserScreenshot(BrowserScreenshotRequest request, BrowserMediaCapture capture, Func<bool> current, CancellationToken token)
        { throw new NotSupportedException(); }
        internal ResourceDataCloseResponse CloseBrowserScreenshot(BrowserScreenshotRequest request) { throw new NotSupportedException(); }
        public ChatInboxResponse GetChatInbox(string chatId, IReadOnlyList<string> receiptOperationIds = null)
        {
            LastChatId = chatId;
            LastReceiptOperationIds = receiptOperationIds;
            return new ChatInboxResponse { ChatId = chatId };
        }
        public ChatInboxResponse StopChatInbox(string chatId, string stopId) { return GetChatInbox(chatId); }
        public ChatInboxResponse SubmitChatInput(SubmitChatInputPayload request, Action<string, string, string, ChatActivity> progress,
            Action<ChatStateResponse> changed)
        {
            LastChatText = request.Text;
            LastChatId = request.ChatId;
            LastResourceDraftIds = request.ResourceDraftIds ?? new List<string>();
            progress?.Invoke("run-input", "thinking", "Testing progress", new ChatActivity { Kind = "notice", Title = "Testing progress", Status = "running" });
            using (var stream = new RNAssistant.Core.ModelProtocol.ConversationStreamProgressProjector("attempt-input", false,
                body => progress?.Invoke("run-input", "model_progress", null, new ChatActivity {
                    ModelProgress = RNAssistant.Core.ModelProtocol.ConversationModelProgress.FromAttempt("run-input", "step-input", body) })))
                stream.OnUpdate(new RNAssistant.Core.Llm.LlmStreamUpdate { ContentDelta = "{\"message\":\"Hel" });
            changed?.Invoke(ChatState("Generated title", request.ChatId));
            return new ChatInboxResponse { ChatId = request.ChatId, Revision = 8,
                AcceptedInput = new ConversationInput { Id = "accepted-input", OperationId = request.OperationId, Text = request.Text } };
        }
        public ChatInboxResponse UpdateChatInput(UpdateChatInputPayload request, string action, Action<string, string, string, ChatActivity> progress,
            Action<ChatStateResponse> changed) { return GetChatInbox(request.ChatId); }
        public ChatInboxResponse ResumeChatInbox(string chatId, Action<string, string, string, ChatActivity> progress,
            Action<ChatStateResponse> changed) { return GetChatInbox(chatId); }

        public event EventHandler<ResourceAuthorityChangedEventArgs> ResourceAuthorityChanged;
        internal void RaiseResourceChange(ResourceAuthorityCommit commit)
        { ResourceAuthorityChanged?.Invoke(this, new ResourceAuthorityChangedEventArgs(commit)); }

        public string LastToolId { get; private set; }
        public string LastArgumentsJson { get; private set; }
        public bool LastDryRun { get; private set; }
        public string LastChatText { get; private set; }
        public string LastChatId { get; private set; }
        public IReadOnlyList<string> LastResourceDraftIds { get; private set; }
        public IReadOnlyList<string> LastReceiptOperationIds { get; private set; }
        public string LastResourceDraftId { get; private set; }
        public string LastResourceFileName { get; private set; }
        public string LastChatMode { get; private set; }
        public bool LastChatReasoning { get; private set; }
        public string LastRunId { get; private set; }
        public AppSettings LastSettings { get; private set; }
        public string LastApiKey { get; private set; }
        public string LastHistorySecret { get; private set; }
        public string LastModuleName { get; private set; }
        public string LastModuleUpload { get; private set; }
        public string LastModuleSourceHash { get; private set; }
        public string LastModuleHash { get; private set; }
        public string LastModuleType { get; private set; }
        public string LastVbaMutationId { get; private set; }
        public string LastVbaMutationCursor { get; private set; }
        public string LastContextKind { get; private set; }
        public string LastContextTitle { get; private set; }
        public string LastContextReference { get; private set; }
        public string LastContextText { get; private set; }
        public string LastToolsJson { get; private set; }
        public string LastToolDocumentationId { get; private set; }
        public string LastToolDocumentationRevision { get; private set; }
        public string LastSkillsJson { get; private set; }
        public string LastSkillReferenceId { get; private set; }
        public string LastSkillReferencePath { get; private set; }
        public string LastSkillReferenceUpload { get; private set; }
        public string LastDocumentHost { get; private set; }
        public string LastHtmlPath { get; private set; }
        public string LastHtmlDataName { get; private set; }
        public string LastHtmlSourceResourceUri { get; private set; }
        public string LastExpectedHtmlArtifactId { get; private set; }
        public string LastArtifactViewerResourceUri { get; private set; }
        public string LastArtifactViewerCursor { get; private set; }
        public string LastArtifactViewerDocumentId { get; private set; }
        public string LastTrajectoryCursor { get; private set; }
        public string LastTrajectoryView { get; private set; }
        public string LastDiagnosticsWorkspaceId { get; private set; }
        public string LastTrajectorySearch { get; private set; }
        public string LastTrajectoryVisibility { get; private set; }
        public IReadOnlyList<string> LastTrajectoryEventTypes { get; private set; }
        public string LastTrajectoryExportRedaction { get; private set; }
        public bool LastTrajectoryExportCas { get; private set; }
        internal ManualResetEventSlim RunToolEntered { get; set; }
        internal ManualResetEventSlim RunToolRelease { get; set; }
        internal ManualResetEventSlim RunEntered { get; set; }
        internal ManualResetEventSlim RunRelease { get; set; }
        internal Action NavigationWork { get; set; }
        internal Action<CancellationToken> ArtifactReadWork { get; set; }
        internal Func<string, ChatStateResponse> CurrentDocumentChatSelection { get; set; }

        public InitResponse Initialize(bool includeChatState = true)
        {
            return new InitResponse
            {
                DetailDeferred = !includeChatState,
                Host = "Excel",
                Title = "Harness.xlsx"
            };
        }
        public ChatCatalogResponse ListChats() { return ChatCatalogState(); }
        internal ChatStateResponse PendingChat { get; set; }
        public ChatStateResponse GetChatState(string chatId = null)
        {
            LastChatId = chatId;
            if (PendingChat != null && PendingChat.ActiveChatId == chatId) return PendingChat;
            return ChatState(null, chatId);
        }
        public ChatStateResponse GetChatDetail(string chatId, Action<string, long> reportStage = null)
        { reportStage?.Invoke("load", 0); return GetChatState(chatId); }
        public ChatMessagePageDto GetPreviousChatMessages(string chatId, int beforeIndex)
        {
            LastChatId = chatId;
            return new ChatMessagePageDto { ChatId = chatId,
                StartIndex = Math.Max(0, beforeIndex), TotalCount = 0,
                Messages = new ChatMessageViewDto[0] };
        }
        internal Exception TrajectoryFailure { get; set; }
        public ChatTrajectoryResponse GetChatTrajectory(ChatTrajectoryRequest request, System.Threading.CancellationToken token = default(System.Threading.CancellationToken))
        {
            if (TrajectoryFailure != null) throw TrajectoryFailure;
            LastDiagnosticsWorkspaceId = request?.WorkspaceId;
            LastChatId = request == null ? null : request.ChatId;
            LastTrajectoryView = request == null ? null : request.View;
            LastTrajectoryCursor = request == null ? null : request.Cursor;
            LastTrajectorySearch = request == null ? null : request.Search;
            LastTrajectoryVisibility = request == null ? null : request.Visibility;
            LastTrajectoryEventTypes = request == null
                ? (IReadOnlyList<string>)new string[0]
                : request.EventTypes ?? new List<string>();
            return new ChatTrajectoryResponse { ChatId = LastChatId, WorkspaceId = LastDiagnosticsWorkspaceId, Revision = 1, Events = new SessionEventDto[0], Rows = new TrajectoryViewRowDto[0] };
        }
        public Task<ChatTrajectoryExportResponse> ExportChatTrajectoryAsync(ChatTrajectoryExportRequest request, CancellationToken token)
        {
            LastDiagnosticsWorkspaceId = request?.WorkspaceId;
            LastChatId = request == null ? null : request.ChatId;
            LastTrajectoryView = request == null ? null : request.View;
            LastTrajectorySearch = request == null ? null : request.Search;
            LastTrajectoryVisibility = request == null ? null : request.Visibility;
            LastTrajectoryEventTypes = request == null
                ? (IReadOnlyList<string>)new string[0]
                : request.EventTypes ?? new List<string>();
            LastTrajectoryExportRedaction = request == null ? null : request.RedactionMode;
            LastTrajectoryExportCas = request != null && request.IncludeCasPayloads == true;
            return Task.FromResult(new ChatTrajectoryExportResponse
            {
                ChatId = LastChatId,
                FileName = "trajectory.zip",
                WorkspaceId = LastDiagnosticsWorkspaceId,
                ContentType = "application/zip",
                Data = new ResourceDownloadOpenResponse { LeaseId = new string('a', 64),
                    Url = "https://rnassistant.local-resource/v1/download/" + new string('a', 64), MaxChunkBytes = 262144,
                    Payload = new PayloadRef(new string('b', 64), 100, "application/zip") },
                RedactionMode = LastTrajectoryExportRedaction,
                CasPayloadsIncluded = LastTrajectoryExportCas
            });
        }
        public Task<ModelContextResponse> GetModelContextAsync(ModelContextQuery query, CancellationToken token)
        { return Task.FromResult(new ModelContextResponse { ChatId = query.ChatId }); }
        public Task<ChatFollowUpResponse> GetChatFollowUpAsync(ChatFollowUpRequest request, CancellationToken token)
        { throw new NotSupportedException("Follow-up generation is exercised with the real controller in MockDemo."); }
        public Task<ModelContextPayloadResponse> GetModelContextPayloadAsync(ModelContextPayloadQuery query, CancellationToken token)
        { return Task.FromResult(new ModelContextPayloadResponse { ChatId = query.ChatId, EventId = query.EventId }); }

        public Task<ChatEventPayloadResponse> GetChatEventPayloadAsync(ChatEventPayloadRequest request, CancellationToken cancellationToken)
        {
            LastDiagnosticsWorkspaceId = request.WorkspaceId;
            LastChatId = request.ChatId;
            return Task.FromResult(new ChatEventPayloadResponse { ChatId = request.ChatId, WorkspaceId = request.WorkspaceId, EventId = request.EventId,
                Sha256 = new string('b', 64), ByteLength = 2, ReturnedCharacters = 2, ContentType = "application/json",
                Data = new ResourceDownloadOpenResponse { LeaseId = new string('a', 64),
                    Url = "https://rnassistant.local-resource/v1/download/" + new string('a', 64), MaxChunkBytes = 262144,
                    Payload = new PayloadRef(new string('b', 64), 2, "text/plain; charset=utf-8") } });
        }
        public ChatStateResponse CreateChat(string title) { NavigationWork?.Invoke(); return ChatState(title); }
        public ChatStateResponse CreateDocumentChat(string title, string host, string documentKey, string documentTitle, string documentPath)
        {
            NavigationWork?.Invoke();
            LastDocumentHost = host;
            return ChatState(title, documentKey);
        }
        public ChatStateResponse SelectChat(string chatId, Action<ChatStateResponse> selected = null,
            Action<string, long> reportStage = null)
        {
            NavigationWork?.Invoke();
            reportStage?.Invoke("load", 0);
            selected?.Invoke(new ChatStateResponse { ActiveChatId = chatId, DetailDeferred = true });
            return ChatState(null, chatId);
        }
        public ChatStateResponse TrySelectCurrentDocumentChat(string chatId)
        {
            return CurrentDocumentChatSelection == null ? null : CurrentDocumentChatSelection(chatId);
        }
        public OpenDocumentResponse OpenDocument(string chatId, string confirmedPath) { NavigationWork?.Invoke(); return new OpenDocumentResponse { Path = string.Empty, Launched = false }; }
        internal OpenFolderResponse OpenFolder(OpenFolderPayload target)
        {
            NavigationWork?.Invoke();
            return new OpenFolderResponse { Dispatched = true };
        }
        public ChatStateResponse ActivateDocument(string documentKey) { NavigationWork?.Invoke(); return ChatState(null, documentKey); }
        public ChatStateResponse DeleteDocument(string host, string documentKey)
        {
            LastDocumentHost = host;
            return ChatState(host, documentKey);
        }
        public ChatStateResponse RenameChat(string chatId, string title) { return ChatState(title, chatId); }
        public RNAssistant.Application.Contracts.ChangeChatGroupResponse ChangeChatGroup(RNAssistant.Application.Contracts.ChangeChatGroupRequest request)
        { throw new InvalidOperationException("Office group controller requires Windows evidence; use the shared domain in this harness."); }
        public ChatPreferenceResponse SetChatModel(string chatId, string model)
        { NavigationWork?.Invoke(); return new ChatPreferenceResponse { ChatId = chatId, Model = model, Mode = "chat" }; }
        public ChatStateResponse SetChatMutationPolicy(string chatId, RNAssistant.Core.Services.MutationPolicy policy)
        { var response = ChatState(null, chatId); response.MutationPolicy = policy; return response; }
        public ChatStateResponse SetChatMode(string chatId, string mode)
        {
            NavigationWork?.Invoke();
            LastChatId = chatId;
            LastChatMode = mode;
            var state = ChatState(null, chatId);
            state.ActiveChatMode = mode;
            return state;
        }
        public ChatPreferenceResponse SetChatReasoning(string chatId, bool enabled)
        {
            NavigationWork?.Invoke();
            LastChatId = chatId;
            LastChatReasoning = enabled;
            return new ChatPreferenceResponse { ChatId = chatId, Mode = "chat", ReasoningEnabled = enabled };
        }
        public ChatStateResponse ClearChat(string chatId) { return ChatState(null, chatId); }
        public Task<ChatStateResponse> CompactChatContextAsync(string chatId = null, Action<string, string, ChatActivity> progress = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastChatId = chatId;
            if (progress != null) progress("compacted", "Context compacted", new ChatActivity { Kind = "compaction", Title = "Context compacted", Status = "completed" });
            return Task.FromResult(ChatState(null, chatId));
        }
        public ChatStateResponse DeleteChat(string chatId) { return ChatState(null, chatId); }
        public bool CancelChatRun(string chatId, string runId) { LastChatId = chatId; return !string.IsNullOrWhiteSpace(runId); }
        public ChatStateResponse DeleteMessage(string id, int index, string chatId = null) { return ChatState(id, chatId); }
        public ChatStateResponse ForkChat(string id, int index, string chatId = null) { return ChatState(id, chatId); }
        public Task<ChatStateResponse> EditMessageAsync(
            string text,
            string id,
            int index,
            string chatId = null,
            Action<string, string, ChatActivity> progress = null,
            Action<ChatStateResponse> chatStateChanged = null,
            CancellationToken cancellationToken = default(CancellationToken),
            string runId = null,
            Action<string, string> messageEdited = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastChatText = text;
            LastChatId = chatId;
            messageEdited?.Invoke(chatId, id);
            if (progress != null)
            {
                progress("thinking", "Testing edit progress", new ChatActivity { Kind = "notice", Title = "Testing edit progress", Status = "running" });
            }
            if (chatStateChanged != null)
            {
                chatStateChanged(ChatState("Edited title", chatId));
            }
            return Task.FromResult(ChatState(id, chatId));
        }
        public ChatStateResponse UpdateMessageActivityData(string messageId, string dataJson, string chatId = null) { return ChatState(messageId, chatId); }
        internal BrowserSourcePage ReadBrowserSource(BrowserSourceRequest request, BrowserTargetDescriptor target, CancellationToken token)
        { throw new InvalidOperationException("Source is not configured by this fixture."); }
        internal RNAssistant.Application.BrowserContentSession OpenBrowserContent(BrowserTargetDescriptor target, CancellationToken token)
        { throw new NotSupportedException("Native document content is checked with the real controller adapter."); }
        internal BrowserResolveResult ResolveBrowserLocator(BrowserResolveRequest request)
        { return RNAssistant.Application.BrowserTargetResolver.ResolveLocalLocator(request.OwnerScope, request.Locator, BrowserTargets(request.OwnerScope)); }
        internal BrowserVersionState BrowserVersionState(BrowserVersionRequest request) { throw new InvalidOperationException("Document versions are not configured by this fixture."); }
        internal HtmlProjectImportResult CopyBrowserProject(BrowserProjectTransferRequest request, CancellationToken token) { throw new NotSupportedException(); }
        internal BrowserHtmlExportResponse PrepareBrowserHtmlExport(BrowserProjectTransferRequest request, CancellationToken token) {
            LastChatId = request.Target.OwnerScope.ChatId;
            return new BrowserHtmlExportResponse { ChatId = LastChatId, Target = request.Target,
                Source = new ResourceDownloadOpenResponse { LeaseId = new string('a',64), Url = "https://rnassistant.local-resource/v1/download/" + new string('a',64),
                    Payload = new PayloadRef(new string('b',64), 42, "application/json"), MaxChunkBytes = 256 * 1024 },
                ResourceExport = new HtmlResourceExport { Bindings = new HtmlResourceExportBinding[0] } };
        }
        internal ArtifactTransferDownload ExportBrowserProject(BrowserProjectTransferRequest request, CancellationToken token) { throw new NotSupportedException(); }
        internal ResourceDataCloseResponse CloseBrowserProjectTransfer(BrowserProjectTransferRequest request) { throw new NotSupportedException(); }
        internal SourceComparisonDto CompareBrowserSources(BrowserSourceComparisonRequest request) { throw new InvalidOperationException("Document comparison is not configured by this fixture."); }
        internal BrowserVersionPage BrowserVersions(BrowserVersionRequest request) { throw new InvalidOperationException("Document versions are not configured by this fixture."); }
        internal BrowserVersionResult BrowserVersionCommand(BrowserVersionCommand request, CancellationToken token) { throw new InvalidOperationException("Document versions are not configured by this fixture."); }
        public SettingsResponse GetSettings() { return new SettingsResponse { Settings = SettingsControlsDto.From(new AppSettings()), HasApiKey = false, HasHistorySecret = false }; }
        internal Func<CasHealthResponse> CasHealthOverride { get; set; }
        internal Func<CasGarbageCollectionResponse> CasCollectionOverride { get; set; }
        internal Func<InitResponse> RuntimeClearOverride { get; set; }
        public CasHealthResponse GetCasHealth() { return CasHealthOverride?.Invoke() ?? new CasHealthResponse { Healthy = true, ReachabilityComplete = true, CanGarbageCollect = true }; }
        public CasGarbageCollectionResponse CollectCasGarbage() { return CasCollectionOverride?.Invoke() ?? new CasGarbageCollectionResponse { Completed = true, Health = GetCasHealth() }; }
        public ApplicationBackupResponse CreateApplicationBackup(ApplicationBackupRequest request) { return new ApplicationBackupResponse { Format = CasMaintenanceService.ApplicationBackupFormat, Destination = request.Path }; }
        public ApplicationRestoreResponse RestoreApplicationBackup(ApplicationRestoreRequest request) { return new ApplicationRestoreResponse { Format = CasMaintenanceService.ApplicationBackupFormat, Destination = request.DestinationPath, IndexRebuilt = true, RestartRequired = true }; }
        internal Func<CancellationToken, Task<ModelCatalogResponse>> ModelCatalogWork { get; set; }
        public Task<ModelCatalogResponse> GetModelCatalogAsync(ModelCatalogPayload request, CancellationToken token)
        {
            NavigationWork?.Invoke();
            token.ThrowIfCancellationRequested();
            return ModelCatalogWork != null ? ModelCatalogWork(token) : Task.FromResult(new ModelCatalogResponse { Catalog = new JObject() });
        }

        public SaveSettingsPayload LastSettingsRequest { get; private set; }

        public SettingsResponse SaveSettings(SaveSettingsPayload request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LastSettingsRequest = request;
            LastSettings = request.Settings.ApplyTo(new AppSettings());
            LastApiKey = request.ApiKey;
            LastHistorySecret = request.HistorySecret;
            return GetSettings();
        }

        public Task<PromptSourceReadResponse> ReadPromptSourceAsync(PromptSourceReadRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(new PromptSourceReadResponse { Type = PromptSourceReadResponse.ContractType,
            ContractVersion = 1, ChatId = request.ChatId, Resource = request.Resource }); }
        public ResourceUploadOpenResponse BeginPromptMutationUpload(PromptMutationUploadRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return new ResourceUploadOpenResponse(); }
        public ResourceDataCloseResponse CancelPromptMutationUpload(ResourceUploadLeaseRequest request)
        { return new ResourceDataCloseResponse { Closed = true }; }

        public ModelDiagnosticCatalogDto GetModelDiagnosticScenarios()
        { return Services.ModelDiagnosticsService.Catalog(new AppSettings { BaseUrl = "http://fixture", Model = "scripted" }); }

        public Task<ModelDiagnosticRunDto> RunModelDiagnosticAsync(RunModelDiagnosticRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new ModelDiagnosticRunDto { ScenarioRevision = ModelDiagnosticScenarios.Revision,
                Seed = request.Seed, Exchanges = new List<ModelDiagnosticExchangeDto> { new ModelDiagnosticExchangeDto {
                    Result = new ModelDiagnosticResult { ScenarioId = request.ScenarioId, Model = request.Model,
                        ExecutionKind = ModelDiagnosticExecutionKind.Synthetic, Verdict = ModelDiagnosticVerdict.Inconclusive } } } });
        }

        public InitResponse ClearRuntimeData() { return RuntimeClearOverride?.Invoke() ?? Initialize(); }
        public ToolLibraryResponse GetTools() { return EmptyToolLibrary(); }
        public Task<ToolLibraryDocumentationResponse> GetToolDocumentationAsync(ToolLibraryDocumentationRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request == null || request.Type != ToolLibraryDocumentationRequest.ContractType || request.ContractVersion != 1 ||
                string.IsNullOrWhiteSpace(request.ChatId)) throw new InvalidOperationException("Unsupported Tool Library documentation contract.");
            LastToolDocumentationId = request.ToolId; LastToolDocumentationRevision = request.ExpectedRevision;
            return Task.FromResult(new ToolLibraryDocumentationResponse { Type = ToolLibraryDocumentationResponse.ContractType, ContractVersion = 1,
                ChatId = request.ChatId, ToolId = request.ToolId, Revision = request.ExpectedRevision,
                Resource = new ResourceRef("rna://catalog/builtin-tools-excel/" + request.ToolId + "/documentation", "exact-docs"),
                Data = new ResourceDownloadOpenResponse { LeaseId = new string('a', 64), Url = "https://rnassistant.local-resource/v1/download/" + new string('a', 64),
                    MaxChunkBytes = 262144, Payload = new PayloadRef(new string('b', 64), 2, "text/markdown; charset=utf-8") } });
        }
        public Task<ToolSourceReadResponse> ReadToolSourceAsync(ToolSourceReadRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastChatId = request.ChatId;
            return Task.FromResult(new ToolSourceReadResponse { Type = ToolSourceReadResponse.ContractType, ContractVersion = 1,
                ChatId = request.ChatId, ToolId = request.ToolId, Revision = request.ExpectedRevision,
                Sources = new List<ResourceRef> { new ResourceRef("rna://catalog/tools/" + request.ToolId + "/source", "exact") },
                Data = new ResourceDownloadOpenResponse { LeaseId = new string('a', 64), Url = "https://rnassistant.local-resource/v1/download/" + new string('a', 64),
                    MaxChunkBytes = 262144, Payload = new PayloadRef(new string('b', 64), 2, "application/json; charset=utf-8") } });
        }
        public ResourceUploadOpenResponse BeginToolMutationUpload(ToolMutationUploadRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastChatId = request.ChatId;
            return new ResourceUploadOpenResponse { LeaseId = new string('a', 64), ByteLength = request.ByteLength,
                Url = "https://rnassistant.local-resource/v1/upload/" + new string('a', 64), MaxChunkBytes = 262144 };
        }
        public ResourceDataCloseResponse CancelToolMutationUpload(ResourceUploadLeaseRequest request)
        { LastChatId = request.ChatId; return new ResourceDataCloseResponse { Closed = true }; }
        public Task<ToolLibraryMutationResponse> SaveToolsAsync(ToolMutationWriteRequest payload, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LastToolsJson = JsonConvert.SerializeObject(payload);
            return Task.FromResult(new ToolLibraryMutationResponse
            {
                Type = ToolLibraryMutationResponse.ContractType,
                ContractVersion = ToolLibraryResponse.CurrentContractVersion,
                Results = new List<ToolMutationResultDto>(),
                Library = EmptyToolLibrary()
            });
        }

        public VbaToolPackageResponse InstallVbaTool(string id, bool dryRun)
        {
            LastToolId = id;
            LastDryRun = dryRun;
            return new VbaToolPackageResponse
            {
                Result = new VbaPackageResultDto
                {
                    ContractVersion = 1,
                    Status = "ok",
                    Success = true,
                    Message = "installed",
                    Effect = "verified_change"
                },
                Tools = EmptyToolLibrary()
            };
        }

        public VbaToolPackageResponse UninstallVbaTool(string id)
        {
            LastToolId = id;
            return new VbaToolPackageResponse
            {
                Result = new VbaPackageResultDto
                {
                    ContractVersion = 1,
                    Status = "ok",
                    Success = true,
                    Message = "uninstalled",
                    Effect = "verified_change"
                },
                Tools = EmptyToolLibrary()
            };
        }

        public SkillLibraryResponse GetSkills()
        {
            return EmptySkillLibrary();
        }

        public ResourceUploadOpenResponse BeginSkillMutationUpload(SkillMutationUploadRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastChatId = request.ChatId;
            return new ResourceUploadOpenResponse { LeaseId = new string('a', 64), ByteLength = request.ByteLength,
                Url = "https://rnassistant.local-resource/v1/upload/" + new string('a', 64), MaxChunkBytes = 262144 };
        }
        public ResourceDataCloseResponse CancelSkillMutationUpload(ResourceUploadLeaseRequest request)
        { LastChatId = request.ChatId; return new ResourceDataCloseResponse { Closed = true }; }
        public Task<SkillLibraryMutationResponse> SaveSkillsAsync(SkillMutationWriteRequest payload, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LastSkillsJson = JsonConvert.SerializeObject(payload);
            return Task.FromResult(new SkillLibraryMutationResponse
            {
                Type = SkillLibraryMutationResponse.ContractType,
                ContractVersion = SkillLibraryResponse.CurrentContractVersion,
                Results = new List<SkillMutationResultDto>(),
                Library = EmptySkillLibrary()
            });
        }
        public Task<SkillSourceReadResponse> ReadSkillSourceAsync(
            SkillSourceReadRequest payload, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LastChatId = payload.ChatId;
            LastSkillReferenceId = payload == null ? null : payload.SkillId;
            LastSkillReferencePath = payload == null ? null : payload.Path;
            return Task.FromResult(new SkillSourceReadResponse { Type = SkillSourceReadResponse.ContractType,
                ContractVersion = 1, ChatId = payload.ChatId, SkillId = payload.SkillId, PackageRevision = payload.ExpectedPackageRevision, Path = payload.Path,
                Reference = new SkillReferenceDto { Path = payload.Path, Revision = "ref", ByteLength = 9 }, TotalCharacters = 9,
                Resource = new ResourceRef("rna://catalog/skills/common.review/reference/rules.md", "r_published"),
                Data = new ResourceDownloadOpenResponse { LeaseId = new string('a', 64),
                    Payload = new PayloadRef(new string('b', 64), 9, "text/markdown; charset=utf-8") } });
        }
        public Task<SkillReferenceResponse> SaveSkillReferenceAsync(SkillMutationWriteRequest payload, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LastSkillReferenceUpload = JsonConvert.SerializeObject(payload);
            return Task.FromResult(SkillReferenceResult("common.review", "references/rules.md", false, "update_reference"));
        }
        public SkillReferenceResponse DeleteSkillReference(
            SkillReferencePayload payload)
        {
            LastSkillReferenceId = payload == null ? null : payload.SkillId;
            LastSkillReferencePath = payload == null ? null : payload.Path;
            return SkillReferenceResult(
                LastSkillReferenceId, LastSkillReferencePath,
                true, "delete_reference");
        }
        private static SkillReferenceResponse SkillReferenceResult(
            string skillId, string path,
            bool deleted, string operation)
        {
            var reference = deleted ? null : new SkillReferenceDto
            {
                Path = path,
                Revision = "ref",
                ByteLength = 0
            };
            return new SkillReferenceResponse
            {
                Type = SkillReferenceResponse.ContractType,
                ContractVersion = SkillLibraryResponse.CurrentContractVersion,
                Result = new SkillMutationResultDto
                {
                    Type = "rnassistant.skillMutationResult",
                    ContractVersion = SkillLibraryResponse.CurrentContractVersion,
                    Status = "ok",
                    Message = "ok",
                    Dispatch = deleted ? "may_have_dispatched" : "not_dispatched",
                    Effect = deleted ? "verified_change" : "none",
                    Id = skillId,
                    Operation = operation,
                    ReferencePath = path,
                    Revision = "package",
                    PreviousRevision = "package",
                    Changed = deleted
                },
                Skill = new SkillPackageDto
                {
                    Revision = "package",
                    Id = skillId,
                    Host = "Common",
                    Name = skillId,
                    Description = "stub",
                    Version = "1.0.0",
                    Body = SkillBodyMetadataDto.From("# Stub"),
                    Enabled = true,
                    BuiltIn = false,
                    References = deleted
                        ? new List<SkillReferenceDto>()
                        : new List<SkillReferenceDto> { reference }
                },
                Path = path,
                Deleted = deleted,
                Reference = reference
            };
        }

        private static SkillLibraryResponse EmptySkillLibrary()
        {
            return new SkillLibraryResponse
            {
                Type = SkillLibraryResponse.ContractType,
                ContractVersion = SkillLibraryResponse.CurrentContractVersion,
                Skills = new List<SkillPackageDto>()
            };
        }

        private static ToolLibraryResponse EmptyToolLibrary()
        {
            return new ToolLibraryResponse
            {
                Type = ToolLibraryResponse.ContractType,
                ContractVersion = ToolLibraryResponse.CurrentContractVersion,
                Tools = new List<ToolLibraryItemDto>()
            };
        }
        public ChatStateResponse ConfirmAgentTool(string pendingId, string chatId = null) { return ChatState(pendingId, chatId); }
        public Task<ChatStateResponse> ConfirmAgentToolAsync(
            string pendingId,
            string chatId = null,
            Action<string, string, ChatActivity> progress = null,
            CancellationToken cancellationToken = default(CancellationToken),
            string runId = null,
            Action<ChatStateResponse> chatStateChanged = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunEntered?.Set();
            RunRelease?.Wait(cancellationToken);
            LastChatId = chatId;
            LastRunId = runId;
            if (progress != null)
            {
                progress("executing", "Testing confirm", new ChatActivity { Kind = "tool", Title = pendingId, Status = "running" });
            }
            if (chatStateChanged != null)
            {
                chatStateChanged(ChatState("Confirmed artifact", chatId));
            }
            return Task.FromResult(ChatState(pendingId, chatId));
        }
        public ChatStateResponse CancelAgentTool(string pendingId, string chatId = null) { return ChatState(pendingId, chatId); }
        public AgentArsenalResponse GetAgentArsenal(AgentArsenalPayload query)
        { return new AgentArsenalResponse { ChatId = query.ChatId }; }

        public PromptContextInspectorResponse InspectPromptContext(string chatId, string text, IReadOnlyList<string> resourceDraftIds, bool includeRaw, bool fullRaw = false)
        {
            return new PromptContextInspectorResponse
            {
                ChatId = chatId,
                Mode = "agent",
                Model = "test-model",
                UsedTokens = 10,
                InputLimitTokens = 100,
                ContextWindowTokens = 128,
                ReservedOutputTokens = 20,
                SafetyTokens = 8,
                RemainingInputTokens = 90,
                Percent = 10,
                Estimated = true,
                Sections = new PromptContextSectionDto[0],
                RawRequestJson = includeRaw ? "must not cross bridge" : null,
                RawData = includeRaw ? new ResourceDownloadOpenResponse { LeaseId = "inspector-download" } : null
            };
        }
        public VbaProjectResponse GetVbaProject() { return new VbaProjectResponse { Result = ToolRunResult.Ok("ok") }; }
        public Task<VbaEditorReadResponse> GetVbaModuleAsync(VbaEditorReadRequest request, CancellationToken token)
        {
            LastModuleName = request.ModuleName; LastChatId = request.ChatId;
            return Task.FromResult(new VbaEditorReadResponse { ChatId = request.ChatId, ModuleName = request.ModuleName,
                ComponentType = "StdModule", TotalCharacters = 0, CodeSha256 = new string('b', 64),
                Resource = new ResourceRef("rna://vba/doc/component/key", "r_snapshot"),
                Data = new ResourceDownloadOpenResponse { LeaseId = new string('a', 64),
                    Url = "https://rnassistant.local-resource/v1/download/" + new string('a', 64), MaxChunkBytes = 262144,
                    Payload = new PayloadRef(new string('c', 64), 0, "text/plain; charset=utf-8") } });
        }
        public VbaMutationQueryResponse GetVbaMutations(VbaMutationQueryPayload request)
        {
            LastVbaMutationCursor = request == null ? null : request.Cursor;
            return new VbaMutationQueryResponse { View = "vba-mutations", Rows = new VbaMutationRowDto[0] };
        }
        public ToolResultPresentationDto ReadToolResultPresentation(ToolResultPresentationRequest request)
        { return new ToolResultPresentationDto { ChatId = request.ChatId, RunId = request.RunId, ToolCallId = request.ToolCallId }; }

        internal string ReadRetainedPatchSource(ResourceRef reference, int maximum, string workspaceId = null)
        { throw new InvalidOperationException("No retained source in bridge stub."); }
        internal IReadOnlyList<RNAssistant.Core.Tools.ResolvedTextEdit> ReadRetainedPatchFragments(ResourceRef reference, ResourceRef after, RNAssistant.Core.Tools.TextPatch patch, string workspaceId = null)
        { throw new InvalidOperationException("No retained source in bridge stub."); }

        public RunChangesDto ReadRunChanges(RunChangesRequest request)
        {
            return new RunChangesDto { ChatId = request.ChatId, RunId = request.RunId };
        }

        public VbaMutationDetailResponse GetVbaMutationDetail(string mutationId)
        {
            LastVbaMutationId = mutationId;
            return new VbaMutationDetailResponse { MutationId = mutationId, Components = new VbaMutationComponentDto[0] };
        }

        public ResourceUploadOpenResponse BeginVbaModuleUpload(VbaEditorUploadRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastChatId = request.ChatId;
            return new ResourceUploadOpenResponse { LeaseId = new string('a', 64), ByteLength = request.ByteLength,
                Url = "https://rnassistant.local-resource/v1/upload/" + new string('a', 64), MaxChunkBytes = 262144 };
        }

        public ResourceDataCloseResponse CancelVbaModuleUpload(ResourceUploadLeaseRequest request)
        {
            LastChatId = request.ChatId; LastModuleUpload = request.LeaseId;
            return new ResourceDataCloseResponse { Closed = true };
        }

        public Task<ToolRunResult> SaveVbaModuleAsync(VbaModulePayload request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastChatId = request.ChatId;
            LastModuleName = request.ModuleName; LastModuleUpload = request.UploadLeaseId;
            LastModuleHash = request.ExpectedCodeSha256; LastModuleSourceHash = request.SourceSha256;
            return Task.FromResult(ToolRunResult.Ok("saved"));
        }

        public Task<ToolRunResult> CreateVbaModuleAsync(VbaCreateModulePayload request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); LastChatId = request.ChatId;
            LastModuleName = request.ModuleName; LastModuleType = request.ComponentType;
            LastModuleUpload = request.UploadLeaseId; LastModuleSourceHash = request.SourceSha256;
            return Task.FromResult(ToolRunResult.Ok("created"));
        }

        public ToolRunResult DeleteVbaModule(string moduleName)
        {
            LastModuleName = moduleName;
            return ToolRunResult.Ok("deleted");
        }

        public ToolRunResult RestoreVbaBackup(string backupId, string moduleName) { return ToolRunResult.Ok("restored"); }
        public ToolRunResult RunVbaMacro(string macroName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastModuleName = macroName;
            return ToolRunResult.Ok("ran macro");
        }
        public ResourceDataOpenResponse OpenResourceData(ResourceDataOpenRequest request, CancellationToken cancellationToken = default(CancellationToken)) { return new ResourceDataOpenResponse(); }
        public ResourceDataCloseResponse CloseResourceData(ResourceDataCloseRequest request) { return new ResourceDataCloseResponse { Closed = true }; }
        internal IReadOnlyList<BrowserTargetDescriptor> BrowserTargets(BrowserOwnerScope owner, string suggestionsPrefix = null, int? suggestionsLimit = null)
        { return new BrowserTargetDescriptor[0]; }
        public HtmlWorkspaceResponse GetHtmlWorkspace(string chatId = null) { return new HtmlWorkspaceResponse { ActiveChatId = chatId ?? string.Empty, Workspace = HtmlWorkspaceDto.From(null) }; }
        public Task<HtmlWorkspaceSourceResponse> ReadHtmlWorkspaceSourceAsync(HtmlWorkspaceSourceRequest request, CancellationToken token) { token.ThrowIfCancellationRequested(); LastChatId = request.ChatId; return Task.FromResult(new HtmlWorkspaceSourceResponse { ChatId = request.ChatId, Resource = request.Resource }); }
        public ResourceUploadOpenResponse BeginHtmlWorkspaceMutationUpload(HtmlWorkspaceMutationUploadRequest request, CancellationToken token) { token.ThrowIfCancellationRequested(); LastChatId = request.ChatId; return new ResourceUploadOpenResponse(); }
        public ResourceDataCloseResponse CancelHtmlWorkspaceMutationUpload(ResourceUploadLeaseRequest request) { LastChatId = request.ChatId; return new ResourceDataCloseResponse { Closed = true }; }
        public HtmlWorkspaceResponse SaveHtmlWorkspaceFile(HtmlWorkspaceFilePayload request, CancellationToken token) { token.ThrowIfCancellationRequested(); LastChatId = request.ChatId; return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId, Workspace = HtmlWorkspaceDto.From(new HtmlWorkspace { ActiveFileId = request.Path ?? string.Empty }) }; }
        public HtmlWorkspaceResponse SaveHtmlWorkspaceData(HtmlWorkspaceDataPayload request, CancellationToken token) { token.ThrowIfCancellationRequested(); LastChatId = request.ChatId; return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId, Workspace = HtmlWorkspaceDto.From(null) }; }
        public ArtifactCatalogResponse ListArtifactCatalog(ArtifactCatalogRequest request, System.Threading.CancellationToken token = default(System.Threading.CancellationToken))
        { LastChatId = request.ChatId; return new ArtifactCatalogResponse { ChatId = request.ChatId }; }
        public ArtifactLibraryPageResponse GetArtifactLibraryPage(ArtifactLibraryPageRequest request)
        { LastChatId = request.ChatId; return new ArtifactLibraryPageResponse { ChatId = request.ChatId }; }
        public ArtifactLibraryHistoryResponse GetArtifactLibraryHistory(ArtifactLibraryHistoryRequest request)
        { LastChatId = request.ChatId; return new ArtifactLibraryHistoryResponse { ChatId = request.ChatId }; }
        public ArtifactTransferDownload ExportArtifact(ArtifactTransferRequest request, System.Threading.CancellationToken token)
        { LastChatId = request.ChatId; return new ArtifactTransferDownload(); }
        public RNAssistant.Application.Contracts.HtmlProjectImportResult CreateHtmlProjectFromArtifact(
            HtmlProjectImportRequest request, System.Threading.CancellationToken token)
        {
            LastChatId = request.ChatId; LastArtifactViewerDocumentId = request.DocumentId; LastArtifactViewerResourceUri = request.ResourceUri;
            return new RNAssistant.Application.Contracts.HtmlProjectImportResult {
                Status = RNAssistant.Application.Contracts.HtmlProjectImportStatus.Created, Backing = request.Backing,
                WorkspaceId = "ws_imported", RootPath = "/managed/imported", EntryPath = "index.html", Name = "Imported HTML" };
        }
        public ChatStateResponse CopyArtifact(ArtifactTransferRequest request, System.Threading.CancellationToken token)
        { LastChatId = request.ChatId; return new ChatStateResponse { ActiveChatId = request.ChatId }; }
        public ChatStateResponse ImportArtifact(ArtifactTransferRequest request, System.Threading.CancellationToken token)
        { LastChatId = request.ChatId; return new ChatStateResponse { ActiveChatId = request.ChatId }; }
        public ResourceUploadOpenResponse BeginArtifactImport(ResourceUploadOpenRequest request, System.Threading.CancellationToken token)
        { LastChatId = request.ChatId; return new ResourceUploadOpenResponse(); }
        public ResourceDataCloseResponse CloseArtifactTransfer(ResourceUploadLeaseRequest request)
        { LastChatId = request.ChatId; return new ResourceDataCloseResponse { Closed = true }; }

        public ChatStateResponse ChangeArtifactLink(ArtifactLinkChangeRequest request)
        { LastChatId = request.ChatId; LastArtifactViewerResourceUri = request.ResourceUri; return new ChatStateResponse { ActiveChatId = request.ChatId }; }
        public ChatStateResponse DeleteDocumentArtifact(ArtifactDeleteRequest request)
        { LastChatId = request.ChatId; LastArtifactViewerResourceUri = request.ResourceUri; return new ChatStateResponse { ActiveChatId = request.ChatId }; }
        public MarkdownGraphSnapshot ReadArtifactMarkdownGraph(string chatId, string documentId, string resourceUri, System.Threading.CancellationToken token)
        {
            ArtifactReadWork?.Invoke(token);
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            return new MarkdownGraphSnapshot { Focus = resourceUri, Scope = "document" };
        }
        public ArtifactViewerPageDto ReadArtifactViewerPage(string chatId, string resourceUri, string cursor,
            System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken), string documentId = null)
        {
            ArtifactReadWork?.Invoke(cancellationToken);
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            LastArtifactViewerCursor = cursor;
            return new ArtifactViewerPageDto
            {
                ResourceUri = resourceUri,
                ViewerKind = "markdown",
                Title = "Plan.md",
                MimeType = "text/markdown",
                ContentSha256 = new string('b', 64),
                Data = new ResourceDataOpenResponse { LeaseId = new string('a', 64),
                    Url = "https://rnassistant.local-resource/v1/" + new string('a', 64) },
                Offset = 32000,
                ReturnedCharacters = 7,
                TotalCharacters = 32007,
                Complete = true,
                SourceComplete = true,
                FullReadAllowed = true,
                MaximumDocumentCharacters = 512000
            };
        }
        public ArtifactImageViewerDto ReadArtifactImage(string chatId, string resourceUri, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            return new ArtifactImageViewerDto
            {
                ResourceUri = resourceUri,
                ViewerKind = "image",
                Title = "pixel.png",
                MimeType = "image/png",
                ContentSha256 = new string('c', 64),
                ByteLength = 3,
                Data = new ResourceDataOpenResponse { LeaseId = new string('a', 64), Url = "https://rnassistant.local-resource/v1/" + new string('a', 64) }
            };
        }
        public ArtifactImageThumbnailDto ReadArtifactImageThumbnail(string chatId, string resourceUri, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            return new ArtifactImageThumbnailDto
            {
                ResourceUri = resourceUri,
                ViewerKind = "image",
                ContentSha256 = new string('c', 64),
                Width = 160,
                Height = 120,
                ImageMimeType = "image/jpeg",
                ImageContentSha256 = new string('f', 64),
                ImageByteLength = 4,
                Data = new ResourceDataOpenResponse { LeaseId = new string('a', 64), Url = "https://rnassistant.local-resource/v1/" + new string('a', 64) }
            };
        }
        public ArtifactPdfViewerDto ReadArtifactPdfInfo(string chatId, string resourceUri, string documentId = null)
        {
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            return new ArtifactPdfViewerDto
            {
                ResourceUri = resourceUri,
                ViewerKind = "pdf",
                Title = "exact.pdf",
                MimeType = "application/pdf",
                ContentSha256 = new string('d', 64),
                ByteLength = 100,
                PageCount = 1,
                PageTextLengths = new List<int> { 5 },
                ExtractedTextSha256 = new string('e', 64),
                ExtractedCharacters = 5
            };
        }
        public ArtifactPdfPageDto ReadArtifactPdfPage(string chatId, string resourceUri, int pageIndex, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            return new ArtifactPdfPageDto
            {
                ResourceUri = resourceUri,
                ViewerKind = "pdf",
                ContentSha256 = new string('d', 64),
                PageIndex = pageIndex,
                PageCount = 1,
                Width = 800,
                Height = 600,
                ImageMimeType = "image/jpeg",
                ImageContentSha256 = new string('f', 64),
                ImageByteLength = 4,
                Data = new ResourceDataOpenResponse { LeaseId = new string('a', 64), Url = "https://rnassistant.local-resource/v1/" + new string('a', 64) }
            };
        }
        public ArtifactPdfPageDto ReadArtifactPdfThumbnail(string chatId, string resourceUri, int pageIndex, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            LastChatId = chatId;
            LastArtifactViewerDocumentId = documentId;
            LastArtifactViewerResourceUri = resourceUri;
            return new ArtifactPdfPageDto
            {
                ResourceUri = resourceUri,
                ViewerKind = "pdf",
                ContentSha256 = new string('d', 64),
                PageIndex = pageIndex,
                PageCount = 1,
                Width = 160,
                Height = 120,
                ImageMimeType = "image/jpeg",
                ImageContentSha256 = new string('a', 64),
                ImageByteLength = 4,
                Data = new ResourceDataOpenResponse { LeaseId = new string('a', 64), Url = "https://rnassistant.local-resource/v1/" + new string('a', 64) }
            };
        }
        public HtmlWorkspaceActionPayload LastHtmlAction { get; private set; }
        public HtmlWorkspaceResponse ImportUploadedHtmlToWorkspace(HtmlWorkspaceImportPayload request) {
            LastHtmlAction = request;
            LastChatId = request.ChatId;
            LastHtmlSourceResourceUri = request.SourceResourceUri;
            LastExpectedHtmlArtifactId = request.ExpectedActiveHtmlArtifactId;
            LastHtmlPath = request.TargetPath;
            return new HtmlWorkspaceResponse
            {
                ActiveChatId = request.ChatId ?? string.Empty,
                ImportedPath = request.TargetPath,
                ImportedFromResourceUri = request.SourceResourceUri,
                Workspace = HtmlWorkspaceDto.From(null)
            };
        }
        public HtmlWorkspaceResponse DeleteHtmlWorkspaceFile(HtmlWorkspaceDeleteFilePayload request) {
            LastHtmlAction = request;
            LastChatId = request.ChatId;
            LastHtmlPath = request.Path;
            return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId ?? string.Empty, Workspace = HtmlWorkspaceDto.From(null) };
        }
        public HtmlWorkspaceResponse DeleteHtmlWorkspaceData(HtmlWorkspaceDeleteDataPayload request) {
            LastHtmlAction = request;
            LastChatId = request.ChatId;
            LastHtmlDataName = request.Name;
            return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId ?? string.Empty, Workspace = HtmlWorkspaceDto.From(null) };
        }
        public HtmlWorkspaceResponse SetActiveHtmlWorkspaceFile(HtmlWorkspaceActiveFilePayload request) {
            LastHtmlAction = request; return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId ?? string.Empty, Workspace = HtmlWorkspaceDto.From(new HtmlWorkspace { ActiveFileId = request.Path ?? string.Empty }) }; }
        public HtmlWorkspaceResponse RestoreHtmlWorkspaceSnapshot(HtmlWorkspaceRestorePayload request) {
            LastHtmlAction = request; return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId ?? string.Empty, Workspace = HtmlWorkspaceDto.From(null) }; }
        public HtmlWorkspaceResponse RedoHtmlWorkspaceSnapshot(HtmlWorkspaceRestorePayload request) {
            LastHtmlAction = request; return new HtmlWorkspaceResponse { ActiveChatId = request.ChatId ?? string.Empty, Workspace = HtmlWorkspaceDto.From(null) }; }
        public DocumentContext GetContext(string chatId = null) { return new DocumentContext { DocumentKey = chatId ?? string.Empty }; }
        public DocumentContext AddSelectionContextFromBridge(string mode, string chatId = null) { return new DocumentContext { Title = mode ?? string.Empty }; }

        public DocumentContext AddTextContext(ContextNoteRole role, string kind, string title, string reference, string text, string detailsJson, string chatId = null)
        {
            LastContextRole = role;
            LastContextKind = kind;
            LastContextTitle = title;
            LastContextReference = reference;
            LastContextText = text;
            LastChatId = chatId;
            return new DocumentContext { Title = kind ?? string.Empty };
        }

        public ContextNoteRole LastContextRole { get; private set; }

        public DocumentContext RemoveContextItem(string id, string chatId = null) { return new DocumentContext { Title = id ?? string.Empty }; }
        public DocumentContext ClearContext(string chatId = null) { return new DocumentContext { DocumentKey = chatId ?? string.Empty }; }
        public Task<QuickActionResponse> RunQuickActionAsync(string action) { return Task.FromResult(new QuickActionResponse { Prompt = action }); }

        public ResourceUploadOpenResponse BeginChatResourceUpload(ResourceUploadOpenRequest request,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            LastChatId = request.ChatId;
            LastResourceFileName = request.FileName;
            return new ResourceUploadOpenResponse { LeaseId = new string('a', 64), ByteLength = request.ByteLength,
                MaxChunkBytes = 256 * 1024, Url = "https://rnassistant.local-resource/v1/upload/" + new string('a', 64) };
        }

        public Task<ChatResourceDraftResponse> CompleteChatResourceUploadAsync(ResourceUploadLeaseRequest request,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            LastChatId = request.ChatId;
            LastResourceDraftId = request.LeaseId;
            return Task.FromResult(new ChatResourceDraftResponse
            {
                Resource = new ChatAttachment { Id = "resource-draft", FileName = LastResourceFileName, ContentType = "image/png", Kind = "image" }
            });
        }

        public ResourceDataCloseResponse CancelChatResourceUpload(ResourceUploadLeaseRequest request)
        {
            LastChatId = request.ChatId;
            LastResourceDraftId = request.LeaseId;
            return new ResourceDataCloseResponse { Closed = true };
        }

        public object DiscardChatResourceDraft(string chatId, string id, string workspaceId = null)
        {
            LastChatId = chatId;
            LastResourceDraftId = id;
            return new { deleted = true };
        }

        public ToolRunResult RunTool(string toolId, IDictionary<string, object> arguments, bool dryRun, string chatId, Action<string, string> progress = null, CancellationToken cancellationToken = default(CancellationToken), ToolSourceGuardDto sourceGuard = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RunToolEntered != null) RunToolEntered.Set();
            if (RunToolRelease != null) RunToolRelease.Wait(cancellationToken);
            LastChatId = chatId;
            LastToolId = toolId;
            LastArgumentsJson = JsonConvert.SerializeObject(arguments ?? new Dictionary<string, object>());
            LastDryRun = dryRun;
            if (progress != null)
            {
                progress("executing", "Testing tool");
            }
            return ToolRunResult.Ok("ran", "{\"ran\":true}");
        }

        private static ChatStateResponse ChatState(string title = null, string chatId = null)
        {
            return new ChatStateResponse
            {
                ActiveChatId = chatId ?? string.Empty,
                ActiveChatModel = title ?? string.Empty,
                ActiveChatMode = "chat",
                Chats = new ChatSessionSummary[0],
                Context = new DocumentContext(),
                Messages = new ChatMessageViewDto[0]
            };
        }

        private static ChatCatalogResponse ChatCatalogState(string chatId = null)
        {
            return new ChatCatalogResponse
            {
                ActiveChatId = chatId ?? string.Empty,
                Chats = new ChatSessionSummary[0]
            };
        }

    }
}
