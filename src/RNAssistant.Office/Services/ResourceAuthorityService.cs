using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Tools;

namespace RNAssistant.Office.Services
{
    internal sealed class ResourceAuthorityService
    {
        private readonly IResourceAuthorityStore _authority;
        private readonly IResourceRevisionStore _revisions;
        private readonly IResourceMutationJournal _mutations;
        private readonly ChatBlobStore _payloads;

        internal ResourceAuthorityService(IResourceAuthorityStore authority, IResourceRevisionStore revisions,
            IResourceMutationJournal mutations = null, ChatBlobStore payloads = null)
        {
            _authority = authority ?? throw new ArgumentNullException(nameof(authority));
            _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
            _mutations = mutations;
            _payloads = payloads;
        }

        internal IResourceAuthorityStore Store { get { return _authority; } }
        internal IResourceRevisionStore Revisions { get { return _revisions; } }
        internal IResourceMutationJournal Mutations { get { return _mutations; } }
        internal ChatBlobStore Payloads { get { return _payloads; } }

        // Authored logical heads retain a typed immutable-snapshot dependency;
        // their own payload is a link, never document source text.
        internal ResourceRef AuthoredSourceSnapshot(ResourceAuthorityScopeId scope, ResourceRef exact)
        {
            var address = ResourceUri.Parse(exact.Uri);
            if (address.Provider != "state" || address.Segments.Count != 3 ||
                !(address.Segments[2].StartsWith("artifact_md_", StringComparison.Ordinal) ||
                  address.Segments[2].StartsWith("artifact_file_", StringComparison.Ordinal))) return exact;
            RequirePublished(Store.Capture(scope), exact);
            var snapshots = Revisions.GetRevision(scope, exact)?.Dependencies.Where(d => d.Kind == "immutable-snapshot").ToArray();
            if (snapshots == null || snapshots.Length != 1 || snapshots[0].Resource.IsExact != true)
                throw new InvalidOperationException("Verified authored source snapshot is unavailable or ambiguous.");
            RequirePublished(Store.Capture(scope), snapshots[0].Resource);
            return snapshots[0].Resource;
        }

        internal long[] PublicationOrder(ResourceAuthoritySnapshot snapshot, ResourceRef exact, ChatSession session = null)
        {
            if (exact?.IsExact != true) return null;
            // A committed fork can retain multiple exact copies while publishing
            // only one head per identity. Their provenance is in the existing chat
            // event stream, and is usable only behind that fork's authority commit.
            if (snapshot.ScopeId.Kind == "conversation" && snapshot.ScopeId.Id == session?.Id)
            {
                var address = ResourceUri.Parse(exact.Uri);
                if ((address.Provider == "state" || address.Provider == "context") && address.Segments.Count == 3 &&
                    address.Segments[0] == "conversation" && address.Segments[1] == session.Id)
                {
                    var copy = (session.ResourceCopies ?? new List<ResourceCopyLink>()).FirstOrDefault(link =>
                        link.Copy.Uri == exact.Uri && link.Copy.Revision == exact.Revision);
                    var fork = copy == null ? null : snapshot.Commits.FirstOrDefault(commit =>
                        commit.Effect?.Operation == "common.chat_fork" && commit.Effect.Outcome == ResourceEffectOutcome.VerifiedChanged);
                    if (fork != null) return new[] { fork.NewGeneration }.Concat(copy.SourcePublicationPath).ToArray();
                }
            }
            return ResourcePublicationReader.PublicationOrder(snapshot, exact);
        }

        internal ResourceRevisionMetadata RequirePublished(ResourceAuthoritySnapshot snapshot, ResourceRef exact, ChatSession session = null)
        {
            var metadata = exact?.IsExact == true ? _revisions.GetRevision(snapshot.ScopeId, exact) : null;
            if (exact?.IsExact != true)
                throw new ResourceRequestException("An exact resource reference is required.", "RESOURCE_SNAPSHOT_INVALID_REFERENCE", false);
            if (metadata == null)
                throw new ResourceRequestException("The exact revision metadata is missing.", "RESOURCE_SNAPSHOT_METADATA_MISSING", false);
            if (PublicationOrder(snapshot, exact, session) == null)
                throw new ResourceRequestException("The revision has not crossed its publication barrier.", "RESOURCE_SNAPSHOT_UNPUBLISHED", false);
            return metadata;
        }

        internal void ReportExternalDrift(ResourceAuthorityScopeId scope, ResourceIdentity identity)
        {
            var snapshot = _authority.Capture(scope);
            var before = snapshot.GetHead(identity);
            if (before != null && before.Knowledge == HeadKnowledge.Unknown) return;
            var effect = new ResourceEffect("re_" + Guid.NewGuid().ToString("N"), "guard", ResourceEffectOutcome.ExternalDriftObserved,
                new[] { new ResourceImpact(identity, ResourceImpactRelation.Exact, before: before?.Revision,
                    changeKind: "external-drift") }, "expected-state guard mismatch; replacement not captured");
            _authority.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, effect,
                new[] { new ResourceHeadChange(identity, before,
                    ResourceHeadState.Unknown(identity, snapshot.Generation + 1, "external-drift")) }, AuthorityCommitReason.ExternalDrift));
        }

        internal ResourceAuthoritySnapshotSet CaptureMany(IReadOnlyList<ResourceAuthorityScopeId> scopes)
        { return ResourceJournal.CapturePublished(_authority, _mutations, scopes, false, System.Threading.CancellationToken.None); }

        internal ResourceAuthoritySnapshotSet CaptureModelContext(IEnumerable<ResourceAuthorityScopeId> scopes,
            System.Threading.CancellationToken token)
        { return ResourceJournal.CapturePublished(_authority, _mutations, scopes, true, token); }

        internal ResourceAuthoritySnapshot CapturePublishedHead(ResourceAuthorityScopeId scope, ResourceIdentity identity)
        {
            var scopes = new[] { scope };
            EnsureReady(scopes);
            var snapshot = _authority.CaptureAddressed(scope, new[] { identity });
            EnsureReady(scopes);
            return snapshot;
        }

        internal ResourceHeadPage ReadPublishedHeads(ResourceAuthorityScopeId scope, ResourceHeadRange range, int offset, int limit)
        {
            var scopes = new[] { scope };
            EnsureReady(scopes);
            var page = _authority.ReadHeads(scope, new[] { range }, offset, limit);
            EnsureReady(scopes);
            return page;
        }

        private void EnsureReady(IEnumerable<ResourceAuthorityScopeId> scopes)
        {
            if (_mutations != null && scopes.Distinct().Any(scope => _mutations.Unresolved(scope).Any(attempt =>
                attempt.State == MutationAttemptState.DispatchMayHaveOccurred)))
                throw new ResourceRequestException("A resource mutation has not reached its authority publication barrier.",
                    "RESOURCE_AUTHORITY_NOT_READY", true);
        }

        internal void ObserveNote(ChatSession session, ContextNote note, ChatBlobStore payloads)
        {
            if (note == null || payloads == null) throw new ArgumentNullException();
            if (note.Role != ContextNoteRole.OfficeObservation && note.Role != ContextNoteRole.SuppliedData)
                throw new ArgumentException("Only typed observations or supplied data can become resource evidence.", nameof(note));
            var mutable = note.Role == ContextNoteRole.OfficeObservation;
            var scope = Scope(session, mutable);
            var identity = new ResourceIdentity(ResourceUri.Create("context", scope.Kind, scope.Id, note.Id));
            var snapshot = _authority.Capture(scope);
            var before = snapshot.GetHead(identity);
            var reference = new ResourceRef(identity.Uri, "r_" + Guid.NewGuid().ToString("N"));
            var payload = PayloadRef.FromBlob(payloads.StoreText(note.Text ?? note.Preview ?? string.Empty, "text/plain; charset=utf-8"));
            _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(reference, payload.Sha256, payload, before?.Revision));
            _authority.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                new[] { new ResourceHeadChange(identity, before, ResourceHeadState.Known(reference, snapshot.Generation + 1)) },
                AuthorityCommitReason.InitialObservation));
            note.Evidence = new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), scope, reference,
                "text", ResourceCoverage.Whole(), true, snapshot.Generation + 1, payload, immutable: !mutable);
            note.InstructionPayload = null;
            note.Preview = ContextNormalizer.TrimForContext(note.Text ?? note.Preview, 360);
            note.Text = note.Preview; // UI preview only; the compiler reads the exact evidence payload.
        }

        internal IReadOnlyList<ResourceEvidence> Observe(ChatSession session, ResourceReadResult result, bool live)
        {
            var scope = ScopeFor(session, result.Resource.Reference, live);
            var snapshot = _authority.Capture(scope);
            return new[] { new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), scope,
                result.Resource.Reference, result.Representation ?? "content",
                result.Coverage ?? CoverageFor(result), result.Complete && result.SourceComplete != false, result.AuthorityGeneration ?? snapshot.Generation,
                result.Payload, result.Resource.Dependencies, immutable: IsImmutable(scope, result.Resource),
                contentSha256: result.ContentSha256 ?? result.Resource.ContentSha256) };
        }

        internal static bool IsImmutable(ResourceAuthorityScopeId scope, ResourceDescriptor resource)
        { return scope.Kind != "document" && !resource.Mutable && ResourceUri.Parse(resource.Reference.Uri).Provider != "state"; }

        internal ResourceAuthorityScopeId Scope(ChatSession session, bool documentScoped)
        {
            if (documentScoped)
            {
                if (session == null || string.IsNullOrWhiteSpace(session.DocumentAuthorityId))
                    throw new ResourceRequestException("Document resource authority is not ready.",
                        "RESOURCE_AUTHORITY_NOT_READY", true);
                return ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId));
            }
            if (session == null || string.IsNullOrWhiteSpace(session.Id))
                throw new ResourceRequestException("Conversation resource authority is not ready.",
                    "RESOURCE_AUTHORITY_NOT_READY", true);
            return new ResourceAuthorityScopeId("conversation", session.Id);
        }

        internal ResourceAuthorityScopeId ScopeFor(ChatSession session, ResourceRef reference, bool live)
        {
            var address = reference == null ? null : ResourceUri.Parse(reference.Uri);
            if (address?.Provider == "catalog") return CatalogPublicationService.ScopeId;
            if (address?.Provider == "chat" && address.Segments.Count >= 3 &&
                address.Segments[0] == session?.DocumentAuthorityId)
                return Scope(session, true);
            if (address?.Provider == "context" || address?.Provider == "state")
            {
                var htmlMember = address.Provider == "state" && HtmlWorkspaceIdentity.IsMemberIdentity(reference.Identity);
                if (address.Segments.Count != 3 && !htmlMember || address.Segments[0] != "conversation" && address.Segments[0] != "document")
                    throw new ResourceRequestException("The embedded authority scope is invalid.", "RESOURCE_ACCESS_DENIED", false);
                var scope = Scope(session, address.Segments[0] == "document");
                if (address.Segments[1] != scope.Id)
                    throw new ResourceRequestException("The resource belongs to another authority scope.", "RESOURCE_ACCESS_DENIED", false);
                return scope;
            }
            return Scope(session, live);
        }

        internal void RetainView(ChatSession session, ResourceReadResult result, bool live)
        {
            if (result == null || result.Resource == null || !result.Resource.Reference.IsExact) return;
            var scope = ScopeFor(session, result.Resource.Reference, live);
            result.Coverage = result.Coverage ?? CoverageFor(result);
            if (result.Payload == null && result.Text != null && _payloads != null)
                result.Payload = PayloadRef.FromBlob(_payloads.StoreText(result.Text,
                    result.Representation == ResourceRepresentations.Tree && result.Tree != null
                        ? "application/json; charset=utf-8"
                        : result.Resource.MimeType ?? "text/plain; charset=utf-8"));
            _revisions.RegisterView(scope, new ResourceRevisionView(result.Resource.Reference,
                result.RetainedViewKey ?? result.Representation,
                result.ContentSha256, result.Payload, result.Coverage));
        }

        internal ResourceReadSelection ReadRetained(ChatSession session, ResourceReadRequest request, bool live)
        {
            if (!live) return null;
            ResourceReadCursor.ParseExact(request, ResourceReadCursor.ReadBinding(request.Reference.Uri, request.Representation));
            if (!request.Reference.IsExact || _payloads == null) return null;
            var scope = Scope(session, true);
            var view = _revisions.GetView(scope, request.Reference, request.Representation);
            if (view?.Payload == null || view.Coverage.Kind != ResourceCoverageKinds.Whole) return null;
            var descriptor = new ResourceDescriptor { Reference = request.Reference.Copy(),
                Provider = ResourceUri.Parse(request.Reference.Uri).Provider, Mutable = true };
            var retained = new ResourceSnapshotReadService(this, _payloads).Read(session, scope, descriptor, request);
            retained.Result.RawContentIncluded = true;
            return retained;
        }

        internal ResourceReadRequest PrepareRead(ChatSession session, ResourceReadRequest request, bool live)
        {
            EnsureReady(new[] { ScopeFor(session, request.Reference, live) });
            if (!live) return request;
            var binding = ResourceReadCursor.ReadBinding(request.Reference.Uri, request.Representation);
            var position = ResourceReadCursor.ParseExact(request, binding);
            if (!request.Reference.IsExact) return request;
            var scope = Scope(session, true);
            var head = _authority.GetHead(scope, request.Reference.Identity);
            if (head == null || head.Knowledge == HeadKnowledge.Unknown)
                throw new ResourceRequestException("The current resource head is unknown; reconcile it before an exact read.",
                    "RESOURCE_HEAD_UNKNOWN", true);
            if (head.Knowledge != HeadKnowledge.Known || !string.Equals(
                head.Revision.Revision, request.Reference.Revision, StringComparison.Ordinal))
            {
                var historical = _revisions.GetRevision(scope, request.Reference);
                throw new ResourceRequestException(historical == null
                    ? "The requested exact resource revision is unavailable."
                    : "The historical resource revision is retained but has no provider snapshot for this view.",
                    "RESOURCE_SNAPSHOT_UNAVAILABLE", false);
            }
            var metadata = _revisions.GetView(scope, head.Revision, request.Representation);
            if (!string.IsNullOrEmpty(position.Revision) && string.IsNullOrEmpty(metadata?.ContentSha256))
                throw new ResourceRequestException("The exact continuation view has no retained physical guard.", "RESOURCE_SNAPSHOT_UNAVAILABLE", false);
            return new ResourceReadRequest
            {
                Reference = new ResourceRef(request.Reference.Uri,
                    metadata == null ? null : metadata.ContentSha256),
                Representation = request.Representation,
                // Physical byte guards are private to the provider dispatch.
                Cursor = string.IsNullOrEmpty(position.Revision) ? null :
                    ResourceReadCursor.CreateRevisionBound(position.Offset, metadata.ContentSha256, binding),
                MaxChars = request.MaxChars, MaxRows = request.MaxRows, RowOffset = request.RowOffset,
                ViewPath = request.ViewPath, Fields = request.Fields, PartNumber = request.PartNumber,
                PageIndex = request.PageIndex, PageStartChar = request.PageStartChar,
                PageCharCount = request.PageCharCount
            };
        }

        internal ResourceReadSelection PublishRead(ChatSession session, ResourceReadSelection selection,
            ResourceReadRequest originalRequest, bool live, string retainedView = null)
        {
            if (selection == null || selection.Result == null ||
                selection.Result.Resource == null || selection.Result.Resource.Reference == null)
                return selection;
            var result = selection.Result;
            var identity = new ResourceIdentity(result.Resource.Reference.Uri);
            var scope = ScopeFor(session, result.Resource.Reference, live);
            var selectedReference = result.Resource.Reference;
            var addressed = new List<ResourceIdentity> { identity };
            ResourceIdentity planIdentity = null;
            if (!live && DocumentArtifactStore.IsPlan(session, selectedReference) && _payloads != null)
            {
                var plan = new DocumentArtifactStore(_authority, _revisions, _payloads).Read(ConversationMetadata.From(session), selectedReference);
                planIdentity = DocumentArtifactStore.PlanIdentity(session, PlanDocumentService.PlanId(plan));
                addressed.Add(planIdentity);
            }
            string currentId;
            if (!live && ChatResourceUri.TryGetCurrentArtifactId(session, selectedReference, out currentId))
            {
                var markdown = MarkdownDocumentIdentity.LogicalId(currentId);
                var html = HtmlWorkspaceIdentity.LogicalId(currentId);
                if (markdown != null) addressed.Add(MarkdownDocumentIdentity.Identity(session, markdown));
                if (html != null) addressed.Add(HtmlWorkspaceIdentity.Identity(session, html));
                string member;
                if (html != null && result.Resource.Kind == ChatHtmlResourceCatalog.FileKind &&
                    result.Resource.Metadata.TryGetValue("logicalMemberKey", out member))
                    addressed.Add(HtmlWorkspaceIdentity.MemberIdentity(session, html, member));
            }
            var snapshot = live && VbaResourceMutationDomain.SourceComponent(identity) != null
                ? _authority.Capture(scope) : _authority.CaptureAddressed(scope, addressed);
            var head = snapshot.GetHead(identity);
            ResourceAuthorityCommit publication = null;
            var contentSha256 = string.IsNullOrWhiteSpace(result.ContentSha256)
                ? result.Resource.ContentSha256
                : result.ContentSha256;
            ResourceReadPosition continuation = null;
            var cursorBinding = ResourceReadCursor.ReadBinding(identity.Uri, result.Representation);
            if (live && !string.IsNullOrWhiteSpace(result.NextCursor))
            {
                continuation = ResourceReadCursor.ParseRevisionBound(result.NextCursor, cursorBinding);
                if (!string.Equals(continuation.Revision, contentSha256, StringComparison.OrdinalIgnoreCase) ||
                    continuation.Offset != (long)result.Offset + result.ReturnedCharacters)
                    throw new ResourceRequestException("The provider continuation does not match the captured view.", "RESOURCE_CURSOR_INVALID", false);
            }
            ResourceRef exact = live ? null : result.Resource.Reference.Copy();
            if (!live)
            {
                if (_revisions.GetRevision(scope, exact) == null)
                    _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, result.Resource.ContentSha256,
                        result.Resource.Payload, dependencies: result.Resource.Dependencies));
                string artifactId;
                var provider = ResourceUri.Parse(exact.Uri).Provider;
                // Already-materialized state/context/catalog resources are activated
                // by their publication owners, never as a side effect of a read.
                if (provider != "state" && provider != "context" && scope.Kind != "catalog" && (head == null ||
                    (provider == "browser" || RNAssistant.Core.Services.ChatResourceUri.TryGetCurrentArtifactId(session, exact, out artifactId)) &&
                    (head.Revision == null || head.Revision.Revision != exact.Revision)))
                    publication = ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                    new[] { new ResourceHeadChange(identity, head, ResourceHeadState.Known(exact, snapshot.Generation + 1)) },
                    AuthorityCommitReason.InitialObservation);
            }
            if (live && head != null && head.Knowledge == HeadKnowledge.Known)
            {
                var currentMetadata = _revisions.GetView(scope, head.Revision, result.Representation);
                // Domain guards may normalize text (for example VBA line endings).
                // Equal guards cannot certify equal immutable source bytes.
                var wholeHash = result.SourceComplete == false ? null : result.CompleteViewPayload?.Sha256 ??
                    (result.Offset == 0 && result.Complete && result.Text != null ? TextPatternEngine.Sha256(result.Text) : null);
                var bytesDiffer = currentMetadata?.Coverage.Kind == ResourceCoverageKinds.Whole &&
                    currentMetadata.Payload != null && wholeHash != null && currentMetadata.Payload.Sha256 != wholeHash;
                if (!bytesDiffer && (currentMetadata == null || string.Equals(currentMetadata.ContentSha256,
                    contentSha256, StringComparison.OrdinalIgnoreCase)))
                    exact = head.Revision.Copy();
            }
            if (exact == null)
            {
                exact = new ResourceRef(identity.Uri, "r_" + Guid.NewGuid().ToString("N"));
                var metadata = new ResourceRevisionMetadata(exact, null,
                    null, head != null && head.Knowledge == HeadKnowledge.Known
                        ? head.Revision : null);
                _revisions.RegisterRevision(scope, metadata);
                var newGeneration = snapshot.Generation + 1;
                var after = ResourceHeadState.Known(exact, newGeneration);
                var changes = new List<ResourceHeadChange> { new ResourceHeadChange(identity, head, after) };
                ResourceEffect effect = null;
                var reason = AuthorityCommitReason.InitialObservation;
                if (head != null)
                {
                    reason = head.Knowledge == HeadKnowledge.Unknown
                        ? AuthorityCommitReason.Reconciliation
                        : AuthorityCommitReason.ExternalDrift;
                    var impacts = new List<ResourceImpact> { new ResourceImpact(identity, ResourceImpactRelation.Intersects,
                            result.Coverage ?? ResourceCoverage.Whole(),
                            head.Knowledge == HeadKnowledge.Known ? head.Revision : null, exact,
                            head.Knowledge == HeadKnowledge.Unknown ? "reconciled" : "external-drift") };
                    if (head.Knowledge == HeadKnowledge.Known)
                        foreach (var related in VbaResourceMutationDomain.RelatedSources(identity, snapshot))
                        {
                            var prior = snapshot.GetHead(related);
                            if (prior.Knowledge != HeadKnowledge.Known) continue;
                            impacts.Add(new ResourceImpact(related, ResourceImpactRelation.Intersects));
                            changes.Add(new ResourceHeadChange(related, prior,
                                ResourceHeadState.Unknown(related, newGeneration, "related VBA source changed")));
                        }
                    effect = new ResourceEffect("re_" + Guid.NewGuid().ToString("N"),
                        "resource.read", ResourceEffectOutcome.ExternalDriftObserved, impacts,
                        "provider observation");
                }
                var commit = ResourceAuthorityCommit.Create(scope, snapshot.Generation,
                    effect, changes, reason);
                publication = commit;
            }

            result.Resource.Reference = exact.Copy();
            if (continuation != null)
                result.NextCursor = ResourceReadCursor.CreateRevisionBound(continuation.Offset, exact.Revision, cursorBinding);
            if (!live)
            {
                if (planIdentity != null)
                {
                    var logical = snapshot.GetHead(planIdentity);
                    if (logical?.Knowledge == HeadKnowledge.Known && _revisions.GetRevision(scope, logical.Revision)?.Dependencies
                        .Any(dependency => dependency.Kind == "immutable-snapshot" && dependency.Resource.Uri == exact.Uri && dependency.Resource.Revision == exact.Revision) == true)
                        result.Resource.Dependencies.Add(new ResourceDependency(logical.Revision, "text", ResourceCoverage.Whole(), "current-state"));
                }
                string artifactId;
                if (ChatResourceUri.TryGetCurrentArtifactId(session, exact, out artifactId) &&
                    (HtmlWorkspaceIdentity.LogicalId(artifactId) != null || MarkdownDocumentIdentity.LogicalId(artifactId) != null))
                {
                    var logicalIdentity = MarkdownDocumentIdentity.LogicalId(artifactId) != null
                        ? MarkdownDocumentIdentity.Identity(session, MarkdownDocumentIdentity.LogicalId(artifactId))
                        : HtmlWorkspaceIdentity.Identity(session, HtmlWorkspaceIdentity.LogicalId(artifactId));
                    var logical = snapshot.GetHead(logicalIdentity);
                    if (logical?.Knowledge == HeadKnowledge.Known)
                    {
                        var source = _revisions.GetRevision(scope, logical.Revision)?.Dependencies.SingleOrDefault(item => item.Kind == "immutable-snapshot")?.Resource;
                        string sourceId;
                        if (source != null && ChatResourceUri.TryGetArtifactId(session, source, out sourceId) && sourceId == artifactId)
                        {
                            string memberKey;
                            var member = result.Resource.Kind == ChatHtmlResourceCatalog.FileKind &&
                                result.Resource.Metadata.TryGetValue("logicalMemberKey", out memberKey)
                                    ? snapshot.GetHead(HtmlWorkspaceIdentity.MemberIdentity(session,
                                        HtmlWorkspaceIdentity.LogicalId(artifactId), memberKey)) : null;
                            result.Resource.Dependencies.Add(new ResourceDependency(
                                member?.Knowledge == HeadKnowledge.Known ? member.Revision : logical.Revision,
                                member?.Knowledge == HeadKnowledge.Known ? "source" : "text",
                                ResourceCoverage.Whole(), "current-state"));
                        }
                    }
                }
                if (ChatResourceUri.TryGetCurrentArtifactId(session, exact, out artifactId))
                {
                    var name = artifactId == session.ActiveTaskListArtifactId ? "task-list" : null;
                    if (name != null)
                    {
                        var state = _authority.GetHead(scope, ResourceStateProvider.Identity(scope, name));
                        if (state?.Knowledge == HeadKnowledge.Known)
                            result.Resource.Dependencies.Add(new ResourceDependency(state.Revision, "text", ResourceCoverage.Whole(), "current-state"));
                    }
                }
            }
            result.ContentSha256 = contentSha256;
            result.Resource.ContentSha256 = contentSha256;
            result.Resource.Coverage = result.Coverage ?? CoverageFor(result);
            result.Coverage = result.Resource.Coverage;
            if (result.Text != null && _payloads != null)
                result.Payload = PayloadRef.FromBlob(_payloads.StoreText(result.Text, result.Resource.MimeType ?? "text/plain; charset=utf-8"));
            if (result.CompleteViewPayload == null)
                _revisions.RegisterView(scope, new ResourceRevisionView(exact,
                    retainedView ?? result.RetainedViewKey ?? result.Representation,
                    contentSha256, result.Payload, result.Coverage));
            else
                _revisions.RegisterView(scope, new ResourceRevisionView(exact,
                    retainedView ?? result.RetainedViewKey ?? result.Representation,
                    contentSha256, result.CompleteViewPayload, ResourceCoverage.Whole(), result.CompleteViewParts));
            // Every referenced view is durable before the head becomes visible to another reader.
            result.AuthorityGeneration = publication == null ? snapshot.Generation :
                _authority.Publish(publication, includeAllHeads: false).Snapshot.Generation;
            if (originalRequest?.Reference?.IsExact == true && originalRequest.Reference.Revision != exact.Revision)
                throw new ResourceRequestException("The resource changed while resolving the requested revision.",
                    "RESOURCE_REVISION_CHANGED", true);
            selection.ResourceRefs = (selection.ResourceRefs ?? new ResourceRef[0])
                .Select(reference => reference != null && reference.Identity.Equals(identity)
                    ? exact.Copy() : reference == null ? null : reference.Copy())
                .Where(reference => reference != null)
                .ToArray();
            if (selection.ResourceRefs.Count == 0) selection.ResourceRefs = new[] { exact.Copy() };
            return selection;
        }

        internal void ApplyHead(ResourceDescriptor descriptor, ChatSession session, bool live)
        {
            if (!live || descriptor == null || descriptor.Reference == null) return;
            var head = _authority.GetHead(Scope(session, true), descriptor.Reference.Identity);
            if (head != null && head.Knowledge == HeadKnowledge.Known)
                descriptor.Reference = head.Revision.Copy();
            else descriptor.Reference = new ResourceRef(descriptor.Reference.Uri);
        }

        private static ResourceCoverage CoverageFor(ResourceReadResult result)
        {
            if (result == null) return ResourceCoverage.Whole();
            if (result.Offset == 0 && result.Complete && result.SourceComplete != false) return ResourceCoverage.Whole();
            return new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: result.Offset,
                end: result.Offset + Math.Max(0, result.ReturnedCharacters));
        }
    }

    internal sealed class ResourceMutationAuthorityObserver : IToolMutationObserver
    {
        internal bool HasConversationOrigin { get { return _origin != null; } }
        private readonly ResourceAuthorityService _authority;
        private readonly IResourceMutationJournal _journal;
        private readonly ChatSession _session;
        private readonly ChatBlobStore _payloads;
        private readonly Action<ChatSession> _persistResources;
        private readonly Func<ResourceIdentity, ResourceMutationReadBack> _captureCatalog;
        private readonly Func<ToolExecutionContext, ResourceMutationOrigin> _origin;
        private readonly Dictionary<string, MutationAttempt> _attempts =
            new Dictionary<string, MutationAttempt>(StringComparer.Ordinal);
        private readonly object _sync = new object();
        private readonly Dictionary<string, IDisposable> _leases = new Dictionary<string, IDisposable>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _documentOperationKeys = new Dictionary<string, string>(StringComparer.Ordinal);

        internal ResourceMutationAuthorityObserver(ResourceAuthorityService authority,
            IResourceMutationJournal journal, ChatSession session, ChatBlobStore payloads,
            Action<ChatSession> persistResources = null,
            Func<ResourceIdentity, ResourceMutationReadBack> captureCatalog = null,
            Func<ToolExecutionContext, ResourceMutationOrigin> origin = null)
        {
            _authority = authority ?? throw new ArgumentNullException(nameof(authority));
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _payloads = payloads ?? throw new ArgumentNullException(nameof(payloads));
            _persistResources = persistResources;
            _captureCatalog = captureCatalog;
            _origin = origin;
        }

        public string Prepare(ToolExecutionContext context, IDictionary<string, object> arguments, string preparedStateJson = null)
        {
            // Conversation metadata and cross-chat delivery never use document authority.
            if (AgentCommunicationToolCatalog.Owns(context.Call.Name) || context.Call.Name == ChatRenameToolHandler.ToolId) return null;
            var route = ResourceMutationToolCatalog.Owns(context.Call.Name) ? RNAssistant.Office.Tools.ResourceMutationPrepared.Read(preparedStateJson) : null;
            var operation = route?.Operation ?? context.Call.Name;
            // Existing domain owners provide intent and the read-back supported
            // by each operation. The native journal pins the accepted call and
            // runtime entry in Prepare, then atomically publishes its authority
            // outcome with that same origin. Opaque calls retain Unknown effects.
            if (_origin != null && TaskListToolCatalog.Owns(operation) && _persistResources == null)
                throw new ToolMutationPreparationException("task_list_persistence_unavailable", "Task-list persistence is unavailable.");
            if (route != null) { arguments = route.RoutingArguments; preparedStateJson = route.OwnerState; }
            if (operation.StartsWith("vba.module.", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(preparedStateJson))
            {
                // Restore is addressed by a backup, while its existing VBA owner
                // pins the live component. Use that prepared target for authority
                // intent; an invalidated project container is not the write target.
                var prepared = JsonConvert.DeserializeObject<RNAssistant.Office.Tools.VbaNativePreparedState>(preparedStateJson ?? "null");
                if (prepared?.Version != 2 || prepared.ToolId != operation || string.IsNullOrWhiteSpace(prepared.ModuleName) ||
                    prepared.ArgumentsSha256 != TextPatternEngine.Sha256(context.Call.ArgumentsJson))
                    throw new ToolMutationPreparationException("vba_prepared_state_mismatch", "VBA authority intent requires its exact prepared live component.");
                arguments = new Dictionary<string, object>(arguments ?? new Dictionary<string, object>());
                arguments["moduleName"] = prepared.ModuleName;
                if (!string.IsNullOrWhiteSpace(prepared.TargetModuleName)) arguments["newModuleName"] = prepared.TargetModuleName;
            }
            if (operation == ExcelPowerQuerySourceToolHandler.Operation)
            {
                var query = JsonConvert.DeserializeObject<ExcelPowerQuerySourcePrepared>(preparedStateJson ?? "null");
                if (query == null || string.IsNullOrWhiteSpace(query.QueryName))
                    throw new ToolMutationPreparationException("excel_query_preparation_missing", "Prepared Power Query source identity is required.");
                arguments = new Dictionary<string, object>(arguments) { ["affectedTables"] = query.AffectedTables ?? new string[0] };
            }
            if (ExcelPowerQueryMutationDomain.OwnsOperation(operation) && route == null)
            {
                var query = JsonConvert.DeserializeObject<RNAssistant.Office.Tools.ExcelPowerQueryToolPrepared>(preparedStateJson ?? "null");
                if (query == null || query.Operation != operation || string.IsNullOrWhiteSpace(query.QueryName))
                    throw new ToolMutationPreparationException("excel_query_preparation_missing", "Exact prepared Power Query bindings are required.");
                arguments = new Dictionary<string, object> {
                    ["queryName"] = query.QueryName,
                    ["sheet"] = query.Refresh?.Sheet ?? query.Load?.Sheet,
                    ["table"] = query.Refresh?.Table ?? query.Load?.Table
                };
            }
            var scope = ResourceMutationDomains.Scope(_authority, _session, operation);
            var expected = StringArgument(arguments, "expectedRevision");
            var browser = RNAssistant.Office.Tools.ExternalBrowserToolHandler.Owns(operation)
                ? JsonConvert.DeserializeObject<RNAssistant.Office.Tools.ExternalBrowserPrepared>(preparedStateJson) : null;
            if (browser != null) expected = browser.Visual ? null : browser.Observation?.Revision;
            var lease = _journal.AcquireScope(scope, ResourceMutationDomains.IsDocumentArtifactOperation(operation));
            try
            {
                var snapshot = _authority.CaptureMany(new[] { scope }).Get(scope);
                if (TaskListToolCatalog.Owns(operation)) TaskListPublication.RequireCurrent(_session, snapshot, _authority.Revisions, _payloads);
                var impacts = browser != null ? new[] { new ResourceImpact(browser.MutationTarget, ResourceImpactRelation.Exact) }
                    : RNAssistant.Core.Tools.PlanDocumentToolCatalog.Owns(operation)
                    ? PreparePlan(context, arguments, operation, route == null ? null : PlanResourcePrepared.Read(preparedStateJson).Command)
                    : RNAssistant.Office.Tools.MarkdownDocumentToolCatalog.Owns(operation)
                        ? MarkdownDocumentService.PreparePublication(_session, context, preparedStateJson,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), _authority)
                    : RNAssistant.Office.Tools.AuthoredFileToolCatalog.Owns(operation)
                        ? AuthoredFileService.PreparePublication(_session, context, preparedStateJson,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), _authority)
                    : HtmlWorkspacePublication.Owns(operation)
                        ? HtmlWorkspacePublication.Prepare(_session, context, arguments,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), _authority, operation, HtmlWorkspaceCommand.Read(preparedStateJson))
                        : ResourceMutationDomains.Impacts(scope, operation, arguments, snapshot);
                var target = impacts[0].Identity;
                if (ResourceMutationDomains.IsDocumentArtifactOperation(operation) || TaskListToolCatalog.Owns(operation) ||
                    CatalogResourceMutationDomain.OwnsOperation(operation))
                    expected = snapshot.GetHead(target)?.Revision?.Revision;
                var payload = PayloadRef.FromBlob(_payloads.StoreText(context.Call.ArgumentsJson, "application/json"));
                var attempt = _journal.Prepare(scope, operation, target, expected, payload, intendedImpacts: impacts, origin: _origin?.Invoke(context));
                lock (_sync)
                {
                    _attempts[attempt.AttemptId] = attempt; _leases[attempt.AttemptId] = lease;
                    if (HtmlWorkspacePublication.Owns(operation))
                        _documentOperationKeys[attempt.AttemptId] = HtmlWorkspacePublication.OperationKey(_session, context);
                    if (RNAssistant.Core.Tools.PlanDocumentToolCatalog.Owns(operation))
                        _documentOperationKeys[attempt.AttemptId] = PlanDocumentService.CreationId(_session, context);
                }
                return attempt.AttemptId;
            }
            catch { if (HtmlWorkspacePublication.Owns(operation)) _session.PreparedHtmlWorkspaceId = null; lease.Dispose(); throw; }
        }

        public void MarkDispatchMayHaveOccurred(string attemptId)
        {
            var next = _journal.MarkDispatchMayHaveOccurred(attemptId);
            lock (_sync) _attempts[attemptId] = next;
        }

        private IReadOnlyList<ResourceImpact> PreparePlan(ToolExecutionContext context, IDictionary<string, object> arguments, string operation, PlanResourceCommand command)
        { return PlanDocumentPublication.Prepare(_session, context,
            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), operation, command); }

        public ResourceAuthorityCommit Complete(string attemptId, ToolExecutionRecord record, string preparedStateJson = null)
        {
            var route = ResourceMutationToolCatalog.Owns(record.Context.Call.Name) ? RNAssistant.Office.Tools.ResourceMutationPrepared.Read(preparedStateJson) : null;
            if (route != null) preparedStateJson = route.OwnerState;
            MutationAttempt attempt;
            string documentOperationKey;
            lock (_sync)
            {
                if (!_attempts.TryGetValue(attemptId, out attempt))
                    throw new InvalidOperationException("Mutation authority attempt is missing.");
                _documentOperationKeys.TryGetValue(attemptId, out documentOperationKey);
            }
            if (attempt.State != MutationAttemptState.DispatchMayHaveOccurred)
                throw new InvalidOperationException("A dispatched mutation lacks its durable dispatch marker.");
            try
            {
                var readBack = record.ResourceReadBack.ToList();
                if (ResourceMutationDomains.IsDocumentArtifactOperation(attempt.Operation))
                {
                    if (record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange && HtmlWorkspacePublication.Owns(attempt.Operation))
                        readBack.AddRange(HtmlWorkspacePublication.ReadBack(_session, attempt, record.Context, documentOperationKey,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), _payloads, route?.RoutingArguments, route?.Operation,
                            record.Result?.Resources.FirstOrDefault(reference => {
                                string id; return ChatResourceUri.TryGetArtifactId(_session, reference, out id) &&
                                    HtmlWorkspaceIdentity.LogicalId(id) == ResourceUri.Parse(attempt.Target.Uri).Segments.Last() &&
                                    !ResourceUri.Parse(reference.Uri).Segments.Contains("member");
                            })));
                    else if (record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange && RNAssistant.Office.Tools.MarkdownDocumentToolCatalog.Owns(attempt.Operation))
                        readBack.AddRange(MarkdownDocumentService.ReadBack(_session, attempt, record, preparedStateJson,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), _payloads));
                    else if (record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange && RNAssistant.Office.Tools.AuthoredFileToolCatalog.Owns(attempt.Operation))
                        readBack.AddRange(AuthoredFileService.ReadBack(_session, attempt, record, preparedStateJson,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads), _payloads));
                    else if (record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange)
                        readBack.AddRange(PlanDocumentPublication.Retain(_session, attempt, documentOperationKey,
                            new DocumentArtifactStore(_authority.Store, _authority.Revisions, _payloads)));
                    ResourceAuthorityCommit publication = null;
                    for (var retry = 0; retry < 8; retry++)
                    {
                        try { publication = PublishAttempt(_authority, _journal, attempt, record, readBack); break; }
                        catch (ResourceAuthorityConflictException) when (retry < 7)
                        { /* Only retry authority publication after an unrelated generation change. */ }
                    }
                    if (record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange) _persistResources?.Invoke(_session);
                    return publication;
                }
                if (attempt.ScopeId.Kind == "catalog" &&
                    attempt.Operation != RNAssistant.Office.Tools.HtmlWorkspaceToolCatalog.PublishAssetToolId &&
                    record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange)
                {
                    if (_captureCatalog == null) throw new InvalidOperationException("Catalog publication requires its typed read-back owner.");
                    readBack.AddRange(attempt.IntendedImpacts.Select(impact => _captureCatalog(impact.Identity)));
                }
                if (attempt.ScopeId.Kind == "conversation" && !RNAssistant.Office.Tools.ExternalBrowserToolHandler.Owns(attempt.Operation) &&
                    record.Evidence?.Effect == ToolEffectEvidence.VerifiedChange)
                {
                    if (_persistResources != null) _persistResources(_session);
                    readBack.AddRange(CaptureConversationReadBack(attempt));
                }
                return PublishAttempt(_authority, _journal, attempt, record, readBack);
            }
            finally { Release(attemptId); }
        }

        private IEnumerable<ResourceMutationReadBack> CaptureConversationReadBack(MutationAttempt attempt)
        {
            foreach (var impact in attempt.IntendedImpacts.Where(item => ResourceMutationDomains.Provider(item.Identity) == "state"))
            {
                var name = ResourceUri.Parse(impact.Identity.Uri).Segments.Last();
                if (attempt.Operation == "common.chat_clear")
                {
                    if (!string.IsNullOrEmpty(_session.ActiveHtmlArtifactId) || !string.IsNullOrEmpty(_session.ActivePlanDocumentArtifactId) ||
                        !string.IsNullOrEmpty(_session.ActiveTaskListArtifactId) || (_session.Artifacts?.Count ?? 0) != 0)
                        throw new InvalidOperationException("Chat clear did not remove its active resource membership.");
                    yield return new ResourceMutationReadBack(impact.Identity, false);
                    continue;
                }
                if (name == "artifacts")
                {
                    var references = (_session.Artifacts ?? new List<ChatArtifact>()).Where(item => item != null)
                        .Select(item => ChatResourceUri.CreateArtifactRevision(_session, item))
                        .OrderBy(item => item.Uri, StringComparer.Ordinal).ToArray();
                    var manifest = PayloadRef.FromBlob(_payloads.StoreText(JsonConvert.SerializeObject(references), "application/json"));
                    yield return new ResourceMutationReadBack(impact.Identity, true, "text", manifest.Sha256, manifest,
                        dependencies: references.Select(reference => new ResourceDependency(reference, kind: "member")));
                    continue;
                }
                if (name != "task-list") continue;
                yield return TaskListPublication.Capture(_session, _payloads);
            }
        }

        private static bool SameCapturedState(IResourceRevisionStore revisions, ResourceAuthorityScopeId scope,
            ResourceHeadState before, ResourceMutationReadBack captured)
        {
            if (captured == null) return false;
            if (!captured.Exists) return before == null || before.Knowledge == HeadKnowledge.Unavailable;
            if (before?.Knowledge != HeadKnowledge.Known) return false;
            var prior = revisions.GetRevision(scope, before.Revision);
            // A no-op requires the same immutable source(s), not merely equal bytes.
            return prior != null && prior.Payload != null && captured.Payload != null &&
                prior.ContentSha256 == captured.ContentSha256 &&
                JsonConvert.SerializeObject(prior.Dependencies) == JsonConvert.SerializeObject(captured.Dependencies);
        }

        private static ResourceAuthorityCommit PublishAttempt(ResourceAuthorityService authority,
            IResourceMutationJournal journal, MutationAttempt attempt, ToolExecutionRecord record,
            IReadOnlyList<ResourceMutationReadBack> capturedReadBack = null)
        {
            if (PlanDocumentToolCatalog.Owns(attempt.Operation))
                return PlanDocumentPublication.Publish(authority.Store, authority.Revisions, journal, attempt, record, capturedReadBack);
            if (TaskListToolCatalog.Owns(attempt.Operation))
                return TaskListPublication.Publish(authority.Store, authority.Revisions, journal, attempt, record,
                    capturedReadBack?.SingleOrDefault(item => item.Identity.Equals(attempt.Target)));
            var prior = authority.Store.Capture(attempt.ScopeId).FindMutationCommit(attempt.AttemptId);
            if (prior != null) { journal.Resolve(attempt.AttemptId, prior.CommitId); return prior; }
            var snapshot = authority.Store.Capture(attempt.ScopeId);
            if (ResourceMutationDomains.IsDocumentArtifactOperation(attempt.Operation) &&
                snapshot.GetHead(attempt.Target)?.Revision?.Revision != attempt.ExpectedRevision)
                throw new InvalidOperationException("The prepared artifact head changed before publication; reconcile the retained attempt without replay.");
            var outcome = Outcome(record);
            if (outcome == ResourceEffectOutcome.VerifiedChanged && (attempt.Operation == "vba.module.restore" ||
                attempt.Operation == "markdown.restore" || attempt.Operation == "plan.document.restore" || attempt.Operation == "html.workspace.restore" ||
                attempt.Operation == "html.workspace.redo" || attempt.Operation == "common.chat_edit" || attempt.Operation == "resource.restore"))
                outcome = ResourceEffectOutcome.Restored;
            var readBack = capturedReadBack ?? (record == null ? null : record.ResourceReadBack) ?? new ResourceMutationReadBack[0];
            var returned = record?.Result?.Resources.Where(reference => reference.IsExact &&
                ResourceMutationDomains.Provider(reference.Identity) == "chat" &&
                snapshot.GetHead(reference.Identity) == null).ToArray() ?? new ResourceRef[0];
            var candidates = attempt.IntendedImpacts.Concat(readBack.Select(item =>
                new ResourceImpact(item.Identity, ResourceImpactRelation.Exact, item.Coverage)))
                .Concat(returned.Select(item => new ResourceImpact(item.Identity, ResourceImpactRelation.Exact)))
                .GroupBy(item => item.Identity.Uri, StringComparer.Ordinal).Select(group => group.First()).ToArray();
            var changes = new List<ResourceHeadChange>();
            var impacts = new List<ResourceImpact>();
            var changed = outcome == ResourceEffectOutcome.VerifiedChanged || outcome == ResourceEffectOutcome.Restored;
            foreach (var impact in candidates)
            {
                var before = snapshot.GetHead(impact.Identity);
                var captured = readBack.FirstOrDefault(item => item.Identity.Equals(impact.Identity));
                var browserObserved = captured?.Revision != null && outcome != ResourceEffectOutcome.UnknownAfterDispatch &&
                    record?.ResourceEvidence.Any(item => item.BrowserOrigin == BrowserObservationOrigin.AfterAction && item.View == captured.View &&
                        item.Payload?.Sha256 == captured.Payload?.Sha256 && item.Dependencies.Any(dependency =>
                            dependency.Resource.Uri == captured.Revision.Uri && dependency.Resource.Revision == captured.Revision.Revision)) == true;
                if (changed && (ConversationResourceMutationDomain.IsHistoryMutation(attempt.Operation) ||
                    outcome == ResourceEffectOutcome.VerifiedChanged && HtmlWorkspacePublication.Owns(attempt.Operation) &&
                    HtmlWorkspaceIdentity.IsMemberIdentity(impact.Identity)) &&
                    SameCapturedState((IResourceRevisionStore)authority.Store, attempt.ScopeId, before, captured)) continue;
                var exact = changed || browserObserved ? captured?.Revision ?? returned.FirstOrDefault(item => item.Identity.Equals(impact.Identity)) : null;
                ResourceHeadState after = before;
                if (browserObserved || changed && (exact != null || captured != null && captured.Exists))
                {
                    exact = exact ?? new ResourceRef(impact.Identity.Uri, "r_" + Guid.NewGuid().ToString("N"));
                    var revisions = (IResourceRevisionStore)authority.Store;
                    ResourceRef restoredFrom = outcome == ResourceEffectOutcome.Restored ? captured?.RestoredFrom : null;
                    if (outcome == ResourceEffectOutcome.Restored && captured != null && restoredFrom == null)
                    {
                        var source = captured.Dependencies.FirstOrDefault(item => item.Kind == "immutable-snapshot")?.Resource;
                        restoredFrom = snapshot.Commits.SelectMany(item => item.HeadChanges)
                            .Where(item => item.Identity.Equals(impact.Identity) && item.After.Knowledge == HeadKnowledge.Known)
                            .Select(item => item.After.Revision)
                            .FirstOrDefault(reference => revisions.GetRevision(attempt.ScopeId, reference)?.Dependencies
                                .Any(dependency => source != null && dependency.Resource.Uri == source.Uri && dependency.Resource.Revision == source.Revision) == true);
                        restoredFrom = restoredFrom ?? source;
                    }
                    if (revisions.GetRevision(attempt.ScopeId, exact) == null)
                        revisions.RegisterRevision(attempt.ScopeId,
                            new ResourceRevisionMetadata(exact, captured?.ContentSha256, captured?.Payload, before?.Revision,
                                restoredFrom: restoredFrom, dependencies: captured?.Dependencies));
                    if (captured != null && !string.IsNullOrWhiteSpace(captured.View))
                        ((IResourceRevisionStore)authority.Store).RegisterView(attempt.ScopeId,
                            new ResourceRevisionView(exact, captured.View, captured.ContentSha256, captured.Payload, captured.Coverage, captured.Parts));
                    after = ResourceHeadState.Known(exact, snapshot.Generation + 1);
                }
                else if (changed && captured != null && !captured.Exists)
                    after = ResourceHeadState.Unavailable(impact.Identity, snapshot.Generation + 1, "verified removal");
                else if (changed || outcome == ResourceEffectOutcome.UnknownAfterDispatch || outcome == ResourceEffectOutcome.ObservedAfterInput)
                    after = ResourceHeadState.Unknown(impact.Identity, snapshot.Generation + 1,
                        changed ? "effect verified; this resource has no captured after-state" : "mutation:" + attempt.AttemptId);
                if (after != before) changes.Add(new ResourceHeadChange(impact.Identity, before, after));
                impacts.Add(new ResourceImpact(impact.Identity, impact.Relation, impact.Coverage,
                    before?.Revision, after?.Revision, impact.ChangeKind ?? "tool-mutation"));
            }
            if (changed && changes.Count == 0 && ConversationResourceMutationDomain.IsHistoryMutation(attempt.Operation))
                outcome = ResourceEffectOutcome.VerifiedNoChange;
            var effect = new ResourceEffect("re_" + Guid.NewGuid().ToString("N"),
                attempt.Operation, outcome, impacts, Verification(record));
            var commit = ResourceAuthorityCommit.Create(attempt.ScopeId, snapshot.Generation,
                effect, changes, outcome == ResourceEffectOutcome.Restored
                    ? AuthorityCommitReason.Restore : AuthorityCommitReason.MutationEffect,
                attempt.AttemptId);
            authority.Store.Publish(commit);
            journal.Resolve(attempt.AttemptId, commit.CommitId);
            return commit;
        }

        public void AbandonBeforeDispatch(string attemptId)
        {
            try { _journal.AbandonBeforeDispatch(attemptId); }
            finally { Release(attemptId); }
        }

        private void Release(string attemptId)
        {
            lock (_sync)
            {
                MutationAttempt attempt;
                if (_attempts.TryGetValue(attemptId, out attempt) && HtmlWorkspacePublication.Owns(attempt.Operation))
                    _session.PreparedHtmlWorkspaceId = null;
                _attempts.Remove(attemptId);
                _documentOperationKeys.Remove(attemptId);
                // Clear transient intent before the next document writer can acquire the lease.
                IDisposable lease;
                if (_leases.TryGetValue(attemptId, out lease)) { _leases.Remove(attemptId); lease.Dispose(); }
            }
        }

        public void ReleaseUnresolved(string attemptId) { Release(attemptId); }

        internal static void ReconcileInterrupted(ResourceAuthorityService authority, IResourceMutationJournal journal)
        {
            foreach (var pending in journal.Unresolved())
            {
                if (!OwnsInterrupted(journal, pending)) continue;
                IDisposable lease;
                try { lease = journal.AcquireScope(pending.ScopeId); }
                catch (System.IO.IOException) { continue; }
                using (lease)
                {
                    var current = journal.Unresolved(pending.ScopeId).FirstOrDefault(item => item.AttemptId == pending.AttemptId);
                    if (current == null) continue;
                    if (current.State == MutationAttemptState.Prepared) journal.AbandonBeforeDispatch(current.AttemptId);
                    else PublishAttempt(authority, journal, current, null);
                }
            }
        }

        private static bool OwnsInterrupted(IResourceMutationJournal journal, MutationAttempt attempt)
        {
            // The journal is shared with Workspace. In particular, resolving a file
            // move here would detach its two-path intent before the file owner sees it.
            var operation = attempt.Operation;
            if (attempt.ScopeId.Kind == "document")
                return ResourceMutationDomains.IsDocumentArtifactOperation(operation) ||
                    new VbaResourceMutationDomain().Owns(operation) || ExcelPowerQueryMutationDomain.OwnsOperation(operation) ||
                    (operation == ExcelRangeMutationToolIds.ClearRange && ResourceMutationDomains.Provider(attempt.Target) == "excel") ||
                    attempt.Target.Equals(new ResourceIdentity(ResourceUri.Create("document", attempt.ScopeId.Id, "root")));
            if (attempt.ScopeId.Equals(CatalogPublicationService.ScopeId))
                return CatalogResourceMutationDomain.OwnsOperation(operation) || LocalHtmlAssetMutationDomain.OwnsOperation(operation);
            if (attempt.ScopeId.Kind != "conversation") return false;
            if (ConversationResourceMutationDomain.IsHistoryMutation(operation))
                return attempt.IntendedImpacts.Any(impact =>
                    impact.Identity.Equals(ResourceStateProvider.Identity(attempt.ScopeId, "artifacts")));
            if (TaskListToolCatalog.Owns(operation) && journal is ResourceJournal resources)
            {
                var origin = resources.Attempt(attempt.ScopeId, attempt.AttemptId)?.Fact.Call?.Origin;
                return origin?.ConversationScope.StartsWith("document:", StringComparison.Ordinal) == true;
            }
            return ExternalBrowserToolHandler.Owns(operation) || ResourceDefinitionToolHandler.Owns(operation) ||
                new ConversationResourceMutationDomain().Owns(operation);
        }

        private static ResourceEffectOutcome Outcome(ToolExecutionRecord record)
        {
            if (record == null || record.Evidence == null) return ResourceEffectOutcome.UnknownAfterDispatch;
            if (record.Evidence.Effect == ToolEffectEvidence.VerifiedChange) return ResourceEffectOutcome.VerifiedChanged;
            if (record.Evidence.Effect == ToolEffectEvidence.VerifiedNoChange) return ResourceEffectOutcome.VerifiedNoChange;
            if (record.Evidence.Effect == ToolEffectEvidence.ObservedAfterInput) return ResourceEffectOutcome.ObservedAfterInput;
            if (record.Evidence.Effect == ToolEffectEvidence.Unknown || record.Outcome == ToolExecutionOutcome.Unknown)
                return ResourceEffectOutcome.UnknownAfterDispatch;
            return record.MayHaveDispatched ? ResourceEffectOutcome.UnknownAfterDispatch : ResourceEffectOutcome.FailedNoEffect;
        }

        private static string Verification(ToolExecutionRecord record)
        {
            return record == null || record.Evidence == null ? "unknown" : record.Evidence.Effect.ToString();
        }


        private static string StringArgument(IDictionary<string, object> arguments, string key)
        {
            object value;
            return arguments != null && arguments.TryGetValue(key, out value) && value != null
                ? Convert.ToString(value) : null;
        }
    }
}
