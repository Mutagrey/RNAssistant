using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace RNAssistant.Core.Models
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum InputDelivery { Steer, Queue }
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ConversationInputStatus { Pending, Delivering, Applied, Removed }

    public sealed class ConversationInput
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public AgentCommunicationContext AgentCommunication { get; set; }
        public string Id { get; set; }
        public string OperationId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string AcceptedRunId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string PendingId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string RequestFingerprint { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string AnswerRunId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string QuestionSetId { get; set; }
        public long Revision { get; set; }
        public string Text { get; set; }
        public InputDelivery Delivery { get; set; }
        public ConversationInputStatus Status { get; set; }
        public string DocumentRuntimeKey { get; set; }
        public DateTime CreatedUtc { get; set; }
        public List<ChatAttachment> Attachments { get; set; } = new List<ChatAttachment>();
    }

    // Runtime-issued identity of an agent pause. Replay never restores peer resume authority.
    public sealed class ConversationAgentPause
    {
        public string RunId { get; set; }
        public string PauseId { get; set; }
        public bool RequiresUserResume { get; set; }
        // Live run-owner lifetime, distinct from journal continuation checkpoints.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string LiveInvocationId { get; set; }
    }

    // One immutable event per accepted transition; replay is the queue authority.
    public sealed class ConversationInputEvent
    {
        public ConversationInput Input { get; set; }
        public bool Paused { get; set; }
        public string PauseReason { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string ExplicitRunId { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public ConversationAgentPause AgentPause { get; set; }
    }
}
