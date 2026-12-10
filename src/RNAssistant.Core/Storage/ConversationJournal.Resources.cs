using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    internal sealed partial class ConversationJournal
    {
        private readonly Lazy<DocumentArtifactStore> _artifactPublications;
        internal long OriginalBindingBatches { get { return _artifactPublications.IsValueCreated ? _artifactPublications.Value.OriginalBindingBatches : 0; } }
        private DocumentArtifactStore ResourceStore() { return _artifactPublications.Value; }

        bool IConversationArtifactBodyReader.LoadArtifactBody(ChatSession session, string artifactId)
        {
            if (session == null || string.IsNullOrWhiteSpace(artifactId)) return false;
            using (RuntimeStorageActivity.Acquire(_paths))
            {
                var metadata = ConversationMetadata.From(session);
                RequireChatRevision(metadata, ReadChat(session.Id));
                var matches = session.Artifacts.Where(item => item?.Id == artifactId).Take(2).ToArray();
                if (matches.Length != 1 || matches[0].OriginalAttachment != null || matches[0].AvailabilityIssue != null) return false;
                var artifact = matches[0];
                var reference = ChatResourceUri.CreateArtifactRevision(session, artifact);
                if (!IsStoredSnapshot(metadata, reference)) return false;
                try
                {
                    var retained = ReadArtifacts(metadata, new[] { reference }).Single();
                    RequireArtifactProjection(artifact, retained);
                    var body = IsPublishedSnapshot(metadata, reference) ? ResourceStore().Read(metadata, reference).InlineText :
                        ReadChatBody(SnapshotBody(retained));
                    if (body == null) return false;
                    artifact.InlineText = body;
                    return true;
                }
                catch (Exception error) when (error is IOException || error is InvalidDataException || error is JsonException || error is UnauthorizedAccessException)
                { return false; }
            }
        }

        private string VisibleSelection(ConversationMetadata metadata, ResourceRef selected, IEnumerable<ChatArtifact> artifacts)
        {
            if (selected == null) return null;
            var id = ResourceUri.Parse(selected.Uri).Segments[2];
            var loaded = artifacts.FirstOrDefault(item => item.Id == id);
            // A bounded page may omit the selected card. Check only its logical head.
            var removed = loaded?.RemovedFromDocument ?? ResourceStore().IsRemoved(metadata, selected);
            return removed ? null : id;
        }

        private void RestoreHtmlProjection(ChatSession session)
        {
            var metadata = ConversationMetadata.From(session);
            var owner = ResourceStore();
            var logical = HtmlWorkspaceIdentity.LogicalId(session.ActiveHtmlArtifactId);
            if (logical != null)
                foreach (var artifact in owner.SnapshotHistory(metadata, logical))
                    if (!session.Artifacts.Any(item => item.Id == artifact.Id)) session.Artifacts.Add(artifact);
            HtmlWorkspaceNavigationService.RestoreProjection(session, artifact => {
                try
                {
                    artifact.InlineText = owner.Read(metadata, ChatResourceUri.CreateArtifactRevision(session, artifact)).InlineText;
                    return artifact.InlineText != null;
                }
                catch (Exception error) when (error is IOException || error is InvalidDataException || error is JsonException || error is UnauthorizedAccessException)
                { return false; }
            });
        }

        private static bool IsPlanSnapshot(ConversationMetadata metadata, ResourceRef reference)
        {
            string owner, id; int revision;
            if (reference?.IsExact != true || !ChatResourceUri.TryParseArtifactRevision(reference, out owner, out id, out revision) ||
                owner != (metadata.DocumentAuthorityId ?? metadata.WorkspaceId) || !id.StartsWith("plan_doc_", StringComparison.Ordinal) ||
                ChatResourceUri.ArtifactSnapshot(reference).Uri != reference.Uri) return false;
            DocumentArtifactStore.PlanIdFromSnapshot(reference); // Validate the runtime snapshot grammar.
            return true;
        }

        private static bool IsPublishedSnapshot(ConversationMetadata metadata, ResourceRef reference)
        { return reference?.IsExact == true && DocumentArtifactStore.Owns(metadata, reference) &&
            ChatResourceUri.ArtifactSnapshot(reference).Uri == reference.Uri; }

        private static bool IsHtmlSnapshot(ConversationMetadata metadata, ResourceRef reference)
        { return metadata.DocumentAuthorityId != null && IsPublishedSnapshot(metadata, reference) &&
            HtmlWorkspaceIdentity.LogicalId(ResourceUri.Parse(reference.Uri).Segments[2]) != null; }

        private static bool IsStoredSnapshot(ConversationMetadata metadata, ResourceRef reference)
        { return IsOriginal(metadata, reference) || IsPublishedSnapshot(metadata, reference) || IsLocalSnapshot(metadata, reference); }

        private static ResourceIdentity WorkingSetIdentity(ConversationMetadata metadata, ResourceRef reference)
        {
            return IsPublishedSnapshot(metadata, reference) ? ArtifactWorkingSet.Identity(metadata, reference) : reference.Identity;
        }

        private ConversationResourceSet ReadResourceSet(PayloadRef reference, ConversationMetadata metadata)
        {
            var state = reference == null ? new ConversationResourceSet(new ResourceRef[0], new ChatArtifactLink[0]) :
                JsonConvert.DeserializeObject<ConversationResourceSet>(ReadChatBody(reference));
            if (state?.References == null || state.Links == null || state.References.Any(item => !IsStoredSnapshot(metadata, item)) ||
                state.References.Select(item => item.Uri).Distinct(StringComparer.Ordinal).Count() != state.References.Count ||
                state.Links.Any(item => item == null || !IsStoredSnapshot(metadata, item.Reference) ||
                    !WorkingSetIdentity(metadata, item.Reference).Equals(item.Identity) || IsLocalSnapshot(metadata, item.Reference)) ||
                state.ActiveContext != null && (!IsCompactionSnapshot(metadata, state.ActiveContext) ||
                    !state.References.Any(item => SameRunValue(item, state.ActiveContext))) ||
                state.ActiveTask != null && (!IsTaskSnapshot(metadata, state.ActiveTask) ||
                    !state.References.Any(item => SameRunValue(item, state.ActiveTask))) ||
                state.ActiveHtml != null && (!IsHtmlSnapshot(metadata, state.ActiveHtml) ||
                    !state.References.Any(item => SameRunValue(item, state.ActiveHtml)) ||
                    state.Links.Any(item => item.Detached && item.Identity.Equals(WorkingSetIdentity(metadata, state.ActiveHtml)))) ||
                state.ActivePlan != null && (!IsPlanSnapshot(metadata, state.ActivePlan) ||
                    !state.References.Any(item => SameRunValue(item, state.ActivePlan)) ||
                    state.Links.Any(item => item.Detached && item.Identity.Equals(WorkingSetIdentity(metadata, state.ActivePlan)))))
                throw new InvalidDataException("Invalid resource working set or Plan selection.");
            ArtifactWorkingSet.Validate(metadata, state.Links);
            return state;
        }

        private PayloadRef PrepareResourceSet(ChatSession session, string forkOperation = null)
        {
            if (session.Artifacts.Any(item => item == null)) throw TextStoreScope();
            var metadata = ConversationMetadata.From(session);
            var references = session.Artifacts.Select(item => ChatResourceUri.CreateArtifactRevision(session, item)).ToArray();
            if (references.Any(item => !IsStoredSnapshot(metadata, item)) || session.ArtifactLinks.Any(item => !IsStoredSnapshot(metadata, item?.Reference) || IsLocalSnapshot(metadata, item.Reference)))
                throw TextStoreScope();
            ArtifactWorkingSet.Validate(session);
            var active = session.ActivePlanDocumentArtifactId == null ? null :
                DocumentArtifactStore.PlanSelectionReference(session, session.ActivePlanDocumentArtifactId);
            var task = session.ActiveTaskListArtifactId == null ? null : references.SingleOrDefault(item =>
                IsTaskSnapshot(metadata, item) && ResourceUri.Parse(item.Uri).Segments[2] == session.ActiveTaskListArtifactId);
            if (session.ActiveTaskListArtifactId != null && task == null) throw new InvalidDataException("Active task-list membership is missing.");
            var html = session.ActiveHtmlArtifactId == null ? null : references.SingleOrDefault(item =>
                IsHtmlSnapshot(metadata, item) && ResourceUri.Parse(item.Uri).Segments[2] == session.ActiveHtmlArtifactId);
            if (session.ActiveHtmlArtifactId != null && html == null) throw new InvalidDataException("Active HTML membership is missing.");
            if (forkOperation != null && session.Artifacts.Any(item => item.RemovedFromDocument))
            {
                // A fork copies the frozen selection exactly. Removal only hides it
                // on read. An accepted retry can outlive the parent chat.
                var source = Access((db, cursor) => FindChatWrite(db, forkOperation, session.Id) ??
                    TextChat(db, session.ParentSessionId), CancellationToken.None);
                if (source == null || source.Fact.Card.ChatId != session.Id && source.Position.Sequence != session.ParentSessionRevision)
                    throw new ChatConcurrencyException("Fork requires the exact source revision.");
                var retained = ReadResourceSet(source.Fact.Resources, ChatMetadata(source));
                if (active == null && ResourceStore().IsRemoved(metadata, retained.ActivePlan)) active = retained.ActivePlan;
                if (html == null && ResourceStore().IsRemoved(metadata, retained.ActiveHtml)) html = retained.ActiveHtml;
            }
            var context = session.ActiveContextCheckpointId == null ? null : references.SingleOrDefault(item =>
                IsCompactionSnapshot(metadata, item) && ResourceUri.Parse(item.Uri).Segments[2] == session.ActiveContextCheckpointId);
            if (session.ActiveContextCheckpointId != null && context == null) throw new InvalidDataException("Active context checkpoint membership is missing.");
            if (references.Length == 0 && session.ArtifactLinks.Count == 0 && active == null && task == null && html == null && context == null) return null;
            return StoreChatJson(new ConversationResourceSet(references, session.ArtifactLinks, active, task, html, context));
        }

        // Called outside the conversation transaction: document authority uses its
        // own existing journal. No chat projection may become authority for it.
        private void ValidatePublishedArtifacts(ChatSession session, IEnumerable<ConversationTextEntry> messages,
            bool inheritedMessages = false)
        {
            var metadata = ConversationMetadata.From(session);
            var published = session.Artifacts.Where(item => item.AvailabilityIssue == null &&
                DocumentArtifactStore.Owns(metadata, ChatResourceUri.CreateArtifactRevision(session, item))).ToArray();
            var checkpoints = messages.Select(item => item.Header.HtmlWorkspaceCheckpoint).Where(item => item != null).ToArray();
            if (published.Length == 0 && checkpoints.Length == 0 && (session.DocumentAuthorityId == null ||
                !messages.Any(item => item.Header.Attachments?.Count > 0))) return;
            var originals = ResourceStore();
            var references = published.Select(item => ChatResourceUri.CreateArtifactRevision(session, item)).ToArray();
            int index = 0;
            foreach (var retained in originals.ReadPublishedMetadata(metadata, references))
            {
                var artifact = published[index++];
                RequireArtifactProjection(artifact, retained);
                if (artifact.Id == session.ActiveHtmlArtifactId && originals.IsRemoved(metadata, retained))
                    throw new InvalidDataException("A removed HTML workspace cannot be selected as active.");
                if (artifact.Id == session.ActivePlanDocumentArtifactId &&
                    (PlanDocumentService.IsTombstone(retained) || originals.IsRemoved(metadata, retained)))
                    throw new InvalidDataException("A removed Plan cannot be selected as active.");
            }
            foreach (var checkpoint in checkpoints)
            {
                if (!IsHtmlSnapshot(metadata, checkpoint)) throw new InvalidDataException("HTML checkpoint is outside this document.");
                originals.Read(metadata, checkpoint, false);
            }
            // PrepareFork compares every inherited header (including attachments)
            // with the frozen parent entry. Only new headers need original binding.
            if (session.DocumentAuthorityId == null || inheritedMessages) return;
            foreach (var message in messages.Select(item => item.Header))
            foreach (var attachment in message.Attachments ?? new List<ChatAttachment>())
            {
                var retained = originals.Read(metadata, AttachmentReference(metadata, message, attachment), false);
                if (!SameRunValue(attachment, retained.OriginalAttachment))
                    throw new InvalidDataException("Message attachment disagrees with its document original.");
            }
        }

        private static void RequireArtifactProjection(ChatArtifact actual, ChatArtifact expected)
        {
            // Local creation time was presentation metadata in the retiring Store.
            // It is now derived from the upload, never a second persisted artifact.
            var copy = actual.ShallowCopy();
            if (expected.Kind != ChatArtifactKinds.Attachment && expected.Kind != ChatArtifactKinds.Image)
            {
                if (actual.InlineText != null)
                {
                    var encoding = DocumentArtifactStore.FileEncoding(expected);
                    var matches = encoding != null
                        ? DocumentArtifactStore.MatchesFileText(expected, encoding, actual.InlineText)
                        : Tools.TextPatternEngine.Sha256(actual.InlineText) == expected.ContentSha256 &&
                          System.Text.Encoding.UTF8.GetByteCount(actual.InlineText) == expected.ContentByteLength;
                    if (!matches) throw new InvalidDataException("Artifact text differs from its published snapshot.");
                }
                // Message links are retained on the message, not rewritten into resource provenance.
                copy.InlineText = null;
                if (expected.Kind == ChatArtifactKinds.PlanDocument)
                { copy.SourceMessageId = expected.SourceMessageId; copy.RunId = expected.RunId; }
            }
            else copy.CreatedUtc = expected.CreatedUtc;
            if (!SameRunValue(copy, expected)) throw new InvalidDataException("Artifact projection differs from its immutable resource.");
        }

        private ChatArtifact[] ReadArtifacts(ConversationMetadata metadata, IEnumerable<ResourceRef> references)
        {
            var selected = references.Where(item => IsStoredSnapshot(metadata, item))
                .GroupBy(item => item.Uri, StringComparer.Ordinal).Select(group => group.First()).ToArray();
            if (selected.Length == 0) return new ChatArtifact[0];
            var result = new Dictionary<string, ChatArtifact>(StringComparer.Ordinal);
            var published = selected.Where(item => DocumentArtifactStore.Owns(metadata, item)).ToArray();
            if (published.Length != 0)
            {
                var resources = ResourceStore();
                foreach (var item in published) result.Add(item.Uri, resources.InspectMetadata(metadata, item));
            }
            var local = selected.Where(item => !result.ContainsKey(item.Uri)).ToArray();
            if (local.Length != 0) Access((db, cursor) => {
                    RequireChatRevision(metadata, TextChat(db, metadata.Id));
                    foreach (var item in local) result.Add(item.Uri, IsLocalSnapshot(metadata, item)
                        ? ReadLocalSnapshot(db, metadata, item) : ReadLocalOriginal(db, metadata, item));
                    return true;
                }, CancellationToken.None);
            return selected.Select(item => result[item.Uri]).ToArray();
        }

        private ChatArtifact[] ReadPageArtifacts(ConversationMetadata metadata, ConversationResourceSet state,
            IEnumerable<ResourceRef> references)
        {
            var page = references.Where(item => item != null).Select(item => DocumentArtifactStore.Owns(metadata, item)
                ? ChatResourceUri.ArtifactSnapshot(item) : item).Where(item => IsStoredSnapshot(metadata, item)).ToArray();
            var plans = new HashSet<string>(page.Where(item => IsPlanSnapshot(metadata, item))
                .Select(DocumentArtifactStore.PlanIdFromSnapshot), StringComparer.Ordinal);
            // An off-page tombstone must still hide old cards. Address only the
            // latest retained metadata for the Plan families actually on this page.
            var heads = state.References.Where(item => IsPlanSnapshot(metadata, item) &&
                plans.Contains(DocumentArtifactStore.PlanIdFromSnapshot(item)))
                .GroupBy(DocumentArtifactStore.PlanIdFromSnapshot)
                .Select(group => group.OrderByDescending(item => int.Parse(item.Revision,
                    System.Globalization.CultureInfo.InvariantCulture)).First());
            return ReadArtifacts(metadata, page.Concat(heads));
        }
    }

    // The manifest contains only membership/selection. Snapshot metadata and bodies
    // retain their owner; local Task/compaction snapshots are conversation facts.
    internal sealed class ConversationResourceSet
    {
        public IReadOnlyList<ResourceRef> References { get; private set; }
        public IReadOnlyList<ChatArtifactLink> Links { get; private set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ResourceRef ActivePlan { get; private set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ResourceRef ActiveTask { get; private set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ResourceRef ActiveHtml { get; private set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ResourceRef ActiveContext { get; private set; }
        [JsonConstructor] internal ConversationResourceSet(IReadOnlyList<ResourceRef> references, IReadOnlyList<ChatArtifactLink> links,
            ResourceRef activePlan = null, ResourceRef activeTask = null, ResourceRef activeHtml = null, ResourceRef activeContext = null)
        { References = references; Links = links; ActivePlan = activePlan; ActiveTask = activeTask; ActiveHtml = activeHtml; ActiveContext = activeContext; }
    }
}
