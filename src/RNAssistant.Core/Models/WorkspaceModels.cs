using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace RNAssistant.Core.Models
{
    // Project configuration is portable. It contains no grants or current resource heads.
    public sealed class WorkspaceManifest
    {
        [JsonProperty("schemaVersion", Required = Required.Always)]
        public int SchemaVersion { get; set; }
        [JsonProperty("workspaceId", Required = Required.Always)]
        public string WorkspaceId { get; set; }
        [JsonProperty("name", Required = Required.Always)]
        public string Name { get; set; }
        [JsonProperty("root", Required = Required.Always)]
        public string Root { get; set; }
        [JsonProperty("htmlEntryPath", NullValueHandling = NullValueHandling.Ignore)]
        public string HtmlEntryPath { get; set; }
        [JsonProperty("htmlProject", NullValueHandling = NullValueHandling.Ignore)]
        public HtmlProjectDefinition HtmlProject { get; set; }
        [JsonProperty("htmlOrigin", NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.Services.ArtifactTransferOrigin HtmlOrigin { get; set; }
    }

    public sealed class HtmlProjectDefinition
    {
        [JsonProperty("entryPath")] public string EntryPath { get; set; }
        [JsonProperty("members")] public string[] Members { get; set; }
    }

    public sealed class HtmlProjectDefinitionState
    {
        [JsonProperty("definition")] public HtmlProjectDefinition Definition { get; set; }
        [JsonProperty("fingerprint")] public string Fingerprint { get; set; }
    }

    public sealed class WorkspaceDescriptor
    {
        public string WorkspaceId { get; internal set; }
        public string Name { get; internal set; }
        public string RootPath { get; internal set; }
        public string HtmlEntryPath { get; internal set; }
        public bool ReadOnly { get; internal set; }
        public IReadOnlyList<WorkspaceMountDescriptor> Mounts { get; internal set; }
    }

    public sealed class WorkspaceConnection
    {
        public string WorkspaceId { get; internal set; }
        public string Name { get; internal set; }
        public string RootPath { get; internal set; }
        public bool Available { get; internal set; }
        public IReadOnlyList<ChatSessionHeader> Chats { get; internal set; }
    }

    public sealed class WorkspaceMountDescriptor
    {
        public string Id { get; internal set; }
        public string Kind { get; internal set; }
        public string RootPath { get; internal set; }
        public bool ReadOnly { get; internal set; }
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum WorkspaceAcceptanceState
    {
        NotRequested,
        Pending,
        Passed,
        Failed,
        Unknown
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum ChangedFileCheck { None, Read, ReadThenVerify }

    // Bind a checked observation to the attempted first edit. Only its terminal
    // journal result can turn that binding into proof of the original order.
    public sealed class WorkspaceBeforeChange
    {
        public string EntryPath { get; set; }
        public string ObservationId { get; set; }
        public string EditRunId { get; set; }
        public string EditCallId { get; set; }
    }

    // The accepted task contract is part of the run record.
    // Assessment is separate from the kernel's lifecycle and tool effect evidence.
    public sealed class WorkspaceRunAcceptance
    {
        public List<string> ExpectedFiles { get; set; } = new List<string>();
        public int MinimumVerifiedReads { get; set; }
        public int MinimumVerifiedWrites { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public ChangedFileCheck AfterChange { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<WorkspaceBeforeChange> BeforeChange { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string BeforeChangeIssue { get; set; }
        [JsonIgnore] public bool RequireChangedFileReads => AfterChange != ChangedFileCheck.None;
        [JsonIgnore] public bool NeedsWebVerification => RequireWebVerification || AfterChange == ChangedFileCheck.ReadThenVerify;
        public bool RequireWebVerification { get; set; }
        public WebFunctionalChecks WebChecks { get; set; }
        // Runtime-owned lineage for write-count assessment after typed answers.
        // This grants no read/overwrite authority and is never model context.
        public List<string> PriorQuestionRunIds { get; set; } = new List<string>();
        public int AcceptedCompleteFileReads { get; set; }
        public int VerifiedFileChanges { get; set; }
        public bool VerifiedWebSnapshot { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> PendingChangedFileReads { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool NeedsOrderedWebVerification { get; set; }
        public WorkspaceAcceptanceState State { get; set; }
        public List<string> MissingFiles { get; set; } = new List<string>();
        public string Error { get; set; }

        [JsonIgnore]
        public bool Requested { get { return ExpectedFiles.Count > 0 || MinimumVerifiedReads > 0 ||
            MinimumVerifiedWrites > 0 || BeforeChange?.Count > 0 || RequireChangedFileReads || RequireWebVerification; } }
    }
}
