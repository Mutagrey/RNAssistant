using RNAssistant.Application.Conversations;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Runtime
{
    public sealed partial class WorkspaceConversationService
    {
        private void StartTitleGeneration(WorkspaceDescriptor workspace, ChatSession session,
            AppSettings settings, Func<string> apiKeyProvider, RunSummary summary,
            Action<WorkspaceRunEvent> progress)
        {
            var draft = session?.LastRun?.ProvisionalTitle;
            if (settings?.SmartChatTitles != true || summary?.Lifecycle != RunLifecycle.Completed ||
                string.IsNullOrWhiteSpace(draft) ||
                string.IsNullOrWhiteSpace(summary.AssistantMessage) ||
                !ChatTitleBuilder.CanReplaceAutoTitle(session, draft)) return;

            var sessionId = session.Id;
            if (!_pendingTitles.TryAdd(sessionId, 0)) return;
            var userText = ChatTitleBuilder.ResolveUserSeed(session, string.Empty);
            var assistantText = summary.AssistantMessage;
            var titleSettings = settings.Clone();
            var token = _titleLifetime.Token;
            Task.Run(async () =>
            {
                try
                {
                    string title;
                    try
                    {
                        title = await ChatTitleBuilder.GenerateLlmTitleAsync(titleSettings,
                            userText, assistantText, new LlmClient(apiKeyProvider).CompleteAsync,
                            null, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { return; }
                    catch { title = ChatTitleBuilder.BuildFallbackTitle(userText, assistantText); }
                    if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(title)) return;

                    // The run lease is released before the title can change metadata.
                    // A later run or manual rename always wins over this best-effort update.
                    for (var attempt = 0; attempt < 120 && !token.IsCancellationRequested; attempt++)
                    {
                        try
                        {
                            using (var runtimeLease = _runtimeUseLease?.Invoke())
                            using (AcquireSessionLease(sessionId))
                            {
                                var current = _workspaces.LoadSession(_conversationStore, workspace, sessionId);
                                if (!ChatTitleBuilder.CanReplaceAutoTitle(current, draft)) return;
                                if (string.Equals(current.Title, title, StringComparison.Ordinal)) return;
                                _conversationStore.SetTitle(current, title);
                                progress?.Invoke(new WorkspaceRunEvent("TitleChanged", summary, null,
                                    ConversationEventFeed.Cursor(current)));
                                return;
                            }
                        }
                        catch (ChatConcurrencyException) { }
                        catch (IOException) { }
                        catch { return; }
                        try { await Task.Delay(500, token).ConfigureAwait(false); }
                        catch (OperationCanceledException) { return; }
                    }
                }
                finally
                {
                    byte ignored;
                    _pendingTitles.TryRemove(sessionId, out ignored);
                }
            });
        }

        public WorkspaceSessionSnapshot ReadState(WorkspaceDescriptor workspace, string sessionId)
        {
            var session = GetSession(workspace, sessionId);
            if (session == null) throw new ArgumentException("Session not found.");
            return ReadState(workspace, session);
        }

        internal WorkspaceSessionSnapshot ReadState(WorkspaceDescriptor workspace, ChatSession session,
            int? totalMessageCount = null)
        {
            var preview = ModelProgress(session);
            return new WorkspaceSessionSnapshot
            {
                Id = session.Id, WorkspaceId = session.WorkspaceId, Title = session.Title,
                TitleGenerationPending = _pendingTitles.ContainsKey(session.Id), Model = session.Model,
                ReadOnly = !session.UsesCurrentProtocol,
                Mode = session.Mode, MutationPolicy = session.MutationPolicy, Revision = session.Revision, Cursor = ConversationEventFeed.Cursor(session),
                ConversationPolicy = session.LastRun?.ConversationPolicy,
                Status = session.LastRun?.Status, ModelConfiguration = session.LastRun?.ModelConfiguration,
                RunViewState = RunViewStateProjector.Create(session),
                Office = session.LastRun?.OfficeTarget == null || IsPluginSource(workspace) ? null : new WorkspaceOfficeContext {
                    Host = session.LastRun.OfficeTarget.Host,
                    DocumentTitle = session.LastRun.OfficeTarget.DocumentTitle },
                CanSteer = preview.CanSteer, HasPendingWait = ConversationInboxService.HasPendingWait(session), PendingInputs = ReadPendingInputs(session),
                RunPaused = session.LastRun?.KernelState?.Summary.PauseId != null, WaitTarget = ConversationInboxService.SavedWaitTarget(session),
                ExecutionQueued = preview.CanSteer && session.LastRun?.KernelState?.ExecutionQueued == true,
                RunId = session.LastRun?.RunId, IterationsUsed = session.LastRun?.KernelState?.Summary.IterationsUsed,
                ContextCheckpointId = ContextCompactionRuntime.ActiveCheckpoint(session)?.Id,
                ToolStepsUsed = session.LastRun?.KernelState?.Summary.ToolStepsUsed, Limits = session.LastRun?.KernelState?.Limits,
                ContextReceipt = session.LastContextReceipt, ContextUsage = ReadContextUsage(session), Acceptance = session.LastRun?.WorkspaceAcceptance,
                UserInput = GetPendingQuestions(session), TaskList = GetTaskList(session), Plan = GetPlan(workspace, session),
                InterruptedToolId = session.LastRun?.InterruptedToolId, InterruptedPath = session.LastRun?.InterruptedFilePath,
                InterruptedEffectPossible = session.LastRun?.InterruptedEffectPossible,
                MessageCount = totalMessageCount ?? session.Messages.Count,
                Presentation = Presentation(workspace, session), ModelProgress = preview.Progress,
                ModelProgressUnavailable = !preview.ReachedOwner
            };
        }

        internal static WorkspaceContextUsage ReadContextUsage(ChatSession session)
        {
            var last = session.Messages.LastOrDefault(message => message.Role == "assistant" && message.ProtocolMessage);
            if (last == null) return null;
            var origin = last.AcceptedCallOrigin;
            // Parallel calls share one completion; only call zero carries provider usage.
            var response = origin == null ? last : session.Messages.FirstOrDefault(message =>
                message.Role == "assistant" && message.ProtocolMessage && message.RunId == last.RunId &&
                message.AcceptedCallOrigin?.ModelAttemptId == origin.ModelAttemptId &&
                message.AcceptedCallOrigin.CallIndex == 0);
            if (response == null) return null;
            return new WorkspaceContextUsage {
                MessageId = response.Id, RunId = response.RunId, StepId = response.AcceptedCallOrigin?.StepId,
                PromptTokens = response.PromptTokens, CompletionTokens = response.CompletionTokens, TotalTokens = response.TotalTokens,
                ContextWindowTokens = !string.IsNullOrWhiteSpace(response.RunId) && session.LastRun?.RunId == response.RunId
                    ? session.LastRun?.ModelConfiguration?.ContextWindowTokens : null
            };
        }

        public ConversationEventPage ReadEvents(WorkspaceDescriptor workspace, string sessionId, string after,
            string through = null, int limit = 50)
        {
            // Event metadata needs no run lease, LLM or reconciliation. Reconnecting
            // cannot start a run, close a pending approval or repeat a tool.
            if (limit < 1 || limit > 100) throw new ArgumentException("Event page limit must be 1–100.");
            try
            {
                var session = ReadSessionMetadata(workspace, sessionId);
                if (session == null) return new ConversationEventPage { SessionId = sessionId, After = after,
                    Reason = ConversationResyncReason.HistoryUnavailable };
                return new ConversationEventFeed(_conversationRouter).Read(session, after, through, limit);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is InvalidOperationException || ex is JsonException || ex is UnauthorizedAccessException)
            { return new ConversationEventPage { SessionId = sessionId, After = after, Reason = ConversationResyncReason.HistoryUnavailable }; }
        }

        public async Task SubscribeEventsAsync(WorkspaceDescriptor workspace, string sessionId, string after,
            Func<ConversationEventPage, Task> onPage, int limit = 50,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (onPage == null) throw new ArgumentNullException(nameof(onPage));
            if (limit < 1 || limit > 100) throw new ArgumentException("Event page limit must be 1–100.");
            cancellationToken.ThrowIfCancellationRequested();
            ConversationMetadata session = null;
            try { session = ReadSessionMetadata(workspace, sessionId); }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is InvalidOperationException || ex is JsonException || ex is UnauthorizedAccessException) { }
            if (session == null)
            {
                await onPage(new ConversationEventPage { SessionId = sessionId, After = after,
                    Reason = ConversationResyncReason.HistoryUnavailable }).ConfigureAwait(false);
                return;
            }
            await new ConversationEventFeed(_conversationRouter)
                .SubscribeAsync(session, after, onPage, limit, cancellationToken).ConfigureAwait(false);
        }

        internal ConversationMetadata ReadSessionMetadata(WorkspaceDescriptor workspace, string sessionId)
        {
            if (workspace == null) throw new ArgumentNullException(nameof(workspace));
            if (string.IsNullOrWhiteSpace(sessionId)) return null;
            var address = new ConversationMetadata(sessionId, 0, "Workspace", workspace.WorkspaceId, workspace.WorkspaceId);
            return _workspaces.ReadSessionMetadata(_conversationRouter.ForAddress(address), workspace, sessionId);
        }

        public WorkspaceInputReceipt FindAcceptedInput(WorkspaceDescriptor workspace, WorkspaceSubmitInputRequest request)
        {
            return FindAcceptedInput(workspace, request, ValidateInput(request));
        }

        private WorkspaceInputReceipt FindAcceptedInput(WorkspaceDescriptor workspace, WorkspaceSubmitInputRequest request,
            WorkspaceRunAcceptance acceptance)
        {
            if (request.RequestId == null) return null;
            var address = ReadSessionMetadata(workspace, request.SessionId);
            if (address == null) throw new ArgumentException("Session not found.");
            return Receipt(_conversationInbox.ReadAccepted(address, request.RequestId, InputFingerprint(request, acceptance)));
        }

        internal WorkspaceInputReceipt ReadInputReceipt(ChatSession session, string requestId)
        {
            if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 128)
                throw new ArgumentException("A receipt request ID must be 1–128 characters.", nameof(requestId));
            // Read-only lookup in the already scoped session. Unlike submit,
            // observing a receipt never accepts/replays an intent or loads drafts.
            return FindAcceptedInput(session, requestId, null);
        }

        private WorkspaceInputReceipt FindAcceptedInput(ChatSession session, string requestId, string fingerprint)
        { return Receipt(_conversationInbox.ReadAccepted(session, requestId, fingerprint)); }

        private static WorkspaceInputReceipt Receipt(ConversationInboxService.AcceptedInput accepted)
        { return accepted == null ? null : Receipt(accepted.Event, accepted.Initial, accepted.Current.Status == ConversationInputStatus.Applied); }

        private static WorkspaceInputReceipt Receipt(SessionEvent fact, ConversationInput input, bool delivered)
        { return new WorkspaceInputReceipt { SessionId = fact.SessionId, RequestId = input.OperationId,
            InputId = input.Id, RunId = input.AcceptedRunId, AcceptedSequence = fact.Sequence,
            AcceptedCursor = ConversationEventFeed.Cursor(fact), DeliveryRecorded = delivered,
            Steering = input.Delivery == InputDelivery.Steer,
            Queued = input.Delivery == InputDelivery.Queue && input.AcceptedRunId == null }; }

        private static WorkspaceRunAcceptance ValidateInput(WorkspaceSubmitInputRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.RequestId != null && (string.IsNullOrWhiteSpace(request.RequestId) || request.RequestId.Length > 128 ||
                string.IsNullOrWhiteSpace(request.SessionId)))
                throw new ArgumentException("A request ID must be 1–128 characters and requires an existing --session (use session create first).");
            if ((request.SteerRunId != null || request.Enqueue) &&
                (request.SteerRunId != null && (string.IsNullOrWhiteSpace(request.SteerRunId) || request.SteerRunId.Length > 128 || request.Enqueue) ||
                string.IsNullOrWhiteSpace(request.RequestId) || (request.Message?.Length ?? 0) > 128 * 1024 ||
                request.EditMessageId != null || request.Answers != null || request.Acceptance != null ||
                request.MutationPolicy.HasValue || request.AutoConfirmToolActions.HasValue))
                throw new ArgumentException("Сообщение во время запуска не меняет его политику и историю.");
            var draftIds = request.ResourceDraftIds ?? new System.Collections.Generic.List<string>();
            if (draftIds.Count > AttachmentStore.MaxFilesPerMessage ||
                draftIds.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 128) ||
                draftIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != draftIds.Count ||
                draftIds.Count > 0 && string.IsNullOrWhiteSpace(request.SessionId))
                throw new ArgumentException("Workspace resource drafts require unique IDs and an existing session.");
            if (request.Answers == null && string.IsNullOrWhiteSpace(request.Message) && draftIds.Count == 0)
                throw new ArgumentException("A task message or resource is required.");
            if (request.Answers != null && (string.IsNullOrWhiteSpace(request.SessionId) || request.Message != null || draftIds.Count > 0))
                throw new ArgumentException("Typed answers require an existing session and cannot include a task message.");
            if (request.EditMessageId != null && (string.IsNullOrWhiteSpace(request.EditMessageId) ||
                string.IsNullOrWhiteSpace(request.SessionId) || string.IsNullOrWhiteSpace(request.Message) ||
                request.Answers != null || draftIds.Count > 0 || !request.ExpectedRevision.HasValue))
                throw new ArgumentException("Editing requires an exact message, revision and replacement text without new resources.");
            if (request.ExpectedRevision.HasValue && (request.ExpectedRevision < 0 || request.EditMessageId == null))
                throw new ArgumentException("A revision is accepted only for an exact message edit.");
            if (request.Mode != null) ConversationRunPolicy.For(request.Mode);
            if (request.MutationPolicy.HasValue && !Enum.IsDefined(typeof(MutationPolicy), request.MutationPolicy.Value))
                throw new ArgumentException("Invalid mutation policy.");
            return WorkspaceAcceptanceEvaluator.Prepare(request.Acceptance);
        }

        private static string InputFingerprint(WorkspaceSubmitInputRequest request, WorkspaceRunAcceptance acceptance)
        {
            // Transport identity is bound to submitted intent. Environment/model
            // settings are execution configuration; a duplicate never reapplies them.
            var canonical = new WorkspaceSubmitInputRequest { Message = request.Message, SteerRunId = request.SteerRunId, Enqueue = request.Enqueue,
                EditMessageId = request.EditMessageId, ExpectedRevision = request.ExpectedRevision,
                ResourceDraftIds = request.ResourceDraftIds?.Count > 0 ? request.ResourceDraftIds : null,
                Mode = request.Mode == null ? null : ChatModes.Require(request.Mode), MutationPolicy = request.MutationPolicy,
                AutoConfirmToolActions = request.AutoConfirmToolActions, ReasoningEnabled = request.ReasoningEnabled,
                Answers = request.Answers, Acceptance = acceptance };
            return ConversationInputJournal.Fingerprint(canonical);
        }
    }
}
