using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Persistence;

namespace RNAssistant.Core.ModelProtocol
{
    // Kernel port. The application adapter supplies materialization; the existing
    // IMaterializedModelProtocol owns provider attempts and wire validation.
    public interface IModelProtocol
    {
        Task<AgentModelResult> SendAsync(AgentModelRequest request, CancellationToken cancellationToken);
    }

    // Ephemeral measurements between model requests. The journal owns durable outcomes.
    public sealed class AgentStepTiming
    {
        public long QueueMs { get; internal set; }
        public long ToolMs { get; internal set; }
        public long? ReadBackMs { get; internal set; }
        public long JournalMs { get; internal set; }
        public int ToolCount { get; internal set; }
        public string LastMutation { get; internal set; }
        public Tools.ToolEffectEvidence? LastEffect { get; internal set; }
    }

    public sealed class AgentModelRequest
    {
        public string RunId { get; private set; }
        public string TurnId { get; private set; }
        public string StepId { get; private set; }
        public Func<RetainedModelAttempt, Task> RetainAttemptAsync { get; private set; }
        public IReadOnlyList<AgentMessage> AcceptedMessages { get; private set; }
        public string CompletionFeedback { get; private set; }
        public string ProgressFeedback { get; private set; }
        public AgentStepTiming Timing { get; private set; }
        public ModelRequestCause RequestCause { get; private set; }
        public FinishCorrection FinishCorrection { get; private set; }
        public int? ReflectionLimit { get; private set; }
        public int ReflectionsUsed { get; private set; }

        internal AgentModelRequest(string runId, string turnId, string stepId,
            IEnumerable<AgentMessage> messages, string completionFeedback = null,
            int? reflectionLimit = null, int reflectionsUsed = 0, ModelRequestCause requestCause = null,
            FinishCorrection finishCorrection = null, Func<RetainedModelAttempt, Task> retainAttemptAsync = null,
            string progressFeedback = null, AgentStepTiming timing = null)
        {
            Timing = timing;
            RetainAttemptAsync = retainAttemptAsync;
            RunId = runId;
            TurnId = turnId;
            StepId = stepId;
            AcceptedMessages = Array.AsReadOnly(messages.ToArray());
            CompletionFeedback = completionFeedback;
            ProgressFeedback = progressFeedback;
            RequestCause = requestCause;
            FinishCorrection = finishCorrection;
            ReflectionLimit = reflectionLimit;
            ReflectionsUsed = reflectionsUsed;
        }
    }

    public sealed class AgentModelResult
    {
        public AgentResponseDraft Response { get; private set; }
        public ModelProtocolFailureKind? FailureKind { get; private set; }
        public string Message { get; private set; }
        public bool ProviderRefusal { get; private set; }
        public bool CompletionRejected { get; private set; }
        public FinishAdmission CompletionRejection { get; private set; }
        public string SourceModelAttemptId { get; private set; }
        public ConversationAttemptSnapshot Attempt { get; private set; }

        private AgentModelResult() { }

        public static AgentModelResult Accepted(AgentResponseDraft response, string sourceModelAttemptId = null, ConversationAttemptSnapshot attempt = null)
        {
            return new AgentModelResult { Response = response ?? throw new ArgumentNullException(nameof(response)),
                SourceModelAttemptId = sourceModelAttemptId, Attempt = attempt };
        }

        // A valid finish failed explicit application-owned postconditions. This is
        // a fresh kernel step, never a format repair or accepted assistant answer.
        public static AgentModelResult RejectCompletion(AgentResponseDraft proposal, FinishAdmission rejection,
            string sourceModelAttemptId = null, ConversationAttemptSnapshot attempt = null)
        {
            if (proposal == null || proposal.Action != ConversationResponse.FinishAction || rejection == null || rejection.Accepted)
                throw new ArgumentException("A validated finish and its explicit rejection are required.");
            return new AgentModelResult { CompletionRejected = true, Response = proposal, CompletionRejection = rejection, Message = rejection.Message,
                SourceModelAttemptId = sourceModelAttemptId, Attempt = attempt };
        }

        public static AgentModelResult Failed(ModelProtocolFailureKind kind, string message)
        {
            if (!Enum.IsDefined(typeof(ModelProtocolFailureKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            return new AgentModelResult { FailureKind = kind, Message = message ?? string.Empty };
        }

        public static AgentModelResult Refused(string message)
        {
            return new AgentModelResult { ProviderRefusal = true, Message = message ?? string.Empty };
        }
    }
}
