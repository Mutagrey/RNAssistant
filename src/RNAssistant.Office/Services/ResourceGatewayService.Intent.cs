using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;

namespace RNAssistant.Office.Services
{
    internal sealed partial class ResourceGatewayService
    {
        private const int IntentPageSize = 50;
        private const int MaximumIntentResources = 1000;
        private const int MaximumIntentResults = 20;
        private const int IntentSnippetCharacters = 600;

        internal ResourceWithinSearchPage SearchText(ChatSession session, ResourceTextSearchRequest request,
            ResourceTextSearch search, System.Threading.CancellationToken token)
        {
            var sources = new ResourceSearchSources();
            var targets = new List<string>();
            if (!string.IsNullOrEmpty(request.Target))
            {
                targets.Add(request.Target);
            }
            else
            {
                if (request.Scope != "vba" && request.Scope != "html")
                    throw new ResourceRequestException("Select scope vba or html.", "resource_search_unsupported", false);
                var unavailable = new HashSet<string>(StringComparer.Ordinal);
                var truncated = false;
                var plans = IntentPlansForScope(request.Scope).ToList();
                if (plans.Count == 0) unavailable.Add(request.Scope);
                var states = EnumerateIntentResources(session, plans, unavailable, null, ref truncated);
                AssignIntentTargets(states);
                targets.AddRange(states.Where(state => ScopeMatches(request.Scope, state.Scope) &&
                    (state.Descriptor.Representations.Contains(ResourceRepresentations.Source) ||
                     state.Descriptor.Representations.Contains(ResourceRepresentations.Text))).Select(state => state.Target));
                sources.Complete = !truncated && unavailable.Count == 0;
                sources.Unavailable = unavailable.ToList();
            }
            foreach (var target in targets)
            {
                var currentTarget = target;
                sources.Items.Add(new ResourceSearchSource { Target = target, CurrentReference = cancellation => {
                    cancellation.ThrowIfCancellationRequested();
                    var selected = ResolveIntentTarget(session, currentTarget);
                    if (!selected.Descriptor.Mutable && selected.Reference.IsExact) return selected.Reference;
                    // Live resources can drift outside RNAssistant. The first ordinary read supplies the
                    // same exact revision as ReadWhole without assembling its remaining pages.
                    var representation = selected.Descriptor.Representations.Contains(ResourceRepresentations.Source)
                        ? ResourceRepresentations.Source : ResourceRepresentations.Text;
                    return Read(session, new ResourceReadRequest { Reference = new ResourceRef(selected.Reference.Uri),
                        Representation = representation, MaxChars = InternalReadCharacters }, cancellation).Result.Resource.Reference;
                }, Open = cancellation => {
                    cancellation.ThrowIfCancellationRequested();
                    var selected = ResolveIntentTarget(session, currentTarget);
                    var representation = selected.Descriptor.Representations.Contains(ResourceRepresentations.Source)
                        ? ResourceRepresentations.Source : ResourceRepresentations.Text;
                    var reference = selected.Descriptor.Mutable ? new ResourceRef(selected.Reference.Uri) : selected.Reference;
                    var read = ReadWhole(session, reference, representation, cancellation).Result;
                    if (read.Text == null) throw new ResourceRequestException("Target has no text/source.", "resource_search_unsupported", false);
                    return new ResourceSearchText { Reader = new System.IO.StringReader(read.Text),
                        Reference = read.Resource.Reference, SourceComplete = read.SourceComplete != false && read.Complete };
                } });
            }
            return search.SearchModel(request, sources, token);
        }

        internal ResourceWithinSearchPage SearchWithin(ChatSession session, string target, string query,
            int limit, bool matchCase, System.Threading.CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(query) || query.Length > 500 || limit < 1 || limit > 50)
                throw new ResourceRequestException("Use a literal query of at most 500 characters and limit from 1 to 50.",
                    "resource_search_invalid", false);
            var selected = ResolveIntentTarget(session, target);
            var page = new ResourceWithinSearchPage { Target = selected.Target, Query = query,
                ExactReference = selected.Reference.Copy() };
            var artifactProvider = ProviderFor(selected.Reference.Uri) as ChatArtifactResourceProvider;
            var artifact = artifactProvider == null ? null : artifactProvider.ResolveArtifact(session, selected.Reference.Uri);
            if (artifact != null && !string.IsNullOrWhiteSpace(artifact.DocumentAuthorityId) &&
                (artifact.OriginalAttachment != null || artifact.Kind == ChatArtifactKinds.Markdown ||
                artifact.Kind == ChatArtifactKinds.PlanDocument || artifact.Kind == ChatArtifactKinds.File &&
                DocumentArtifactStore.FileEncoding(artifact) != null))
            {
                var found = artifactProvider.SearchOccurrences(session, selected.Reference, query, limit, matchCase);
                page.TotalMatches = found.TotalMatches;
                page.ScanComplete = !found.ScanTruncated;
                page.SourceComplete = !(artifact.OriginalAttachment?.TextTruncated == true ||
                    artifact.OriginalAttachment?.Kind == "pdf" && artifact.OriginalAttachment.PageCount >
                    (artifact.OriginalAttachment.PageTextLengths?.Count ?? 0));
                page.Matches = found.Matches.Select(match => new ResourceWithinSearchItem {
                    Snippet = match.Snippet, PartNumber = match.PartNumber, SectionTitle = match.SectionTitle
                }).ToList();
                return page;
            }
            var reference = selected.Descriptor.Mutable ? new ResourceRef(selected.Reference.Uri) : selected.Reference;
            var representation = selected.Descriptor.Representations.Contains(ResourceRepresentations.Source)
                ? ResourceRepresentations.Source
                : selected.Descriptor.Representations.Contains(ResourceRepresentations.Text)
                    ? ResourceRepresentations.Text : null;
            if (representation == null)
                throw new ResourceRequestException("This target has no searchable text/source representation. " +
                    (IntentUsage(selected.Type, selected.Descriptor) ??
                        "Use core.find with a query, then search a returned text/source target."),
                    "resource_search_unsupported", false);
            var read = ReadWhole(session, reference, representation, cancellationToken).Result;
            if (read.Text == null)
                throw new ResourceRequestException("This target has no searchable text representation.", "resource_search_unsupported", false);
            page.ExactReference = read.Resource.Reference.Copy();
            page.SourceComplete = read.SourceComplete != false;
            page.ScanComplete = page.SourceComplete;
            var line = 1; var column = 1; var coordinateOffset = 0;
            for (var position = 0; position <= read.Text.Length - query.Length;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var hit = read.Text.IndexOf(query, position,
                    matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
                if (hit < 0) break;
                page.TotalMatches++;
                if (page.Matches.Count < limit)
                {
                    var start = Math.Max(0, hit - 200);
                    while (coordinateOffset < hit)
                    {
                        var c = read.Text[coordinateOffset++];
                        if (c == '\r' || c == '\n' && (coordinateOffset < 2 || read.Text[coordinateOffset - 2] != '\r'))
                        { line++; column = 1; }
                        else if (c != '\n') column++;
                    }
                    page.Matches.Add(new ResourceWithinSearchItem { Target = target, StartLine = line, StartColumn = column,
                        Snippet = read.Text.Substring(start, Math.Min(600, read.Text.Length - start)) });
                }
                position = hit + 1;
            }
            return page;
        }

        internal ResourceTextOutline Outline(ChatSession session, string target, int fromPart, int limit)
        {
            if (fromPart < 1 || limit < 1 || limit > 50)
                throw new ResourceRequestException("Select a positive fromPart and limit from 1 to 50.",
                    "resource_outline_invalid", false);
            var selected = ResolveIntentTarget(session, target);
            var provider = ProviderFor(selected.Reference.Uri) as ChatArtifactResourceProvider;
            var artifact = provider?.ResolveArtifact(session, selected.Reference.Uri);
            if (artifact == null || string.IsNullOrWhiteSpace(artifact.DocumentAuthorityId) ||
                artifact.OriginalAttachment == null && artifact.Kind != ChatArtifactKinds.Markdown &&
                artifact.Kind != ChatArtifactKinds.PlanDocument &&
                !(artifact.Kind == ChatArtifactKinds.File && DocumentArtifactStore.FileEncoding(artifact) != null))
                throw new ResourceRequestException(selected.Type == "VBA module"
                    ? "Live VBA modules have no indexed outline. Read the VBA project with representation=structure for module inventory, then read this module with representation=source and startLine/lineCount for excerpts."
                    : "This target has no indexed text outline. Use a supported representation from resource discovery.",
                    "resource_outline_unsupported", false);
            var outline = provider.OutlineText(session, selected.Reference, fromPart, limit);
            outline.Target = selected.Target;
            return outline;
        }

        public ResourceFindPage Find(
            ChatSession session,
            string query,
            string scope)
        {
            query = query ?? string.Empty;
            if (!query.StartsWith(ExcelResourceProvider.QueryPrefix, StringComparison.Ordinal)) query = query.Trim();
            scope = NormalizeIntentScope(scope);
            var direct = ResolveDirectIntentQuery(session, query, scope);
            if (direct != null)
            {
                var state = new ResourceIntentState
                {
                    Descriptor = direct,
                    Reference = direct.Reference.Copy(),
                    Type = IntentType(direct)
                };
                state.Scope = IntentScope(direct, state.Type);
                state.Target = query.StartsWith(ChatResourceReferenceService.MessageAttachmentPrefix, StringComparison.Ordinal)
                    ? query : IntentTarget(direct);
                var candidate = ProjectIntentCandidate(state, null);
                return new ResourceFindPage
                {
                    Scope = scope,
                    Query = query,
                    Items = new List<ResourceFindCandidate> { candidate },
                    Total = 1,
                    Complete = true,



                    UnavailableScopes = new List<string>(),
                    ResourceRefs = new List<ResourceRef> { candidate.Reference }
                };
            }
            var unavailable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unavailableFailures = new Dictionary<string, ResourceRequestException>(StringComparer.OrdinalIgnoreCase);
            var sourceTruncated = false;
            var plans = IntentPlansForScope(scope).ToList();
            if (!string.Equals(scope, "all", StringComparison.Ordinal) &&
                plans.Count == 0)
            {
                unavailable.Add(scope);
            }
            var states = EnumerateIntentResources(
                session, plans, unavailable, unavailableFailures, ref sourceTruncated);
            Dictionary<string, ResourceSearchMatch> matches = null;
            if (query.Length > 0)
            {
                matches = SearchIntentResources(
                    session, query, scope, unavailable, ref sourceTruncated);
                foreach (var match in matches.Values)
                {
                    if (states.Any(state => state.Reference.Uri == match.Reference.Uri)) continue;
                    try { AddIntentState(states, DescriptorFromSearchMatch(session, match)); }
                    catch (Exception ex) when (IsIntentAvailabilityFailure(ex)) { unavailable.Add("html"); }
                }
            }
            AssignIntentTargets(states);

            var messageTargets = ChatResourceReferenceService.MessageAttachmentTargets(session);
            foreach (var state in states)
            {
                string messageTarget;
                if (messageTargets.TryGetValue(state.Reference.Uri, out messageTarget)) state.Target = messageTarget;
            }

            var selected = states
                .Where(state => ScopeMatches(scope, state.Scope) || scope == "html" && state.Type == "HTML workspace")
                .Where(state => query.Length == 0 ||
                    matches.ContainsKey(state.Reference.Uri) ||
                    IntentMetadata(state).IndexOf(
                        query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(state => matches != null &&
                    matches.ContainsKey(state.Reference.Uri))
                .ThenByDescending(state => query.Length == 0 &&
                    string.Equals(scope, "vba", StringComparison.Ordinal) &&
                    string.Equals(state.Type, "VBA project", StringComparison.Ordinal))
                .ThenBy(state => state.Target, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var shown = selected.Take(MaximumIntentResults)
                .Select(state => ProjectIntentCandidate(
                    state,
                    matches == null ? null : Match(matches, state.Reference.Uri)))
                .ToList();
            var resultTruncated = sourceTruncated || selected.Count > shown.Count;
            return new ResourceFindPage
            {
                Scope = scope,
                Query = query.Length == 0 ? null : query,
                Items = shown,
                Total = selected.Count,
                Complete = !resultTruncated && unavailable.Count == 0,


                AvailabilityHint = unavailable.Count == 0 ? null :
                    "Discovery is incomplete for unavailableScopes. Explicit message attachment targets can still be read directly. Restore unavailable sources or search a healthy scope; do not infer absence or generic target uniqueness within an unavailable scope. Repeat only after availability changes." +
                    string.Concat(unavailableFailures.Values.Where(failure => failure.ErrorCode == "excel_query_names_unavailable")
                        .Select(failure => " " + failure.Message)),

                UnavailableScopes = unavailable
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                ResourceRefs = shown.Select(item => item.Reference).ToList()
            };
        }

        private ResourceDescriptor ResolveDirectIntentQuery(
            ChatSession session,
            string query,
            string scope)
        {
            if ((scope == "all" || scope == "html") && IsHtmlIntentTarget(query) && query.EndsWith("Z]", StringComparison.Ordinal))
                return ResolveIntentTarget(session, query).Descriptor;
            if (query.Length == 0 ||
                scope != "all" && scope != "document") return null;
            if (query.StartsWith(ChatResourceReferenceService.MessageAttachmentPrefix, StringComparison.Ordinal))
                return ResolveIntentTarget(session, query).Descriptor;
            var excel = _registry.All().OfType<ExcelResourceProvider>()
                .SingleOrDefault();
            if (query.StartsWith("Outlook collection: ", StringComparison.Ordinal))
            {
                var outlook = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return outlook?.IsOutlook == true ? WithProvider(outlook, session,
                    () => outlook.ResolveOutlookCollection(session, query)) : null;
            }
            if (query.StartsWith("Outlook attachment: ", StringComparison.Ordinal))
            {
                var outlook = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return outlook?.IsOutlook == true ? WithProvider(outlook, session,
                    () => outlook.ResolveOutlookAttachmentTarget(session, query)) : null;
            }
            if (query.StartsWith("Outlook archive page: ", StringComparison.Ordinal))
            {
                var outlook = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return outlook?.IsOutlook == true ? WithProvider(outlook, session,
                    () => outlook.ResolveOutlookArchivePage(session, query)) : null;
            }
            if (query.StartsWith("Outlook archive digest: ", StringComparison.Ordinal))
            {
                var outlook = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return outlook?.IsOutlook == true ? WithProvider(outlook, session,
                    () => outlook.ResolveOutlookArchiveDigest(session, query)) : null;
            }
            if (query.StartsWith("Outlook archive mail: ", StringComparison.Ordinal))
            {
                var outlook = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return outlook?.IsOutlook == true ? WithProvider(outlook, session,
                    () => outlook.ResolveOutlookArchiveMail(session, query)) : null;
            }
            if (query.StartsWith("Excel search scope: ", StringComparison.Ordinal))
                return excel == null ? null : WithProvider(excel, session,
                    () => excel.ResolveSearch(session, query.Substring(20)));
            if (query.StartsWith("Excel table: ", StringComparison.Ordinal))
                return excel == null ? null : WithProvider(excel, session,
                    () => excel.ResolveTable(session, query.Substring(13)));
            if (query.StartsWith("Excel name: ", StringComparison.Ordinal))
                return excel == null ? null : WithProvider(excel, session,
                    () => excel.ResolveName(session, query.Substring(12)));
            if (query.StartsWith(ExcelResourceProvider.QueryPrefix, StringComparison.Ordinal))
                return excel == null ? null : WithProvider(excel, session,
                    () => excel.ResolveQuery(session, ExcelResourceProvider.QueryNameFromTarget(query)));
            if (query.IndexOf('!') > 0)
                return excel == null ? null : WithProvider(excel, session,
                    () => excel.ResolveRange(session, query));
            if (query.StartsWith("Word range: ", StringComparison.Ordinal))
            {
                var word = _registry.All().OfType<LiveDocumentResourceProvider>()
                    .SingleOrDefault();
                return word == null ? null : WithProvider(word, session,
                    () => word.ResolveWordRange(session, query));
            }
            if (query.StartsWith("PowerPoint slide: ", StringComparison.Ordinal))
            {
                var powerPoint = _registry.All()
                    .OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return powerPoint == null ? null : WithProvider(powerPoint,
                    session, () => powerPoint.ResolvePowerPointSlide(session, query));
            }
            if (query.StartsWith("PowerPoint notes: ", StringComparison.Ordinal))
            {
                var powerPoint = _registry.All()
                    .OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                return powerPoint == null ? null : WithProvider(powerPoint,
                    session, () => powerPoint.ResolvePowerPointNotes(session, query));
            }
            return null;
        }

        internal void EnsureCurrentHtmlReference(ChatSession session, ResourceRef reference)
        {
            var provider = _registry.All().OfType<ChatArtifactResourceProvider>().SingleOrDefault();
            if (provider == null)
                throw new ResourceRequestException("HTML resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
            provider.EnsureCurrentHtmlReference(session, reference);
        }

        internal ResourceIntentTarget ResolveBrowserDisplayLocator(ChatSession session, string locator)
        {
            var provider = _registry.All().OfType<ChatArtifactResourceProvider>().SingleOrDefault();
            if (provider == null)
                throw new ResourceRequestException("HTML resource provider is unavailable.",
                    "RESOURCE_PROVIDER_UNAVAILABLE", false);
            var descriptor = WithProvider(provider, session,
                () => provider.ResolveBrowserDisplayLocator(session, locator));
            var type = IntentType(descriptor);
            return new ResourceIntentTarget
            {
                Target = IntentTarget(descriptor),
                Type = type,
                Scope = IntentScope(descriptor, type),
                Descriptor = descriptor,
                Reference = descriptor.Reference.Copy()
            };
        }

        public ResourceIntentTarget ResolveIntentTarget(
            ChatSession session,
            string target, bool allowUniqueBase = false)
        {
            target = target ?? string.Empty;
            if (!target.StartsWith(ExcelResourceProvider.QueryPrefix, StringComparison.Ordinal)) target = target.Trim();
            if (target.Length == 0)
            {
                throw new ResourceRequestException(
                    "A semantic resource target is required.",
                    "resource_target_required",
                    true);
            }
            if (IsUriLikeIntentTarget(target))
            {
                throw new ResourceRequestException(
                    "Display addresses and URI schemes cannot be used as model targets. Copy one exact semantic target from RUNTIME_CONTEXT or core.find; semantic targets do not start with a URI scheme.",
                    "resource_target_runtime_owned",
                    true);
            }
            if (target.StartsWith(ExternalBrowserResourceProvider.TargetPrefix, StringComparison.Ordinal) || target.StartsWith(ExternalBrowserResourceProvider.ObservationPrefix, StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<ExternalBrowserResourceProvider>().SingleOrDefault();
                if (provider == null) throw new ResourceRequestException("Browser provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = provider.ResolveSemanticTarget(session, target);
                return new ResourceIntentTarget { Target = target, Type = IntentType(descriptor), Scope = "browser",
                    Descriptor = descriptor, Reference = descriptor.Reference.Copy() };
            }
            if (target.StartsWith(ChatResourceReferenceService.MessageAttachmentPrefix, StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<ChatArtifactResourceProvider>().SingleOrDefault();
                if (provider == null)
                    throw new ResourceRequestException("Attachment resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveMessageAttachmentTarget(session, target));
                var type = IntentType(descriptor);
                return new ResourceIntentTarget { Target = target, Type = type, Scope = IntentScope(descriptor, type),
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (IsHtmlIntentTarget(target))
            {
                var provider = _registry.All().OfType<ChatArtifactResourceProvider>().SingleOrDefault();
                if (provider == null)
                    throw new ResourceRequestException("HTML resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveHtmlTarget(session, target, allowUniqueBase));
                var type = IntentType(descriptor);
                return new ResourceIntentTarget { Target = target, Type = type, Scope = IntentScope(descriptor, type),
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("VBA module: ", StringComparison.Ordinal) ||
                target.StartsWith("VBA project: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<VbaResourceProvider>().SingleOrDefault();
                if (provider == null)
                    throw new ResourceRequestException("VBA resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveSemanticTarget(session, target));
                return new ResourceIntentTarget { Target = target, Type = IntentType(descriptor), Scope = "vba",
                    Descriptor = descriptor, Reference = descriptor.Reference.Copy() };
            }
            if (target.StartsWith("document: ", StringComparison.Ordinal) ||
                target.StartsWith("selection: ", StringComparison.Ordinal))
            {
                var provider = _registry.All()
                    .OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider == null)
                    throw new ResourceRequestException(
                        "Live document resource provider is unavailable.",
                        "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var singleton = target.StartsWith(
                    "selection: ", StringComparison.Ordinal)
                        ? "selection"
                        : "root";
                var descriptor = WithProvider(provider, session,
                    () => provider.ResolveSingleton(session, singleton));
                if (!string.Equals(IntentTarget(descriptor), target,
                    StringComparison.Ordinal))
                {
                    throw new ResourceRequestException(
                        "Resource target is no longer available: " + target +
                        ". Use the current target from RUNTIME_CONTEXT.",
                        "resource_target_not_found", true);
                }
                var type = IntentType(descriptor);
                return new ResourceIntentTarget
                {
                    Target = target,
                    Type = type,
                    Scope = IntentScope(descriptor, type),
                    Descriptor = descriptor,
                    Reference = descriptor.Reference.Copy()
                };
            }
            if (target.StartsWith("Word search scope: ", StringComparison.Ordinal))
            {
                var word = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (word == null) throw new ResourceRequestException("Word resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(word, session, () => word.ResolveWordSearch(session, target.Substring(19)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Word search scope", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Excel search scope: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault();
                if (provider == null) throw new ResourceRequestException("Excel resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveSearch(session, target.Substring(20)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Excel search scope", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Outlook attachment: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider?.IsOutlook != true) throw new ResourceRequestException("Outlook is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveOutlookAttachmentTarget(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Outlook attachment", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Outlook collection: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider?.IsOutlook != true) throw new ResourceRequestException("Outlook is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveOutlookCollection(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Outlook collection", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Outlook archive page: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider?.IsOutlook != true) throw new ResourceRequestException("Outlook is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveOutlookArchivePage(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Outlook archive page", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Outlook archive digest: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider?.IsOutlook != true) throw new ResourceRequestException("Outlook is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveOutlookArchiveDigest(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Outlook archive digest", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Outlook archive mail: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider?.IsOutlook != true) throw new ResourceRequestException("Outlook is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveOutlookArchiveMail(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Outlook archive mail", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Outlook search scope: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider == null) throw new ResourceRequestException("Outlook resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolveOutlookSearch(session, target.Substring(22)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Outlook search scope", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("PowerPoint search scope: ", StringComparison.Ordinal))
            {
                var provider = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (provider == null) throw new ResourceRequestException("PowerPoint resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(provider, session, () => provider.ResolvePowerPointSearch(session, target.Substring(25)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "PowerPoint search scope", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Excel name: ", StringComparison.Ordinal))
            {
                var excel = _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault();
                if (excel == null) throw new ResourceRequestException("Excel resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(excel, session, () => excel.ResolveName(session, target.Substring(12)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Excel name", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith(ExcelResourceProvider.QueryPrefix, StringComparison.Ordinal))
            {
                var excel = _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault();
                if (excel == null) throw new ResourceRequestException("Excel resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(excel, session, () => excel.ResolveQuery(session, ExcelResourceProvider.QueryNameFromTarget(target)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Excel query", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Excel table: ", StringComparison.Ordinal))
            {
                var excel = _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault();
                if (excel == null) throw new ResourceRequestException("Excel resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(excel, session, () => excel.ResolveTable(session, target.Substring(13)));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Excel table", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Excel range: ", StringComparison.Ordinal))
            {
                var excel = _registry.All().OfType<ExcelResourceProvider>().SingleOrDefault();
                if (excel == null) throw new ResourceRequestException("Excel resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(excel, session, () => excel.ResolveRange(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Excel range", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("PowerPoint slide: ", StringComparison.Ordinal))
            {
                var powerPoint = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (powerPoint == null) throw new ResourceRequestException("PowerPoint resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(powerPoint, session, () => powerPoint.ResolvePowerPointSlide(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "PowerPoint slide", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("PowerPoint notes: ", StringComparison.Ordinal))
            {
                var powerPoint = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (powerPoint == null) throw new ResourceRequestException("PowerPoint resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(powerPoint, session, () => powerPoint.ResolvePowerPointNotes(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "PowerPoint notes", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            if (target.StartsWith("Word range: ", StringComparison.Ordinal))
            {
                var word = _registry.All().OfType<LiveDocumentResourceProvider>().SingleOrDefault();
                if (word == null) throw new ResourceRequestException("Word resource provider is unavailable.", "RESOURCE_PROVIDER_UNAVAILABLE", false);
                var descriptor = WithProvider(word, session, () => word.ResolveWordRange(session, target));
                return new ResourceIntentTarget { Target = IntentTarget(descriptor), Type = "Word range", Scope = "document",
                    Descriptor = descriptor, Reference = descriptor.Reference };
            }
            var unavailable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var failures = new Dictionary<string, ResourceRequestException>(
                StringComparer.OrdinalIgnoreCase);
            var truncated = false;
            var scope = IntentTargetScope(target);
            var states = EnumerateIntentResources(
                session, IntentPlansForTarget(scope, target), unavailable, failures, ref truncated);
            var searchConfirmedTarget = false;
            var searchIncomplete = false;
            if (truncated)
            {
                var searchTruncated = false;
                var searchMatches = SearchIntentResources(session, IntentTargetQuery(target), scope, unavailable, ref searchTruncated);
                foreach (var foundMatch in searchMatches.Values)
                {
                    var descriptor = DescriptorFromSearchMatch(session, foundMatch);
                    if (string.Equals(IntentTarget(descriptor), target, StringComparison.Ordinal))
                        searchConfirmedTarget = true;
                    AddIntentState(states, descriptor);
                }
                searchIncomplete = searchTruncated;
            }
            AssignIntentTargets(states);
            var matches = states.Where(state => string.Equals(
                    state.Target, target, StringComparison.Ordinal) ||
                    allowUniqueBase && string.Equals(IntentBaseTarget(state.Descriptor), target, StringComparison.Ordinal))
                .Take(2)
                .ToList();
            if (unavailable.Count > 0)
            {
                ResourceRequestException availabilityFailure;
                if (failures.TryGetValue(scope, out availabilityFailure)) throw availabilityFailure;
                throw new ResourceRequestException(
                    "Some resources in this scope are unavailable; target uniqueness cannot be established. Restore availability and run core.find again. Exact retained references remain readable.",
                    "resource_scope_incomplete", false);
            }
            if ((truncated || searchIncomplete) &&
                !(matches.Count == 1 && searchConfirmedTarget && !searchIncomplete))
                throw new ResourceRequestException(
                    target.StartsWith("Outlook mail: ", StringComparison.Ordinal)
                        ? "Outlook mail discovery covers only the newest folder items; this mail target cannot be proved unique. Do not repeat the same read. Use a bounded Outlook collection for an overview or the Outlook account chat for an archive scan."
                        : "The resource scope is incomplete; a unique semantic target cannot be established from the captured collection.",
                    "resource_scope_incomplete", false);
            if (matches.Count > 1)
            {
                throw new ResourceRequestException(
                    "The selected resource target is ambiguous. Run core.find again and choose one exact returned target.",
                    "resource_target_ambiguous",
                    false);
            }
            if (matches.Count == 0)
            {
                throw new ResourceRequestException(
                    "Resource target is no longer available: " + target +
                    ". Run core.find and choose one exact returned target.",
                    "resource_target_not_found",
                    true);
            }
            var match = matches[0];
            return new ResourceIntentTarget
            {
                Target = match.Target,
                Type = match.Type,
                Scope = match.Scope,
                Descriptor = match.Descriptor,
                Reference = new ResourceRef(
                    match.Reference.Uri,
                    match.Reference.Revision)
            };
        }

        internal static bool IsUriLikeIntentTarget(string target)
        {
            var value = (target ?? string.Empty).Trim();
            var colon = value.IndexOf(':');
            if (colon <= 0 || !char.IsLetter(value[0])) return false;
            for (var index = 1; index < colon; index++)
            {
                var character = value[index];
                if (!char.IsLetterOrDigit(character) &&
                    character != '+' && character != '-' && character != '.')
                    return false;
            }
            // Semantic targets use labels such as "document: title" and
            // "HTML file: index.html". A scheme is followed immediately by data.
            return colon + 1 >= value.Length || !char.IsWhiteSpace(value[colon + 1]);
        }

        private List<ResourceIntentState> EnumerateIntentResources(
            ChatSession session,
            IEnumerable<ResourceIntentPlan> plans,
            ISet<string> unavailable,
            IDictionary<string, ResourceRequestException> failures,
            ref bool truncated)
        {
            var states = new List<ResourceIntentState>();
            foreach (var plan in plans ?? new ResourceIntentPlan[0])
            {
                if (states.Count >= MaximumIntentResources)
                {
                    truncated = true;
                    break;
                }
                try
                {
                    var cursor = string.Empty;
                    var sourcePages = 0;
                    do
                    {
                        if (sourcePages++ >= 20) { truncated = true; break; }
                        var page = List(session, plan.Provider.Id, plan.Kind, cursor, IntentPageSize);
                        // A normal page is completed by its continuation. Terminal
                        // truncation is missing source coverage, not a finished catalog.
                        if (page.Truncated && string.IsNullOrWhiteSpace(page.NextCursor)) truncated = true;
                        if (page.UnavailableResources > 0)
                        {
                            unavailable.Add(plan.Scope);
                            if (plan.Kind == ExcelResourceProvider.QueryKind && failures != null)
                                failures["excel-query:names"] = new ResourceRequestException(
                                    page.UnavailableResources.ToString(CultureInfo.InvariantCulture) +
                                    " Power Query names are outside the supported exact semantic/URI name rules and were omitted. Supported query targets remain readable; this catalog does not prove absence.",
                                    "excel_query_names_unavailable", false);
                        }
                        foreach (var descriptor in page.Items ??
                            new List<ResourceDescriptor>())
                        {
                            AddIntentState(states, descriptor);
                            if (states.Count >= MaximumIntentResources)
                            {
                                truncated = true;
                                break;
                            }
                        }
                        if (states.Count >= MaximumIntentResources) break;
                        cursor = page.NextCursor;
                    }
                    while (!string.IsNullOrWhiteSpace(cursor));
                }
                catch (Exception ex) when (IsIntentAvailabilityFailure(ex))
                {
                    unavailable.Add(plan.Scope);
                    var resourceFailure = ex as ResourceRequestException;
                    if (failures != null && resourceFailure != null &&
                        !failures.ContainsKey(plan.Scope))
                    {
                        failures.Add(plan.Scope, resourceFailure);
                    }
                }
            }
            return states
                .GroupBy(state => state.Reference.Uri, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToList();
        }

        private Dictionary<string, ResourceSearchMatch> SearchIntentResources(
            ChatSession session,
            string query,
            string scope,
            ISet<string> unavailable,
            ref bool truncated)
        {
            var matches = new Dictionary<string, ResourceSearchMatch>(
                StringComparer.Ordinal);
            foreach (var plan in IntentSearchPlans(scope))
            {
                try
                {
                    var result = Search(session, plan.Provider.Id, query, plan.Kind, MaximumIntentResults, IntentSnippetCharacters);
                    truncated = truncated || result.ScanTruncated;
                    if (result.UnavailableResources > 0) unavailable.Add(plan.Scope);
                    foreach (var match in result.Matches ??
                        new List<ResourceSearchMatch>())
                    {
                        if (match == null || match.Reference == null ||
                            string.IsNullOrWhiteSpace(match.Reference.Uri) ||
                            matches.ContainsKey(match.Reference.Uri)) continue;
                        matches.Add(match.Reference.Uri, match);
                    }
                }
                catch (Exception ex) when (IsIntentAvailabilityFailure(ex))
                {
                    unavailable.Add(plan.Scope);
                }
            }
            return matches;
        }

        private IEnumerable<ResourceIntentPlan> IntentListPlans()
        {
            foreach (var provider in _registry.All())
            {
                if (string.Equals(provider.Id,
                    ChatArtifactResourceProvider.ProviderName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    yield return new ResourceIntentPlan(provider, null, "conversation");
                    yield return new ResourceIntentPlan(provider, ChatArtifactResourceProvider.DocumentArtifactKind, "document");
                    yield return new ResourceIntentPlan(provider, ChatHtmlResourceCatalog.FileKind, "html");
                    yield return new ResourceIntentPlan(provider, ChatHtmlResourceCatalog.DataKind, "html");
                }
                else if (string.Equals(provider.Id,
                    LiveDocumentResourceProvider.ProviderName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    yield return new ResourceIntentPlan(provider, null, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsWord == true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.WordSearchKind, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsPowerPoint == true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.PowerPointSearchKind, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsOutlook == true &&
                        (provider as LiveDocumentResourceProvider)?.IsOutlookMailbox != true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.OutlookSearchKind, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsOutlook == true &&
                        (provider as LiveDocumentResourceProvider)?.IsOutlookMailbox != true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.OutlookMailKind, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsOutlook == true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.OutlookArchivePageKind, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsOutlook == true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.OutlookArchiveDigestKind, "document");
                    if ((provider as LiveDocumentResourceProvider)?.IsOutlook == true &&
                        (provider as LiveDocumentResourceProvider)?.IsOutlookMailbox != true)
                        yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.OutlookAttachmentKind, "document");
                    yield return new ResourceIntentPlan(provider, LiveDocumentResourceProvider.SelectionKind, "selection");
                }
                else if (string.Equals(provider.Id,
                    VbaResourceProvider.ProviderName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    yield return new ResourceIntentPlan(provider, null, "vba");
                    yield return new ResourceIntentPlan(provider, VbaResourceProvider.BackupKind, "backups");
                }
                else if (provider is ExcelResourceProvider)
                {
                    yield return new ResourceIntentPlan(provider, null, "document");
                    yield return new ResourceIntentPlan(provider, ExcelResourceProvider.SearchKind, "document");
                    yield return new ResourceIntentPlan(provider, ExcelResourceProvider.TableKind, "document");
                    yield return new ResourceIntentPlan(provider, ExcelResourceProvider.NameKind, "document");
                    if (((ExcelResourceProvider)provider).PowerQueryBackend != null)
                        yield return new ResourceIntentPlan(provider, ExcelResourceProvider.QueryKind, "document");
                }
                else if (provider is CatalogResourceProvider)
                {
                    yield return new ResourceIntentPlan(provider, null, "catalogs");
                }
                else if (provider is ContextResourceProvider)
                {
                    yield return new ResourceIntentPlan(provider, ContextResourceProvider.DataKind, "conversation");
                    yield return new ResourceIntentPlan(provider, ContextResourceProvider.ObservationKind, "document");
                }
                else if (provider is ExternalBrowserResourceProvider)
                {
                    yield return new ResourceIntentPlan(provider, ExternalBrowserResourceProvider.Kind, "browser");
                    yield return new ResourceIntentPlan(provider, ExternalBrowserResourceProvider.SourceKind, "browser");
                    yield return new ResourceIntentPlan(provider, ExternalBrowserResourceProvider.ObservationKind, "browser");
                }
                else
                {
                    yield return new ResourceIntentPlan(provider, null, "conversation");
                }
            }
        }

        private IEnumerable<ResourceIntentPlan> IntentSearchPlans(string scope)
        {
            foreach (var plan in IntentListPlans())
            {
                if (!ScopeMatches(scope, plan.Scope)) continue;
                if (string.Equals(plan.Scope, "backups", StringComparison.Ordinal) &&
                    string.Equals(scope, "all", StringComparison.Ordinal)) continue;
                yield return plan;
            }
        }

        private IEnumerable<ResourceIntentPlan> IntentPlansForTarget(string scope, string target)
        {
            // The document target belongs to the live document provider. Unrelated
            // name/table/artifact catalogs cannot prove or disprove its identity.
            if (target.StartsWith("document: ", StringComparison.Ordinal))
                return _registry.All().OfType<LiveDocumentResourceProvider>()
                    .Select(provider => new ResourceIntentPlan(provider, LiveDocumentResourceProvider.DocumentKind, "document"));
            // Attachment targets resolve directly; selected-mail attachment coverage cannot qualify another resource family.
            return IntentPlansForScope(scope).Where(plan => plan.Kind != LiveDocumentResourceProvider.OutlookAttachmentKind);
        }

        private IEnumerable<ResourceIntentPlan> IntentPlansForScope(string scope)
        {
            foreach (var plan in IntentListPlans())
            {
                if (ScopeMatches(scope, plan.Scope) ||
                    string.Equals(scope, "html", StringComparison.Ordinal) &&
                    string.Equals(plan.Provider.Id,
                        ChatArtifactResourceProvider.ProviderName,
                        StringComparison.OrdinalIgnoreCase) &&
                    plan.Kind == null)
                {
                    yield return plan;
                }
            }
        }

        private static void AddIntentState(
            ICollection<ResourceIntentState> states,
            ResourceDescriptor descriptor)
        {
            if (descriptor == null || descriptor.Reference == null ||
                string.IsNullOrWhiteSpace(descriptor.Reference.Uri)) return;
            if (states.Any(state => state.Reference.Uri == descriptor.Reference.Uri)) return;
            var type = IntentType(descriptor);
            states.Add(new ResourceIntentState
            {
                Descriptor = descriptor,
                Reference = new ResourceRef(
                    descriptor.Reference.Uri,
                    descriptor.Reference.Revision),
                Type = type,
                Scope = IntentScope(descriptor, type)
            });
        }

        private static void AssignIntentTargets(
            IEnumerable<ResourceIntentState> states)
        {
            foreach (var state in states ?? new ResourceIntentState[0])
                state.Target = IntentTarget(state.Descriptor);
        }

        private static ResourceFindCandidate ProjectIntentCandidate(
            ResourceIntentState state,
            ResourceSearchMatch match)
        {
            string description;
            state.Descriptor.Metadata.TryGetValue("description", out description);
            return new ResourceFindCandidate
            {
                Description = description,
                Target = state.Target,
                SnapshotTarget = state.Descriptor.SnapshotTarget,
                Type = state.Type,
                Scope = state.Scope,
                Title = state.Descriptor.Title,
                MimeType = state.Descriptor.MimeType,
                Mutable = state.Descriptor.Mutable,
                ByteLength = state.Descriptor.ByteLength,
                CreatedUtc = state.Descriptor.CreatedUtc,
                Representations = (state.Descriptor.Representations ??
                    new List<string>()).Where(view => view != "records").ToList(),
                Usage = IntentUsage(state.Type, state.Descriptor),
                MatchRepresentation = match == null ? null : match.Representation,
                SectionTitle = match == null ? null : match.SectionTitle,
                Snippet = match == null ? null : match.Snippet,
                Evidence = match == null ? null : match.Evidence,
                Reference = new ResourceRef(
                    state.Reference.Uri,
                    match == null ? state.Reference.Revision : match.Reference.Revision)
            };
        }

        private static string IntentUsage(
            string type,
            ResourceDescriptor descriptor)
        {
            if (type == "VBA project")
                return "Read structure for the complete component inventory. To search code across the project, use core.find with scope=vba and query; use core.search with scope=vba for literal/regex occurrences across modules.";
            if (type == "VBA module")
                return "Read source directly; procedure selects a unique VBA procedure, optionally qualified by procedureKind for a property accessor. For a large module, continue with startLine/lineCount using sourceTotalLines and sourceCoverage; use core.search for literal/regex occurrences. Live VBA modules do not support resources.outline or partNumber.";
            if (type == "HTML file")
                return "Read source for the complete file contents. Structure belongs to the HTML workspace root; a structure request on this file returns source explicitly.";
            if (type == "HTML workspace")
                return "Read structure for member targets and binding sourceTarget metadata, then read an exact HTML file target with source. The workspace itself is not a dataset.";
            if (type == "Browser source") return "Discovery only: use browser.open with this exact target. Opening does not imply page execution/read/input availability.";
            if (type == "HTML data")
                return "Existing binding, not data values: read text for name/view/policy/sourceTarget. Page code already opens RN.resources.open(name). Do not bind this metadata or request table on it; use its sourceTarget for data reads or a deliberate rebind.";
            if (type == "Outlook mail")
                return "Read structure for attachment metadata and targets without reading the mail body. Pass a copied attachment target to core.find, then read its text or media.";
            if (type == "Outlook attachment")
                return "Read text for PDF/text files or media for images/scanned PDFs (vision model). Filename discovery covers selected/open mail only; read another mail with structure for its attachment targets.";
            if (descriptor.Kind == ChatArtifactKinds.Attachment &&
                string.Equals(descriptor.MimeType, "application/pdf", StringComparison.OrdinalIgnoreCase))
                return "Use representation=text with startPage/pageCount for consecutive complete PDF pages, or zero-based pageIndex with startChar/charCount for a long page. Extraction may omit scanned or visual content; media can inspect the original PDF.";
            if (type == "Outlook archive page")
                return "Read text for full indexed mail records and coverage. If a row has bodyTarget, discover that exact Outlook archive mail target and read its complete body separately. Rows expose exact Outlook attachment targets for on-demand text or media reads. Count duplicate=true rows once; unread attachments remain unexamined.";
            if (type == "Outlook archive digest")
                return "Read text for compact conversation groups ranked by message count. Grouping without ConversationID is approximate; samples do not prove decisions or complete issue coverage. Open cited archive pages and rows for evidence.";
            if (type == "Excel search scope")
                return "Discovery only: use excel.cells.find with a query. Do not read this target to enumerate worksheet data; read an Excel range, table, or name target instead.";
            if (type == "Excel query")
                return "Read source for exact M and edit through core.patch/write. Read bindings for loaded table targets, status for the session observer, and dependencies for analysis coverage. Source reads/edits never execute M. excel.query.refresh executes the selected worksheet load; read its Excel table separately and report verification coverage.";
            if (type == "Excel range" && ExcelResourceProvider.NeedsRangeOverview(descriptor))
                return "Read structure for dimensions and small sample targets, then read selected targets for values. Samples cannot establish whole-range totals; excel.cells.find locates text.";
            if (descriptor.Kind == LiveDocumentResourceProvider.DocumentKind &&
                descriptor.Metadata.TryGetValue("host", out var host) && host == "Word")
                return "Read structure for exact main-story start/end without materializing document text. For a large document, read explicit Word range: start:end targets within those bounds; each range is a selected part, not the whole document.";
            if (descriptor.Metadata.ContainsKey("sectionRead"))
                return "Use representation=text and section with an exact unique visible ATX or Setext heading title (without heading markers) to read that section and nested subsections, up to 32000 characters. Omit section to read the text; a large source may return a bounded first excerpt. Discovery descriptions/snippets are not whole-read evidence.";
            if (type == "file")
                return "Current authored text/code file. Use core.search and resources.outline to locate exact parts, core.read with partNumber for bounded source, then core.patch with unique exact fragments. Download preserves the original extension and encoding.";
            if (!string.IsNullOrWhiteSpace(IntentRecordsPath(descriptor)))
                return "For table omit path; runtime applies this target's canonical row view.";
            return null;
        }

        internal static string ResolveStructuralViewPath(
            ResourceIntentTarget target,
            string requestedPath)
        {
            if (target?.Type == "HTML workspace" || target?.Type == "HTML data")
                throw new ResourceRequestException(
                    "This target is HTML workspace/binding metadata, not a record array. " +
                    "Read the HTML data target with representation=text for sourceTarget, then read that source. " +
                    "An existing page binding is opened by RN.resources.open(name); do not recreate it to inspect data.",
                    "RESOURCE_VIEW_UNSUPPORTED", false);
            var canonical = IntentRecordsPath(target == null
                ? null
                : target.Descriptor);
            if (string.IsNullOrWhiteSpace(requestedPath))
                return string.IsNullOrWhiteSpace(canonical) ? "$" : canonical;
            if (!string.IsNullOrWhiteSpace(canonical) &&
                !string.Equals(canonical, requestedPath, StringComparison.Ordinal))
            {
                throw new ResourceRequestException(
                    "This target exposes records at " + canonical +
                    ". Omit path or pass that exact value.",
                    "RESOURCE_VIEW_PATH_MISMATCH",
                    false);
            }
            return requestedPath;
        }

        internal HtmlResourceBindingInfo DescribeHtmlBinding(ChatSession session, string name, HtmlWorkspaceDataBinding binding)
        {
            var info = HtmlResourceBindingInfo.Create(name, binding, null);
            try
            {
                var descriptor = Resolve(session, binding.Resource.Uri).Resource;
                info.SourceTarget = IntentTarget(descriptor);
            }
            catch (Exception ex) when (IsIntentAvailabilityFailure(ex))
            {
                info.SourceUnavailable = "The binding is retained, but source metadata is unavailable. Restore the source before changing or retrying the binding.";
            }
            return info;
        }

        internal HtmlResourceMemberInfo DescribeHtmlMember(ChatSession session, ResourceDescriptor member, ResourceDescriptor workspace)
        {
            member.ParentTarget = IntentTarget(workspace);
            if (workspace.CurrentTarget == null) member.CurrentTarget = null;
            var info = new HtmlResourceMemberInfo {
                Target = IntentTarget(member), Type = IntentType(member), Name = member.Title,
                Active = member.Metadata.ContainsKey("active") && member.Metadata["active"] == "true",
                Representations = member.Representations };
            string source;
            if (member.Kind == ChatHtmlResourceCatalog.DataKind && member.Metadata.TryGetValue("boundResource", out source))
            {
                string path;
                member.Metadata.TryGetValue("bindingPath", out path);
                info.Binding = DescribeHtmlBinding(session, member.Title, new HtmlWorkspaceDataBinding {
                    Resource = new ResourceRef(source), View = member.Metadata["bindingView"],
                    Policy = member.Metadata["bindingPolicy"], ViewPath = path });
            }
            return info;
        }

        private static string IntentRecordsPath(ResourceDescriptor descriptor)
        {
            string path;
            return descriptor != null && descriptor.Metadata != null &&
                descriptor.Metadata.TryGetValue("recordsPath", out path) &&
                !string.IsNullOrWhiteSpace(path)
                    ? path
                    : null;
        }

        private static string IntentMetadata(ResourceIntentState state)
        {
            return string.Join("\n", new[]
            {
                state.Target,
                state.Type,
                state.Scope,
                state.Descriptor.Title,
                state.Descriptor.MimeType,
                string.Join(" ", (state.Descriptor.Metadata ??
                    new Dictionary<string, string>()).Values.ToArray())
            }.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray());
        }

        internal static string IntentBaseTarget(ResourceDescriptor descriptor)
        {
            descriptor = descriptor ?? new ResourceDescriptor();
            return IntentType(descriptor) + ": " +
                (string.IsNullOrWhiteSpace(descriptor.Title)
                    ? "Untitled"
                    : descriptor.Title.Trim());
        }

        private const string CreatedMarker = " [created ";
        private const string CreatedFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

        internal static bool IsDatedNoteTarget(string target)
        {
            target = (target ?? string.Empty).Trim();
            if (!target.StartsWith("note: ", StringComparison.Ordinal) ||
                !target.EndsWith("]", StringComparison.Ordinal)) return false;
            var marker = target.LastIndexOf(CreatedMarker, StringComparison.Ordinal);
            if (marker < 0) return false;
            var start = marker + CreatedMarker.Length;
            return DateTime.TryParseExact(target.Substring(start, target.Length - start - 1),
                CreatedFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        }

        internal static string IntentTarget(ResourceDescriptor descriptor)
        {
            if (descriptor?.Kind == ExternalBrowserResourceProvider.ObservationKind) return descriptor.SnapshotTarget;
            if (!string.IsNullOrWhiteSpace(descriptor?.CurrentTarget)) return descriptor.CurrentTarget;
            var value = IntentBaseTarget(descriptor);
            value = descriptor != null && descriptor.CreatedUtc.HasValue
                ? value + CreatedMarker + descriptor.CreatedUtc.Value.ToUniversalTime()
                    .ToString(CreatedFormat, CultureInfo.InvariantCulture) + "]"
                : value;
            return descriptor != null && ChatHtmlResourceCatalog.SupportsKind(descriptor.Kind) &&
                !string.IsNullOrWhiteSpace(descriptor.ParentTarget)
                ? value + " in " + descriptor.ParentTarget : value;
        }

        private static bool IsHtmlIntentTarget(string target)
        {
            return target.StartsWith("HTML snapshot: ", StringComparison.Ordinal) || target.StartsWith("HTML workspace: ", StringComparison.Ordinal) ||
                target.StartsWith("HTML file: ", StringComparison.Ordinal) ||
                target.StartsWith("HTML data: ", StringComparison.Ordinal);
        }

        private static ResourceSearchMatch Match(
            IDictionary<string, ResourceSearchMatch> matches,
            string uri)
        {
            ResourceSearchMatch match;
            return matches != null && matches.TryGetValue(uri, out match)
                ? match
                : null;
        }

        private ResourceDescriptor DescriptorFromSearchMatch(
            ChatSession session, ResourceSearchMatch match)
        {
            if (ChatHtmlResourceCatalog.SupportsKind(match.Kind))
                return Resolve(session, match.Reference.Uri).Resource;
            var descriptor = new ResourceDescriptor
            {
                Reference = match.Reference == null ? null : match.Reference.Copy(),
                Kind = match.Kind,
                CreatedUtc = match.CreatedUtc,
                Title = match.Title
            };
            if (match.DocumentScoped) descriptor.Metadata["scope"] = "document";
            if (match.Description != null) descriptor.Metadata["description"] = match.Description;
            ResourceAddress address;
            if (match.Reference != null &&
                ResourceUri.TryParse(match.Reference.Uri, out address))
            {
                descriptor.Provider = address.Provider;
            }
            if (!string.IsNullOrWhiteSpace(match.Representation))
                descriptor.Representations.Add(match.Representation);
            return descriptor;
        }

        private static string IntentTargetQuery(string target)
        {
            var value = (target ?? string.Empty).Trim();
            var separator = value.IndexOf(": ", StringComparison.Ordinal);
            if (separator >= 0) value = value.Substring(separator + 2);
            var created = value.IndexOf(CreatedMarker, StringComparison.Ordinal);
            if (created >= 0) value = value.Substring(0, created);
            return value.Trim();
        }

        private static string NormalizeIntentScope(string value)
        {
            value = (value ?? string.Empty).Trim().ToLowerInvariant();
            if (value.Length == 0) return "all";
            switch (value)
            {
                case "all":
                case "conversation":
                case "document":
                case "selection":
                case "vba":
                case "html":
                case "backups":
                case "catalogs":
                case "browser":
                    return value;
                default:
                    throw new ResourceRequestException(
                        "Unknown semantic resource scope: " + value + ".",
                        "resource_scope_unknown",
                        false);
            }
        }

        private static bool ScopeMatches(string requested, string actual)
        {
            return string.Equals(requested, "all", StringComparison.Ordinal) ||
                string.Equals(requested, actual, StringComparison.Ordinal);
        }

        private static string IntentTargetScope(string target)
        {
            var separator = (target ?? string.Empty).IndexOf(": ", StringComparison.Ordinal);
            var type = separator < 0 ? string.Empty : target.Substring(0, separator);
            switch (type)
            {
                case "Browser page":
                case "Browser observation": return "browser";
                case "document": return "document";
                case "Excel range": return "document";
                case "Excel table": return "document";
                case "Excel name": return "document";
                case "Excel query": return "document";
                case "Excel search scope": return "document";
                case "Outlook attachment":
                case "Outlook mail":
                case "Outlook collection":
                case "Outlook search scope":
                case "Outlook archive page":
                case "Outlook archive digest":
                case "Outlook archive mail":
                case "PowerPoint slide":
                case "PowerPoint notes":
                case "Word range": return "document";
                case "Word search scope": return "document";
                case "PowerPoint search scope": return "document";
                case "Office observation": return "document";
                case "catalog":
                case "tool source":
                case "prompt":
                case "prompt default":
                case "skill":
                case "skill reference": return "catalogs";
                case "selection": return "selection";
                case "VBA project":
                case "VBA module": return "vba";
                case "VBA backup": return "backups";
                case "HTML file":
                case "HTML data":
                case "HTML workspace": return "html";
                default: return "conversation";
            }
        }

        internal static string IntentType(ResourceDescriptor descriptor)
        {
            var kind = (descriptor.Kind ?? string.Empty).Trim().ToLowerInvariant();
            if (kind == ChatArtifactKinds.File && descriptor.Metadata != null &&
                descriptor.Metadata.ContainsKey("authoredFile")) return "file";
            switch (kind)
            {
                case ExternalBrowserResourceProvider.Kind: return "Browser page";
                case ExternalBrowserResourceProvider.SourceKind: return "Browser source";
                case ExternalBrowserResourceProvider.ObservationKind: return "Browser observation";
                case RNAssistant.Core.Storage.DocumentArtifactStore.SharedContextKind: return "shared context";
                case ContextResourceProvider.DataKind: return "context data";
                case ContextResourceProvider.ObservationKind: return "Office observation";
                case "catalog": return "catalog";
                case "tool-source": return "tool source";
                case "prompt": return "prompt";
                case "prompt-default": return "prompt default";
                case "skill": return "skill";
                case "skill-reference": return "skill reference";
                case LiveDocumentResourceProvider.DocumentKind: return "document";
                case ExcelResourceProvider.RangeKind: return "Excel range";
                case ExcelResourceProvider.TableKind: return "Excel table";
                case ExcelResourceProvider.NameKind: return "Excel name";
                case ExcelResourceProvider.QueryKind: return "Excel query";
                case ExcelResourceProvider.SearchKind: return "Excel search scope";
                case LiveDocumentResourceProvider.OutlookAttachmentKind: return "Outlook attachment";
                case LiveDocumentResourceProvider.OutlookMailKind: return "Outlook mail";
                case LiveDocumentResourceProvider.OutlookCollectionKind: return "Outlook collection";
                case LiveDocumentResourceProvider.OutlookSearchKind: return "Outlook search scope";
                case LiveDocumentResourceProvider.OutlookArchivePageKind: return "Outlook archive page";
                case LiveDocumentResourceProvider.OutlookArchiveDigestKind: return "Outlook archive digest";
                case LiveDocumentResourceProvider.OutlookArchiveMailKind: return "Outlook archive mail";
                case LiveDocumentResourceProvider.PowerPointSlideKind: return "PowerPoint slide";
                case LiveDocumentResourceProvider.PowerPointNotesKind: return "PowerPoint notes";
                case LiveDocumentResourceProvider.WordRangeKind: return "Word range";
                case LiveDocumentResourceProvider.WordSearchKind: return "Word search scope";
                case LiveDocumentResourceProvider.PowerPointSearchKind: return "PowerPoint search scope";
                case LiveDocumentResourceProvider.SelectionKind: return "selection";
                case VbaResourceProvider.ProjectKind: return "VBA project";
                case VbaResourceProvider.ComponentKind: return "VBA module";
                case VbaResourceProvider.BackupKind: return "VBA backup";
                case ChatHtmlResourceCatalog.FileKind: return "HTML file";
                case ChatHtmlResourceCatalog.DataKind: return "HTML data";
                case ChatArtifactKinds.PlanDocument: return "plan";
                case ChatArtifactKinds.TaskList: return "task list";
                case ChatArtifactKinds.HtmlWorkspace: return "HTML workspace";
                case ChatArtifactKinds.Image: return "image";
                case ChatArtifactKinds.Chart: return "chart";
                case ChatArtifactKinds.Markdown: return "note";
                case ChatArtifactKinds.File:
                case ChatArtifactKinds.Attachment: return "attachment";
                default: return "conversation resource";
            }
        }

        private static string IntentScope(
            ResourceDescriptor descriptor,
            string type)
        {
            string scope;
            if (descriptor.Metadata != null && descriptor.Metadata.TryGetValue("scope", out scope) && scope == "document") return scope;
            if (descriptor.Provider == "catalog") return "catalogs";
            if (descriptor.Provider == "browser") return "browser";
            if (type == "Excel search scope") return "document";
            if (type == "Excel table") return "document";
            if (type == "Excel name") return "document";
            if (type == "Excel query") return "document";
            if (type == "Outlook search scope") return "document";
            if (string.Equals(type, "document", StringComparison.Ordinal) || type == "Excel range" || type == "Word range" || type == "Word search scope" || type == "PowerPoint search scope" || type == "PowerPoint slide" || type == "PowerPoint notes" || type == "Outlook attachment" || type == "Outlook mail" || type == "Outlook collection" || type == "Outlook archive page" || type == "Outlook archive digest" || type == "Outlook archive mail" || type == "Office observation") return "document";
            if (string.Equals(type, "selection", StringComparison.Ordinal)) return "selection";
            if (string.Equals(type, "VBA backup", StringComparison.Ordinal)) return "backups";
            if (string.Equals(type, "VBA module", StringComparison.Ordinal) ||
                string.Equals(type, "VBA project", StringComparison.Ordinal)) return "vba";
            if (string.Equals(type, "HTML file", StringComparison.Ordinal) ||
                string.Equals(type, "HTML data", StringComparison.Ordinal) ||
                string.Equals(type, "HTML workspace", StringComparison.Ordinal)) return "html";
            return "conversation";
        }

        private static bool IsIntentAvailabilityFailure(Exception ex)
        {
            var resource = ex as ResourceRequestException;
            if (resource != null &&
                (string.Equals(resource.ErrorCode, "tool_mutation_busy", StringComparison.Ordinal) ||
                 string.Equals(resource.ErrorCode, "tool_mutation_lock_unavailable", StringComparison.Ordinal)))
            {
                return false;
            }
            return ex is ResourceRequestException ||
                ex is InvalidOperationException ||
                ex is KeyNotFoundException;
        }

        private sealed class ResourceIntentPlan
        {
            public IResourceProvider Provider { get; private set; }
            public string Kind { get; private set; }
            public string Scope { get; private set; }

            public ResourceIntentPlan(
                IResourceProvider provider,
                string kind,
                string scope)
            {
                Provider = provider;
                Kind = kind;
                Scope = scope;
            }
        }

        private sealed class ResourceIntentState
        {
            public ResourceDescriptor Descriptor { get; set; }
            public ResourceRef Reference { get; set; }
            public string Type { get; set; }
            public string Scope { get; set; }
            public string Target { get; set; }
        }
    }

    internal sealed class ResourceIntentTarget
    {
        public string Target { get; set; }
        public string Type { get; set; }
        public string Scope { get; set; }
        public ResourceDescriptor Descriptor { get; set; }
        public ResourceRef Reference { get; set; }
    }
}
