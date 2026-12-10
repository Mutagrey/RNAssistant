using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace RNAssistant.Core.Models
{
    public static class ChatModes
    {
        public const string Chat = "chat";
        public const string Agent = "agent";
        public const string Plan = "plan";

        public static string Normalize(string value)
        {
            value = (value ?? string.Empty).Trim().ToLowerInvariant();
            return value == Chat || value == Plan ? value : Agent;
        }

        public static string Require(string value)
        {
            value = (value ?? string.Empty).Trim().ToLowerInvariant();
            if (value != Chat && value != Plan && value != Agent)
                throw new System.ArgumentException("Mode must be chat, plan or agent.");
            return value;
        }
    }

    public static class ChatStorageWarningLevels
    {
        public const string None = "none";
        public const string Warning = "warning";
        public const string Critical = "critical";
    }

    public static class ChatStorageUsagePolicy
    {
        public const long WarningJsonlByteLength = 64L * 1024 * 1024;
        public const long CriticalJsonlByteLength = 256L * 1024 * 1024;
        public const long WarningStoredFootprintByteLength = 256L * 1024 * 1024;
        public const long CriticalStoredFootprintByteLength = 1024L * 1024 * 1024;
        public const long WarningCasLogicalByteLength = 512L * 1024 * 1024;
        public const long CriticalCasLogicalByteLength = 2L * 1024 * 1024 * 1024;

        public static string GetWarningLevel(
            long jsonlByteLength,
            long casLogicalByteLength,
            long casStoredByteLength,
            int missingCasBlobCount,
            int casReferenceIssueCount)
        {
            var storedFootprint = SaturatingAdd(jsonlByteLength, casStoredByteLength);
            if (missingCasBlobCount > 0 || casReferenceIssueCount > 0 ||
                jsonlByteLength >= CriticalJsonlByteLength ||
                storedFootprint >= CriticalStoredFootprintByteLength ||
                casLogicalByteLength >= CriticalCasLogicalByteLength)
            {
                return ChatStorageWarningLevels.Critical;
            }
            if (jsonlByteLength >= WarningJsonlByteLength ||
                storedFootprint >= WarningStoredFootprintByteLength ||
                casLogicalByteLength >= WarningCasLogicalByteLength)
            {
                return ChatStorageWarningLevels.Warning;
            }
            return ChatStorageWarningLevels.None;
        }

        private static long SaturatingAdd(long first, long second)
        {
            first = first < 0 ? 0 : first;
            second = second < 0 ? 0 : second;
            return first > long.MaxValue - second ? long.MaxValue : first + second;
        }
    }

    // Correlates one accepted runtime call with its position in an immutable raw
    // model attempt. A kernel step alone is insufficient when protocol repair ran.
    public sealed class AcceptedToolCallOrigin
    {
        public string StepId { get; private set; }
        public string ModelAttemptId { get; private set; }
        public int CallIndex { get; private set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? CallCount { get; private set; }

        public AcceptedToolCallOrigin(string stepId, string modelAttemptId, int? callIndex)
            : this(stepId, modelAttemptId, callIndex, 1) { }

        [JsonConstructor]
        public AcceptedToolCallOrigin(string stepId, string modelAttemptId, int? callIndex, int? callCount)
        {
            if (string.IsNullOrWhiteSpace(stepId) || string.IsNullOrWhiteSpace(modelAttemptId) ||
                !callIndex.HasValue || callIndex.Value < 0)
                throw new ArgumentException("Complete accepted call origin is required.");
            StepId = stepId;
            ModelAttemptId = modelAttemptId;
            CallIndex = callIndex.Value;
            // Old streams did not record batch size. Keep that absence readable;
            // current history admission rejects it instead of guessing a size.
            CallCount = callCount;
            if (CallCount.HasValue && (CallCount <= CallIndex || CallCount > RNAssistant.Core.ModelProtocol.ConversationResponseSchemaBuilder.MaximumToolCalls))
                throw new ArgumentException("Call index exceeds its accepted batch.");
        }
    }

    public sealed class ChatMessage
    {
        // Context owns mutable presentation records; bodies and typed immutable
        // evidence remain shared values. Wire batching provenance is request-local.
        internal ChatMessage CopyForContext()
        {
            var copy = (ChatMessage)MemberwiseClone();
            copy.ProjectedSourceMessageIds = null;
            copy.ProjectedEvidenceReferences = null;
            copy.ProjectedResourceOrigins = null;
            copy.AgentCommunication = AgentCommunication?.CopyForContext();
            copy.RunViewState = RunViewState?.CopyForContext();
            copy.ResourceModelReferences = ResourceModelReferences?.ToList();
            copy.ToolCalls = ToolCalls?.Select(call => call == null ? null : new RNAssistant.Core.Llm.LlmToolCall {
                Id = call.Id, Type = call.Type, Name = call.Name, ArgumentsJson = call.ArgumentsJson }).ToList();
            copy.Attachments = Attachments?.Select(item => item?.CopyForContext()).ToList();
            copy.AttachmentAnalysis = AttachmentAnalysis?.CopyForContext();
            copy.ResourceRefs = ResourceRefs?.ToList();
            copy.ResourceEvidence = ResourceEvidence?.ToList();
            copy.ContextClaims = ContextClaims?.Select(item => item?.CopyForContext()).ToList();
            copy.ResourceEffect = ResourceEffect?.CopyForContext();
            copy.CompletedOperation = CompletedOperation?.CopyForContext();
            copy.Activity = Activity?.CopyForContext();
            return copy;
        }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public AgentCommunicationContext AgentCommunication { get; set; }
        // Request-local provenance for grouped JSON exchanges; never durable state.
        [JsonIgnore]
        public List<string> ProjectedSourceMessageIds { get; set; }
        [JsonIgnore]
        public List<string> ProjectedEvidenceReferences { get; set; }
        [JsonIgnore]
        internal IReadOnlyList<RNAssistant.Core.ModelProtocol.ModelResourceOrigin> ProjectedResourceOrigins { get; set; }
        public string Id { get; set; }
        public string Role { get; set; }
        public string Content { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public LegacyChatHistoryProvenance LegacyHistory { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ExcludeFromModelContext { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ProtocolMessage { get; set; }
        // Visible runtime summary, never an accepted model response or prompt fact.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool RuntimeProjection { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int ResponseProtocolVersion { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string ResponseReason { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string ResponseModelAttemptId { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int ToolResultProtocolVersion { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string ResponseStatus { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RunViewState RunViewState { get; set; }
        public string ToolCallId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.ModelProtocol.ModelReference ToolCallReference { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.ModelProtocol.ModelReference EvidenceReference { get; set; }
        public List<RNAssistant.Core.ModelProtocol.ModelResourceReference> ResourceModelReferences { get; set; } =
            new List<RNAssistant.Core.ModelProtocol.ModelResourceReference>();
        // Runtime origin of a terminal result; not model-facing or an argument.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string ResultStepId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public AcceptedToolCallOrigin AcceptedCallOrigin { get; set; }
        public string ToolName { get; set; }
        public string ToolResultRole { get; set; }
        public List<RNAssistant.Core.Llm.LlmToolCall> ToolCalls { get; set; }
        public List<ChatAttachment> Attachments { get; set; }
        public AttachmentAnalysisContext AttachmentAnalysis { get; set; }
        public List<ResourceRef> ResourceRefs { get; set; }
        public List<ResourceEvidence> ResourceEvidence { get; set; } = new List<ResourceEvidence>();
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool SyntheticResourceObservation { get; set; }

        // Set only by the frozen request builder. Quoted user JSON cannot replace feedback.
        [JsonIgnore]
        internal bool IsFinishCorrection { get; set; }
        [JsonIgnore]
        internal string ObservationCallId { get; set; }

        public List<StructuredContextClaim> ContextClaims { get; set; } = new List<StructuredContextClaim>();
        public PayloadRef ArgumentPayload { get; set; }
        public PayloadRef AcceptedCallPayload { get; set; }
        // Exact accepted response text retained in the lightweight call header,
        // so folding archived arguments does not also discard the explanation.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string AcceptedCallNarration { get; set; }
        public PayloadRef ResultPayload { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RetainedToolResultBody ResultBody { get; set; }
        public ResourceEffect ResourceEffect { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.Tools.ToolExecutionProgress ExecutionProgress { get; set; }
        // Derived request projection only. Durable terminal events remain authoritative.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public CompletedToolOperation CompletedOperation { get; set; }
        public string AuthorityCommitId { get; set; }
        public ResourceRef HtmlWorkspaceCheckpoint { get; set; }
        public ChatActivity Activity { get; set; }
        public int? PromptTokens { get; set; }
        public int? CompletionTokens { get; set; }
        public int? TotalTokens { get; set; }
        public string UsageJson { get; set; }
        public string ReasoningContent { get; set; }
        public int? ReasoningTokens { get; set; }
        public bool ReasoningTruncated { get; set; }
        public string RunId { get; set; }
        public int? Sequence { get; set; }
        public DateTime CreatedUtc { get; set; }

        public ChatMessage()
        {
            Id = Guid.NewGuid().ToString("N");
            CreatedUtc = DateTime.UtcNow;
            Attachments = new List<ChatAttachment>();
            ToolCalls = new List<RNAssistant.Core.Llm.LlmToolCall>();
            ResourceRefs = new List<ResourceRef>();
        }
    }

    public sealed class AttachmentAnalysisContext
    {
        internal AttachmentAnalysisContext CopyForContext()
        {
            var copy = (AttachmentAnalysisContext)MemberwiseClone();
            copy.Models = Models?.ToList(); copy.AttachmentIds = AttachmentIds?.ToList();
            return copy;
        }

        public const int CurrentPromptVersion = 1;

        public int PromptVersion { get; set; }
        public string SourceFingerprint { get; set; }
        public string Content { get; set; }
        public List<string> Models { get; set; }
        public List<string> AttachmentIds { get; set; }
        public DateTime CreatedUtc { get; set; }

        public AttachmentAnalysisContext()
        {
            PromptVersion = CurrentPromptVersion;
            Models = new List<string>();
            AttachmentIds = new List<string>();
            CreatedUtc = DateTime.UtcNow;
        }
    }

    public sealed class ChatAttachment
    {
        internal ChatAttachment CopyForContext()
        {
            var copy = (ChatAttachment)MemberwiseClone();
            copy.PageTextLengths = PageTextLengths?.ToList();
            copy.VisualSelectionPage = VisualSelectionPage?.Copy();
            return copy;
        }

        public string Id { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string DraftChatId { get; set; }
        public string FileName { get; set; }
        public string ContentType { get; set; }
        public long Size { get; set; }
        public string Kind { get; set; }
        public string RelativePath { get; set; }
        public string ContentSha256 { get; set; }
        public long? ContentByteLength { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ExactBrowserImage { get; set; }
        public string ExtractedText { get; set; }
        public string ExtractedTextPath { get; set; }
        public string ExtractedTextSha256 { get; set; }
        public long? ExtractedTextByteLength { get; set; }
        public int ExtractedCharCount { get; set; }
        public bool TextTruncated { get; set; }
        public int PageCount { get; set; }
        public List<int> PageTextLengths { get; set; }
        public string ExtractionWarning { get; set; }
        // Host-verified source of a visual selection. The bounded DOM evidence is
        // kept in the attachment CAS body, not duplicated in chat metadata.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ResourceRef VisualSelectionSource { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public HtmlVisualSourcePage VisualSelectionPage { get; set; }
        public string Status { get; set; }
        public string Error { get; set; }
        public DateTime CreatedUtc { get; set; }

        public ChatAttachment()
        {
            Id = Guid.NewGuid().ToString("N");
            CreatedUtc = DateTime.UtcNow;
            Status = "ready";
            PageTextLengths = new List<int>();
        }
    }

    // Historical read activities retain this field for replay.
    public sealed class ResourceReadSummary
    {
        internal ResourceReadSummary CopyForContext() { return (ResourceReadSummary)MemberwiseClone(); }
        public string Representation { get; set; }
        public int? ReturnedCharacters { get; set; }
        public int? ReturnedRows { get; set; }
        public bool Complete { get; set; }
        public bool HydratedForNextModelStep { get; set; }
    }

    // Bounded presentation only. Coverage and next-step preparation are not
    // execution-effect evidence or proof that a body reached the model.
    public sealed class ToolResultSummary
    {
        internal ToolResultSummary CopyForContext() { return (ToolResultSummary)MemberwiseClone(); }
        public string Kind { get; set; }
        public string Representation { get; set; }
        public int? ReturnedItems { get; set; }
        public int? TotalItems { get; set; }
        public int? ReturnedCharacters { get; set; }
        public int? ReturnedRows { get; set; }
        public bool Complete { get; set; }
        public bool Partial { get; set; }
        public bool HydratedForNextModelStep { get; set; }
    }

    public sealed class ChatActivity
    {
        internal ChatActivity CopyForContext(int depth = 0)
        {
            if (depth > 64) throw new InvalidOperationException("Context activity nesting exceeds the supported depth.");
            var copy = (ChatActivity)MemberwiseClone();
            copy.ResultSummary = ResultSummary?.CopyForContext();
            copy.ReadSummary = ReadSummary?.CopyForContext();
            copy.Children = Children?.Select(item => item?.CopyForContext(depth + 1)).ToList();
            return copy;
        }

        public string RunId { get; set; }
        public int? Sequence { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string ModelAttemptId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public RNAssistant.Core.ModelProtocol.ConversationModelProgress ModelProgress { get; set; }
        public string StepId { get; set; }
        public string StepMessage { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string StepReason { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string StepDecision { get; set; }
        public string Kind { get; set; }
        public string Title { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.Tools.ToolDisplayMetadata Display { get; set; }
        public string Subtitle { get; set; }
        public string Status { get; set; }
        public string ExecutionStatus { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.Tools.ToolExecutionEvidence ExecutionEvidence { get; set; }
        public string ErrorCode { get; set; }
        public bool? Retryable { get; set; }
        public string PendingId { get; set; }
        public string ConfirmationCatalogSha256 { get; set; }
        public string ToolId { get; set; }
        public string ToolCallId { get; set; }
        public string ArgumentsJson { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public PayloadRef ArgumentsPayload { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public PayloadRef ResultPayload { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string RuntimeGuardJson { get; set; }
        public string ResultMessage { get; set; }
        public string DataJson { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ToolResultSummary ResultSummary { get; set; }
        // Historical read activities may carry this field without ResultSummary.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ResourceReadSummary ReadSummary { get; set; }
        public List<ChatActivity> Children { get; set; }

        public ChatActivity()
        {
            Children = new List<ChatActivity>();
        }
    }

    public sealed class ChatSession
    {
        // Transient commit state, never a history window or a load/save snapshot.
        // Canonical messages are supplied by storage, not by the runtime caller.
        internal ChatSession CopyForRunCommit()
        {
            var copy = (ChatSession)MemberwiseClone();
            copy.Messages = new List<ChatMessage>();
            copy.Artifacts = Artifacts?.ToList();
            copy.ArtifactLinks = ArtifactLinks?.ToList();
            copy.PreviousDocumentKeys = PreviousDocumentKeys?.ToList();
            copy.ResourceCopies = ResourceCopies?.ToList();
            copy.ContextCheckpoints = (ContextCheckpoints ?? new List<ContextCheckpoint>())
                .Where(item => item.Id == ActiveContextCheckpointId).ToList();
            copy.ResourceReferenceIndex = new List<RNAssistant.Core.ModelProtocol.ModelResourceReference>();
            // The active view is rebuilt from exact artifact refs after commit.
            copy.HtmlWorkspace = new HtmlWorkspace();
            return copy;
        }

        public const int CurrentFormatVersion = 8;
        public static bool IsReadableFormat(int? version) { return version == 6 || version == 7 || version == CurrentFormatVersion; }

        [JsonProperty(Required = Required.Always)]
        public int FormatVersion { get; set; }
        public long Revision { get; set; }
        // Replay-derived high water; removals/compaction never lower it.
        public long ToolCallReferenceSequence { get; set; }
        public long EvidenceReferenceSequence { get; set; }
        // Missing revision in an existing stream is legacy, never implicitly upgraded.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Populate)]
        public int ReferenceContractVersion { get; set; } = RNAssistant.Core.ModelProtocol.ConversationResponse.ReferenceContractVersion;
        [JsonIgnore]
        public bool UsesCurrentProtocol { get { return FormatVersion == CurrentFormatVersion &&
            ReferenceContractVersion == RNAssistant.Core.ModelProtocol.ConversationResponse.ReferenceContractVersion; } }
        // Derived from message and saved-request bindings in the same event stream.
        public List<RNAssistant.Core.ModelProtocol.ModelResourceReference> ResourceReferenceIndex { get; set; } =
            new List<RNAssistant.Core.ModelProtocol.ModelResourceReference>();
        [JsonIgnore]
        internal string StorageHeadHash { get; set; }
        // Physical append/recovery cursor; a shared journal segment end is not
        // per-chat usage. User-facing sizes belong to the Store header projection.
        [JsonIgnore]
        internal long StorageByteLength { get; set; }
        [JsonIgnore]
        internal long StorageLastWriteUtcTicks { get; set; }
        [JsonIgnore]
        internal long StorageTailByteOffset { get; set; }
        public string Id { get; set; }
        public string ParentSessionId { get; set; }
        public long? ParentSessionRevision { get; set; }
        public string ForkedThroughMessageId { get; set; }
        public List<ResourceCopyLink> ResourceCopies { get; set; } = new List<ResourceCopyLink>();
        public string Host { get; set; }
        // New workspace conversations have no Office document authority.
        public string WorkspaceId { get; set; }
        public string DocumentKey { get; set; }
        public string DocumentAuthorityId { get; set; }
        public ContextReceipt LastContextReceipt { get; set; }
        public List<string> PreviousDocumentKeys { get; set; }
        public string DocumentTitle { get; set; }
        public string DocumentPath { get; set; }
        public string Title { get; set; }
        public bool TitleAssignedByAgent { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public AgentThreadCreation AgentCreation { get; set; }
        public string Model { get; set; }
        public string Mode { get; set; }
        public RNAssistant.Core.Services.MutationPolicy MutationPolicy { get; set; }
        public bool ReasoningEnabled { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public DocumentContext Context { get; set; }
        public ChatRunRecord LastRun { get; set; }
        public HtmlWorkspace HtmlWorkspace { get; set; }
        [JsonIgnore]
        public HtmlWorkspaceRecoveryState HtmlWorkspaceRecovery { get; set; }
        public List<ChatMessage> Messages { get; set; }
        public List<ContextCheckpoint> ContextCheckpoints { get; set; }
        public string ActiveContextCheckpointId { get; set; }
        public List<ChatArtifact> Artifacts { get; set; }
        public List<ChatArtifactLink> ArtifactLinks { get; set; }
        public string ActiveHtmlArtifactId { get; set; }
        [JsonIgnore]
        public string PreparedHtmlWorkspaceId { get; set; }
        public string ActiveTaskListArtifactId { get; set; }
        public string ActivePlanDocumentArtifactId { get; set; }

        public ChatSession()
        {
            FormatVersion = CurrentFormatVersion;
            Id = Guid.NewGuid().ToString("N");
            CreatedUtc = DateTime.UtcNow;
            UpdatedUtc = DateTime.UtcNow;
            Context = new DocumentContext();
            HtmlWorkspace = new HtmlWorkspace();
            HtmlWorkspaceRecovery = new HtmlWorkspaceRecoveryState();
            Messages = new List<ChatMessage>();
            ContextCheckpoints = new List<ContextCheckpoint>();
            Artifacts = new List<ChatArtifact>();
            ArtifactLinks = new List<ChatArtifactLink>();
            PreviousDocumentKeys = new List<string>();
            Mode = ChatModes.Agent;
        }
    }

    public sealed class ContextCheckpointMetadata
    {
        [JsonProperty("throughMessageId")] public string ThroughMessageId { get; set; }
        [JsonProperty("sourceMessageCount")] public int SourceMessageCount { get; set; }
        [JsonProperty("sourceTokens")] public int SourceTokens { get; set; }
        [JsonProperty("summaryTokens")] public int SummaryTokens { get; set; }
    }

    public sealed class ContextCheckpoint
    {
        public const string CurrentPromptVersion = "context-claims-v5";
        public ResourceRef SharedResource { get; set; }
        public string SharedPublicationIssue { get; set; }

        public string Id { get; set; }
        public string ThroughMessageId { get; set; }
        public string SummaryJson { get; set; }
        public string SummaryMarkdown { get; set; }
        public List<StructuredContextClaim> Claims { get; set; } = new List<StructuredContextClaim>();
        public string Model { get; set; }
        public string PromptVersion { get; set; }
        public int SourceMessageCount { get; set; }
        public int SourceTokens { get; set; }
        public int SummaryTokens { get; set; }
        public DateTime CreatedUtc { get; set; }

        public ContextCheckpoint()
        {
            Id = Guid.NewGuid().ToString("N");
            PromptVersion = CurrentPromptVersion;
            CreatedUtc = DateTime.UtcNow;
        }
    }

    public sealed class ChatRunRecord
    {
        public List<SelectedSkill> SelectedSkills { get; set; } = new List<SelectedSkill>();
        public string RunId { get; set; }
        public string TurnId { get; set; }
        public string RuntimeId { get; set; }
        public int ResponseProtocolVersion { get; set; }
        public string Status { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.Persistence.AgentRunState KernelState { get; set; }
        public string Phase { get; set; }
        public string CurrentAction { get; set; }
        public string DocumentRuntimeKey { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public WorkspaceOfficeRunTarget OfficeTarget { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string ProvisionalTitle { get; set; }
        public int IterationsUsed { get; set; }
        public int ToolStepsUsed { get; set; }
        public DateTime StartedUtc { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ModelRunMetadata ModelConfiguration { get; set; }
        public RNAssistant.Core.Services.ConversationRunPolicy ConversationPolicy { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public WorkspaceRunAcceptance WorkspaceAcceptance { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string InterruptedToolId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string InterruptedFilePath { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string InterruptedTargetPath { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool InterruptedEffectPossible { get; set; }
    }

    // An Office target borrowed by one workspace run. Workspace identity and chat
    // storage remain independent; a later turn may select another live document.
    public sealed class WorkspaceOfficeRunTarget
    {
        public string Host { get; set; }
        public string DocumentKey { get; set; }
        public string RuntimeDocumentKey { get; set; }
        public string DocumentAuthorityId { get; set; }
        public string DocumentTitle { get; set; }
    }

    // Snapshot of the selected provider profile for a single run. The model's
    // answer and session-level model selection are not evidence of these values.
    public sealed class ModelRunMetadata
    {
        public string Model { get; set; }
        public string Digest { get; set; }
        public string EndpointSha256 { get; set; }
        public int ContextWindowTokens { get; set; }
        public string AgentResponseMode { get; set; }
        public string SystemPromptRole { get; set; }
        public string ToolResultRole { get; set; }
        public string ReasoningRequestMode { get; set; }
        public bool ReasoningEnabled { get; set; }
    }

    public sealed class ChatSessionHeader
    {
        public string Id { get; set; }
        public long Revision { get; set; }
        public string Host { get; set; }
        public string WorkspaceId { get; set; }
        public string DocumentKey { get; set; }
        public string DocumentTitle { get; set; }
        public string DocumentPath { get; set; }
        public string DocumentAuthorityId { get; set; }
        public string CreatorChatId { get; set; }
        public string Title { get; set; }
        public string Model { get; set; }
        public string Mode { get; set; }
        public bool ReasoningEnabled { get; set; }
        public bool HasHtmlWorkspace { get; set; }
        public int HtmlFileCount { get; set; }
        public int HtmlDataSourceCount { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public DateTime LastActivityUtc { get; set; }
        public int MessageCount { get; set; }
        public string RunId { get; set; }
        public string RunRuntimeId { get; set; }
        public string RunStatus { get; set; }
        public string RunPhase { get; set; }
        public DateTime? RunStartedUtc { get; set; }
        public RunViewState RunViewState { get; set; }
        public long JsonlByteLength { get; set; }
        public int CasBlobCount { get; set; }
        public long CasLogicalByteLength { get; set; }
        public long CasStoredByteLength { get; set; }
        public int CasMissingBlobCount { get; set; }
        public int CasReferenceIssueCount { get; set; }
        public string StorageWarningLevel { get; set; }
    }

    public sealed class ChatSessionSummary
    {
        public string Id { get; set; }
        public long Revision { get; set; }
        public string Host { get; set; }
        public string WorkspaceId { get; set; }
        public string DocumentKey { get; set; }
        public string DocumentTitle { get; set; }
        public string DocumentPath { get; set; }
        public string DocumentAuthorityId { get; set; }
        public string CreatorChatId { get; set; }
        public string Title { get; set; }
        public string Model { get; set; }
        public string Mode { get; set; }
        public bool ReasoningEnabled { get; set; }
        public bool HasHtmlWorkspace { get; set; }
        public int HtmlFileCount { get; set; }
        public int HtmlDataSourceCount { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public DateTime LastActivityUtc { get; set; }
        public int MessageCount { get; set; }
        public bool IsCurrentDocument { get; set; }
        public RunViewState RunViewState { get; set; }
        public long JsonlByteLength { get; set; }
        public int CasBlobCount { get; set; }
        public long CasLogicalByteLength { get; set; }
        public long CasStoredByteLength { get; set; }
        public int CasMissingBlobCount { get; set; }
        public int CasReferenceIssueCount { get; set; }
        public string StorageWarningLevel { get; set; }
    }

    public sealed class HtmlWorkspace
    {
        public string ActiveFileId { get; set; }
        public List<HtmlWorkspaceFile> Files { get; set; }
        public List<HtmlWorkspaceDataSource> DataSources { get; set; }
        public List<HtmlWorkspaceSnapshot> History { get; set; }
        public List<HtmlWorkspaceRedoBranch> RedoBranches { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public HtmlWorkspace()
        {
            Files = new List<HtmlWorkspaceFile>();
            DataSources = new List<HtmlWorkspaceDataSource>();
            History = new List<HtmlWorkspaceSnapshot>();
            RedoBranches = new List<HtmlWorkspaceRedoBranch>();
            UpdatedUtc = DateTime.UtcNow;
        }
    }

    public sealed class HtmlWorkspaceRedoBranch
    {
        public string Id { get; set; }
        public string ParentArtifactId { get; set; }
        public string Label { get; set; }
        public int Revision { get; set; }
        public int? FileCount { get; set; }
        public int? DataSourceCount { get; set; }
        public DateTime CreatedUtc { get; set; }
    }

    public static class HtmlWorkspaceRecoveryStatuses
    {
        public const string Empty = "empty";
        public const string Healthy = "healthy";
        public const string Degraded = "degraded";
    }

    public static class HtmlWorkspaceRecoveryIssues
    {
        public const string ActiveArtifactMissing = "active_artifact_missing";
        public const string ActiveBodyUnavailable = "active_body_unavailable";
        public const string ActiveBodyInvalid = "active_body_invalid";
        public const string ParentArtifactMissing = "parent_artifact_missing";
        public const string LineageCycle = "lineage_cycle";
    }

    public sealed class HtmlWorkspaceRecoveryState
    {
        public string Status { get; set; }
        public string Issue { get; set; }
        public string Message { get; set; }
        public string ActiveArtifactId { get; set; }
        public string ProblemArtifactId { get; set; }
        public bool CanMutate { get; set; }
        public List<HtmlWorkspaceRecoveryCandidate> Candidates { get; set; }

        public HtmlWorkspaceRecoveryState()
        {
            Status = HtmlWorkspaceRecoveryStatuses.Empty;
            CanMutate = true;
            Candidates = new List<HtmlWorkspaceRecoveryCandidate>();
        }
    }

    public sealed class HtmlWorkspaceRecoveryCandidate
    {
        public string Id { get; set; }
        public string ParentArtifactId { get; set; }
        public string Label { get; set; }
        public int Revision { get; set; }
        public int? FileCount { get; set; }
        public int? DataSourceCount { get; set; }
        public DateTime CreatedUtc { get; set; }
    }

    public sealed class HtmlWorkspaceSnapshot
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string ActiveFileId { get; set; }
        public List<HtmlWorkspaceFile> Files { get; set; }
        public List<HtmlWorkspaceDataSource> DataSources { get; set; }
        public DateTime CreatedUtc { get; set; }

        public HtmlWorkspaceSnapshot()
        {
            Id = Guid.NewGuid().ToString("N");
            Files = new List<HtmlWorkspaceFile>();
            DataSources = new List<HtmlWorkspaceDataSource>();
            CreatedUtc = DateTime.UtcNow;
        }
    }

    public sealed class HtmlWorkspaceFile
    {
        public string Id { get; set; }
        public string Path { get; set; }
        public string Kind { get; set; }
        public string Content { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public HtmlWorkspaceFile()
        {
            CreatedUtc = DateTime.UtcNow;
            UpdatedUtc = CreatedUtc;
        }
    }

    public sealed class HtmlWorkspaceDataSource
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public HtmlWorkspaceDataBinding Binding { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public HtmlWorkspaceDataSource()
        {
            CreatedUtc = DateTime.UtcNow;
            UpdatedUtc = CreatedUtc;
        }
    }

    // Configuration only. Bodies and freshness are owned by canonical resources.
    public sealed class HtmlWorkspaceDataBinding
    {
        public ResourceRef Resource { get; set; }
        public string Policy { get; set; } = "exact";
        public string View { get; set; } = "text";
        public string ViewPath { get; set; }
        public ResourceRef Schema { get; set; }
        public ResourceRef Mapping { get; set; }
    }
}
