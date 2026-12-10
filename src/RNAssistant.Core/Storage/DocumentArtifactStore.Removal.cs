using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    public sealed partial class DocumentArtifactStore
    {
        private bool HasPublishedSnapshot(ResourceAuthorityScopeId scope, ResourceRef reference)
        {
            var head = _authority.GetHead(scope, reference.Identity);
            if (head?.Knowledge == HeadKnowledge.Known)
                return head.Revision.Uri == reference.Uri && head.Revision.Revision == reference.Revision;
            // A removal is not permission to read a speculative registration.
            // Exact historical reads still require a prior publication barrier.
            return head?.Knowledge == HeadKnowledge.Removed && _authority.Capture(scope).Commits
                .SelectMany(commit => commit.HeadChanges).Any(change => change.After.Knowledge == HeadKnowledge.Known &&
                    change.After.Revision.Uri == reference.Uri && change.After.Revision.Revision == reference.Revision);
        }

        public bool IsRemoved(ConversationMetadata session, ChatArtifact artifact)
        {
            if (artifact == null || string.IsNullOrEmpty(session?.DocumentAuthorityId) ||
                !Owns(session, ChatResourceUri.CreateArtifactRevision(session.Id, artifact))) return false;
            return _authority.GetHead(Scope(session), ArtifactWorkingSet.Identity(session, artifact))?.Knowledge == HeadKnowledge.Removed;
        }

        internal bool IsRemoved(ConversationMetadata session, ResourceRef reference)
        {
            return reference != null && !string.IsNullOrEmpty(session.DocumentAuthorityId) &&
                _authority.GetHead(Scope(session), ArtifactWorkingSet.Identity(session, reference))?.Knowledge == HeadKnowledge.Removed;
        }

        // Caller holds the document mutation lease. One exact-current publication
        // removes the logical resource across chats; immutable history stays retained.
        public ChatArtifact Remove(ChatSession session, ResourceRef reference)
        {
            var scope = Scope(session);
            if (!Owns(session, reference) || !IsSnapshotReference(reference))
                throw new InvalidDataException("Требуется точный артефакт текущего документа.");
            var artifact = InspectMetadata(ConversationMetadata.From(session), reference);
            if (artifact.Kind == SharedContextKind) throw new InvalidOperationException("Служебный ресурс нельзя удалить из библиотеки.");
            var identity = ArtifactWorkingSet.Identity(session, artifact);
            var before = _authority.Capture(scope);
            var head = before.GetHead(identity);
            if (head?.Knowledge != HeadKnowledge.Known)
                throw new InvalidOperationException("Артефакт удалён или недоступен. Обновите дерево.");
            var current = head.Revision;
            if (!identity.Equals(reference.Identity))
            {
                var dependencies = _revisions.GetRevision(scope, head.Revision)?.Dependencies
                    .Where(item => item.Kind == "immutable-snapshot").ToArray();
                if (dependencies == null || dependencies.Length != 1)
                    throw new InvalidDataException("Не удалось проверить актуальную версию артефакта.");
                current = dependencies[0].Resource;
            }
            if (current.Uri != reference.Uri)
                throw new InvalidOperationException("Версия артефакта изменилась. Обновите дерево перед удалением.");
            _authority.Publish(ResourceAuthorityCommit.Create(scope, before.Generation, null,
                new[] { new ResourceHeadChange(identity, head, ResourceHeadState.Removed(identity, before.Generation + 1)) },
                AuthorityCommitReason.DerivedPublication));
            if (_authority.GetHead(scope, identity)?.Knowledge != HeadKnowledge.Removed)
                throw new InvalidDataException("Не удалось подтвердить удаление артефакта. Обновите дерево.");
            artifact.RemovedFromDocument = true;
            return artifact;
        }

        public void ProjectRemovals(ChatSession session)
        {
            if (session == null) return;
            var removed = ProjectRemovals(ConversationMetadata.From(session), session.Artifacts);
            if (removed.Contains(session.ActiveHtmlArtifactId))
            {
                session.ActiveHtmlArtifactId = null;
                session.HtmlWorkspace = new HtmlWorkspace();
                session.HtmlWorkspaceRecovery = new HtmlWorkspaceRecoveryState();
            }
            if (removed.Contains(session.ActivePlanDocumentArtifactId)) session.ActivePlanDocumentArtifactId = null;
        }

        public ISet<string> ProjectRemovals(ConversationMetadata metadata, IEnumerable<ChatArtifact> artifacts)
        {
            var removed = new HashSet<string>(StringComparer.Ordinal);
            if (artifacts == null || string.IsNullOrEmpty(metadata?.DocumentAuthorityId)) return removed;
            foreach (var artifact in artifacts.Where(item => IsRemoved(metadata, item)))
            {
                artifact.RemovedFromDocument = true;
                removed.Add(artifact.Id);
            }
            return removed;
        }
    }
}
