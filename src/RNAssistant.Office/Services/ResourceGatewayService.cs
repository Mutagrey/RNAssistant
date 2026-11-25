using RNAssistant.Application.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;

namespace RNAssistant.Office.Services
{
    internal sealed partial class ResourceGatewayService
    {
        private readonly ResourceProviderRouter<IResourceProvider> _registry;
        private readonly Func<ChatSession, IDisposable> _beginLiveOfficeRead;
        private readonly ResourceAuthorityService _authority;
        private readonly ArtifactViewerService _mediaViews;
        internal ResourceAuthorityService Authority { get { return _authority; } }
        internal ExcelResourceProvider PowerQueryProvider
        { get { return _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault(); } }
        internal RNAssistant.Office.Domains.Excel.IExcelPowerQueryBackend PowerQueryBackend
        { get { return PowerQueryProvider?.PowerQueryBackend; } }
        internal ExternalBrowserResourceProvider BrowserProvider => _registry.All().OfType<ExternalBrowserResourceProvider>().SingleOrDefault();
        internal IOfficeApplicationAdapter PowerQueryAdapter { get; private set; }
        internal RNAssistant.Core.Persistence.IToolOperationResolutionStore PowerQueryOperationResolutions { get; set; }
        internal RNAssistant.Core.Services.IPowerQuerySyntaxAnalyzer PowerQuerySyntaxAnalyzer { get; set; }
        internal ResourceAuthorityScopeId ScopeFor(ChatSession session, ResourceRef reference)
        { return _authority.ScopeFor(session, reference, ProviderFor(reference.Uri) is ILiveOfficeResourceProvider); }

        internal ResourceAuthoritySnapshotSet CaptureAuthorityFor(ChatSession session, IEnumerable<ResourceDescriptor> resources)
        {
            var references = resources.SelectMany(item => new[] { item.Reference }.Concat(
                item.Dependencies.Where(dependency => dependency.Kind != "immutable-snapshot").Select(dependency => dependency.Resource)));
            return _authority.CaptureMany(references.Select(reference => ScopeFor(session, reference)).Distinct().ToArray());
        }

        internal void RequireCurrent(ChatSession session, ResourceDescriptor resource, string view, ResourceAuthoritySnapshotSet frozen)
        {
            var scope = ScopeFor(session, resource.Reference);
            var snapshot = frozen.Get(scope);
            // A metadata-only currentness query, not a published complete-body observation.
            var evidence = new ResourceEvidence("data-plane-read", scope, resource.Reference, view,
                resource.Coverage, false, snapshot.Generation, dependencies: resource.Dependencies,
                immutable: ResourceAuthorityService.IsImmutable(scope, resource));
            var projection = new EvidenceStateReducer().Reduce(evidence, frozen);
            if (projection.State == EvidenceState.Current) return;
            var head = snapshot.GetHead(resource.Reference.Identity);
            var code = projection.State == EvidenceState.Unknown ? "RESOURCE_EFFECT_UNKNOWN" :
                projection.State == EvidenceState.Unavailable ? "RESOURCE_SNAPSHOT_UNAVAILABLE" :
                head?.Knowledge == HeadKnowledge.Known && head.Revision.Revision != resource.Reference.Revision ? "RESOURCE_REVISION_CHANGED" : "RESOURCE_DEPENDENCY_STALE";
            throw new ResourceRequestException("The selected head or its dependencies are not current. Open an exact historical revision explicitly or reconcile the source.", code, false);
        }

        public ResourceGatewayService(
            Func<ChatSession, string, bool> loadArtifactBody = null,
            Func<ChatAttachment, int, string> readAttachmentText = null)
            : this(null, null, null, loadArtifactBody, readAttachmentText, null, null)
        {
        }

        internal ResourceGatewayService(
            IOfficeApplicationAdapter adapter,
            IVbaResourceSource vbaSource,
            VbaJournalStore vbaJournalStore,
            Func<ChatSession, string, bool> loadArtifactBody = null,
            Func<ChatAttachment, int, string> readAttachmentText = null,
            Func<ChatSession, IDisposable> beginLiveOfficeRead = null,
            ResourceAuthorityService authority = null, CatalogPublicationService catalogs = null,
            Func<ChatAttachment, byte[]> readAttachmentBytes = null,
            Func<bool> agentJavaScriptEnabled = null,
            Func<RNAssistant.Application.Contracts.IBrowserReadSource> externalBrowser = null)
        {
            PowerQueryAdapter = adapter;
            var providers = new List<IResourceProvider>
            {
                new ChatArtifactResourceProvider(loadArtifactBody, readAttachmentText, authority?.Payloads,
                    readAttachmentBytes, authority?.Payloads == null ? null :
                        new DocumentArtifactStore(authority.Store, authority.Revisions, authority.Payloads))
            };
            if (authority?.Payloads != null)
            {
                providers.Add(new ResourceStateProvider(authority, authority.Payloads));
                providers.Add(new ContextResourceProvider(authority, authority.Payloads));
            }
            if (catalogs != null) providers.Add(new CatalogResourceProvider(catalogs, authority, agentJavaScriptEnabled));
            if (externalBrowser != null) providers.Add(new ExternalBrowserResourceProvider(externalBrowser, beginLiveOfficeRead, authority));
            if (adapter != null)
            {
                providers.Add(new LiveDocumentResourceProvider(adapter, authority?.Payloads,
                    string.Equals(adapter.HostName, "Outlook", StringComparison.OrdinalIgnoreCase) &&
                    authority?.Payloads != null && vbaJournalStore != null
                        ? new OutlookArchiveIndexService(vbaJournalStore.Paths, authority.Payloads) : null));
                var excel = adapter as RNAssistant.Office.Domains.Excel.IExcelBackendProvider;
                if (excel?.ExcelReadBackend != null) providers.Add(new ExcelResourceProvider(adapter, excel.ExcelReadBackend, authority?.Payloads));
                if (vbaSource != null && VbaResourceProvider.SupportsHost(adapter.HostName))
                {
                    providers.Add(new VbaResourceProvider(adapter, vbaSource, vbaJournalStore, authority?.Payloads));
                }
            }
            _registry = new ResourceProviderRouter<IResourceProvider>(providers);
            _beginLiveOfficeRead = beginLiveOfficeRead;
            _authority = authority;
            if (readAttachmentBytes != null) _mediaViews = new ArtifactViewerService(this, readAttachmentBytes);
        }

        internal ResourceGatewayService(IEnumerable<IResourceProvider> providers)
            : this(providers, null)
        {
        }

        // Comparison reads derive a member from its retained catalog publication, never current settings/files.
        internal string ReadRetainedCatalogText(ResourceRef exact, int maximum)
        {
            if (exact?.IsExact != true) throw new InvalidOperationException("An exact retained catalog source is required.");
            var provider = ProviderFor(exact.Uri) as CatalogResourceProvider;
            if (provider == null) throw new InvalidOperationException("A catalog source is required.");
            var text = new System.Text.StringBuilder();
            string cursor = null;
            do
            {
                var page = provider.Read(null, new ResourceReadRequest { Reference = exact, Representation = "text", Cursor = cursor, MaxChars = 32000 }).Result;
                if (page.Text == null || page.TotalCharacters > maximum || text.Length + page.Text.Length > maximum)
                    throw new InvalidOperationException("Catalog source exceeds the comparison budget.");
                text.Append(page.Text); cursor = page.NextCursor;
                if (!page.Complete && cursor == null) throw new InvalidOperationException("Incomplete retained catalog source.");
            } while (cursor != null);
            return text.ToString();
        }

        internal ChatArtifact ResolveArtifact(ChatSession session, string resourceUri)
        {
            var provider = ProviderFor(resourceUri) as ChatArtifactResourceProvider;
            if (provider == null) throw new ResourceRequestException("An artifact resource is required.", "invalid_resource_uri", false);
            return provider.ResolveArtifact(session, resourceUri);
        }

        internal ResourceGatewayService(IEnumerable<IResourceProvider> providers,
            ResourceAuthorityService authority)
        {
            _registry = new ResourceProviderRouter<IResourceProvider>(providers);
            _authority = authority;
        }

        public ResourceListPage List(ChatSession session, string providerId, string kind, string cursor, int limit)
        {
            var providers = _registry.All();
            if (string.IsNullOrWhiteSpace(providerId) && providers.Count > 1)
            {
                ResourceReadCursor.RejectCursor(cursor);
                return new ResourceListPage
                {
                    Providers = providers.Select(item => item.Id).ToList(),
                    Items = new List<ResourceDescriptor>(),
                    Total = 0,
                    Cursor = string.Empty,
                    NextCursor = null,
                    Truncated = false
                };
            }
            var provider = SelectProvider(providerId);
            kind = (kind ?? string.Empty).Trim().ToLowerInvariant();
            if (kind.Length == 0) kind = null;
            var result = WithProvider(provider, session, delegate
            {
                return provider.List(session, kind, cursor, limit);
            });
            result.Provider = provider.Id;
            result.Providers = providers.Select(item => item.Id).ToList();
            if (_authority != null)
                foreach (var descriptor in result.Items)
                    _authority.ApplyHead(descriptor, session, provider is ILiveOfficeResourceProvider);
            return result;
        }

        internal ResourceReadSelection ReadExcelLiteralFind(ChatSession session,
            RNAssistant.Office.Domains.Excel.ExcelFindRequest query, System.Threading.CancellationToken cancellationToken)
        {
            var provider = _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault();
            if (provider == null)
                throw new ResourceRequestException("The bound Excel search reader is unavailable.",
                    "RESOURCE_PROVIDER_UNAVAILABLE", false);
            return WithProvider(provider, session, () => {
                var selection = provider.CaptureLiteralFind(session, query, cancellationToken);
                return _authority == null ? selection : _authority.PublishRead(session, selection, null, true);
            });
        }

        public ResourceResolveResult Resolve(ChatSession session, string resourceUri)
        {
            var provider = ProviderFor(resourceUri);
            var excelStatus = provider as ExcelResourceProvider;
            var resolved = excelStatus != null && ExcelResourceProvider.IsQueryStatusUri(resourceUri)
                ? new ResourceResolveResult { Resource = excelStatus.ResolveQueryStatus(session, resourceUri), Complete = true }
                : WithProvider(provider, session, delegate
            {
                return new ResourceResolveResult
                {
                    Resource = provider.Resolve(session, resourceUri),
                    Complete = true
                };
            });
            if (_authority != null) _authority.ApplyHead(resolved.Resource, session,
                provider is ILiveOfficeResourceProvider);
            return resolved;
        }

        public ResourceResolveResult ResolveMember(ChatSession session, string parentUri,
            string memberPath, string memberType)
        {
            var provider = ProviderFor(parentUri);
            var resolver = provider as IResourceMemberResolver;
            if (resolver == null)
            {
                throw new ResourceRequestException(
                    "This resource provider does not expose path-addressable members. " +
                    "Resolve the exact URI returned by resource discovery.",
                    "resource_member_resolve_unsupported",
                    false);
            }
            var result = WithProvider(provider, session, delegate
            {
                return new ResourceResolveResult
                {
                    Resource = resolver.ResolveMember(session, parentUri, memberPath, memberType),
                    Complete = true
                };
            });
            if (_authority != null) _authority.ApplyHead(result.Resource, session, provider is ILiveOfficeResourceProvider);
            return result;
        }

        public ResourceSearchResult Search(
            ChatSession session,
            string providerId,
            string query,
            string kind,
            int limit,
            int maxCharsPerMatch)
        {
            var provider = SelectProvider(providerId);
            var result = WithProvider(provider, session, delegate
            {
                if (_authority != null) _authority.CaptureMany(new[] { _authority.Scope(session, provider is ILiveOfficeResourceProvider) });
                var found = provider.Search(session, query, kind, limit, maxCharsPerMatch);
                if (_authority != null && provider is ILiveOfficeResourceProvider)
                {
                    foreach (var scan in found.Scans)
                        _authority.PublishRead(session, new ResourceReadSelection { Result = scan }, null, true);
                    foreach (var match in found.Matches)
                    {
                        if (match.Representation == ResourceRepresentations.Metadata)
                        {
                            var descriptor = new ResourceDescriptor { Reference = match.Reference };
                            _authority.ApplyHead(descriptor, session, true);
                            match.Reference = descriptor.Reference;
                            continue;
                        }
                        var scan = found.Scans.SingleOrDefault(item =>
                            item.Resource.Reference.Uri == match.Reference.Uri && item.Representation == match.Representation);
                        if (scan == null)
                            throw new ResourceRequestException("Search matches require a captured source view.", "RESOURCE_SNAPSHOT_UNAVAILABLE", false);
                        match.Reference = scan.Resource.Reference.Copy();
                        var observation = new ResourceReadResult {
                            Resource = new ResourceDescriptor { Reference = match.Reference, Provider = provider.Id, Kind = match.Kind, Title = match.Title },
                            Representation = match.Representation, ContentSha256 = scan.ContentSha256,
                            AuthorityGeneration = scan.AuthorityGeneration,
                            Text = match.Snippet, Offset = match.SnippetOffset, ReturnedCharacters = (match.Snippet ?? string.Empty).Length,
                            Complete = false };
                        match.Evidence = Evidence(session, observation);
                    }
                }
                return found;
            });
            result.Provider = provider.Id;
            return result;
        }

        public ResourceReadSelection Read(ChatSession session, ResourceReadRequest request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request == null || request.Reference == null || string.IsNullOrWhiteSpace(request.Reference.Uri))
            {
                throw new ResourceRequestException(
                    "A canonical resource reference is required.",
                    "resource_reference_required",
                    true);
            }
            var provider = ProviderFor(request.Reference.Uri);
            if (!(provider is ExternalBrowserResourceProvider) && (request.BrowserRegion != null || request.BrowserWaitFor != null ||
                request.Representation == ResourceRepresentations.Inspect))
                throw new ResourceRequestException("Inspect, region and waitFor require a live Browser target.", "RESOURCE_VIEW_UNSUPPORTED", false);
            var live = provider is ILiveOfficeResourceProvider;
            var address = ResourceUri.Parse(request.Reference.Uri);
            if (address.Provider == "chat" && address.Segments.Count >= 3 &&
                RNAssistant.Core.Storage.DocumentArtifactStore.ContextLogicalId(address.Segments[2]) != null &&
                request.Representation != null && request.Representation != "auto" && request.Representation != "text" && request.Representation != "metadata")
                throw new ResourceRequestException("Shared context supports metadata or complete text reads; row and source views cannot bypass claim filtering.", "RESOURCE_VIEW_UNSUPPORTED", false);
            if (request.Section != null && (!(provider is ChatArtifactResourceProvider) ||
                request.Representation != null && request.Representation != "auto" && request.Representation != "text" ||
                !string.IsNullOrEmpty(request.Cursor) || request.ViewPath != null || request.Fields != null || request.RowOffset != 0 || request.MaxRows != 0))
                throw new ResourceRequestException("Section reads support document Markdown text only, without row selectors or cursors.", "resource_section_unsupported", false);
            if (request.PartNumber.HasValue && (!(provider is ChatArtifactResourceProvider) || request.PartNumber.Value < 1 ||
                !string.IsNullOrEmpty(request.Cursor) || request.Section != null ||
                request.Representation != "text" && request.Representation != "source"))
                throw new ResourceRequestException(provider is VbaResourceProvider
                    ? "Live VBA modules have no indexed parts. Omit partNumber; read representation=source, then use startLine/lineCount and sourceTotalLines for further excerpts."
                    : "Part reads require a positive partNumber on an indexed text/source artifact.",
                    "resource_part_unsupported", false);
            if (request.PageStart.HasValue && (!(provider is ChatArtifactResourceProvider) ||
                request.PageStart.Value < 0 || request.PageRangeCount < 1 || request.MaxChars < 1 ||
                request.PageIndex.HasValue || request.PageStartChar != 0 || request.PageCharCount != 0 ||
                request.Representation != ResourceRepresentations.Text || request.Section != null ||
                request.PartNumber.HasValue || !string.IsNullOrEmpty(request.Cursor) || request.ViewPath != null ||
                request.Fields != null || request.RowOffset != 0 || request.MaxRows != 0) ||
                !request.PageStart.HasValue && request.PageRangeCount != 0)
                throw new ResourceRequestException("PDF page ranges require startPage, positive pageCount and a bounded model read budget on an attachment text view.",
                    "resource_page_selector_invalid", false);
            if (request.PageIndex.HasValue && (!(provider is ChatArtifactResourceProvider) ||
                request.PageIndex.Value < 0 || request.Representation != ResourceRepresentations.Text ||
                request.PageStart.HasValue ||
                request.PageStartChar < 0 || request.PageCharCount < 1 || request.Section != null ||
                request.PartNumber.HasValue || !string.IsNullOrEmpty(request.Cursor) || request.ViewPath != null ||
                request.Fields != null || request.RowOffset != 0 || request.MaxRows != 0) ||
                !request.PageIndex.HasValue && (request.PageStartChar != 0 || request.PageCharCount != 0))
                throw new ResourceRequestException("PDF page text requires pageIndex and a bounded character window on an attachment text view.",
                    "resource_page_selector_invalid", false);
            if (provider is ExcelResourceProvider && ExcelResourceProvider.IsQueryStatusUri(request.Reference.Uri))
                return ReadPowerQueryStatus(session, request, (ExcelResourceProvider)provider);
            var outlook = provider as LiveDocumentResourceProvider;
            if (outlook?.IsOutlookAttachment(request.Reference.Uri) == true)
                return ReadOutlookAttachment(session, request, outlook);
            // Structural owners validate the caller's exact continuation before a
            // floating artifact identity can be resolved to its current revision.
            if (request.Representation == "table" || request.Representation == "records")
            {
                if (_authority?.Payloads == null) throw new ResourceRequestException("Canonical snapshot storage is required for structural views.", "RESOURCE_VIEW_UNAVAILABLE", false);
                var derived = ResourceDerivedViewService.TryRead(this, _authority, session, request, cancellationToken);
                if (derived != null) return derived;
                return new ResourceStructuredViewService(this, _authority).Read(session, request, live, cancellationToken);
            }
            var identityResolver = provider as IResourceIdentityResolver;
            if (identityResolver != null && !request.Reference.IsExact && request.Reference.Uri == request.Reference.Identity.Uri)
            {
                request = new ResourceReadRequest { Reference = identityResolver.ResolveIdentity(session, request.Reference.Identity),
                    Section = request.Section,
                    Representation = request.Representation, Cursor = request.Cursor, MaxChars = request.MaxChars,
                    MaxRows = request.MaxRows, RowOffset = request.RowOffset, ViewPath = request.ViewPath, Fields = request.Fields,
                    PartNumber = request.PartNumber, PageIndex = request.PageIndex,
                    PageStartChar = request.PageStartChar, PageCharCount = request.PageCharCount };
            }
            if (IsBinaryView(request.Representation)) return ReadBinaryView(session, request);
            var retained = _authority == null || request.PartNumber.HasValue ? null : _authority.ReadRetained(session, request, live);
            if (retained != null) return retained;
            return WithProvider(provider, session, delegate
            {
                var providerRequest = _authority == null ? request : _authority.PrepareRead(session, request, live);
                var result = provider.Read(session, providerRequest, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return _authority == null ? result : _authority.PublishRead(session, result, request, live);
            });
        }

        private ResourceReadSelection ReadPowerQueryStatus(ChatSession session, ResourceReadRequest request,
            ExcelResourceProvider provider)
        {
            var descriptor = provider.ResolveQueryStatus(session, request.Reference.Uri);
            if (request.Representation != null && request.Representation != "auto" && request.Representation != "status" ||
                request.Section != null || request.PartNumber.HasValue || request.PageIndex.HasValue || request.PageStart.HasValue ||
                request.PageRangeCount != 0 || request.PageStartChar != 0 || request.PageCharCount != 0 ||
                request.ViewPath != null || request.Fields != null || request.RowOffset != 0 || request.MaxRows != 0)
                throw new ResourceRequestException("Power Query operation status supports its complete status view without source/data selectors.",
                    "excel_query_status_selectors_unsupported", false);
            var normalized = new ResourceReadRequest { Reference = request.Reference.Copy(), Representation = "status",
                Cursor = request.Cursor, MaxChars = request.MaxChars <= 0 ? ResourceReadRequest.MaximumCharacters :
                    Math.Min(request.MaxChars, ResourceReadRequest.MaximumCharacters) };
            if (request.Reference.IsExact)
            {
                var retained = _authority?.ReadRetained(session, normalized, true);
                if (retained != null) return retained;
                throw new ResourceRequestException("The exact retained Power Query status is unavailable; a current observation cannot replace it.",
                    "RESOURCE_SNAPSHOT_UNAVAILABLE", false);
            }
            if (!string.IsNullOrEmpty(request.Cursor))
                throw new ResourceRequestException("A current Power Query status is one complete observation. Use its exact revision for retained paging.",
                    "RESOURCE_CURSOR_INVALID", false);
            return ExcelPowerQueryExecutionService.For(PowerQueryAdapter).ReadStatusSelection(this, session,
                descriptor.Metadata["queryName"], normalized.MaxChars);
        }

        internal string ReadObservedText(ResourceEvidence evidence)
        {
            if (evidence?.Payload == null || _authority?.Payloads == null) return null;
            return _authority.Payloads.ReadText(evidence.Payload.ToBlobReference());
        }

        internal IReadOnlyList<ResourceEvidence> Evidence(ChatSession session, ResourceReadResult result)
        {
            if (result.BrowserOrigin.HasValue && BrowserProvider != null)
                return new[] { BrowserProvider.BrowserEvidence(session, result, result.BrowserOrigin.Value) };
            if (_authority != null) _authority.RetainView(session, result,
                ProviderFor(result.Resource.Reference.Uri) is ILiveOfficeResourceProvider);
            return _authority == null ? new ResourceEvidence[0] :
                _authority.Observe(session, result, ProviderFor(result.Resource.Reference.Uri) is ILiveOfficeResourceProvider);
        }

        private T WithProvider<T>(IResourceProvider provider, ChatSession session, Func<T> action)
        {
            if (provider is ILiveOfficeResourceProvider && _authority == null)
                throw new ResourceRequestException("Live resources require the shared logical revision authority.", "RESOURCE_AUTHORITY_NOT_READY", true);
            if (!(provider is ILiveOfficeResourceProvider) || _beginLiveOfficeRead == null)
            {
                return action();
            }
            using (_beginLiveOfficeRead(session))
            {
                return action();
            }
        }

        private IResourceProvider SelectProvider(string providerId)
        {
            return _registry.Select(providerId);
        }

        private IResourceProvider ProviderFor(string resourceUri)
        {
            try
            {
                return _registry.ForUri(resourceUri);
            }
            catch (FormatException)
            {
                throw new ResourceRequestException(
                    "Runtime preparation requires one canonical resource reference.",
                    "invalid_resource_uri", false);
            }
            catch (KeyNotFoundException)
            {
                throw new ResourceRequestException(
                    "Unknown resource provider in the runtime-bound reference.",
                    "invalid_resource_uri",
                    false);
            }
        }
    }
}
