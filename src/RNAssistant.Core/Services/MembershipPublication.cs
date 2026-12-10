using System;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;

namespace RNAssistant.Core.Services
{
    // Publish the single membership head proven by the owner's read-back.
    internal static class MembershipPublication
    {
        internal static ResourceAuthorityCommit Publish(IResourceAuthorityStore authority, IResourceRevisionStore revisions,
            IResourceMutationJournal journal, MutationAttempt attempt, bool changed, ResourceMutationReadBack captured,
            bool requireEmptyScope = false)
        {
            if (attempt.State != MutationAttemptState.DispatchMayHaveOccurred || attempt.IntendedImpacts.Count != 1)
                throw new InvalidOperationException("A dispatched single-target mutation is required.");
            var snapshot = authority.Capture(attempt.ScopeId);
            var published = snapshot.FindMutationCommit(attempt.AttemptId);
            if (published != null) { journal.Resolve(attempt.AttemptId, published.CommitId); return published; }
            var before = snapshot.GetHead(attempt.Target);
            if (before?.Revision?.Revision != attempt.ExpectedRevision || requireEmptyScope && snapshot.Generation != 0)
                throw new InvalidOperationException("Membership authority changed before publication.");
            if (changed && (captured == null || !captured.Identity.Equals(attempt.Target)))
                throw new InvalidOperationException("Membership publication requires matching source read-back.");
            ResourceHeadState after;
            if (changed && captured.Exists)
            {
                var exact = new ResourceRef(attempt.Target.Uri, "r_" + Guid.NewGuid().ToString("N"));
                revisions.RegisterRevision(attempt.ScopeId, new ResourceRevisionMetadata(exact,
                    captured.ContentSha256, captured.Payload, before?.Revision, dependencies: captured.Dependencies));
                revisions.RegisterView(attempt.ScopeId, new ResourceRevisionView(exact, captured.View,
                    captured.ContentSha256, captured.Payload, captured.Coverage, captured.Parts));
                after = ResourceHeadState.Known(exact, snapshot.Generation + 1);
            }
            else if (changed) after = ResourceHeadState.Unavailable(attempt.Target, snapshot.Generation + 1, "verified removal");
            else after = ResourceHeadState.Unknown(attempt.Target, snapshot.Generation + 1, "mutation:" + attempt.AttemptId);
            var effect = new ResourceEffect("re_" + Guid.NewGuid().ToString("N"), attempt.Operation,
                changed ? ResourceEffectOutcome.VerifiedChanged : ResourceEffectOutcome.UnknownAfterDispatch,
                new[] { new ResourceImpact(attempt.Target, ResourceImpactRelation.ContainerMembership,
                    before: before?.Revision, after: after.Revision, changeKind: "tool-mutation") },
                changed ? "VerifiedChange" : "unknown");
            var commit = ResourceAuthorityCommit.Create(attempt.ScopeId, snapshot.Generation, effect,
                new[] { new ResourceHeadChange(attempt.Target, before, after) }, AuthorityCommitReason.MutationEffect, attempt.AttemptId);
            authority.Publish(commit);
            journal.Resolve(attempt.AttemptId, commit.CommitId);
            return commit;
        }
    }
}
