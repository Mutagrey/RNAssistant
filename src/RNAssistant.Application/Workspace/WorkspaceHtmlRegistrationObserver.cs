using System;
using System.Collections.Generic;
using System.Linq;
using RNAssistant.Application;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;

namespace RNAssistant.Runtime
{
    // The definition belongs to the Workspace, even when different chats register it.
    internal sealed class WorkspaceHtmlRegistrationObserver : IToolMutationObserver
    {
        private readonly string _workspaceId;
        private readonly ResourceJournal _journal;
        private readonly Func<ToolExecutionContext, ResourceMutationOrigin> _origin;
        private IDisposable _lease;
        private MutationAttempt _attempt;

        internal WorkspaceHtmlRegistrationObserver(string workspaceId, ResourceJournal journal,
            Func<ToolExecutionContext, ResourceMutationOrigin> origin)
        {
            _workspaceId = workspaceId;
            _journal = journal;
            _origin = origin;
        }

        public string Prepare(ToolExecutionContext context, IDictionary<string, object> arguments, string preparedStateJson = null)
        {
            if (_lease != null) throw new InvalidOperationException("HTML registration is already active.");
            var scope = new ResourceAuthorityScopeId("workspace-html", _workspaceId);
            var identity = WorkspaceHtmlRegistrationTool.Identity(_workspaceId);
            _lease = _journal.AcquireScope(scope);
            try
            {
                foreach (var pending in _journal.Unresolved(scope))
                {
                    if (pending.State == MutationAttemptState.Prepared)
                        _journal.AbandonBeforeDispatch(pending.AttemptId);
                    else
                        MembershipPublication.Publish(_journal, _journal, _journal, pending, false, null);
                }
                var previous = _journal.CaptureAddressed(scope, new[] { identity }).GetHead(identity);
                _attempt = _journal.Prepare(scope, context.Call.Name, identity, previous?.Revision?.Revision,
                    intendedImpacts: new[] { new ResourceImpact(identity, ResourceImpactRelation.ContainerMembership) },
                    origin: _origin(context));
                return _attempt.AttemptId;
            }
            catch { Release(); throw; }
        }

        public void MarkDispatchMayHaveOccurred(string id)
        {
            RequireAttempt(id);
            _attempt = _journal.MarkDispatchMayHaveOccurred(id);
        }

        public ResourceAuthorityCommit Complete(string id, ToolExecutionRecord record, string preparedStateJson = null)
        {
            RequireAttempt(id);
            try
            {
                bool changed = record.Evidence.Effect == ToolEffectEvidence.VerifiedChange;
                var proof = changed ? record.ResourceReadBack.Single() : null;
                return MembershipPublication.Publish(_journal, _journal, _journal, _attempt, changed, proof);
            }
            finally { Release(); }
        }

        public void AbandonBeforeDispatch(string id)
        {
            RequireAttempt(id);
            try { _journal.AbandonBeforeDispatch(id); }
            finally { Release(); }
        }

        public void ReleaseUnresolved(string id)
        {
            if (_attempt == null) return;
            RequireAttempt(id);
            Release();
        }

        private void RequireAttempt(string id)
        {
            if (_attempt == null || _attempt.AttemptId != id)
                throw new InvalidOperationException("HTML registration attempt changed.");
        }

        private void Release()
        {
            _attempt = null;
            _lease.Dispose();
            _lease = null;
        }
    }
}
