using RNAssistant.Core.Persistence;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Application.Conversations;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Llm;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Runtime
{
    public sealed partial class WorkspaceConversationService
    {
        internal (SessionEventPosition Head, ChatRunRecord Run) ReadRunForControl(WorkspaceDescriptor workspace,
            string sessionId, CancellationToken token)
        {
            WorkspaceStore.ValidateDescriptor(workspace);
            if (string.IsNullOrWhiteSpace(sessionId)) return default;
            var address = new ConversationMetadata(sessionId, 0, "Workspace", workspace.WorkspaceId, workspace.WorkspaceId);
            return _conversationRouter.ForAddress(address).ReadRunForControl(address, token);
        }

        public async Task<WorkspaceCancellationReceipt> CancelRunAsync(WorkspaceDescriptor workspace,
            WorkspaceRunControlRequest request, CancellationToken cancellationToken = default(CancellationToken))
        {
            ValidateControl(request);
            var observed = ReadRunForControl(workspace, request.SessionId, cancellationToken);
            return await CancelObservedRunAsync(request, observed, cancellationToken).ConfigureAwait(false);
        }

        internal async Task<WorkspaceCancellationReceipt> CancelObservedRunAsync(WorkspaceRunControlRequest request,
            (SessionEventPosition Head, ChatRunRecord Run) observed, CancellationToken cancellationToken)
        {
            ValidateControl(request);
            var receipt = new WorkspaceCancellationReceipt { SessionId = request.SessionId, RunId = request.RunId };
            var run = observed.Run;
            if (observed.Head?.SessionId != request.SessionId || run?.RunId != request.RunId ||
                ConversationEventFeed.Cursor(observed.Head) != request.Cursor)
                receipt.Status = WorkspaceCancellationStatus.StaleState;
            else if (run.KernelState == null)
                receipt.Status = WorkspaceCancellationStatus.Unconfirmed;
            else if (run.KernelState.Summary.Lifecycle != RunLifecycle.Running && run.KernelState.Summary.Lifecycle != RunLifecycle.Waiting)
                receipt.Status = WorkspaceCancellationStatus.AlreadyStopped;
            else receipt.Status = await WorkspaceRunControl.SendAsync(_paths.WorkspaceDirectory, request, cancellationToken).ConfigureAwait(false);
            return receipt;
        }

        public Task<WorkspaceRunResult> ContinueAsync(WorkspaceDescriptor workspace, WorkspaceRunControlRequest request,
            AppSettings settings, Func<string> apiKeyProvider, Action<WorkspaceRunEvent> progress = null,
            CancellationToken cancellationToken = default(CancellationToken), string modelDigest = null)
        {
            ValidateControl(request);
            return _conversationApplication.ExecuteAsync(token => DeferTerminalProgressAsync(progress,
                report => ContinueOwnedAsync(workspace, request, settings,
                    apiKeyProvider, report, token, modelDigest)), cancellationToken);
        }

        private async Task EnsureCanStartTurnAsync(WorkspaceDescriptor workspace, ChatSession session,
            ConversationRunPolicy policy, AppSettings settings, Func<string> apiKeyProvider,
            Action<WorkspaceRunEvent> progress, CancellationToken cancellationToken)
        {
            var changedPolicy = session.Mode != policy.Mode || session.MutationPolicy != policy.MutationPolicy;
            var pending = session.LastRun?.KernelState;
            if (changedPolicy && pending?.Summary?.Lifecycle == RunLifecycle.AwaitingConfirmation)
            {
                var ports = CreateRunPorts(workspace, session, settings, apiKeyProvider, progress);
                var continuation = RestoreConfirmation(session, _storage.Payloads);
                await ResumeConfirmationAsync(ports, pending.Summary.PendingConfirmation.PendingId, continuation,
                    approve: false, token: cancellationToken).ConfigureAwait(false);
            }
            if (ConversationInboxService.HasPendingWait(session))
                throw new InvalidOperationException("Resume the saved wait before starting another run.");
            if (session.LastRun?.KernelState?.Summary?.Lifecycle == RunLifecycle.AwaitingConfirmation)
                throw new InvalidOperationException("The pending approval must be resolved before another turn.");
        }

        private async Task<WorkspaceRunResult> ExecutePendingAsync(WorkspaceDescriptor workspace,
            string sessionId, string pendingId, bool approve, AppSettings settings,
            Func<string> apiKeyProvider, Action<WorkspaceRunEvent> progress,
            CancellationToken cancellationToken, string modelDigest, Action admitted, bool waitForLease)
        {
            if (workspace == null || string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(pendingId))
                throw new ArgumentException("Workspace, session and pending confirmation are required.");
            if (approve && (settings == null || string.IsNullOrWhiteSpace(settings.BaseUrl)))
                throw new ArgumentException("The LLM endpoint and model are required after approval.", nameof(settings));
            if (approve) ValidateMessageRoles(settings);
            using (var runReservation = ReserveRun(sessionId, wait: waitForLease, cancellationToken: cancellationToken))
            {
                var session = _workspaces.LoadSession(_conversationStore, workspace, sessionId);
                if (approve) ConversationRunPolicy.ForAcceptedRun(session);
                if (ConversationInboxService.PendingConfirmationId(session) != pendingId)
                    throw new InvalidOperationException("Pending confirmation was not found or was already resolved.");
                if (approve)
                {
                    if (ChatModes.Require(session.Mode) != ChatModes.Agent)
                        throw new InvalidOperationException("This mode cannot approve a file mutation.");
                    var resolved = ResolveContinuationSettings(session, settings, modelDigest);
                    RegisterAgentScope(workspace, settings, apiKeyProvider);
                    settings = resolved;
                }
                var continuation = RestoreConfirmation(session, _storage.Payloads);
                var ports = CreateRunPorts(workspace, session, settings ?? new AppSettings(), apiKeyProvider, progress,
                    restorePendingObservation: approve, diagnostics: ReportModelRequestDiagnostics);
                ports.ConfirmationClaimed += admitted;
                return await RunControlledAsync(ports, apiKeyProvider, runReservation,
                    cancellationToken, (token, channel) =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return ResumeConfirmationAsync(ports, pendingId, continuation, approve, token, channel);
                    }, acceptInput: approve).ConfigureAwait(false);
            }
        }

        internal static AgentRunContinuation RestoreConfirmation(ChatSession session, ChatBlobStore payloads)
        {
            return AgentRunContinuation.Restore(session.LastRun.KernelState, 0, RestoreRunHistory(session, payloads));
        }

        private Task<AgentRunResult> ResumeConfirmationAsync(WorkspacePorts ports, string pendingId,
            AgentRunContinuation continuation, bool approve, CancellationToken token, IRunInputChannel input = null)
        {
            return ConversationRunCoordinator.ResumeAsync(ports.Session.LastRun.RunId, pendingId, continuation,
                ports, ports.Tools, ports, token, rejectPending: !approve, input: input,
                suspendOnCancellation: SuspendOnCancellation, admission: _executionAdmission);
        }

        internal static AgentRunContinuation RestoreContinuation(ChatSession session, ChatBlobStore payloads)
        {
            var history = RestoreRunHistory(session, payloads);
            var state = session.LastRun.KernelState;
            return ConversationInboxService.HasPendingWait(session)
                ? AgentRunContinuation.RestoreWait(state, 0, history)
                : AgentRunContinuation.RestoreCheckpoint(state, 0, history);
        }

        private async Task<WorkspaceRunResult> ContinueOwnedAsync(WorkspaceDescriptor workspace,
            WorkspaceRunControlRequest request, AppSettings settings, Func<string> apiKeyProvider,
            Action<WorkspaceRunEvent> progress, CancellationToken cancellationToken, string modelDigest, bool queuedWait = false)
        {
            using (var runReservation = ReserveRun(request.SessionId, cancellationToken: cancellationToken))
            {
                var session = GetSession(workspace, request.SessionId);
                if (session?.LastRun?.RunId != request.RunId || ConversationEventFeed.Cursor(session) != request.Cursor)
                    throw new InvalidOperationException("stale_run_checkpoint: inspect the session before requesting continuation.");
                ConversationRunPolicy.ForAcceptedRun(session);
                settings = ResolveContinuationSettings(session, settings, modelDigest);
                RegisterAgentScope(workspace, settings, apiKeyProvider);
                if (session.LastRun.InterruptedToolId != null || session.LastRun.InterruptedEffectPossible ||
                    session.Messages.Any(item => item.RunId == request.RunId && item.ProtocolMessage && item.ExcludeFromModelContext))
                    throw new InvalidOperationException("An interrupted tool exchange requires explicit inspection/new input, not same-run continuation.");
                var continuation = RestoreContinuation(session, _storage.Payloads);
                var ports = CreateRunPorts(workspace, session, settings, apiKeyProvider, progress,
                    diagnostics: ReportModelRequestDiagnostics);
                var acceptance = ports.Acceptance;
                // The kernel's first mandatory append claims this cursor. No new
                // input, run ID, budget or accepted tool call is manufactured.
                acceptance.State = acceptance.Requested ? WorkspaceAcceptanceState.Pending : WorkspaceAcceptanceState.NotRequested;
                acceptance.Error = null;
                session.LastRun.Phase = null;
                session.LastRun.CurrentAction = null;
                return await RunControlledAsync(ports, apiKeyProvider, runReservation,
                    cancellationToken, (token, channel) =>
                    {
                        // Bind the leased session before the resume append. A queue worker may hold an older projection.
                        if (!queuedWait) _conversationInbox.Resume(session);
                        return ConversationRunCoordinator.ContinueAsync(continuation, ports, ports.Tools, ports,
                            token, channel, SuspendOnCancellation, _executionAdmission);
                    }, queuedWait: queuedWait).ConfigureAwait(false);
            }
        }

        private bool SuspendOnCancellation() => _titleLifetime.IsCancellationRequested;

        private async Task<WorkspaceRunResult> RunControlledAsync(WorkspacePorts ports, Func<string> apiKeyProvider,
            ConversationRunReservation reservation, CancellationToken cancellationToken,
            Func<CancellationToken, IRunInputChannel, Task<AgentRunResult>> execute,
            WorkspaceInputReceipt receipt = null, bool acceptInput = true, bool queuedWait = false)
        {
            var session = ports.Session;
            var workspace = ports.Workspace;
            using (var input = acceptInput ? new WorkspaceInputChannel(this, session, workspace, queuedWait) : null)
            using (var run = reservation.Activate(session.LastRun.RunId, cancellationToken))
            {
                var initialRevision = session.Revision;
                _activeRuns.UpdateIdentity(session, run.RunId);
                bool Matches(string cursor)
                {
                    var lifecycle = session.LastRun.KernelState?.Summary.Lifecycle;
                    return (lifecycle == RunLifecycle.Running || lifecycle == RunLifecycle.Waiting) &&
                        session.Revision > initialRevision && ConversationEventFeed.Cursor(session) == cursor;
                }

                using (new WorkspaceRunControl(_paths.WorkspaceDirectory, run, Matches, () => LocalModelProgress(session),
                    input == null ? null : new Func<WorkspaceSubmitInputRequest, WorkspaceInputReceipt>(input.Submit),
                    () => input != null && input.Accepting, command => ChangeInbox(session, command)))
                {
                    var result = await execute(run.Token, input).ConfigureAwait(false);
                    StartTitleGeneration(workspace, session, ports.Settings, apiKeyProvider, result.Summary, ports.Progress);
                    return new WorkspaceRunResult(session.Id, result.Summary, ports.Acceptance, GetPendingQuestions(session),
                        receipt, ConversationEventFeed.Cursor(session), Presentation(workspace, session), RunViewStateProjector.Create(session));
                }
            }
        }

        private static void ValidateControl(WorkspaceRunControlRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.SessionId) || string.IsNullOrWhiteSpace(request.RunId) ||
                string.IsNullOrWhiteSpace(request.Cursor) || request.Cursor.Length > 512 || !request.Cursor.StartsWith("events1.", StringComparison.Ordinal))
                throw new ArgumentException("Session, exact run ID and inspect cursor are required.");
        }

    }
}
