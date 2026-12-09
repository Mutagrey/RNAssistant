using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Office
{
    public sealed partial class AssistantController
    {
        private ConversationMetadata LoadDiagnosticsMetadata(string chatId, string workspaceId)
        {
            if (string.IsNullOrWhiteSpace(chatId))
                throw new InvalidOperationException("RESOURCE_ACCESS_DENIED: an explicit chat is required.");
            var session = workspaceId == null ? _chatSessions.LoadDiagnosticsMetadata(chatId) :
                ChatDiagnosticsScope.ReadWorkspaceMetadata(_paths, _conversationStore, workspaceId, chatId);
            ChatDiagnosticsScope.Require(session, chatId, workspaceId);
            return session;
        }

        public ChatTrajectoryResponse GetChatTrajectory(ChatTrajectoryRequest request, CancellationToken token = default(CancellationToken))
        {
            request = request ?? new ChatTrajectoryRequest();
            var session = LoadDiagnosticsMetadata(request.ChatId, request.WorkspaceId);
            token.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(request.View) && !TrajectoryViews.IsSupported(request.View))
            {
                throw new InvalidOperationException("Unsupported trajectory view: " + request.View + ".");
            }
            var view = TrajectoryViews.Normalize(request.View);
            if (!string.Equals(view, TrajectoryViews.Raw, StringComparison.OrdinalIgnoreCase))
            {
                var query = request.ToViewQueryRequest(view);
                var derived = request.ScopeToRun ? _conversationRouter.ForAddress(session).ReadRunTrajectory(session, query, token) :
                    _trajectoryQuery.QueryView(_conversationRouter.ReadEvents(session, SessionEventReadMode.Validated, token), query);
                return new ChatTrajectoryResponse
                {
                    ChatId = session.Id,
                    WorkspaceId = session.WorkspaceId,
                    Revision = session.Revision,
                    View = view,
                    TotalEvents = derived.TotalEvents,
                    TotalRows = derived.TotalRows,
                    TotalMatches = derived.TotalMatches,
                    Cursor = derived.Cursor,
                    NextCursor = derived.NextCursor,
                    HasMore = derived.HasMore,
                    Events = new List<SessionEventDto>(),
                    Rows = derived.Rows.Select(TrajectoryViewRowDto.From).Where(item => item != null).ToList()
                };
            }
            var raw = request.ToQueryRequest();
            var unfiltered = (raw.EventTypes == null || raw.EventTypes.Count == 0) && !raw.MinSequence.HasValue && !raw.MaxSequence.HasValue &&
                new[] { raw.Search, raw.RunId, raw.TurnId, raw.StepId, raw.ResourceUri, raw.ToolCallId, raw.ArtifactId, raw.Status, raw.Visibility }.All(string.IsNullOrWhiteSpace);
            var page = unfiltered && session.Revision > 0 ? _conversationRouter.ReadRawPage(session, raw, token) :
                _trajectoryQuery.Query(_conversationRouter.ReadEvents(session, SessionEventReadMode.Validated, token), raw);
            return new ChatTrajectoryResponse
            {
                ChatId = session.Id,
                WorkspaceId = session.WorkspaceId,
                Revision = session.Revision,
                View = TrajectoryViews.Raw,
                TotalEvents = page.TotalEvents,
                TotalRows = page.TotalEvents,
                TotalMatches = page.TotalMatches,
                Cursor = page.Cursor,
                NextCursor = page.NextCursor,
                HasMore = page.HasMore,
                Events = page.Records.Select(SessionEventDto.From).Where(item => item != null).ToList(),
                Rows = new List<TrajectoryViewRowDto>()
            };
        }

        public Task<ChatTrajectoryExportResponse> ExportChatTrajectoryAsync(ChatTrajectoryExportRequest request, CancellationToken token)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.ChatId))
                throw new InvalidOperationException("RESOURCE_ACCESS_DENIED: an explicit chat is required for export.");
            var session = LoadDiagnosticsMetadata(request.ChatId, request.WorkspaceId);
            var selection = request.ToExportRequest();
            var source = session;
            // Reservation precedes complete stream validation and ZIP construction; no UI/COM
            // work runs in the producer, and the captured stream never changes during delivery.
            return Task.Run(() => new TrajectoryExportDownloadService(_trajectoryExportService, _resourceData).Open(
                source, () => _conversationRouter.ReadEvents(source, SessionEventReadMode.RequireComplete, token), selection, token), token);
        }

        public Task<ChatEventPayloadResponse> GetChatEventPayloadAsync(ChatEventPayloadRequest request, CancellationToken token)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.ChatId) || string.IsNullOrWhiteSpace(request.EventId))
                throw new InvalidOperationException("RESOURCE_ACCESS_DENIED: an explicit chat and event are required.");
            var session = LoadDiagnosticsMetadata(request.ChatId, request.WorkspaceId);
            var source = session;
            return Task.Run(() => new TrajectoryPayloadService(_eventStore, _toolExecutor.Payloads, _resourceData)
                .Open(source, request.EventId, token), token);
        }

        public async Task<ChatStateResponse> CompactChatContextAsync(
            string chatId = null,
            Action<string, string, ChatActivity> progress = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var session = LoadAddressedSession(chatId);
            using (ReserveChatOperation(session))
            {
                session = ReloadReservedSession(session);
                ConversationProtocolContext.EnsureCurrentHistory(session);
                var settings = ResolveChatSettings(session);
                var firstMessage = session.Messages.Count;
                try
                {
                    await _contextCompactionService.EnsureWithinBudgetAsync(
                        session,
                        settings,
                        string.Empty,
                        true,
                        progress,
                        cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    PersistTokenEstimateCalibration(settings);
                }
                SaveSessionChanges(session, session.Messages.Skip(firstMessage));
            }
            return ChatState(session);
        }

        public ChatStateResponse DeleteMessage(string id, int index, string chatId = null)
        {
            return WithReservedChatState(LoadAddressedSession(chatId), session =>
            {
                var targetIndex = -1;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    targetIndex = session.Messages.FindIndex(message =>
                        message != null && string.Equals(message.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (targetIndex < 0)
                    {
                        throw new InvalidOperationException("Message was not found.");
                    }
                }
                else if (index >= 0 && index < session.Messages.Count)
                {
                    targetIndex = index;
                }

                if (targetIndex < 0)
                {
                    throw new InvalidOperationException("Message was not found.");
                }

                var removedMessages = ChatHistoryEditService.SelectMessagesForDeletion(
                    session.Messages,
                    targetIndex);
                _toolExecutor.MutateChatResources(session,
                    new ChatResourceMutationIntent(ChatResourceMutationKind.DeleteMessage, id, targetIndex), () =>
                    {
                        session.Messages.RemoveAll(message => removedMessages.Contains(message));
                        RemovePendingAgentToolsForSession(session.Id);
                        CancelPendingActivities(session, "Pending action cancelled because chat history changed.");
                        session.LastRun = null;
                        session.LastContextReceipt = null;
                        session.ContextCheckpoints = new List<ContextCheckpoint>();
                        session.ActiveContextCheckpointId = null;
                        ChatResourceReferenceService.PruneUnreachable(session);
                        return true;
                    });
                _chatSessions.NotifySaved(session);
                foreach (var removedMessage in removedMessages) _attachmentStore.DeleteMessage(removedMessage);
            });
        }

        public ChatStateResponse ForkChat(string id, int index, string chatId = null)
        {
            var source = LoadAddressedSession(chatId);
            ChatSession fork;
            using (ReserveChatOperation(source))
            {
                source = ReloadReservedSession(source);
                if (HasPendingAgentConfirmation(source))
                {
                    throw new InvalidOperationException("Сначала подтвердите или отмените ожидающее действие агента.");
                }
                var sourceMessages = source.Messages ?? new List<ChatMessage>();
                var targetIndex = -1;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    targetIndex = sourceMessages.FindIndex(message =>
                        message != null && string.Equals(message.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (targetIndex < 0)
                    {
                        throw new InvalidOperationException("Message was not found.");
                    }
                }
                else if (index >= 0 && index < sourceMessages.Count)
                {
                    targetIndex = index;
                }
                else
                {
                    targetIndex = sourceMessages.Count - 1;
                }

                fork = _conversationStore.CreateTransient(
                    source.Host,
                    source.DocumentKey,
                    source.DocumentTitle,
                    ChatSessionService.BuildForkTitle(source));
                fork.ParentSessionId = source.Id;
                fork.ToolCallReferenceSequence = source.ToolCallReferenceSequence;
                fork.EvidenceReferenceSequence = source.EvidenceReferenceSequence;
                fork.ReferenceContractVersion = source.ReferenceContractVersion;
                fork.ResourceReferenceIndex = source.ResourceReferenceIndex.ToList();
                fork.DocumentAuthorityId = source.DocumentAuthorityId;
                fork.DocumentPath = source.DocumentPath;
                fork.ParentSessionRevision = source.Revision;
                fork.ForkedThroughMessageId = targetIndex < 0 ? null : sourceMessages[targetIndex].Id;
                fork.Model = source.Model;
                ConversationRunPolicy.RequireCurrentSession(source);
                fork.Mode = source.Mode;
                fork.MutationPolicy = source.MutationPolicy;
                fork.ReasoningEnabled = source.ReasoningEnabled;
                fork.Context = ChatCloneService.CloneContext(LoadContext(source)) ?? CreateEmptyContext();
                fork.Messages = targetIndex < 0
                    ? new List<ChatMessage>()
                    : ChatCloneService.CloneMessages(sourceMessages.Take(targetIndex + 1));
                ToolProtocolMessages.ExcludeUnmatchedToolCalls(fork.Messages);
                foreach (var message in fork.Messages)
                {
                    _attachmentStore.CloneMessageAttachments(message);
                }
                var forkResources = ChatCloneService.PrepareForkResources(source, fork, _conversationRouter.LoadArtifactBody,
                    new ResourceForkService(_toolExecutor.ResourceAuthority, _toolExecutor.Payloads));
                NormalizeContext(fork.Context, fork);
                // Cloning above is unpublished preparation. The first durable fork
                // state and all of its logical heads share the normal commit barrier.
                _toolExecutor.MutateChatResources(fork,
                    new ChatResourceMutationIntent(ChatResourceMutationKind.Fork, fork.ForkedThroughMessageId, targetIndex, source: source, fork: forkResources), () => fork);
                _chatSessions.NotifySaved(fork);
                _chatSessions.SetActiveSession(fork);
            }

            return ChatState(fork);
        }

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
            return _conversationApplication.ExecuteAsync(token => EditMessageOwnedAsync(
                text, id, index, chatId, progress, chatStateChanged, token, runId, messageEdited), cancellationToken);
        }

        private async Task<ChatStateResponse> EditMessageOwnedAsync(
            string text,
            string id,
            int index,
            string chatId,
            Action<string, string, ChatActivity> progress,
            Action<ChatStateResponse> chatStateChanged,
            CancellationToken cancellationToken,
            string runId,
            Action<string, string> messageEdited)
        {
            var session = LoadAddressedSession(chatId);
            var sessionId = session.Id;
            return await ExecuteChatTurnAsync(
                session,
                _settingsService.Load(),
                null,
                currentSession =>
                {
                    ChatHistoryEditService.ValidateUserMessageEdit(currentSession, id, index, text);
                    _inbox.ReleaseEmptyPauseForEditedTurn(currentSession);
                    var edit = _toolExecutor.MutateChatResources(currentSession,
                        new ChatResourceMutationIntent(ChatResourceMutationKind.Edit, id, index, text),
                        () => _chatHistoryEditService.RewriteUserMessage(currentSession, sessionId, id, index, text));
                    try { messageEdited?.Invoke(sessionId, edit.Message.Id); }
                    catch { /* Delivery of the receipt cannot invalidate the committed edit. */ }
                    return new ChatTurnInput
                    {
                        Text = edit.Message == null ? string.Empty : edit.Message.Content,
                        Attachments = edit.Message == null
                            ? (IReadOnlyList<ChatAttachment>)new ChatAttachment[0]
                            : edit.Message.Attachments,
                        AppendUserMessage = false,
                        CommitUserAttachments = false,
                        MessagesToDeleteAfterSave = edit.RemovedMessages
                    };
                },
                progress,
                chatStateChanged,
                cancellationToken,
                runId).ConfigureAwait(false);
        }

        public ChatStateResponse UpdateMessageActivityData(string messageId, string dataJson, string chatId = null)
        {
            if (string.IsNullOrWhiteSpace(chatId))
            {
                throw new InvalidOperationException("An exact chat id is required for chart updates.");
            }
            if (string.IsNullOrWhiteSpace(messageId))
            {
                throw new InvalidOperationException("messageId is required.");
            }

            if ((dataJson ?? string.Empty).Length > ChatArtifactLimits.MaximumTextCharacters)
            {
                throw new InvalidOperationException("Chart artifact is too large.");
            }

            var parsed = JObject.Parse(dataJson ?? string.Empty);
            var type = (string)parsed["Type"] ?? (string)parsed["type"];
            if (!string.Equals(type, "rnassistant.chart", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Only rnassistant.chart activity data can be updated.");
            }

            var addressed = LoadAddressedSession(chatId);
            if (!_chatSessions.IsCurrentDocument(addressed))
            {
                throw new InvalidOperationException(
                    "Chart updates are limited to a chat of the current document.");
            }
            return WithReservedChatState(addressed, session =>
            {
                var message = (session.Messages ?? new List<ChatMessage>()).FirstOrDefault(m =>
                    m != null && string.Equals(m.Id, messageId, StringComparison.OrdinalIgnoreCase));
                if (message == null || message.Activity == null)
                {
                    throw new InvalidOperationException("Message activity was not found.");
                }

                message.Activity.DataJson = parsed.ToString(Formatting.None);
                SaveSessionChanges(session, new[] { message });
            });
        }

        public ChatCatalogResponse ListChats()
        {
            var timer = Stopwatch.StartNew();
            EnsureStartupRecovery();
            var recoveryMs = timer.ElapsedMilliseconds;
            string activeId;
            var chats = _chatSessions.GetChatCatalogForOfficeState(out activeId);
            var response = new ChatCatalogResponse { ActiveChatId = activeId,
                Chats = chats, Documents = ListOpenDocuments(), GroupScopes = ChatGroupCatalog(chats) };
            if (timer.ElapsedMilliseconds >= 250)
                RNAssistant.Office.Diagnostics.RuntimeLog.Info(
                    "Chat catalog timing: recovery=" + recoveryMs + "ms, catalog=" +
                    (timer.ElapsedMilliseconds - recoveryMs) + "ms, chats=" +
                    (response.Chats == null ? 0 : response.Chats.Count) +
                    ", casRefs=" + (response.Chats == null ? 0 : response.Chats.Sum(item => item.CasBlobCount)) + ".");
            return response;
        }

        public ChatStateResponse GetChatState(string chatId = null)
        {
            return LoadChatDetail(chatId, true);
        }

        public async Task<ChatFollowUpResponse> GetChatFollowUpAsync(ChatFollowUpRequest request, CancellationToken token)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.ChatId) || string.IsNullOrWhiteSpace(request.RunId) ||
                string.IsNullOrWhiteSpace(request.TurnId) || request.SessionRevision <= 0)
                throw new ArgumentException("A chat and its observed run completion are required.", nameof(request));
            CancellationToken lifetime;
            try { lifetime = _lifetimeCancellation.Token; }
            catch (ObjectDisposedException) { throw new OperationCanceledException("The controller is closing."); }
            using (var requestLifetime = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime))
            {
                requestLifetime.Token.ThrowIfCancellationRequested();
                var settings = _settingsService.Load();
                var address = settings.ChatFollowUpSuggestions ? LoadDiagnosticsMetadata(request.ChatId, request.WorkspaceId) : null;
                return await _chatFollowUps.GetAsync(address, request, settings, requestLifetime.Token).ConfigureAwait(false);
            }
        }

        public ChatStateResponse GetChatDetail(string chatId, Action<string, long> reportStage = null)
        {
            // An unaddressed read completes the deferred startup with its catalog.
            return LoadChatDetail(chatId, string.IsNullOrWhiteSpace(chatId), reportStage);
        }

        private ChatStateResponse LoadChatDetail(string chatId, bool includeCatalog,
            Action<string, long> reportStage = null)
        {
            var timer = Stopwatch.StartNew();
            var session = LoadAddressedSession(chatId);
            var loadMs = timer.ElapsedMilliseconds;
            ReportChatReadStage(reportStage, "load", loadMs);
            var response = ChatState(session, includeCatalog);
            ReportChatReadStage(reportStage, "state", timer.ElapsedMilliseconds - loadMs);
            if (timer.ElapsedMilliseconds >= 250)
                RNAssistant.Office.Diagnostics.RuntimeLog.Info(
                    "Chat detail timing: load=" + loadMs + "ms, projection=" +
                    (timer.ElapsedMilliseconds - loadMs) + "ms, messages=" +
                    (session.Messages == null ? 0 : session.Messages.Count) + ".");
            return response;
        }

        public ChatMessagePageDto GetPreviousChatMessages(string chatId, int beforeIndex)
        {
            if (string.IsNullOrWhiteSpace(chatId))
                throw new ArgumentException("A chat id is required.", nameof(chatId));
            if (!_activeRuns.IsRunning(chatId) && !_inbox.HasActiveWork(chatId))
            {
                var window = _conversationStore.ReadMessageWindow(chatId, beforeIndex, ChatMessageWindowViewDto.PageSize);
                if (window != null)
                {
                    var visible = ChatCloneService.CloneMessagesForBridge(window.Metadata, window.Artifacts, window.PageMessages, _attachmentStore);
                    var presentation = ArtifactLibraryProjectionService.ProjectMessagePage(window, visible);
                    return new ChatMessagePageDto
                    {
                        ChatId = window.Metadata.Id,
                        SessionRevision = window.Metadata.Revision,
                        StartIndex = window.StartIndex,
                        TotalCount = window.TotalCount,
                        Messages = visible,
                        Artifacts = presentation.Artifacts,
                        RemovedResourceUris = presentation.Library.RemovedResourceUris
                    };
                }
            }
            var session = LoadAddressedSession(chatId);
            var page = ChatCloneService.ClonePreviousMessagesForBridge(session, beforeIndex, _attachmentStore);
            var artifactPresentation = ArtifactLibraryProjectionService.ProjectMessagePage(session, page.Messages);
            page.Artifacts = artifactPresentation.Artifacts;
            page.RemovedResourceUris = artifactPresentation.Library.RemovedResourceUris;
            return page;
        }

        public ChatStateResponse CreateChat(string title)
        {
            return CreatePersistentChat(title);
        }

        public ChatStateResponse CreatePersistentChat(string title)
        {
            using (_conversationLeases.AcquireMaintenance())
            {
                var bound = _adapter as IOfficeDocumentSessionProvider;
                if (bound != null)
                {
                    var mismatch = OfficeDocumentExecutionGuardState.Validate(_adapter,
                        new OfficeDocumentExecutionExpectation
                        {
                            Host = _adapter.HostName,
                            RuntimeDocumentKey = _adapter.RuntimeDocumentKey
                        });
                    if (mismatch != null) throw new OfficeDocumentGuardException(mismatch);
                }
                var replacedDraftId = _chatSessions.ActiveTransientSessionId;
                var session = _chatSessions.CreatePersistentChat(title);
                return NewChatState(session, replacedDraftId);
            }
        }

        public ChatStateResponse CreateDocumentChat(string title, string host, string documentKey, string documentTitle, string documentPath)
        {
            using (_conversationLeases.AcquireMaintenance())
            {
                var replacedDraftId = _chatSessions.ActiveTransientSessionId;
                var session = _chatSessions.CreatePersistentChatForDocument(title, host, documentKey, documentTitle, documentPath);
                return NewChatState(session, replacedDraftId);
            }
        }

        private ChatStateResponse NewChatState(ChatSession session, string replacedDraftId)
        {
            // A fresh session has no interrupted run to recover. Return its own
            // state and catalog delta without scanning every existing chat/CAS.
            var response = new ChatStateResponse
            {
                CatalogChanges = new ChatCatalogChangesDto
                {
                    UpsertedChats = new[] { _chatSessions.GetChatSummary(session) },
                    RemovedTransientChatIds = string.IsNullOrEmpty(replacedDraftId)
                        ? new string[0] : new[] { replacedDraftId }
                }
            };
            PopulateChatState(session, response, includeCatalog: false);
            return response;
        }

        public ChatStateResponse SelectChat(string chatId, Action<ChatStateResponse> selected = null,
            Action<string, long> reportStage = null)
        {
            var timer = Stopwatch.StartNew();
            EnsureStartupRecovery();
            var replacedDraftId = _chatSessions.ActiveTransientSessionId;
            var session = _chatSessions.SelectSession(chatId);
            var catalogChanges = RemovedTransientAfterSelection(replacedDraftId, session.Id);
            var loadMs = timer.ElapsedMilliseconds;
            ReportChatReadStage(reportStage, "load", loadMs);
            // SelectSession already commits the selection through ChatSessionService.
            // Do not fsync the same active pointer again for the selection preview.
            if (selected != null)
            {
                try
                {
                    var preview = ChatSelectionState(session);
                    preview.CatalogChanges = catalogChanges;
                    selected(preview);
                }
                catch (Exception ex) { RNAssistant.Office.Diagnostics.RuntimeLog.Error("Chat selection preview failed.", ex); }
            }
            var previewMs = timer.ElapsedMilliseconds - loadMs;
            if (selected != null) ReportChatReadStage(reportStage, "preview", previewMs);
            var response = ChatState(session, false);
            response.CatalogChanges = catalogChanges;
            var stateMs = timer.ElapsedMilliseconds - loadMs - previewMs;
            ReportChatReadStage(reportStage, "state", stateMs);
            if (timer.ElapsedMilliseconds >= 250)
                RNAssistant.Office.Diagnostics.RuntimeLog.Info(
                    "Chat select timing: load=" + loadMs + "ms, preview=" + previewMs + "ms, projection=" + stateMs +
                    "ms, messages=" + (session.Messages == null ? 0 : session.Messages.Count) +
                    ", artifacts=" + (session.Artifacts == null ? 0 : session.Artifacts.Count) + ".");
            return response;
        }

        private static void ReportChatReadStage(Action<string, long> reportStage, string name, long elapsedMs)
        {
            try { reportStage?.Invoke(name, elapsedMs); }
            catch { /* Diagnostic timing cannot interrupt chat delivery. */ }
        }

        public ChatStateResponse TrySelectCurrentDocumentChat(string chatId)
        {
            EnsureStartupRecovery();
            var replacedDraftId = _chatSessions.ActiveTransientSessionId;
            var session = _chatSessions.TryLoadCurrentDocumentChat(chatId);
            if (session == null) return null;
            _chatSessions.SetActiveSession(session);
            var response = ChatState(session, false);
            response.CatalogChanges = RemovedTransientAfterSelection(replacedDraftId, session.Id);
            return response;
        }

        private static ChatCatalogChangesDto RemovedTransientAfterSelection(string replacedDraftId, string selectedId)
        {
            if (string.IsNullOrWhiteSpace(replacedDraftId) ||
                string.Equals(replacedDraftId, selectedId, StringComparison.OrdinalIgnoreCase)) return null;
            return new ChatCatalogChangesDto { RemovedTransientChatIds = new[] { replacedDraftId } };
        }

        public OpenDocumentResponse OpenDocument(string chatId, string confirmedPath = null)
        {
            var session = LoadSession(chatId);
            var catalog = _adapter as IOfficeDocumentCatalog;
            var sameHost = string.Equals(session.Host, _adapter.HostName, StringComparison.OrdinalIgnoreCase);
            var path = _chatSessions.GetDocumentPath(session);
            if (confirmedPath != null && !string.Equals(confirmedPath, path, StringComparison.Ordinal))
                throw new InvalidOperationException("Адрес документа изменился. Повторите открытие.");
            if (sameHost && catalog != null && catalog.ActivateDocument(session.DocumentKey))
            {
                session = LoadSession(session.Id);
                return new OpenDocumentResponse { Path = path, Launched = false, State = ChatState(session) };
            }
            if (_chatSessions.IsCurrentDocument(session))
            {
                return new OpenDocumentResponse { Path = path, Launched = false, State = ChatState(session) };
            }

            if (DocumentOpenService.RequiresShell(path, session.Host, _adapter.HostName))
            {
                if (confirmedPath == null) return new OpenDocumentResponse { Path = path, RequiresConfirmation = true };
                DocumentOpenService.OpenConfirmed(path, confirmedPath);
                return new OpenDocumentResponse { Path = path, DispatchedToShell = true };
            }
            if (catalog == null || string.IsNullOrWhiteSpace(session.DocumentKey))
                throw new InvalidOperationException("Откройте документ вручную в Office.");
            if (catalog.ListOpenDocuments().Any(document => DocumentOpenService.SamePath(document?.Path, path)))
                throw new InvalidOperationException("По этому пути уже открыт документ. Проверьте его привязку к чату.");
            if (!catalog.OpenDocument(path))
                throw new InvalidOperationException("Office не смог открыть документ. Проверьте файл вручную.");
            var matches = catalog.ListOpenDocuments().Count(document => document != null &&
                string.Equals(document.DocumentKey, session.DocumentKey, StringComparison.OrdinalIgnoreCase) &&
                DocumentOpenService.SamePath(document.Path, path));
            if (matches != 1)
                throw new InvalidOperationException("Office открыл файл, но его привязку к чату подтвердить не удалось.");
            return new OpenDocumentResponse { Path = path, Launched = true, State = ChatState(LoadSession(session.Id)) };
        }

        internal OpenFolderResponse OpenFolder(OpenFolderPayload target)
        {
            if (!string.IsNullOrWhiteSpace(target.WorkspaceId))
            {
                var workspace = new WorkspaceStore(StoragePaths).OpenConnected(target.WorkspaceId);
                DocumentOpenService.OpenFolder(workspace.RootPath);
            }
            else
            {
                var path = !string.IsNullOrWhiteSpace(target.ChatId)
                    ? _chatSessions.GetDocumentPathForChat(target.ChatId)
                    : ListOpenDocuments().FirstOrDefault(document => document != null &&
                        string.Equals(document.DocumentKey, target.DocumentKey, StringComparison.OrdinalIgnoreCase))?.Path;
                DocumentOpenService.OpenContainingFolder(path);
            }
            return new OpenFolderResponse { Dispatched = true };
        }

        public ChatStateResponse RenameChat(string chatId, string title)
        {
            return WithReservedChatState(LoadAddressedSession(chatId), session =>
            {
                if (!string.IsNullOrWhiteSpace(title))
                {
                    session.Title = title.Trim();
                    if (_conversationStore.IsPersisted(session))
                    {
                        _conversationStore.SetTitle(session, session.Title);
                        _chatSessions.NotifySaved(session);
                    }
                }
            });
        }

        public ChatPreferenceResponse SetChatModel(string chatId, string model)
        {
            return WithReservedChatPreference(LoadAddressedSession(chatId), session =>
            {
                ChatSettingsResolver.RequireEditablePreferences(session);
                session.Model = string.IsNullOrWhiteSpace(model) ? null : model.Trim();
                if (_conversationStore.IsPersisted(session))
                {
                    _conversationStore.SetModel(session, session.Model);
                    _chatSessions.NotifySaved(session);
                }
            }, true);
        }

        public ChatStateResponse SetChatMode(string chatId, string mode)
        {
            return WithReservedChatState(LoadAddressedSession(chatId), session =>
            {
                ConversationRunPolicy.RequireCurrentSession(session);
                session.Mode = ConversationRunPolicy.For(mode, session.MutationPolicy).Mode;
                RemovePendingAgentToolsForSession(session.Id);
                var changed = CancelPendingActivities(session, "Pending action cancelled because chat mode changed.");
                session.LastRun = null;
                SaveSessionChanges(session, changed);
            });
        }

        public ChatStateResponse SetChatMutationPolicy(string chatId, MutationPolicy policy)
        {
            return WithReservedChatState(LoadAddressedSession(chatId), session =>
            {
                ConversationRunPolicy.RequireCurrentSession(session);
                session.MutationPolicy = ConversationRunPolicy.For(session.Mode, policy).MutationPolicy;
                RemovePendingAgentToolsForSession(session.Id);
                var changed = CancelPendingActivities(session, "Pending action cancelled because permissions changed.");
                session.LastRun = null;
                SaveSessionChanges(session, changed);
            });
        }

        public ChatPreferenceResponse SetChatReasoning(string chatId, bool enabled)
        {
            return WithReservedChatPreference(LoadAddressedSession(chatId), session =>
            {
                ChatSettingsResolver.RequireEditablePreferences(session);
                session.ReasoningEnabled = enabled;
                if (_conversationStore.IsPersisted(session))
                {
                    _conversationStore.SetReasoningEnabled(session, enabled);
                    _chatSessions.NotifySaved(session);
                }
            }, false);
        }

        public ChatStateResponse ClearChat(string chatId)
        {
            return WithReservedChatState(LoadAddressedSession(chatId), session =>
            {
                _toolExecutor.MutateChatResources(session, new ChatResourceMutationIntent(ChatResourceMutationKind.Clear), () =>
                {
                    _chatHistoryEditService.Clear(session, CreateEmptyContext());
                    NormalizeContext(session.Context, session);
                    return true;
                });
                _chatSessions.NotifySaved(session);
            });
        }

        public ChatStateResponse DeleteChat(string chatId)
        {
            var timer = Stopwatch.StartNew();
            var session = LoadSession(chatId);
            var loadMs = timer.ElapsedMilliseconds;
            var next = WithReservedSession(session, current =>
            {
                var sessionId = current.Id;
                var selected = _chatSessions.DeleteAndSelectNext(current);
                _resourceData.CloseTransfers(sessionId);
                RemovePendingAgentToolsForSession(sessionId);
                return selected;
            });
            var deleteMs = timer.ElapsedMilliseconds - loadMs;
            var response = ChatState(next);
            if (timer.ElapsedMilliseconds >= 250)
                RNAssistant.Office.Diagnostics.RuntimeLog.Info("Chat delete timing: load=" + loadMs +
                    "ms, deleteAndSelect=" + deleteMs + "ms, projection=" +
                    (timer.ElapsedMilliseconds - loadMs - deleteMs) + "ms.");
            return response;
        }

        public ChatStateResponse DeleteDocument(string host, string documentKey)
        {
            EnsureStartupRecovery();
            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(documentKey))
            {
                throw new InvalidOperationException("Документ не указан.");
            }
            using (_conversationLeases.AcquireMaintenance())
            {
                // Deletion is rare and destructive. A short global coordination window is safer
                // than racing a newly created chat that was not present during enumeration.
                EnsureNoActiveRuns();

                var sessions = _conversationStore.ListHeaders(host, documentKey, string.Empty)
                    .OrderBy(session => session.Id, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                _conversationStore.DeleteDocument(host, documentKey);
                foreach (var header in sessions)
                {
                    _resourceData.CloseTransfers(header.Id);
                    RemovePendingAgentToolsForSession(header.Id);
                }
            }
            _chatSessions.Reset();
            return ChatState(LoadSession(null));
        }

        private ChatSession LoadSession(string requestedSessionId)
        {
            return LoadSession(requestedSessionId, false);
        }

        private ChatSession LoadSession(string requestedSessionId, bool allowMissingRequestedFallback)
        {
            EnsureStartupRecovery();
            return _chatSessions.LoadSession(requestedSessionId, allowMissingRequestedFallback);
        }

        private ChatSession LoadAddressedSession(string requestedSessionId)
        {
            EnsureStartupRecovery();
            return _chatSessions.LoadAddressedSession(requestedSessionId);
        }

        private IDisposable ReserveChatOperation(ChatSession session)
        {
            try { return _conversationLeases.Reserve(session.Id); }
            catch (System.IO.IOException)
            { throw new InvalidOperationException("В этом чате уже выполняется запрос в другом окне RNAssistant."); }
            catch (UnauthorizedAccessException)
            { throw new InvalidOperationException("Не удалось получить блокировку чата."); }
        }

        private ChatSession ReloadReservedSession(ChatSession session)
        {
            if (session == null || !_conversationStore.IsPersisted(session)) return session;
            return _conversationStore.Load(session.Host, session.DocumentKey, session.Id) ?? session;
        }

        private T WithReservedSession<T>(ChatSession session, Func<ChatSession, T> action)
        {
            if (action == null) throw new ArgumentNullException("action");
            using (ReserveChatOperation(session))
            {
                return action(ReloadReservedSession(session));
            }
        }

        private void EnsureNoActiveRuns()
        {
            if (HasInboxWorkers || _activeRuns.HasRuns() || _conversationLeases.AnyHeld())
            {
                throw new InvalidOperationException("Сначала остановите выполняющиеся запросы во всех окнах RNAssistant.");
            }
        }

        public void EnsureHostSwitchReady()
        {
            if (HasInboxWorkers || _activeRuns.HasRuns())
                throw new InvalidOperationException("Сначала остановите выполняющийся запрос в этой панели RN Assistant.");
        }

        private ChatStateResponse WithReservedChatState(ChatSession session, Action<ChatSession> action)
        {
            var updated = WithReservedSession(session, current =>
            {
                action(current);
                return current;
            });
            return ChatState(updated);
        }

        private ChatPreferenceResponse WithReservedChatPreference(ChatSession session, Action<ChatSession> action,
            bool includeUsage)
        {
            var updated = WithReservedSession(session, current =>
            {
                action(current);
                return current;
            });
            return new ChatPreferenceResponse
            {
                ChatId = updated.Id,
                SessionRevision = updated.Revision,
                Model = updated.Model,
                Mode = ChatModes.Normalize(updated.Mode),
                MutationPolicy = updated.MutationPolicy,
                ChatReadOnly = !updated.UsesCurrentProtocol,
                ReasoningEnabled = updated.ReasoningEnabled,
                ContextUsage = includeUsage ? ContextUsageEstimator.FromSession(updated, ResolveChatSettings(updated)) : null
            };
        }

        private ChatStateResponse ChatState(ChatSession session, bool includeCatalog = true)
        {
            var response = new ChatStateResponse();
            PopulateChatState(session, response, includeCatalog);
            return response;
        }

        private PendingUserQuestions ReadChatUserInput(ChatSession session, RunViewState runView)
        {
            if (runView?.Lifecycle != RunViewLifecycles.AwaitingUser) return null;
            try { return UserQuestionAnswers.Pending(session, _toolExecutor.Payloads); }
            catch (Exception error) when (error is IOException || error is InvalidOperationException || error is JsonException ||
                error is CryptographicException || error is UnauthorizedAccessException)
            {
                Diagnostics.RuntimeLog.Error("Could not load pending user questions for chat " + session.Id, error);
                return null;
            }
        }

        private void PopulateChatState(ChatSession session, ChatStateResponse response,
            bool includeCatalog = true, AppSettings settings = null)
        {
            HtmlWorkspaceEditorResourceService.RefreshSelected(session, _artifacts);
            var timer = Stopwatch.StartNew();
            var activeId = session.Id;
            int messageStartIndex;
            var bridgeMessages = ChatCloneService.CloneRecentMessagesForBridge(session, out messageStartIndex, _attachmentStore);
            var messagesMs = timer.ElapsedMilliseconds;
            var artifactPresentation = ArtifactLibraryProjectionService.ProjectState(session, bridgeMessages);
            var artifactsMs = timer.ElapsedMilliseconds - messagesMs;
            var chats = includeCatalog ? _chatSessions.GetChatSummaries(activeId) : null;
            var documents = includeCatalog ? ListOpenDocuments() : null;
            var catalogMs = timer.ElapsedMilliseconds - messagesMs - artifactsMs;
            var context = session == null ? CreateEmptyContext() : ChatCloneService.CloneContext(LoadContext(session));
            var contextMs = timer.ElapsedMilliseconds - messagesMs - artifactsMs - catalogMs;
            var contextUsage = ContextUsageEstimator.FromSession(session, ResolveChatSettings(session, settings));
            var usageMs = timer.ElapsedMilliseconds - messagesMs - artifactsMs - catalogMs - contextMs;
            var htmlWorkspace = HtmlWorkspaceEditorResourceService.Metadata(session);
            var htmlMs = timer.ElapsedMilliseconds - messagesMs - artifactsMs - catalogMs - contextMs - usageMs;
            response.Inbox = InboxResponse(_inbox.Snapshot(session));
            var inboxMs = timer.ElapsedMilliseconds - messagesMs - artifactsMs - catalogMs - contextMs - usageMs - htmlMs;
            response.MessageStartIndex = messageStartIndex;
            response.MessageTotalCount = session.Messages.Count;
            response.SessionRevision = session == null ? 0 : session.Revision;
            response.RunViewState = RunViewStateProjector.Create(session);
            response.UserInput = ReadChatUserInput(session, response.RunViewState);
            response.ModelProgress = _activeRuns.ModelProgress(session.Id, session.LastRun?.RunId);
            var runViewMs = timer.ElapsedMilliseconds - messagesMs - artifactsMs - catalogMs - contextMs - usageMs - htmlMs - inboxMs;
            response.ActiveChatId = activeId;
            response.ActiveChatModel = session == null ? string.Empty : session.Model;
            response.ActiveChatMode = ChatModes.Normalize(session == null ? null : session.Mode);
            response.MutationPolicy = session?.MutationPolicy ?? MutationPolicy.Ask;
            response.ChatReadOnly = session != null && !session.UsesCurrentProtocol;
            response.ActiveChatReasoning = session != null && session.ReasoningEnabled;
            response.Chats = chats;
            response.GroupScopes = ChatGroupCatalog(chats ?? new[] { _chatSessions.GetChatSummary(session, includeStorageUsage: false) });
            response.Documents = documents;
            response.Context = context;
            response.Messages = bridgeMessages;
            response.Artifacts = artifactPresentation.Artifacts;
            response.ArtifactLibrary = artifactPresentation.Library;
            response.ActiveContextCheckpointId = session == null ? string.Empty : session.ActiveContextCheckpointId;
            response.ActiveHtmlArtifactId = session == null ? string.Empty : session.ActiveHtmlArtifactId;
            response.ActiveTaskListArtifactId = session == null ? string.Empty : session.ActiveTaskListArtifactId;
            response.ActivePlanDocumentArtifactId = session == null ? string.Empty : session.ActivePlanDocumentArtifactId;
            response.ContextUsage = contextUsage;
            response.HtmlWorkspace = htmlWorkspace;
            if (timer.ElapsedMilliseconds >= 250)
                RNAssistant.Office.Diagnostics.RuntimeLog.Info("Chat state timing: messages=" + messagesMs +
                    "ms, artifacts=" + artifactsMs + "ms, catalog=" + catalogMs +
                    "ms, context=" + contextMs + "ms, usage=" + usageMs +
                    "ms, html=" + htmlMs + "ms, inbox=" + inboxMs + "ms, runView=" + runViewMs + "ms, other=" +
                    (timer.ElapsedMilliseconds - messagesMs - artifactsMs - catalogMs - contextMs - usageMs - htmlMs - inboxMs - runViewMs) +
                    "ms, totalMessages=" + (session.Messages == null ? 0 : session.Messages.Count) +
                    ", totalArtifacts=" + (session.Artifacts == null ? 0 : session.Artifacts.Count) + ".");
        }

        private ChatStateResponse ChatSelectionState(ChatSession session)
        {
            return new ChatStateResponse
            {
                DetailDeferred = true,
                ActiveChatId = session.Id,
                SessionRevision = session.Revision,
                MessageTotalCount = session.Messages == null ? 0 : session.Messages.Count,
                RunViewState = RunViewStateProjector.Create(session),
                ActiveChatModel = session.Model,
                ActiveChatMode = ChatModes.Normalize(session.Mode),
                MutationPolicy = session?.MutationPolicy ?? MutationPolicy.Ask,
                ChatReadOnly = session != null && !session.UsesCurrentProtocol,
                ActiveChatReasoning = session.ReasoningEnabled,
                ActiveContextCheckpointId = session.ActiveContextCheckpointId,
                ActiveHtmlArtifactId = session.ActiveHtmlArtifactId,
                ActiveTaskListArtifactId = session.ActiveTaskListArtifactId,
                ActivePlanDocumentArtifactId = session.ActivePlanDocumentArtifactId
            };
        }

        private AppSettings ResolveChatSettings(ChatSession session, AppSettings settings = null)
        {
            return ChatSettingsResolver.Resolve(settings ?? _settingsService.Load(), session);
        }

        private void SaveSessionChanges(ChatSession session, IEnumerable<ChatMessage> messages = null, ChatMessage recordedToolResult = null)
        {
            if (session == null ||
                (!_conversationStore.IsPersisted(session) && !HasCompletedExchange(session)))
            {
                return;
            }

            var timer = Stopwatch.StartNew();
            var view = RunViewStateProjector.StampCurrentRun(session);
            var updates = (messages ?? new ChatMessage[0]).ToList();
            var projected = session.Messages.LastOrDefault(message => view != null && ReferenceEquals(message.RunViewState, view));
            if (projected != null) updates.Add(projected);
            var runViewMs = timer.ElapsedMilliseconds;
            _conversationStore.Commit(session, recordedToolResult == null
                ? new ConversationCommit(updates) : ConversationCommit.ToolResult(recordedToolResult, updates));
            var storageMs = timer.ElapsedMilliseconds - runViewMs;
            _chatSessions.NotifySaved(session);
            if (timer.ElapsedMilliseconds >= 500)
                RNAssistant.Office.Diagnostics.RuntimeLog.Info(
                    "Chat save timing: chat=" + session.Id + ", runView=" + runViewMs + "ms, storage=" + storageMs +
                    "ms, notify=" + (timer.ElapsedMilliseconds - runViewMs - storageMs) +
                    "ms, messages=" + (session.Messages == null ? 0 : session.Messages.Count) + ".");
        }

        private static bool HasCompletedExchange(ChatSession session)
        {
            var messages = session == null ? null : session.Messages;
            return messages != null &&
                messages.Any(message => message != null && string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase)) &&
                messages.Any(message => message != null && string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase));
        }

    }
}
