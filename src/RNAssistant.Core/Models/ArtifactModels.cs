using System;
using System.Collections.Generic;

namespace RNAssistant.Core.Models
{
    public sealed class ChatArtifactLink
    {
        public ResourceIdentity Identity { get; set; }
        public ResourceRef Reference { get; set; }
        public bool Detached { get; set; }
    }
    public static class ChatArtifactLimits
    {
        // String representability, not a configured document or model-context budget.
        public const int MaximumTextCharacters = int.MaxValue;
    }

    public static class ChatArtifactKinds
    {
        public const string TaskList = "task_list";
        public const string PlanDocument = "plan_document";
        public const string Markdown = "markdown";
        public const string HtmlWorkspace = "html_workspace";
        public const string HtmlProjectVersion = "html_project_version";
        public const string Image = "image";
        public const string File = "file";
        public const string Attachment = "attachment";
        public const string Chart = "chart";
        public const string Compaction = "compaction";
        public const string ToolResult = "tool_result";
    }

    public sealed class ChatTaskList
    {
        public const int CurrentProtocolVersion = 1;

        [Newtonsoft.Json.JsonProperty("protocolVersion")]
        public int ProtocolVersion { get; set; }

        [Newtonsoft.Json.JsonProperty("id")]
        public string Id { get; set; }

        [Newtonsoft.Json.JsonProperty("goal")]
        public string Goal { get; set; }

        [Newtonsoft.Json.JsonProperty("status")]
        public string Status { get; set; }

        [Newtonsoft.Json.JsonProperty("steps")]
        public List<ChatTaskStep> Steps { get; set; }

        [Newtonsoft.Json.JsonProperty("blocker", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Blocker { get; set; }

        [Newtonsoft.Json.JsonProperty("reason", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Reason { get; set; }

        public ChatTaskList()
        {
            ProtocolVersion = CurrentProtocolVersion;
            Status = "active";
            Steps = new List<ChatTaskStep>();
        }
    }

    public sealed class ChatTaskStep
    {
        [Newtonsoft.Json.JsonProperty("id")]
        public string Id { get; set; }

        [Newtonsoft.Json.JsonProperty("text")]
        public string Text { get; set; }

        [Newtonsoft.Json.JsonProperty("status")]
        public string Status { get; set; }

        [Newtonsoft.Json.JsonProperty("note", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Note { get; set; }
    }

    public sealed class ChatArtifact
    {
        private string _inlineText;

        public string Id { get; set; }
        public string Kind { get; set; }
        public string Title { get; set; }
        public string MimeType { get; set; }
        public string SourceMessageId { get; set; }
        // Publication provenance from the retained record; never authority or a second store.
        [Newtonsoft.Json.JsonIgnore]
        public string SourceChatId { get; set; }
        public string DocumentAuthorityId { get; set; }
        // Workspace-owned Plan snapshots use their real workspace identity.
        // This is mutually exclusive with document ownership.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string WorkspaceId { get; set; }
        // Disposable reference-only recovery state, never durable artifact metadata.
        [Newtonsoft.Json.JsonIgnore]
        public string AvailabilityIssue { get; set; }
        // Derived from document authority, never persisted in chat/artifact metadata.
        [Newtonsoft.Json.JsonIgnore]
        public bool RemovedFromDocument { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        public ChatAttachment OriginalAttachment { get; set; }
        public string RunId { get; set; }
        public int Revision { get; set; }
        public string ParentArtifactId { get; set; }
        public string RelativePath { get; set; }
        public string InlineText
        {
            get { return _inlineText; }
            set
            {
                if (!string.Equals(_inlineText, value, StringComparison.Ordinal)) StorageInlineTextTrusted = false;
                _inlineText = value;
            }
        }
        public string ContentSha256 { get; set; }
        public long? ContentByteLength { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        internal bool StorageInlineTextTrusted { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        internal string StorageContentSha256 { get; set; }
        [Newtonsoft.Json.JsonIgnore]
        internal long? StorageContentByteLength { get; set; }
        public string MetadataJson { get; set; }
        public List<string> RelatedArtifactIds { get; set; }
        public DateTime CreatedUtc { get; set; }

        internal ChatArtifact ShallowCopy()
        {
            return (ChatArtifact)MemberwiseClone();
        }

        public ChatArtifact CopyMetadata()
        {
            var copy = ShallowCopy();
            copy.InlineText = null;
            copy.StorageInlineTextTrusted = false; copy.StorageContentSha256 = null; copy.StorageContentByteLength = null;
            copy.RelatedArtifactIds = new List<string>(RelatedArtifactIds ?? new List<string>());
            copy.OriginalAttachment = OriginalAttachment?.CopyForContext();
            return copy;
        }

        public ChatArtifact()
        {
            Id = Guid.NewGuid().ToString("N");
            Revision = 1;
            RelatedArtifactIds = new List<string>();
            CreatedUtc = DateTime.UtcNow;
        }
    }
}
