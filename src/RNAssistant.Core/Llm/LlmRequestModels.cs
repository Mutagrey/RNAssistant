using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.ModelProtocol;

namespace RNAssistant.Core.Llm
{
    public enum LlmFailureKind
    {
        Http,
        ResponseFormatUnsupported,
        RateLimited,
        TransientServer,
        Network,
        Timeout,
        InvalidResponse,
        RequestTooLarge,
        ResponseTooLarge
    }

    public sealed class LlmRequestException : InvalidOperationException
    {
        public LlmRequestException(LlmFailureKind kind, string message, Exception innerException = null, int? statusCode = null)
            : base(message, innerException)
        {
            Kind = kind;
            StatusCode = statusCode;
        }

        public LlmFailureKind Kind { get; private set; }
        public int? StatusCode { get; private set; }
    }

    public delegate Task<LlmCompletionResult> LlmCompletionDelegate(
        AppSettings settings,
        IEnumerable<ChatMessage> messages,
        LlmRequestOptions requestOptions,
        Action<LlmStreamUpdate> streamProgress,
        CancellationToken cancellationToken);

    public delegate string LlmAttachmentTextReader(ChatAttachment attachment, int maxChars);

    public delegate IReadOnlyList<ModelImagePart> LlmModelImageProvider(
        AppSettings settings,
        ChatAttachment attachment,
        int maxImages,
        CancellationToken cancellationToken);

    public static class LlmResponseFormats
    {
        public const string Text = "text";
        public const string JsonObject = "json_object";
        public const string JsonSchema = "json_schema";
    }

    // Explicit per-request diagnostic variants. Default production projection is unchanged.
    public enum NativeToolCallContentMode { Preserve, Null, Empty, Omitted }

    public sealed class LlmFunctionDefinition
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string ParametersJson { get; set; }

        internal JObject ToWire()
        {
            var parameters = ToolResultWire.ParseData(ParametersJson) as JObject;
            if (string.IsNullOrWhiteSpace(Name) || parameters == null)
                throw new ArgumentException("A function name and object parameter schema are required.");
            return new JObject { ["type"] = "function", ["function"] = new JObject {
                ["name"] = Name, ["description"] = Description ?? string.Empty, ["parameters"] = parameters } };
        }
    }

    public sealed class LlmRequestOptions
    {
        public NativeToolCallContentMode NativeToolCallContent { get; set; }
        public IReadOnlyList<LlmFunctionDefinition> NativeTools { get; set; }
        public bool RequireNativeToolCall { get; set; }
        public bool InspectNativeToolCalls { get; set; }
        // Explicit diagnostic runner only; ordinary UI streaming has no durable SSE trace.
        public bool CaptureStreamBody { get; set; }
        public string ResponseFormat { get; set; }
        public string ResponseSchemaName { get; set; }
        public string ResponseSchemaJson { get; set; }
        public LlmRunCache RunCache { get; set; }
        public bool? ReasoningEnabled { get; set; }
        public Action<LlmRequestDiagnosticUpdate> DiagnosticProgress { get; set; }
        [JsonIgnore]
        public LlmContextPreparationTiming ContextPreparation { get; set; }
        [JsonIgnore]
        public ChatSession TraceSession { get; set; }
        [JsonIgnore]
        public string TracePurpose { get; set; }
        [JsonIgnore]
        public Action<LlmTraceRecord> TraceSink { get; set; }
        [JsonIgnore]
        public bool TraceSinkConfigured { get; set; }
        [JsonIgnore]
        public string TraceStepId { get; set; }
        internal int StepAttempt { get; set; }
        [JsonIgnore]
        public string TraceModelAttemptId { get; set; }
        [JsonIgnore]
        public ModelRequestCause TraceRequestCause { get; set; }
        [JsonIgnore]
        public string TraceRequestId { get; set; }
        [JsonIgnore]
        public ContextReceipt TraceContextReceipt { get; set; }
        // One request attempt only: a wire projection may change a compiled message
        // while preserving its source ID. Positions match visible provider messages.
        [JsonIgnore]
        internal bool[] TraceMessageContentChanged { get; set; }

        public LlmRequestOptions()
        {
            ResponseFormat = LlmResponseFormats.Text;
        }
    }

    public sealed class LlmTraceRecord
    {
        private string _payloadJson;

        // Hash/length describe captured wire, not a CAS reference or reconstruction promise.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string WireSha256 { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public long? WireBytes { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string DiagnosticCaptureId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public DateTime? DiagnosticExpiresUtc { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool ProtectedDiagnosticCapture { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ModelDiagnosticCaptureStatus? DiagnosticCapture { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ModelPayloadRepresentation? PayloadRepresentation { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public ModelRequestManifest Manifest { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public long? DiagnosticDropped { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public long? DiagnosticEvicted { get; set; }

        internal LlmTraceRecord CopyMetadata()
        {
            var copy = (LlmTraceRecord)MemberwiseClone();
            copy._payloadJson = null; copy.PayloadUtf8Bytes = null; copy.PayloadContentType = null;
            return copy;
        }

        public string Stage { get; set; }
        public string SessionId { get; set; }
        public string RunId { get; set; }
        public string TurnId { get; set; }
        public string StepId { get; set; }
        public string ModelAttemptId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ModelRequestCause RequestCause { get; set; }
        public string ContextSnapshotId { get; set; }
        public string DocumentRuntimeId { get; set; }
        public List<ContextMessagePresentation> ContextMessages { get; set; }
        // Assigned by ChatStore from the same resource registry as message observations.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<ModelProtocol.ModelResourceReference> ResourceModelReferences { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public LlmRequestComposition RequestComposition { get; set; }
        public bool? Streaming { get; set; }
        public string Type { get; set; }
        public string RequestId { get; set; }
        public string ResponseStatus { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool NormalizedNativeCalls { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool NormalizedReadPreamble { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ModelResourceOrigin[] RemovedRedundantCitations { get; set; }
        public string[] ToolCallIds { get; set; }
        public string Purpose { get; set; }
        public string Endpoint { get; set; }
        public string Model { get; set; }
        public string ResponseFormat { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public LlmRequestSettingsSnapshot Settings { get; set; }
        public int MessageCount { get; set; }
        public int? Attempt { get; set; }
        public int? EstimatedPromptTokens { get; set; }
        public int? PromptTokens { get; set; }
        public int? CompletionTokens { get; set; }
        public int? TotalTokens { get; set; }
        public int? ReasoningTokens { get; set; }
        public string UsageJson { get; set; }
        public int? StatusCode { get; set; }
        public string FailureKind { get; set; }
        public string Error { get; set; }
        public int? ChunkIndex { get; set; }
        public int? ChunkCount { get; set; }
        public bool? Completed { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? CaptureTruncated { get; set; }
        public string ChunkEncoding { get; set; }
        [JsonIgnore]
        public string PayloadJson
        {
            get
            {
                if (_payloadJson == null && PayloadUtf8Bytes != null)
                {
                    _payloadJson = Encoding.UTF8.GetString(PayloadUtf8Bytes);
                }
                return _payloadJson;
            }
            set { _payloadJson = value; }
        }
        [JsonIgnore]
        public byte[] PayloadUtf8Bytes { get; set; }
        [JsonIgnore]
        public string PayloadContentType { get; set; }

        [JsonIgnore]
        internal bool PayloadTextMaterialized
        {
            get { return _payloadJson != null; }
        }
    }

    [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum ModelDiagnosticCaptureStatus { Disabled, Retained, SizeLimit, CaptureFailed, Unavailable }
    [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum ModelPayloadRepresentation { RequestJson, ResponseJson, NormalizedStreamJson }

    public sealed class ModelRequestManifest
    {
        public int Version { get; set; } = 1;
        public string CompilerBuild { get; set; }
        // Indices refer to the final provider messages, including runtime guidance.
        public Dictionary<int, string> InstructionSha256 { get; set; } = new Dictionary<int, string>();
        public LlmContextPreparationTiming ContextPreparation { get; set; }
        public string ToolGeneration { get; set; }
        public string SkillGeneration { get; set; }
        public string SchemaGeneration { get; set; }
        public string ResponseSchemaSha256 { get; set; }
        public long ConversationHighWaterMark { get; set; }
        public Dictionary<string, int> OmittedContext { get; set; } = new Dictionary<string, int>();
    }

    // Frozen, non-secret settings of this dispatch, including repair/fallback.
    // Absent on older traces; consumers must never substitute current settings.
    public sealed class LlmRequestSettingsSnapshot
    {
        public int? RequestTimeoutSeconds { get; set; }
        public string ResponseFormat { get; set; }
        public string ToolResultRole { get; set; }
        public string InstructionRole { get; set; }
        public int? MaxOutputTokens { get; set; }
        public double? Temperature { get; set; }
        public double? TopP { get; set; }
        public bool Streaming { get; set; }
    }

    public sealed class LlmRunCache
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, string> _attachmentText = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, IReadOnlyList<ModelImagePart>> _modelImages =
            new Dictionary<string, IReadOnlyList<ModelImagePart>>(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> _attachmentBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        internal bool TryGetAttachmentText(string key, out string value)
        {
            lock (_sync) return _attachmentText.TryGetValue(key, out value);
        }

        internal void StoreAttachmentText(string key, string value)
        {
            lock (_sync) _attachmentText[key] = value ?? string.Empty;
        }

        internal bool TryGetModelImages(string key, out IReadOnlyList<ModelImagePart> value)
        {
            lock (_sync) return _modelImages.TryGetValue(key, out value);
        }

        internal void StoreModelImages(string key, IReadOnlyList<ModelImagePart> value)
        {
            lock (_sync) _modelImages[key] = value ?? new ModelImagePart[0];
        }

        internal bool TryGetAttachmentBytes(string key, out byte[] value)
        {
            lock (_sync) return _attachmentBytes.TryGetValue(key, out value);
        }

        internal void StoreAttachmentBytes(string key, byte[] value)
        {
            lock (_sync) _attachmentBytes[key] = value;
        }
    }

    public sealed class ModelImagePart
    {
        public string ContentType { get; set; }
        public byte[] Bytes { get; set; }
        public string Label { get; set; }
        public int? PageNumber { get; set; }
        public int? TotalPages { get; set; }
    }

}
