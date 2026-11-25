using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace RNAssistant.Core.Models
{
    public static class ResourceRepresentations
    {
        public const string Metadata = "metadata";
        public const string Text = "text";
        public const string Structure = "structure";
        public const string Media = "media";
        public const string Inspect = "inspect";
        public const string Source = "source";
        public const string Tree = "tree";
        public const string Raw = "raw";
        public const string Image = "image";
        public const string Thumbnail = "thumbnail";
        public const string RenderPage = "render-page";
        public const string PageThumbnail = "page-thumbnail";
    }

    public sealed class ResourceRef
    {
        [Newtonsoft.Json.JsonProperty("uri")]
        public string Uri { get; private set; }
        [Newtonsoft.Json.JsonProperty("revision")]
        public string Revision { get; private set; }

        [Newtonsoft.Json.JsonIgnore]
        public string RevisionId
        {
            get { return Revision; }
        }

        [Newtonsoft.Json.JsonIgnore]
        public ResourceIdentity Identity
        {
            get { return string.IsNullOrWhiteSpace(Uri) ? null : new ResourceIdentity(Uri); }
        }

        [Newtonsoft.Json.JsonIgnore]
        public bool IsExact { get { return !string.IsNullOrWhiteSpace(Uri) && !string.IsNullOrWhiteSpace(Revision); } }

        [Newtonsoft.Json.JsonConstructor]
        public ResourceRef(string uri, string revision = null)
        {
            Uri = uri;
            Revision = revision;
        }

        public ResourceRef Copy()
        {
            return new ResourceRef(Uri, Revision);
        }
    }

    public sealed class ResourceDescriptor
    {
        [Newtonsoft.Json.JsonProperty("reference")]
        public ResourceRef Reference { get; set; }
        [Newtonsoft.Json.JsonProperty("provider")]
        public string Provider { get; set; }
        [Newtonsoft.Json.JsonProperty("kind")]
        public string Kind { get; set; }
        [Newtonsoft.Json.JsonProperty("title")]
        public string Title { get; set; }
        [Newtonsoft.Json.JsonProperty("mimeType")]
        public string MimeType { get; set; }
        [Newtonsoft.Json.JsonProperty("mutable")]
        public bool Mutable { get; set; }
        [Newtonsoft.Json.JsonProperty("byteLength")]
        public long? ByteLength { get; set; }
        [Newtonsoft.Json.JsonProperty("createdUtc")]
        public DateTime? CreatedUtc { get; set; }
        [Newtonsoft.Json.JsonProperty("contentSha256")]
        public string ContentSha256 { get; set; }
        [Newtonsoft.Json.JsonProperty("payload", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public PayloadRef Payload { get; set; }
        [Newtonsoft.Json.JsonProperty("coverage", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ResourceCoverage Coverage { get; set; }
        [Newtonsoft.Json.JsonProperty("capabilities")]
        public List<string> Capabilities { get; set; }
        [Newtonsoft.Json.JsonProperty("viewCapabilities")]
        public List<ResourceViewCapability> ViewCapabilities { get; set; }
        [Newtonsoft.Json.JsonProperty("tracking")]
        public string Tracking { get; set; }
        [Newtonsoft.Json.JsonProperty("schema", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ResourceRef Schema { get; set; }
        [Newtonsoft.Json.JsonProperty("dependencies")]
        public List<ResourceDependency> Dependencies { get; set; }
        [Newtonsoft.Json.JsonProperty("sourceMessageId")]
        public string SourceMessageId { get; set; }
        [Newtonsoft.Json.JsonProperty("parent")]
        public ResourceRef Parent { get; set; }
        // Runtime projection hint; retained structure bytes keep exact references.
        [Newtonsoft.Json.JsonIgnore]
        public string ParentTarget { get; set; }
        // Model-facing working address. The exact Reference still names one retained revision.
        [Newtonsoft.Json.JsonIgnore]
        public string CurrentTarget { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public string SnapshotTarget { get; set; }
        [Newtonsoft.Json.JsonProperty("related")]
        public List<ResourceRef> Related { get; set; }
        [Newtonsoft.Json.JsonProperty("representations")]
        public List<string> Representations { get; set; }
        [Newtonsoft.Json.JsonProperty("metadata")]
        public Dictionary<string, string> Metadata { get; set; }

        public ResourceDescriptor()
        {
            Representations = new List<string>();
            Related = new List<ResourceRef>();
            Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Capabilities = new List<string>();
            ViewCapabilities = new List<ResourceViewCapability>();
            Dependencies = new List<ResourceDependency>();
        }
    }

    public sealed class ResourceReadRequest
    {
        [Newtonsoft.Json.JsonProperty("section", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Section { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PartNumber { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PageIndex { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PageStart { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int PageRangeCount { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int PageStartChar { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int PageCharCount { get; set; }
        public const int MinimumCharacters = 128;
        public const int DefaultCharacters = 2048;
        public const int MaximumCharacters = 32000;

        [Newtonsoft.Json.JsonProperty("reference")]
        public ResourceRef Reference { get; set; }
        [Newtonsoft.Json.JsonProperty("representation")]
        public string Representation { get; set; }
        [Newtonsoft.Json.JsonProperty("cursor")]
        public string Cursor { get; set; }
        [Newtonsoft.Json.JsonProperty("maxChars")]
        public int MaxChars { get; set; }
        [Newtonsoft.Json.JsonProperty("maxRows")]
        public int MaxRows { get; set; }
        [Newtonsoft.Json.JsonProperty("path")]
        public string ViewPath { get; set; }
        [Newtonsoft.Json.JsonProperty("fields")]
        public List<string> Fields { get; set; }
        [Newtonsoft.Json.JsonProperty("rowOffset")]
        public int RowOffset { get; set; }
        [JsonIgnore] public string BrowserRegion { get; set; }
        [JsonIgnore] public BrowserCondition BrowserWaitFor { get; set; }
        [JsonIgnore] public bool IncludeBrowserImage { get; set; }
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum BrowserConditionKind { Visible, Hidden, Text, Value, Checked, Selected, Pressed, Expanded, Focus, Navigation, Dialog, Download }

    public sealed class BrowserCondition
    {
        [JsonProperty("kind", Required = Required.Always)] public BrowserConditionKind Kind { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("value")] public string Value { get; set; }
        [JsonProperty("state")] public bool? State { get; set; }
        [JsonProperty("timeoutMs")] public int? TimeoutMs { get; set; }
    }

    public sealed class BrowserReadInfo
    {
        [JsonProperty("region")] public string Region { get; set; }
        [JsonProperty("pageState", NullValueHandling = NullValueHandling.Ignore)] public string PageState { get; set; }
        [JsonProperty("semanticInputAvailable")] public bool SemanticInputAvailable { get; set; }
        [JsonProperty("visualInputAvailable")] public bool VisualInputAvailable { get; set; }
        [JsonProperty("imageWidth", NullValueHandling = NullValueHandling.Ignore)] public int? ImageWidth { get; set; }
        [JsonProperty("imageHeight", NullValueHandling = NullValueHandling.Ignore)] public int? ImageHeight { get; set; }
        [JsonProperty("imageUnavailable", NullValueHandling = NullValueHandling.Ignore)] public string ImageUnavailable { get; set; }
        [JsonProperty("conditionMatched", NullValueHandling = NullValueHandling.Ignore)] public bool? ConditionMatched { get; set; }
        [JsonProperty("timedOut", NullValueHandling = NullValueHandling.Ignore)] public bool? TimedOut { get; set; }
        [JsonProperty("dialog", NullValueHandling = NullValueHandling.Ignore)] public BrowserDialogInfo Dialog { get; set; }
        [JsonProperty("download", NullValueHandling = NullValueHandling.Ignore)] public BrowserDownloadInfo Download { get; set; }
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum BrowserDownloadState { Waiting, InProgress, Completed, Failed }

    public sealed class BrowserDownloadInfo
    {
        [JsonProperty("state")] public BrowserDownloadState State { get; set; }
        [JsonProperty("fileName", NullValueHandling = NullValueHandling.Ignore)] public string FileName { get; set; }
        [JsonProperty("target", NullValueHandling = NullValueHandling.Ignore)] public string Target { get; set; }
        [JsonProperty("byteLength", NullValueHandling = NullValueHandling.Ignore)] public long? ByteLength { get; set; }
    }

    public sealed class BrowserDialogInfo
    {
        [JsonProperty("kind")] public string Kind { get; set; }
        [JsonProperty("message")] public string Message { get; set; }
        [JsonProperty("defaultText", NullValueHandling = NullValueHandling.Ignore)] public string DefaultText { get; set; }
    }

    public sealed class ResourceReadResult
    {
        [Newtonsoft.Json.JsonProperty("mediaDescription", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string MediaDescription { get; set; }
        [JsonProperty("browser", NullValueHandling = NullValueHandling.Ignore)]
        public BrowserReadInfo Browser { get; set; }
        [JsonIgnore]
        public BrowserObservationOrigin? BrowserOrigin { get; set; }
        // Exact bounded provider body for application/browser consumers, never model JSON.
        [Newtonsoft.Json.JsonIgnore]
        public byte[] Bytes { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public long? AuthorityGeneration { get; set; }
        // Provider read-back ownership only, never proof of consumer observation.
        [Newtonsoft.Json.JsonIgnore]
        public PayloadRef CompleteViewPayload { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<PayloadRef> CompleteViewParts { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public string RetainedViewKey { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public string ExtractionProfile { get; set; }
        [Newtonsoft.Json.JsonProperty("resource")]
        public ResourceDescriptor Resource { get; set; }
        [Newtonsoft.Json.JsonProperty("representation")]
        public string Representation { get; set; }
        [Newtonsoft.Json.JsonProperty("text")]
        public string Text { get; set; }
        [Newtonsoft.Json.JsonProperty("table", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ResourceTableBatch Table { get; set; }
        [Newtonsoft.Json.JsonProperty("tree", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ResourceTree Tree { get; set; }
        [Newtonsoft.Json.JsonProperty("binary", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ResourceBinaryView Binary { get; set; }
        [Newtonsoft.Json.JsonProperty("contentSha256")]
        public string ContentSha256 { get; set; }
        [Newtonsoft.Json.JsonProperty("payload", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public PayloadRef Payload { get; set; }
        [Newtonsoft.Json.JsonProperty("coverage", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ResourceCoverage Coverage { get; set; }
        // Coordinates in the parent source for a complete selected subresource.
        // The provider owns them; only the model projection exposes them.
        [Newtonsoft.Json.JsonIgnore]
        public ResourceCoverage SourceCoverage { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public ResourceProcedureSelection Procedure { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? SourceEndChar { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? SourceTotalLines { get; set; }
        [Newtonsoft.Json.JsonProperty("leaseId", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string LeaseId { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int Offset { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PartNumber { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PartCount { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PageIndex { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public int? PageCount { get; set; }
        [Newtonsoft.Json.JsonProperty("returnedCharacters")]
        public int ReturnedCharacters { get; set; }
        [Newtonsoft.Json.JsonProperty("totalCharacters")]
        public int TotalCharacters { get; set; }
        [Newtonsoft.Json.JsonProperty("nextCursor")]
        public string NextCursor { get; set; }
        [Newtonsoft.Json.JsonProperty("complete")]
        public bool Complete { get; set; }
        // A retained extraction may end normally while covering only part of the original.
        [Newtonsoft.Json.JsonProperty("sourceComplete", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public bool? SourceComplete { get; set; }
        [Newtonsoft.Json.JsonProperty("truncated")]
        public bool Truncated { get; set; }
        [Newtonsoft.Json.JsonProperty("hydratedForNextModelStep")]
        public bool HydratedForNextModelStep { get; set; }
        [Newtonsoft.Json.JsonProperty("rawContentIncluded")]
        public bool RawContentIncluded { get; set; }
        [Newtonsoft.Json.JsonProperty("related")]
        public List<ResourceRef> Related { get; set; }

        public ResourceReadResult()
        {
            Related = new List<ResourceRef>();
        }
    }

    public sealed class ResourceBinaryView
    {
        [Newtonsoft.Json.JsonProperty("payload")] public PayloadRef Payload { get; set; }
        [Newtonsoft.Json.JsonProperty("width")] public int Width { get; set; }
        [Newtonsoft.Json.JsonProperty("height")] public int Height { get; set; }
        [Newtonsoft.Json.JsonProperty("pageIndex")] public int? PageIndex { get; set; }
        [Newtonsoft.Json.JsonProperty("pageCount")] public int? PageCount { get; set; }
    }

    public sealed class ResourceTableColumn
    {
        [Newtonsoft.Json.JsonProperty("key")] public string Key { get; set; }
        [Newtonsoft.Json.JsonProperty("label")] public string Label { get; set; }
        [Newtonsoft.Json.JsonProperty("type")] public string Type { get; set; }
    }

    public sealed class ResourceTableBatch
    {
        [Newtonsoft.Json.JsonProperty("columns")] public IReadOnlyList<ResourceTableColumn> Columns { get; set; }
        [Newtonsoft.Json.JsonProperty("rows")] public IReadOnlyList<IDictionary<string, object>> Rows { get; set; }
        [Newtonsoft.Json.JsonProperty("totalRows")] public int TotalRows { get; set; }
    }

    public sealed class ResourceListPage
    {
        [Newtonsoft.Json.JsonProperty("totalIsExact")]
        public bool TotalIsExact { get; set; } = true;
        [Newtonsoft.Json.JsonProperty("unavailableResources")]
        public int UnavailableResources { get; set; }
        [Newtonsoft.Json.JsonProperty("provider")]
        public string Provider { get; set; }
        [Newtonsoft.Json.JsonProperty("providers")]
        public List<string> Providers { get; set; }
        [Newtonsoft.Json.JsonProperty("items")]
        public List<ResourceDescriptor> Items { get; set; }
        [Newtonsoft.Json.JsonProperty("total")]
        public int Total { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public string Cursor { get; set; }
        [Newtonsoft.Json.JsonProperty("nextCursor")]
        public string NextCursor { get; set; }
        [Newtonsoft.Json.JsonProperty("truncated")]
        public bool Truncated { get; set; }

        public ResourceListPage()
        {
            Providers = new List<string>();
            Items = new List<ResourceDescriptor>();
        }
    }

    public sealed class ResourceResolveResult
    {
        [Newtonsoft.Json.JsonProperty("resource")]
        public ResourceDescriptor Resource { get; set; }
        [Newtonsoft.Json.JsonProperty("complete")]
        public bool Complete { get; set; }
    }

    public sealed class ResourceSearchMatch
    {
        [Newtonsoft.Json.JsonProperty("sectionTitle", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string SectionTitle { get; set; }
        [Newtonsoft.Json.JsonProperty("description", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Description { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public bool DocumentScoped { get; set; }
        [Newtonsoft.Json.JsonProperty("createdUtc", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public DateTime? CreatedUtc { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<ResourceEvidence> Evidence { get; set; }
        [Newtonsoft.Json.JsonProperty("reference")]
        public ResourceRef Reference { get; set; }
        [Newtonsoft.Json.JsonProperty("kind")]
        public string Kind { get; set; }
        [Newtonsoft.Json.JsonProperty("title")]
        public string Title { get; set; }
        [Newtonsoft.Json.JsonProperty("representation")]
        public string Representation { get; set; }
        [Newtonsoft.Json.JsonProperty("matchOffset")]
        public int MatchOffset { get; set; }
        [Newtonsoft.Json.JsonProperty("matchLength")]
        public int MatchLength { get; set; }
        [Newtonsoft.Json.JsonProperty("snippetOffset")]
        public int SnippetOffset { get; set; }
        [Newtonsoft.Json.JsonProperty("snippet")]
        public string Snippet { get; set; }
        [Newtonsoft.Json.JsonProperty("partNumber", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? PartNumber { get; set; }
    }

    public sealed class ResourceSearchResult
    {
        [Newtonsoft.Json.JsonProperty("unavailableResources")]
        public int UnavailableResources { get; set; }
        // Provider captures, including zero-match scans. Never part of search output.
        [Newtonsoft.Json.JsonIgnore]
        public List<ResourceReadResult> Scans { get; set; }
        [Newtonsoft.Json.JsonProperty("provider")]
        public string Provider { get; set; }
        [Newtonsoft.Json.JsonProperty("query")]
        public string Query { get; set; }
        [Newtonsoft.Json.JsonProperty("matches")]
        public List<ResourceSearchMatch> Matches { get; set; }
        [Newtonsoft.Json.JsonProperty("scannedCharacters")]
        public int ScannedCharacters { get; set; }
        [Newtonsoft.Json.JsonProperty("totalMatches")]
        public int TotalMatches { get; set; }
        [Newtonsoft.Json.JsonProperty("scanTruncated")]
        public bool ScanTruncated { get; set; }

        public ResourceSearchResult()
        {
            Matches = new List<ResourceSearchMatch>();
            Scans = new List<ResourceReadResult>();
        }
    }
}
