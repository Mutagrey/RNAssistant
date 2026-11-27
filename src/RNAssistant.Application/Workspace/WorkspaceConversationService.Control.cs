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
                settings = ChatSettingsResolver.ResolveAcceptedRun(settings, session);
                ChatSettingsResolver.ValidateAcceptedRun(session, settings, modelDigest);
                RegisterAgentScope(workspace, settings, apiKeyProvider);
                if (session.LastRun.InterruptedToolId != null || session.LastRun.InterruptedEffectPossible ||
                    session.Messages.Any(item => item.RunId == request.RunId && item.ProtocolMessage && item.ExcludeFromModelContext))
                    throw new InvalidOperationException("An interrupted tool exchange requires explicit inspection/new input, not same-run continuation.");
                var waiting = ConversationInboxService.HasPendingWait(session);
                var history = RestoreAcceptedHistory(session, _payloads, currentRunOnly: true);
                var continuation = waiting ? AgentRunContinuation.RestoreWait(session.LastRun.KernelState, 0, history)
                    : AgentRunContinuation.RestoreCheckpoint(session.LastRun.KernelState, 0, history);
                var acceptance = session.LastRun.WorkspaceAcceptance ?? new WorkspaceRunAcceptance();
                var ports = new WorkspacePorts(_paths, _conversationStore, _contextStore, _eventStore, _artifacts, _files, _payloads, _webSnapshots, workspace,
                    session, settings, apiKeyProvider, progress, acceptance, webHost: _webHost,
                    extraTools: _extraTools?.Invoke(workspace, session),
                    office: OfficeFor(workspace, session.LastRun.OfficeTarget, session, settings, session.LastRun.RunId),
                    pluginSource: IsPluginSource(workspace), modelProgress: value => _activeRuns.SetModelProgress(session.Id, request.RunId, value),
                    toolProfile: _toolProfile, diagnosticProgress: ReportModelRequestDiagnostics,
                    agentCommunication: AgentCommunication, agentInbox: _conversationInbox, browser: _browserCapabilities,
                    resourceAuthority: _resources, resourceMutations: _resources,
                    mutationOrigin: context => _conversationRouter.MutationOrigin(session, context));
                // The kernel's first mandatory append claims this cursor. No new
                // input, run ID, budget or accepted tool call is manufactured.
                acceptance.State = acceptance.Requested ? WorkspaceAcceptanceState.Pending : WorkspaceAcceptanceState.NotRequested;
                acceptance.Error = null;
                session.LastRun.Phase = null;
                session.LastRun.CurrentAction = null;
                using (var input = new WorkspaceInputChannel(this, session, workspace, queuedWait))
                using (var control = OpenRunControl(session, runReservation, cancellationToken, input))
                {
                    // Bind this leased session before the resume append. A queue
                    // worker may still hold an older projection of the same chat.
                    if (!queuedWait) _conversationInbox.Resume(session);
                    var result = await ConversationRunCoordinator.ContinueAsync(continuation,
                        ports, ports.Tools, ports, control.Token, input, () => _titleLifetime.IsCancellationRequested, _executionAdmission).ConfigureAwait(false);
                    if (acceptance.Requested)
                    {
                        AssessAcceptance(workspace, session, result.Summary, acceptance);
                        session.LastRun.WorkspaceAcceptance = acceptance;
                        _conversationStore.Commit(session, new ConversationCommit());
                    }
                    StartTitleGeneration(workspace, session, settings, apiKeyProvider, result.Summary, progress);
                    return new WorkspaceRunResult(session.Id, result.Summary, acceptance, GetPendingQuestions(session),
                        cursor: ConversationEventFeed.Cursor(session), presentation: Presentation(workspace, session));
                }
            }
        }

        private WorkspaceRunControl OpenRunControl(ChatSession session, ConversationRunReservation reservation,
            CancellationToken cancellationToken, WorkspaceInputChannel input = null)
        {
            var initialRevision = session.Revision;
            var run = reservation.Activate(session.LastRun.RunId, cancellationToken);
            _activeRuns.UpdateIdentity(session, session.LastRun.RunId);
            try
            {
                return new WorkspaceRunControl(_paths.WorkspaceDirectory, session.Id, session.LastRun.RunId,
                    cursor => (session.LastRun.KernelState?.Summary.Lifecycle == RunLifecycle.Running || session.LastRun.KernelState?.Summary.Lifecycle == RunLifecycle.Waiting) &&
                        session.Revision > initialRevision && ConversationEventFeed.Cursor(session) == cursor,
                    () => LocalModelProgress(session), run,
                    input == null ? null : new Func<WorkspaceSubmitInputRequest, WorkspaceInputReceipt>(input.Submit),
                    () => input != null && input.Accepting,
                    command => ChangeInbox(session, command));
            }
            catch { run.Dispose(); throw; }
        }

        private static void ValidateControl(WorkspaceRunControlRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.SessionId) || string.IsNullOrWhiteSpace(request.RunId) ||
                string.IsNullOrWhiteSpace(request.Cursor) || request.Cursor.Length > 512 || !request.Cursor.StartsWith("events1.", StringComparison.Ordinal))
                throw new ArgumentException("Session, exact run ID and inspect cursor are required.");
        }

    }
}
