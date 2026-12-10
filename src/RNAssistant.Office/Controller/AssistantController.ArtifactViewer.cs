using System.Collections.Generic;
using RNAssistant.Core.Persistence;
using System;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Models;
using RNAssistant.Office.Contracts;
using RNAssistant.Core.Services;
using RNAssistant.Office.Services;
using System.Threading;

namespace RNAssistant.Office
{
    public sealed partial class AssistantController
    {
        public ArtifactLibraryPageResponse GetArtifactLibraryPage(ArtifactLibraryPageRequest request)
        { return ArtifactLibraryProjectionService.Page(LoadArtifactViewerSession(request?.ChatId), request); }

        public ArtifactLibraryHistoryResponse GetArtifactLibraryHistory(ArtifactLibraryHistoryRequest request)
        { return ArtifactLibraryProjectionService.History(LoadArtifactViewerSession(request?.ChatId), request); }

        public RNAssistant.Application.Contracts.HtmlProjectImportResult CreateHtmlProjectFromArtifact(
            HtmlProjectImportRequest request, CancellationToken token)
        {
            if (request == null || request.Backing != RNAssistant.Application.Contracts.HtmlProjectBacking.Managed)
                throw new ArgumentException("Поддерживается создание проекта в хранилище приложения.");
            ArtifactTransferPackage source;
            try
            {
                token.ThrowIfCancellationRequested();
                var session = LoadArtifactViewerSession(request.ChatId);
                source = ArtifactCatalog().ReadHtmlProjectSource(session, request.DocumentId, request.ResourceUri);
            }
            catch (Exception error) { return new RNAssistant.Application.Contracts.HtmlProjectImportResult {
                Status = RNAssistant.Application.Contracts.HtmlProjectImportStatus.Rejected, Backing = request.Backing,
                Message = error.Message, Reason = (error as RNAssistant.Application.HtmlProjectImportException)?.Reason ?? RNAssistant.Application.Contracts.BrowserRefusalCode.InvalidContent }; }
            return new RNAssistant.Application.HtmlProjectImportService(_paths).Import(source, token);
        }

        private ArtifactCatalogService ArtifactCatalog()
        {
            return new ArtifactCatalogService(_documentAuthorityRegistry, _artifacts,
                _artifactWorkingSet, _resourceAuthorityStore, _toolExecutor.Payloads, _resourceAuthorityStore);
        }

        public ArtifactCatalogResponse ListArtifactCatalog(ArtifactCatalogRequest request, CancellationToken token = default(CancellationToken))
        {
            IReadOnlyList<ResourceRef> membership;
            var actor = _conversationRouter.ReadCatalogActor(request?.ChatId, out membership) ??
                _chatSessions.AddressedDraft(request?.ChatId) ?? throw new ChatSessionNotFoundException(request?.ChatId);
            return ArtifactCatalog().List(actor, request, actor.Revision > 0 ? membership : null, token);
        }

        public ArtifactTransferDownload ExportArtifact(ArtifactTransferRequest request, CancellationToken token)
        {
            var session = LoadArtifactViewerSession(request?.ChatId);
            ArtifactTransferContent content = null;
            var data = _resourceData.OpenDownload(ConversationMetadata.From(session), ArtifactCatalogService.Owner, ArtifactTransferPackage.MaximumBytes,
                cancellation => {
                    cancellation.ThrowIfCancellationRequested();
                    content = ArtifactCatalog().Export(session, request);
                    return new ResourceDownloadContent { Bytes = content.Bytes, ContentType = content.ContentType };
                }, token);
            return new ArtifactTransferDownload { FileName = content.FileName, ContentType = content.ContentType, Kind = content.Kind, Data = data, BrowserTarget = content.BrowserTarget };
        }

        public ResourceUploadOpenResponse BeginArtifactImport(ResourceUploadOpenRequest request, CancellationToken token)
        { return _resourceData.OpenUpload(ConversationMetadata.From(LoadArtifactViewerSession(request?.ChatId)), request, token,
            ArtifactCatalogService.Owner, ArtifactTransferPackage.MaximumBytes, allowEmpty: true); }

        public ResourceDataCloseResponse CloseArtifactTransfer(ResourceUploadLeaseRequest request)
        {
            _resourceData.CloseUpload(request.ChatId, request.LeaseId, ArtifactCatalogService.Owner);
            _resourceData.Close(request.ChatId, ArtifactCatalogService.Owner, request.LeaseId);
            return new ResourceDataCloseResponse { Closed = true };
        }

        public ChatStateResponse ImportArtifact(ArtifactTransferRequest request, CancellationToken token)
        {
            return WithReservedChatState(LoadArtifactViewerSession(request?.ChatId), session => {
                RequireArtifactTransferRevision(session, request);
                var artifact = _resourceData.ConsumeUpload(ConversationMetadata.From(session), request.UploadLeaseId, ArtifactCatalogService.Owner,
                    (bytes, name, type) => {
                        token.ThrowIfCancellationRequested();
                        using (_resourceAuthorityStore.AcquireScope(ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId))))
                            return ArtifactCatalog().Import(session, bytes, name, type, request.OperationId);
                    }, token);
                AttachTransferredArtifact(session, artifact);
            });
        }

        public ChatStateResponse CopyArtifact(ArtifactTransferRequest request, CancellationToken token)
        {
            return WithReservedChatState(LoadArtifactViewerSession(request?.ChatId), session => {
                RequireArtifactTransferRevision(session, request);
                request.Preview = false;
                var source = ArtifactCatalog().Export(session, request);
                token.ThrowIfCancellationRequested();
                ChatArtifact artifact;
                using (_resourceAuthorityStore.AcquireScope(ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId))))
                    artifact = ArtifactCatalog().Import(session, source.Bytes, source.FileName, source.ContentType, request.OperationId, source.Origin);
                AttachTransferredArtifact(session, artifact);
            });
        }

        private static void RequireArtifactTransferRevision(ChatSession session, ArtifactTransferRequest request)
        {
            if (request.ExpectedSessionRevision != session.Revision)
                throw new InvalidOperationException("Чат изменился. Обновите каталог перед переносом.");
        }

        private void AttachTransferredArtifact(ChatSession session, ChatArtifact artifact)
        {
            _artifactWorkingSet.Change(session, new ArtifactLinkChangeRequest { ChatId = session.Id,
                ExpectedSessionRevision = session.Revision, ResourceUri = ChatResourceUri.CreateArtifactRevisionUri(session, artifact), Detached = false },
                current => { _conversationStore.Commit(current, new ConversationCommit()); _chatSessions.NotifySaved(current); });
        }

        public ChatStateResponse ChangeArtifactLink(ArtifactLinkChangeRequest request)
        {
            return WithReservedChatState(LoadArtifactViewerSession(request?.ChatId), session =>
            {
                if (!_chatSessions.IsCurrentDocument(session))
                    throw new InvalidOperationException("Откройте документ этого чата перед изменением ссылок.");
                _artifactWorkingSet.Change(session, request, current =>
                {
                    _conversationStore.Commit(current, new ConversationCommit());
                    _chatSessions.NotifySaved(current);
                });
            });
        }

        public ChatStateResponse DeleteDocumentArtifact(ArtifactDeleteRequest request)
        {
            return WithReservedChatState(LoadArtifactViewerSession(request?.ChatId), session =>
                _artifactWorkingSet.Delete(session, request, current =>
                {
                    _conversationStore.Commit(current, new ConversationCommit());
                    _chatSessions.NotifySaved(current);
                }));
        }

        private static ResourceAuthorityScopeId PatchOwnerScope(ResourceRef reference, string workspaceId)
        {
            var address = ResourceUri.Parse(reference.Uri);
            var owner = address.Provider == "state" ? address.Segments[1] : address.Segments[0];
            return workspaceId != null && owner == workspaceId ? new ResourceAuthorityScopeId("workspace", workspaceId) : null;
        }

        internal string ReadRetainedPatchSource(ResourceRef exact, int maximum)
        { return ReadRetainedPatchSource(exact, maximum, null); }
        internal System.Collections.Generic.IReadOnlyList<RNAssistant.Core.Tools.ResolvedTextEdit> ReadRetainedPatchFragments(ResourceRef exact, ResourceRef after, RNAssistant.Core.Tools.TextPatch patch)
        { return ReadRetainedPatchFragments(exact, after, patch, null); }
        internal string ReadRetainedPatchSource(ResourceRef exact, int maximum, string workspaceId)
        { return ResourceUri.Parse(exact.Uri).Provider == "catalog"
            ? _toolExecutor.ResourceGateway.ReadRetainedCatalogText(exact, maximum)
            : PatchChangesProjection.ReadSource(_toolExecutor.ResourceGateway.Authority, exact, maximum, PatchOwnerScope(exact, workspaceId)); }
        internal System.Collections.Generic.IReadOnlyList<RNAssistant.Core.Tools.ResolvedTextEdit> ReadRetainedPatchFragments(ResourceRef exact, ResourceRef after, RNAssistant.Core.Tools.TextPatch patch, string workspaceId)
        {
            if (ResourceUri.Parse(exact.Uri).Provider != "catalog")
                return PatchChangesProjection.ReadFragments(_toolExecutor.ResourceGateway.Authority, exact, after, patch, PatchOwnerScope(exact, workspaceId));
            var beforeText = _toolExecutor.ResourceGateway.ReadRetainedCatalogText(exact, 512000);
            var afterText = _toolExecutor.ResourceGateway.ReadRetainedCatalogText(after, 512000);
            using (var beforeReader = new System.IO.StringReader(beforeText))
            using (var afterReader = new System.IO.StringReader(afterText))
                return RNAssistant.Core.Tools.TextPatch.ReadAfterFragments(afterReader, patch.Resolve(beforeReader));
        }

        public RunChangesDto ReadRunChanges(RunChangesRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.RunId))
                throw new ArgumentException("An exact run is required.");
            var session = LoadArtifactViewerSession(request.ChatId);
            return new RunChangesService(
                artifact => RunChangesService.ReadRetainedSource(session, artifact,
                    _conversationRouter.LoadArtifactBody, _toolExecutor.ResourceGateway),
                query => _vbaJournalStore.QueryMutations(session.Host, session.DocumentKey, query),
                id => _vbaJournalStore.GetMutationDetail(session.Host, session.DocumentKey, id,
                    RunChangesService.MaximumSourceCharacters), _toolExecutor.ResourceGateway.Authority)
                .Read(session, request.RunId, request.ToolCallId);
        }

        public ToolResultPresentationDto ReadToolResultPresentation(ToolResultPresentationRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var session = LoadArtifactViewerSession(request.ChatId);
            var changes = new RunChangesService(
                artifact => RunChangesService.ReadRetainedSource(session, artifact, _conversationRouter.LoadArtifactBody, _toolExecutor.ResourceGateway),
                query => _vbaJournalStore.QueryMutations(session.Host, session.DocumentKey, query),
                id => _vbaJournalStore.GetMutationDetail(session.Host, session.DocumentKey, id, RunChangesService.MaximumSourceCharacters),
                _toolExecutor.ResourceGateway.Authority);
            return new ToolResultPresentationService(call => changes.Read(session, request.RunId, call), _toolExecutor.Payloads)
                .Read(session, request.RunId, request.ToolCallId, _conversationRouter);
        }

        public MarkdownGraphSnapshot ReadArtifactMarkdownGraph(string chatId, string documentId, string resourceUri, CancellationToken token)
        {
            return _artifactViewer.ReadMarkdownGraph(ReadArtifactActor(chatId, documentId, resourceUri), resourceUri, _artifacts, token);
        }

        public ArtifactViewerPageDto ReadArtifactViewerPage(
            string chatId,
            string resourceUri,
            string cursor, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken), string documentId = null)
        {
            if (string.IsNullOrWhiteSpace(chatId))
                throw new InvalidOperationException("RESOURCE_ACCESS_DENIED: an explicit chat is required for artifact text reads.");
            return _artifactViewer.ReadPage(ReadArtifactActor(chatId, documentId, resourceUri), resourceUri, cursor, _resourceData, cancellationToken);
        }

        public ArtifactImageViewerDto ReadArtifactImage(string chatId, string resourceUri, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            var data = OpenArtifactView(chatId, resourceUri, "image", cancellationToken: cancellationToken, documentId: documentId);
            return new ArtifactImageViewerDto { ResourceUri = resourceUri, ViewerKind = "image",
                Title = data.Descriptor.Title, MimeType = data.Binary.Payload.ContentType,
                ContentSha256 = data.Descriptor.Metadata["sourceContentSha256"],
                ByteLength = data.Binary.Payload.ByteLength, Data = data };
        }

        public ArtifactImageThumbnailDto ReadArtifactImageThumbnail(string chatId, string resourceUri, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            var data = OpenArtifactView(chatId, resourceUri, "thumbnail", cancellationToken: cancellationToken, documentId: documentId);
            return new ArtifactImageThumbnailDto { ResourceUri = resourceUri, ViewerKind = "image",
                ContentSha256 = data.Descriptor.Metadata["sourceContentSha256"],
                Width = data.Binary.Width, Height = data.Binary.Height,
                ImageMimeType = data.Binary.Payload.ContentType, ImageContentSha256 = data.Binary.Payload.Sha256,
                ImageByteLength = data.Binary.Payload.ByteLength, Data = data };
        }

        public ArtifactPdfViewerDto ReadArtifactPdfInfo(string chatId, string resourceUri, string documentId = null)
        {
            return _artifactViewer.ReadPdfInfo(ReadArtifactActor(chatId, documentId, resourceUri), resourceUri);
        }

        public ArtifactPdfPageDto ReadArtifactPdfPage(string chatId, string resourceUri, int pageIndex, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            return OpenArtifactPage(chatId, resourceUri, pageIndex, "render-page", cancellationToken, documentId);
        }

        public ArtifactPdfPageDto ReadArtifactPdfThumbnail(string chatId, string resourceUri, int pageIndex, CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            return OpenArtifactPage(chatId, resourceUri, pageIndex, "page-thumbnail", cancellationToken, documentId);
        }

        private ResourceDataOpenResponse OpenArtifactView(string chatId, string resourceUri, string view, string path = null,
            CancellationToken cancellationToken = default(CancellationToken), string documentId = null)
        {
            var session = ReadArtifactActor(chatId, documentId, resourceUri);
            var artifact = _toolExecutor.ResourceGateway.ResolveArtifact(session, resourceUri);
            return _resourceData.Open(session, "viewer", ChatResourceUri.CreateArtifactRevision(session, artifact), view, path, cancellationToken);
        }

        private ArtifactPdfPageDto OpenArtifactPage(string chatId, string resourceUri, int pageIndex, string view, CancellationToken cancellationToken, string documentId)
        {
            var data = OpenArtifactView(chatId, resourceUri, view, pageIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken, documentId);
            return new ArtifactPdfPageDto { ResourceUri = resourceUri, ViewerKind = "pdf",
                ContentSha256 = data.Descriptor.Metadata["sourceContentSha256"],
                PageIndex = data.Binary.PageIndex.Value, PageCount = data.Binary.PageCount.Value,
                Width = data.Binary.Width, Height = data.Binary.Height,
                ImageMimeType = data.Binary.Payload.ContentType, ImageContentSha256 = data.Binary.Payload.Sha256,
                ImageByteLength = data.Binary.Payload.ByteLength, Data = data };
        }

        private ChatSession ReadArtifactActor(string chatId, string documentId, string resourceUri)
        {
            if (string.IsNullOrWhiteSpace(chatId)) throw new ArgumentException("An exact viewer chat is required.");
            var actor = _conversationRouter.ReadArtifactActor(chatId, resourceUri) ?? _chatSessions.AddressedDraft(chatId) ??
                throw new ChatSessionNotFoundException(chatId);
            return string.IsNullOrEmpty(documentId) ? actor : ArtifactCatalog().Source(actor, documentId);
        }

        private ChatSession LoadArtifactViewerSession(string chatId, string documentId = null)
        {
            if (string.IsNullOrWhiteSpace(chatId))
                throw new InvalidOperationException("RESOURCE_ACCESS_DENIED: an explicit chat is required for artifact viewing.");
            var actor = LoadAddressedSession(chatId);
            return string.IsNullOrEmpty(documentId) ? actor : ArtifactCatalog().Source(actor, documentId);
        }
    }
}
