using RNAssistant.Core.Tools;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Office.Services
{
    // Application-owned model context. The run loop never owns prompt/media or
    // working-set lifecycle; this owner stays outside the future Core kernel.
    internal sealed class ConversationModelSession : IDisposable
    {
        private readonly IOfficeApplicationAdapter _adapter;
        private readonly ContextCompactionService _contextCompactionService;
        private readonly AttachmentAnalysisService _attachmentAnalysisService;
        private readonly ToolPackAdmissionJournal _toolPackJournal;
        private readonly IConversationContextStore _contextStore;
        private string _mode;
        private string _userText;
        private ChatSession _session;
        private AppSettings _settings;
        private IReadOnlyList<ToolCatalogEntry> _runnableCatalog;
        private IReadOnlyList<SkillDefinition> _skills;
        private SkillCatalogSnapshot _skillSnapshot;
        private long? _catalogGeneration;
        private Action<string, string, ChatActivity> _progress;
        private ModelContextCompiler _compiler;
        private ResourceAuthorityService _authority;
        private ChatBlobStore _payloads;
        private ModelContextSnapshot _lastSnapshot;
        private ModelAuthoritySnapshot _currentAuthority;
        private DocumentContext _context;
        private IReadOnlyList<ChatAttachment> _currentAttachments;
        private string _currentUserId;
        private ChatMessage _packState;
        private List<ResourceEvidence> _responseEvidence = new List<ResourceEvidence>();
        private CallableToolSet _toolPack;
        private string _requestStepId;
        private JObject _completionFeedback;
        private LlmRunCache _runCache;
        private string _browserPageTarget;
        private string _referencedResourceTarget;
        private string _referencedResourceError;

        private ConversationModelSession(IOfficeApplicationAdapter adapter,
            ContextCompactionService contextCompactionService, AttachmentAnalysisService attachmentAnalysisService,
            IEventStore eventStore, IConversationContextStore contextStore, ChatSession session)
        {
            _adapter = adapter;
            _contextCompactionService = contextCompactionService;
            _attachmentAnalysisService = attachmentAnalysisService;
            _toolPackJournal = new ToolPackAdmissionJournal(eventStore, session);
            _contextStore = contextStore;
        }

        internal static async Task<ConversationModelSession> CreateAsync(
            IOfficeApplicationAdapter adapter,
            ContextCompactionService contextCompactionService,
            AttachmentAnalysisService attachmentAnalysisService,
            IEventStore eventStore,
            string mode,
            string text,
            ChatSession session,
            DocumentContext context,
            AppSettings settings,
            IReadOnlyList<ToolCatalogEntry> runnableCatalog,
            IReadOnlyList<SkillDefinition> skills,
            IReadOnlyList<ChatAttachment> attachments,
            bool replayCurrentUserInHistory,
            Action<string, string, ChatActivity> progress,
            CancellationToken cancellationToken,
            ResourceAuthorityService authority = null, ChatBlobStore payloads = null,
            Func<SkillCatalogSnapshot> captureSkills = null, long? catalogGeneration = null,
            IConversationContextStore contextStore = null, string browserPageTarget = null,
            string referencedResourceTarget = null, string referencedResourceError = null, Func<string, string, bool> ownsSearch = null,
            Func<ResourceEvidence, bool> browserMediaCurrent = null)
        {
            if (authority != null && !catalogGeneration.HasValue || catalogGeneration < 0)
                throw new ArgumentException("An authority-backed model session requires its captured catalog generation.", nameof(catalogGeneration));
            var owner = new ConversationModelSession(adapter, contextCompactionService, attachmentAnalysisService,
                eventStore, contextStore, session)
            {
                _mode = mode,
                _userText = text,
                _session = session,
                _settings = settings,
                _runnableCatalog = runnableCatalog,
                _skills = skills ?? new SkillDefinition[0],
                _progress = progress,
                _browserPageTarget = browserPageTarget,
                _referencedResourceTarget = referencedResourceTarget,
                _referencedResourceError = referencedResourceError
            };
            owner._authority = authority;
            owner._catalogGeneration = catalogGeneration;
            owner._payloads = payloads;
            owner._skillSnapshot = captureSkills == null ? new SkillCatalogSnapshot(skills) : captureSkills();
            owner._compiler = new ModelContextCompiler(payloads, projection: ModelToolResultProjection.Instance, ownsSearch: ownsSearch,
                browserMediaCurrent: browserMediaCurrent);
            await owner.BuildMessagesAsync(mode, text, session, context, settings, runnableCatalog,
                skills, attachments, replayCurrentUserInHistory, progress, cancellationToken).ConfigureAwait(false);
            owner._runCache = new LlmRunCache();
            return owner;
        }

        internal ModelProtocolRequest CreateRequest(string stepId, ModelProtocolCallContext callContext)
        {
            _requestStepId = stepId;
            _lastSnapshot = CompileCurrent(true);
            var request = CreateRequestFromSnapshot(stepId, callContext);
            _lastSnapshot = null;
            return request;
        }

        internal void ApplyUserInput(ChatMessage message, IReadOnlyList<ChatAttachment> attachments)
        {
            _userText = message.Content ?? string.Empty;
            _currentUserId = message.Id;
            _currentAttachments = attachments ?? message.Attachments;
            _lastSnapshot = null;
        }

        internal async Task<ModelProtocolRequest> PrepareRequestAsync(
            string stepId, ModelProtocolCallContext callContext, CancellationToken cancellationToken,
            JObject completionFeedback = null)
        {
            if (_requestStepId != stepId || !JToken.DeepEquals(_completionFeedback, completionFeedback))
            {
                _requestStepId = stepId;
                _completionFeedback = completionFeedback == null ? null : (JObject)completionFeedback.DeepClone();
                _lastSnapshot = null;
            }
            // Compile at the request boundary, after every accepted terminal
            // result (including confirmation continuation) has entered history.
            if (_lastSnapshot == null)
                await PrepareCurrentSnapshotAsync(cancellationToken).ConfigureAwait(false);
            if (EndResponse(stepId))
                await PrepareCurrentSnapshotAsync(cancellationToken).ConfigureAwait(false);
            return CreateRequestFromSnapshot(stepId, callContext);
        }

        private ModelProtocolRequest CreateRequestFromSnapshot(
            string stepId, ModelProtocolCallContext callContext)
        {
            var snapshot = _lastSnapshot;
            var receipt = snapshot.Receipt;
            var activeTools = ToolsForSnapshot(snapshot);
            _session.LastContextReceipt = receipt;
            _responseEvidence = snapshot.DeliveredObservations.ToList();
            var preparation = PrepareRequest(activeTools, callContext);
            var options = preparation.Options;
            options.TraceStepId = stepId;
            options.TraceContextReceipt = receipt;
            return preparation.CreateRequest(snapshot, _runnableCatalog,
                notice => _compiler.CompileRepair(snapshot, notice));
        }

        private IReadOnlyList<ToolCatalogEntry> ToolsForSnapshot(ModelContextSnapshot snapshot)
        {
            // Admission and dispatch must use the same frozen exposure, including selected skills.
            var exposed = new HashSet<string>(snapshot.Receipt.Arsenal.Tools.Select(item => item.Id), StringComparer.Ordinal);
            return _runnableCatalog.Where(item => exposed.Contains(item.Id))
                .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        }

        internal void RebindAuthority(IReadOnlyList<ToolCatalogEntry> catalog, SkillCatalogSnapshot skills,
            AppSettings settings, DocumentContext context, long catalogGeneration)
        {
            if (catalogGeneration < 0) throw new ArgumentOutOfRangeException(nameof(catalogGeneration));
            var restoredAdmissions = _toolPackJournal.ReadAccepted();
            var pack = CallableToolPack.Create(_mode, _adapter.HostName, _session.LastRun?.RunId, catalog,
                restoredAdmissions);
            _runnableCatalog = catalog; _toolPack = pack; _skillSnapshot = skills; _skills = skills.Skills;
            _catalogGeneration = catalogGeneration;
            _settings = settings;
            _context = context == null ? null : JsonConvert.DeserializeObject<DocumentContext>(JsonConvert.SerializeObject(context));
            _packState = null;
            _lastSnapshot = null;
        }

        internal void SetBrowserContext(string browserPageTarget,
            string referencedResourceTarget, string referencedResourceError)
        {
            browserPageTarget = string.IsNullOrWhiteSpace(browserPageTarget)
                ? null : browserPageTarget;
            referencedResourceTarget = string.IsNullOrWhiteSpace(referencedResourceTarget)
                ? null : referencedResourceTarget;
            referencedResourceError = string.IsNullOrWhiteSpace(referencedResourceError)
                ? null : referencedResourceError;
            if (_browserPageTarget == browserPageTarget &&
                _referencedResourceTarget == referencedResourceTarget &&
                _referencedResourceError == referencedResourceError) return;
            _browserPageTarget = browserPageTarget;
            _referencedResourceTarget = referencedResourceTarget;
            _referencedResourceError = referencedResourceError;
            _lastSnapshot = null;
        }

        internal void AppendAcceptedResponse(IEnumerable<ChatMessage> messages)
        {
            foreach (var message in messages)
            {
                AttachResponseEvidence(message);
                _session.Messages.Add(message);
            }
            _lastSnapshot = null;
        }

        internal void AttachResponseEvidence(ChatMessage message)
        {
            if (message != null) message.ResourceEvidence = _responseEvidence.ToList();
        }

        internal void AppendConfirmedResult(ToolInvocation command, ToolResultMaterialization result)
        {
            // The callable pack was reconstructed from the durable turn event before
            // this confirmed result is projected into the next model request.
            ChatMessage model;
            var accepted = MaterializeToolResultMessage(
                command, result, out model);
            _session.Messages.Add(accepted);
            // Confirmation may construct this session before the terminal result
            // is appended. That initial request snapshot must not be reused.
            _lastSnapshot = null;
        }

        internal async Task<PreparedToolResult> PrepareToolResultAsync(
            ToolInvocation command,
            ToolResultMaterialization result,
            CancellationToken cancellationToken)
        {
            ChatMessage media = null;
            if ((result.ModelAttachments ?? new ChatAttachment[0]).Count > 0)
            {
                var browserImage = ResourceMediaMessages.HasBrowserImage(result);
                try
                {
                    if (browserImage)
                    {
                        media = ResourceMediaMessages.Create(result);
                        var evidence = result.ResourceEvidence.Single(item => item.BrowserOrigin.HasValue && item.View == "media");
                        ResourceMediaMessages.RequireImagesReady(media, _settings, attachment => _payloads.ReadBytes(evidence.Payload.ToBlobReference()), cancellationToken);
                    }
                    else media = await BuildArtifactMediaMessageAsync(_userText, _session, _settings,
                        result, _progress, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    media = null;
                    if (browserImage && !ResourceMediaMessages.IsExplicitMediaRead(result))
                        ResourceMediaMessages.BrowserDeliveryUnavailable(result, ex.Message);
                    else result = ProjectionFailure(command, result,
                        "Artifact media could not be prepared for the model: " + ex.Message,
                        "artifact_media_unavailable");
                }
            }
            return new PreparedToolResult(result, media);
        }

        internal static ToolResultMaterialization ProjectionFailure(ToolInvocation command,
            ToolResultMaterialization source,
            string message, string code)
        {
            // Preserve mutation outcome/effect authority. A read whose requested
            // evidence cannot reach the model fails closed as a read result.
            var data = new JObject
            {
                ["code"] = code,
                ["loaded"] = false,
                ["complete"] = false,
                ["tool_data"] = source.Data.DeepClone()
            };
            if (!ToolResultResourceService.IsExactReadEvidence(command))
                data = new JObject {
                    ["tool_data"] = source.Data.DeepClone(),
                    ["delivery_warning"] = new JObject {
                        ["code"] = code, ["loaded"] = false, ["complete"] = false }
                };
            return new ToolResultMaterialization(
                new RNAssistant.Core.Tools.Contracts.ToolResult(
                    ToolResultResourceService.ProjectionFailureStatus(
                        command, source.Result.Status),
                    ToolResultResourceService.IsExactReadEvidence(command) ? message :
                        source.Result.Message + "\nResult delivery warning: " + message,
                    data.ToString(Formatting.None),
                    source.Result.Resources),
                resultResource: source.ResultResource,
                resultResourceKind: source.ResultResourceKind,
                data: data,
                resourceEvidence: source.ResourceEvidence,
                resourceEffect: source.ResourceEffect,
                authorityCommitId: source.AuthorityCommitId) { ExecutionProgress = source.ExecutionProgress };
        }

        internal void AppendToolResult(ToolInvocation command, PreparedToolResult prepared)
        {
            var result = prepared.Result;
            ChatMessage model;
            var accepted = MaterializeToolResultMessage(
                command, result, out model);
            _session.Messages.Add(accepted);
            _lastSnapshot = null;
            _toolPack.StageReadResult(model);
            if (prepared.Media != null && (result.Result.Status == RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok ||
                ResourceMediaMessages.HasBrowserImage(result)))
            {
                prepared.Media.RunId = accepted.RunId;
                _session.Messages.Add(prepared.Media);
                ChatMessageAttachmentService.LinkMedia(_session, prepared.Media);
            }
        }

        internal bool EndResponse(string nextStepId)
        {
            var admission = _toolPack.PreparePending(CanPublishToolPack);
            if (admission == null) return false;
            // Persistence is the publication barrier. An append failure leaves the
            // live pack unchanged and prevents the next request from being sent.
            _toolPackJournal.Append(admission, nextStepId);
            _toolPack.Publish(admission);
            _packState = admission.StateMessage;
            return true;
        }

        internal static IReadOnlyList<ChatMessage> ReleasePreviousMedia(ChatSession session)
        {
            return ReleaseHydratedArtifactMedia(session == null ? null : session.Messages);
        }

        internal IReadOnlyList<ChatMessage> ReleaseRequestMedia()
        {
            var changed = ReleaseHydratedArtifactMedia(_session == null ? null : _session.Messages);
            _lastSnapshot = null;
            return changed;
        }

        public void Dispose()
        {
            ReleaseRequestMedia();
        }

        // Media/bounded data belong to the request projection. Execution evidence
        // and its terminal result have already been persisted before this step.
        internal sealed class PreparedToolResult
        {
            internal ToolResultMaterialization Result { get; private set; }
            internal ChatMessage Media { get; private set; }

            internal PreparedToolResult(ToolResultMaterialization result, ChatMessage media)
            {
                Result = result;
                Media = media;
            }
        }

        private ModelRequestPreparation PrepareRequest(IReadOnlyList<ToolCatalogEntry> tools,
            ModelProtocolCallContext callContext = null)
        {
            var preparation = new ModelRequestPreparation(_settings, tools,
                callContext ?? new ModelProtocolCallContext(ConversationProtocolContext.SequentialBatchIds(_runnableCatalog),
                    reflectionEnabled: (_session.LastRun?.KernelState?.Limits.MaxConsecutiveReflections ?? _settings.MaxConsecutiveReflections) > 0),
                ConversationPromptComposer.ProjectJsonSchemaMessages);
            preparation.Options.ReasoningEnabled = _session.ReasoningEnabled;
            preparation.Options.RunCache = _runCache;
            preparation.Options.TraceSession = _session;
            preparation.Options.TracePurpose = ChatModes.Normalize(_mode);
            return preparation;
        }

        private Task BuildMessagesAsync(
            string mode,
            string text,
            ChatSession session,
            DocumentContext context,
            AppSettings settings,
            IReadOnlyList<ToolCatalogEntry> runnableCatalog,
            IReadOnlyList<SkillDefinition> skills,
            IReadOnlyList<ChatAttachment> attachments,
            bool replayCurrentUserInHistory,
            Action<string, string, ChatActivity> progress,
            CancellationToken cancellationToken)
        {
            _context = context == null ? null : JsonConvert.DeserializeObject<DocumentContext>(JsonConvert.SerializeObject(context));
            _currentAttachments = attachments;
            _currentUserId = ConversationInputMessage.Latest(session)?.Id;
            var restoredAdmissions = _toolPackJournal.ReadAccepted();
            _toolPack = CallableToolPack.Create(
                mode,
                _adapter == null ? string.Empty : _adapter.HostName,
                session == null || session.LastRun == null ? null : session.LastRun.RunId,
                runnableCatalog,
                restoredAdmissions);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        private async Task PrepareCurrentSnapshotAsync(CancellationToken cancellationToken)
        {
            await PrepareCurrentSnapshotCoreAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task PrepareCurrentSnapshotCoreAsync(CancellationToken cancellationToken)
        {
            try
            {
                _lastSnapshot = CompileCurrent(true, cancellationToken);
                EnsureToolPackFits(_lastSnapshot, true);
            }
            catch (PromptBudgetExceededException ex) when (
                ex.CanCompact && _settings.AutoCompressContext && _contextCompactionService != null)
            {
                var checkpoint = await _contextCompactionService.EnsureWithinBudgetAsync(
                    _session, _settings, string.Empty, true, _progress, cancellationToken,
                    _currentAuthority, _runnableCatalog).ConfigureAwait(false);
                if (checkpoint == null) throw;
                _lastSnapshot = CompileCurrent(true, cancellationToken);
                EnsureToolPackFits(_lastSnapshot, false);
            }
        }

        internal ContextReceipt LastReceipt { get { return _lastSnapshot == null ? null : _lastSnapshot.Receipt; } }

        internal string AdmitSkillSelection(IReadOnlyList<SelectedSkill> selections, ChatMessage previewResult)
        {
            try
            {
                CompileCurrent(_toolPack.Tools, _toolPack.Revision,
                    _packState ?? _toolPack.RestorationStateMessage, true, false, selections, previewResult);
                return null;
            }
            catch (PromptBudgetExceededException ex)
            {
                return "Skill selection refused before activation: the complete next request exceeds its budget. " +
                    "The previous selection remains active. To free selected instructions and tool schemas, call core.skills.load with action=remove for a skill whose editing work is finished or currently unneeded; wait for that result, then retry the requested load. " +
                    "Do not call tools from the refused selection. If every selected skill is still needed, reduce other context before retrying. " + ex.Message;
            }
        }

        private ModelContextSnapshot CompileCurrent(bool enforceBudget = false, CancellationToken token = default(CancellationToken))
        {
            return CompileCurrent(
                _toolPack.Tools,
                _toolPack.Revision,
                _packState ?? _toolPack.RestorationStateMessage,
                enforceBudget,
                true, token: token);
        }

        private ModelContextSnapshot CompileCurrent(
            IReadOnlyList<ToolCatalogEntry> tools,
            string toolGeneration,
            ChatMessage packState,
            bool enforceBudget,
            bool retainAuthority, IReadOnlyList<SelectedSkill> candidateSelections = null, ChatMessage previewResult = null,
            CancellationToken token = default(CancellationToken))
        {
            var skills = _skillSnapshot;
            var skillDefinitions = skills.Skills;
            var surface = SkillTaskService.Compile(_session, skills,
                ToolPackSnapshotFactory.Capture(_mode, _adapter.HostName, _runnableCatalog),
                _runnableCatalog, tools, _requestStepId, _settings, candidateSelections, _toolPack);
            tools = surface.Tools;
            toolGeneration = surface.Arsenal.ToolFingerprint;
            if (retainAuthority) _skills = skillDefinitions;
            var facts = PromptBudgetComposer.ConversationHistory(_session, true, false);
            if (previewResult != null) facts.Add(previewResult);
            var currentIndex = facts.FindIndex(item => item.Id == _currentUserId);
            var current = currentIndex < 0 ? null : facts[currentIndex];
            if (current == null && _currentUserId == null)
            {
                current = new ChatMessage { Role = "user", Content = _userText };
                facts.Add(current);
                currentIndex = facts.Count - 1;
            }
            if (current != null && _currentAttachments != null)
            {
                // The compiler clones every fact; only this attachment override
                // needs a detached copy before that boundary.
                current = JsonConvert.DeserializeObject<ChatMessage>(JsonConvert.SerializeObject(current));
                current.Attachments = _currentAttachments.ToList();
                facts[currentIndex] = current;
            }
            var workingBudget = Math.Max(1, ModelContextBudget.InputBudgetTokens(_settings));
            var workingSet = _contextStore == null
                ? ContextWorkingSet.Restore(_session, facts, workingBudget)
                : _contextStore.RestoreWorkingSet(_session, facts, workingBudget, token);
            var archivedEvidence = workingSet.Operations.Concat(workingSet.Bodies)
                .SelectMany(item => item.Source.ResourceEvidence ?? new List<ResourceEvidence>())
                .Where(item => item != null);
            var scopes = facts.SelectMany(item => item.ResourceEvidence ?? new List<ResourceEvidence>())
                .Concat(archivedEvidence)
                .Concat((_context?.Notes ?? new List<ContextNote>()).Where(item => item.Evidence != null).Select(item => item.Evidence))
                .Select(item => item.ScopeId).ToList();
            scopes.Add(new ResourceAuthorityScopeId("conversation", _session.Id));
            scopes.Add(CatalogPublicationService.ScopeId);
            if (!string.IsNullOrWhiteSpace(_session.DocumentAuthorityId))
                scopes.Add(ResourceAuthorityScopeId.Document(new DocumentAuthorityId(_session.DocumentAuthorityId)));
            var resources = _authority == null ? new ResourceAuthoritySnapshotSet(scopes.Distinct().Select(scope =>
                new ResourceAuthoritySnapshot(scope, 0, null, 0, new ResourceHeadState[0]))) : _authority.CaptureModelContext(scopes, token);
            // Compare against this same frozen tuple, not a second current-head read.
            // A later publication may affect the next request, never this one.
            var resourceCatalogGeneration = resources.Get(CatalogPublicationService.ScopeId).Generation;
            if (_catalogGeneration.HasValue && resourceCatalogGeneration != _catalogGeneration.Value)
                throw new ResourceRequestException("Published catalogs changed before the model snapshot was frozen (expected generation " +
                    _catalogGeneration.Value + ", actual " + resourceCatalogGeneration + "). Capture fresh catalogs before retrying the request.",
                    "RESOURCE_CATALOG_CHANGED", true);
            var frozen = new ModelAuthoritySnapshot(resources, toolGeneration, skills, ResourceStateProvider.CaptureSchemas(resources),
                _session.Revision);
            if (retainAuthority) _currentAuthority = frozen;
            var required = new ConversationPromptComposer().BuildRequiredMessages(_mode, _userText, null,
                tools, skillDefinitions, null, _settings, _session, null, true, 0,
                _toolPack.CapabilityContext(skillDefinitions, tools), _completionFeedback, surface,
                _authority == null ? null : TaskListPublication.Project(_session,
                    resources.Get(TaskListPublication.Scope(_session)), _authority.Revisions, _payloads),
                _browserPageTarget, _referencedResourceTarget, _referencedResourceError);
            if (packState != null) required.Add(packState);
            var budget = PrepareRequest(tools).MessageBudget(required);
            return _compiler.Compile(frozen, required, facts, _context?.Notes, _runnableCatalog,
                _settings, budget, enforceBudget, surface, workingSet: workingSet, token: token);
        }

        private ChatMessage MaterializeToolResultMessage(
            ToolInvocation command, ToolResultMaterialization result, out ChatMessage modelMessage)
        {
            var artifact = ToolResultResourceService.ExternalizeIfNeeded(_session, command, result,
                AgentJsonProtocol.DefaultMaxToolResultDataTokens, _settings);
            var message = ToolResultPersistence.Create(command.ToolCallId, command.ToolId,
                command.RuntimeStepId, result, _payloads, _session.LastRun?.RunId);
            AddVerifiedSourceEvidence(_session, _authority, _payloads, message, command, result);
            // Admission validates runtime-owned descriptor/revision evidence before
            // archival externalization. Model projection deliberately strips these
            // fields and can never be callable authority.
            // Only capability admission consumes this pre-archival projection.
            // Ordinary resource/tool results go directly to the durable CAS path.
            modelMessage = string.Equals(command.ToolId, CapabilityToolCatalog.ReadToolId, StringComparison.Ordinal)
                ? ToolResultPersistence.Hydrate(message, _payloads) : null;
            if (artifact != null && !string.Equals(artifact.Kind, ChatArtifactKinds.Chart, StringComparison.OrdinalIgnoreCase))
                artifact.SourceMessageId = message.Id;
            return message;
        }

        internal static void AddVerifiedSourceEvidence(ChatSession session, ResourceAuthorityService authority,
            ChatBlobStore payloads, ChatMessage message, ToolInvocation command, ToolResultMaterialization result)
        {
            if (authority == null || payloads == null || result.ResourceEffect == null) return;
            var effect = result.ResourceEffect;
            // The package outcome may be unknown even though earlier targets were verified.
            var verified = effect.Targets != null
                ? effect.Targets.Where(item => item.Status == ResourceTargetStatus.Changed || item.Status == ResourceTargetStatus.Unchanged)
                    .Select(item => item.After)
                : effect.Outcome == ResourceEffectOutcome.VerifiedChanged || effect.Outcome == ResourceEffectOutcome.Restored
                    ? effect.Impacts.Select(item => item.After) : Enumerable.Empty<ResourceRef>();
            foreach (var verifiedReference in verified.Where(item => item?.IsExact == true)
                .GroupBy(item => item.Uri + "\n" + item.Revision, StringComparer.Ordinal).Select(group => group.First()))
            {
                var exact = verifiedReference;
                // HTML member after-states are projected below through the retained
                // workspace snapshot, using the same source identity as core.read.
                if (HtmlWorkspaceIdentity.IsMemberIdentity(exact.Identity)) continue;
                var provider = ResourceUri.Parse(exact.Uri).Provider;
                if (provider == "state")
                {
                    var planSource = new DocumentArtifactStore(authority.Store, authority.Revisions, payloads)
                        .ReadPlanSourceEvidence(session, exact);
                    if (planSource != null) { message.ResourceEvidence.Add(planSource); continue; }
                    var sourceScope = authority.ScopeFor(session, exact, false);
                    var authoredHead = authority.Store.Capture(sourceScope).GetHead(exact.Identity);
                    if (authoredHead?.Knowledge != HeadKnowledge.Known || authoredHead.Revision.Revision != exact.Revision) continue;
                    exact = authority.AuthoredSourceSnapshot(sourceScope, exact);
                    provider = ResourceUri.Parse(exact.Uri).Provider;
                }
                var vba = provider == "vba";
                ChatArtifact artifact = null;
                if (!vba && provider == "chat")
                {
                    string artifactId;
                    if (ChatResourceUri.TryGetArtifactId(session, exact, out artifactId))
                        artifact = (session.Artifacts ?? new List<ChatArtifact>()).SingleOrDefault(item =>
                            item != null && item.Id == artifactId &&
                            (item.Kind == ChatArtifactKinds.Markdown || item.Kind == ChatArtifactKinds.PlanDocument || item.Kind == ChatArtifactKinds.File));
                }
                if (!vba && artifact == null) continue;
                var scope = authority.ScopeFor(session, exact, vba);
                var frozen = authority.Store.Capture(scope);
                var head = frozen.GetHead(exact.Identity);
                if (head?.Knowledge != HeadKnowledge.Known ||
                    head.Revision.Uri != exact.Uri || head.Revision.Revision != exact.Revision) continue;
                var revision = authority.Revisions.GetRevision(scope, exact);
                var file = artifact?.Kind == ChatArtifactKinds.File;
                var view = vba || file ? authority.Revisions.GetView(scope, exact, file ? DocumentArtifactStore.FileTextView : ResourceRepresentations.Source) : null;
                var payload = vba || file ? view?.Payload : revision?.Payload;
                var coverage = vba || file ? view?.Coverage : ResourceCoverage.Whole();
                if (payload == null || coverage?.Kind != ResourceCoverageKinds.Whole) continue;
                var dependencies = (revision?.Dependencies ?? new ResourceDependency[0]).ToList();
                if (artifact != null)
                {
                    var logical = artifact.Kind == ChatArtifactKinds.Markdown
                        ? MarkdownDocumentIdentity.Identity(session, MarkdownDocumentIdentity.LogicalId(artifact.Id))
                        : file ? verifiedReference.Identity : DocumentArtifactStore.PlanIdentity(session, DocumentArtifactStore.PlanIdFromArtifact(artifact));
                    var logicalHead = frozen.GetHead(logical);
                    if (logicalHead?.Knowledge != HeadKnowledge.Known) continue;
                    dependencies.Add(new ResourceDependency(logicalHead.Revision, kind: "current-authored-source"));
                }
                var complete = true;
                var hash = vba || file ? view.ContentSha256 : revision.ContentSha256;
                if (file && payload.ByteLength > 32000)
                {
                    using (var stream = payloads.OpenVerifiedRead(payload.ToBlobReference(), long.MaxValue, CancellationToken.None))
                    using (var reader = new System.IO.StreamReader(stream, new System.Text.UTF8Encoding(false, true), false))
                    {
                        var buffer = new char[32000];
                        var count = reader.ReadBlock(buffer, 0, buffer.Length);
                        complete = reader.Peek() < 0;
                        if (!complete && count > 0 && char.IsHighSurrogate(buffer[count - 1])) count--;
                        if (!complete && count > 0 && buffer[count - 1] == '\r' && reader.Peek() == '\n') count--;
                        var text = new string(buffer, 0, count);
                        payload = PayloadRef.FromBlob(payloads.StoreText(text, "text/plain; charset=utf-8"));
                        if (!complete) coverage = new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: 0, end: count);
                    }
                }
                message.ResourceEvidence.Add(new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"),
                    scope, exact, vba ? ResourceRepresentations.Source : ResourceRepresentations.Text,
                    coverage, complete, frozen.Generation, payload, dependencies,
                    immutable: artifact != null, contentSha256: hash));
            }

            var verifiedHtmlMembers = verified.Where(item => item?.IsExact == true &&
                HtmlWorkspaceIdentity.IsMemberIdentity(item.Identity)).ToArray();
            var publicPatch = ResourceMutationToolCatalog.Owns(command.ToolId) && verifiedHtmlMembers.Length > 0;
            if (!publicPatch && (!HtmlWorkspaceToolCatalog.Owns(command.ToolId) ||
                effect.Outcome != ResourceEffectOutcome.VerifiedChanged && effect.Outcome != ResourceEffectOutcome.Restored)) return;
            var htmlOwner = new RNAssistant.Core.Storage.DocumentArtifactStore(authority.Store, authority.Revisions, payloads);
            var htmlIds = verifiedHtmlMembers.Select(item => ResourceUri.Parse(item.Identity.Uri).Segments[2]).Distinct().ToArray();
            foreach (var logicalId in htmlIds)
            {
                var published = htmlOwner.CurrentSnapshot(session, HtmlWorkspaceIdentity.Identity(session, logicalId));
                if (published == null) continue;
                var current = htmlOwner.Read(ConversationMetadata.From(session), published, false);
                var artifactRef = ChatResourceUri.CreateArtifactRevision(session, current);
                var documentScope = authority.ScopeFor(session, artifactRef, false);
                var frozenDocument = authority.Store.Capture(documentScope);
                var logicalHeadState = frozenDocument.GetHead(HtmlWorkspaceIdentity.Identity(session, logicalId));
                var logicalRevision = logicalHeadState?.Knowledge == HeadKnowledge.Known
                    ? authority.Revisions.GetRevision(documentScope, logicalHeadState.Revision) : null;
                if (logicalRevision?.Dependencies.Count(item => item.Kind == "immutable-snapshot" &&
                    item.Resource.Uri == artifactRef.Uri && item.Resource.Revision == artifactRef.Revision) != 1) continue;
                var retained = authority.Revisions.GetRevision(documentScope, artifactRef);
                var body = retained?.Payload == null ? null : payloads.ReadText(retained.Payload.ToBlobReference());
                var workspace = body == null ? null : JsonConvert.DeserializeObject<HtmlWorkspaceSnapshot>(body);
                if (workspace == null) continue;
                foreach (var file in (workspace.Files ?? new List<HtmlWorkspaceFile>())
                    .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id)))
                {
                    var source = file.Content ?? string.Empty;
                    var payload = PayloadRef.FromBlob(payloads.StoreText(source, "text/plain; charset=utf-8"));
                    var fileHead = frozenDocument.GetHead(HtmlWorkspaceIdentity.MemberIdentity(session, logicalId,
                        ChatHtmlResourceCatalog.FileMemberKey(file.Id)));
                    if (publicPatch && (fileHead?.Knowledge != HeadKnowledge.Known ||
                        !verifiedHtmlMembers.Any(item => item.Uri == fileHead.Revision.Uri && item.Revision == fileHead.Revision.Revision))) continue;
                    message.ResourceEvidence.Add(new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"),
                        documentScope, ChatHtmlResourceCatalog.FileReference(session, current, file.Id),
                        ResourceRepresentations.Source, ResourceCoverage.Whole(), true, frozenDocument.Generation,
                        payload, new[] { new ResourceDependency(fileHead?.Knowledge == HeadKnowledge.Known
                            ? fileHead.Revision : logicalHeadState.Revision,
                            kind: fileHead?.Knowledge == HeadKnowledge.Known ? "current-html-file" : "current-html-workspace") }, immutable: true,
                        contentSha256: TextPatternEngine.Sha256(source)));
                }
            }
        }

        private bool CanPublishToolPack(IReadOnlyList<ToolCatalogEntry> candidateTools, ChatMessage stateMessage)
        {
            try
            {
                var candidate = CompileCurrent(
                    candidateTools,
                    _toolPack.RevisionFor(candidateTools),
                    stateMessage,
                    true,
                    false);
                return PrepareRequest(ToolsForSnapshot(candidate)).EstimateAdmittedTokens(candidate.Messages) <=
                    ModelContextBudget.InputBudgetTokens(_settings);
            }
            catch (PromptBudgetExceededException)
            {
                return false;
            }
        }

        private void EnsureToolPackFits(
            ModelContextSnapshot snapshot,
            bool canCompact)
        {
            var estimated = PrepareRequest(ToolsForSnapshot(snapshot)).EstimateAdmittedTokens(snapshot.Messages);
            var budget = ModelContextBudget.InputBudgetTokens(_settings);
            if (estimated <= budget) return;
            throw new PromptBudgetExceededException(
                "Callable tool pack cannot be published: the complete request plus format-repair and continuation reserves uses ≈" +
                estimated + " tokens at an input limit of " + budget +
                ". Start a new chat, use a larger-context model, or reduce optional schemas.",
                canCompact);
        }



        private async Task<ChatMessage> BuildArtifactMediaMessageAsync(
            string userText,
            ChatSession session,
            AppSettings settings,
            ToolResultMaterialization result,
            Action<string, string, ChatActivity> progress,
            CancellationToken cancellationToken)
        {
            var attachments = (result.ModelAttachments ?? new ChatAttachment[0])
                .Where(attachment => attachment != null)
                .GroupBy(AttachmentModelRoutingService.AttachmentIdentity, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
            if (attachments.Count == 0) return null;
            var routing = AttachmentModelRoutingService.Select(settings, session, attachments);
            if (routing.HasMedia && progress != null) progress("routing", routing.ProgressMessage ?? string.Empty, null);
            var message = ResourceMediaMessages.Create(result, attachments);
            await _attachmentAnalysisService.EnsureAsync(
                userText,
                session,
                message,
                routing,
                progress,
                cancellationToken).ConfigureAwait(false);
            message.Attachments = (routing.PrimaryAttachments ?? new ChatAttachment[0]).ToList();
            return message;
        }

        private static IReadOnlyList<ChatMessage> ReleaseHydratedArtifactMedia(IEnumerable<ChatMessage> messages)
        { return ResourceMediaMessages.Release(messages); }

    }
}
