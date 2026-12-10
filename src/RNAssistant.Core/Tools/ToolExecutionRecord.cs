using System;
using System.Linq;
using Newtonsoft.Json;
using RNAssistant.Core.Agent;

namespace RNAssistant.Core.Tools
{
    // Observation only. Scope the clock to this invocation, including patch children.
    // A host crossing onto its STA explicitly carries the same callback.
    internal sealed class ToolReadBackTiming : IDisposable
    {
        private static readonly System.Threading.AsyncLocal<Action<long>> Slot = new System.Threading.AsyncLocal<Action<long>>();
        private readonly Action<long> _previous;
        internal static Action<long> Current => Slot.Value;

        internal ToolReadBackTiming(Action<long> report)
        {
            _previous = Slot.Value;
            Slot.Value = report;
        }

        public void Dispose() { Slot.Value = _previous; }

        internal static T Measure<T>(Func<T> read)
        {
            var report = Current;
            if (report == null) return read();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { return read(); }
            finally { report(watch.ElapsedMilliseconds); }
        }
    }

    // Legacy callers retain captured safety; registered handlers also capture the
    // complete typed policy. A typed contract cannot match an untyped snapshot.
    public sealed class ToolPolicySnapshot
    {
        [JsonIgnore] internal bool HasLiveContinuation { get; set; }
        [JsonIgnore] internal bool HasMatchingSearch { get; set; }
        public string ToolId { get; private set; }
        public string Revision { get; private set; }
        public bool MayHaveSideEffects { get; private set; }
        public bool RequiresConfirmation { get; private set; }
        public bool IndependentLocalRead { get; private set; }
        public ToolPolicy Policy { get; private set; }
        public string AdmissionRevision { get; private set; }
        [JsonIgnore]
        public bool AllowsSequentialBatch { get { return Policy?.AllowsSequentialBatch ?? IndependentLocalRead; } }

        [JsonConstructor]
        public ToolPolicySnapshot(string toolId, string revision, bool mayHaveSideEffects,
            bool requiresConfirmation = false, bool independentLocalRead = false, ToolPolicy policy = null,
            string admissionRevision = null)
        {
            if (string.IsNullOrWhiteSpace(toolId)) throw new ArgumentException("Tool id is required.", nameof(toolId));
            if (string.IsNullOrWhiteSpace(revision)) throw new ArgumentException("Policy revision is required.", nameof(revision));
            if (independentLocalRead && (mayHaveSideEffects || requiresConfirmation))
                throw new ArgumentException("An independent local read cannot have effects or require confirmation.");
            if (policy != null && (policy.MayHaveSideEffects != mayHaveSideEffects ||
                policy.RequiresConfirmation != requiresConfirmation || policy.IndependentLocalRead != independentLocalRead))
                throw new ArgumentException("Typed and captured policy metadata disagree.", nameof(policy));
            ToolId = toolId;
            Revision = revision;
            MayHaveSideEffects = mayHaveSideEffects;
            RequiresConfirmation = requiresConfirmation;
            IndependentLocalRead = independentLocalRead;
            Policy = policy;
            AdmissionRevision = admissionRevision;
        }

        public ToolPolicySnapshot(string toolId, string revision, ToolPolicy policy, string admissionRevision = null)
            : this(toolId, revision, (policy ?? throw new ArgumentNullException(nameof(policy))).MayHaveSideEffects,
                policy.RequiresConfirmation, policy.IndependentLocalRead, policy, admissionRevision)
        {
        }

        public bool Matches(ToolPolicySnapshot other)
        {
            return other != null && string.Equals(ToolId, other.ToolId, StringComparison.Ordinal) &&
                string.Equals(Revision, other.Revision, StringComparison.Ordinal) &&
                MayHaveSideEffects == other.MayHaveSideEffects &&
                RequiresConfirmation == other.RequiresConfirmation &&
                IndependentLocalRead == other.IndependentLocalRead &&
                (Policy == null ? other.Policy == null : Policy.Matches(other.Policy));
        }
    }

    public enum ToolExecutionOutcome { Ok, Error, Unknown, AwaitingConfirmation, NotDispatched, Waiting }

    public sealed class ToolBusyRetry
    {
        internal const int Limit = 2;
        public bool DuringPreparation { get; private set; }
        public int DelayMilliseconds { get; private set; }
        public string Reason { get; private set; }

        [JsonConstructor]
        public ToolBusyRetry(bool duringPreparation, int delayMilliseconds, string reason)
        {
            DuringPreparation = duringPreparation;
            DelayMilliseconds = delayMilliseconds;
            Reason = reason != null && reason.Length > 512 ? reason.Substring(0, 512) : reason;
        }
    }

    // Small terminal metadata carried by the existing accepted result event.
    // Bodies, resource evidence and effects retain their existing owners.
    public sealed class ToolExecutionProgress
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public System.Collections.Generic.IReadOnlyList<ToolBusyRetry> BusyRetries { get; private set; }
        public ToolExecutionOutcome Outcome { get; private set; }
        public ToolRecoveryContract Recovery { get; private set; }
        public string ResultFingerprint { get; private set; }
        public bool IndependentLocalRead { get; private set; }
        public bool OpaqueAction { get; private set; }
        public bool OpaqueActionCompleted { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ObservedAfterInput { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ManualVerificationRequired { get; private set; }
        public EvidenceEligibility EvidenceEligibility { get; private set; }
        public DateTime? CompletedUtc { get; private set; }
        public string AdmissionRevision { get; private set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RNAssistant.Core.Models.ToolOperationReference Operation { get; private set; }

        [JsonConstructor]
        public ToolExecutionProgress(ToolExecutionOutcome outcome, ToolRecoveryContract recovery = null,
            string resultFingerprint = null, bool independentLocalRead = false, string admissionRevision = null,
            DateTime? completedUtc = null, bool opaqueAction = false, EvidenceEligibility evidenceEligibility = EvidenceEligibility.None,
            bool opaqueActionCompleted = false, bool waitTimedOut = false,
            RNAssistant.Core.Models.ToolOperationReference operation = null, bool manualVerificationRequired = false,
            bool observedAfterInput = false, System.Collections.Generic.IReadOnlyList<ToolBusyRetry> busyRetries = null)
        {
            BusyRetries = busyRetries;
            Outcome = outcome; Recovery = recovery; ResultFingerprint = resultFingerprint;
            CompletedUtc = completedUtc;
            IndependentLocalRead = independentLocalRead;
            if (!Enum.IsDefined(typeof(EvidenceEligibility), evidenceEligibility)) throw new ArgumentOutOfRangeException(nameof(evidenceEligibility));
            EvidenceEligibility = evidenceEligibility;
            OpaqueAction = opaqueAction;
            if (opaqueActionCompleted && (!opaqueAction || outcome != ToolExecutionOutcome.Unknown))
                throw new ArgumentException("Normal opaque completion must retain unknown effect health.");
            ManualVerificationRequired = outcome == ToolExecutionOutcome.Unknown && manualVerificationRequired;
            OpaqueActionCompleted = opaqueActionCompleted;
            if (observedAfterInput && (independentLocalRead || opaqueAction || outcome != ToolExecutionOutcome.Ok && outcome != ToolExecutionOutcome.Error))
                throw new ArgumentException("Observed input requires a terminal managed write.", nameof(observedAfterInput));
            ObservedAfterInput = observedAfterInput;
            AdmissionRevision = admissionRevision;
            if (waitTimedOut && (outcome != ToolExecutionOutcome.Ok || recovery != null ||
                independentLocalRead || opaqueAction || evidenceEligibility != EvidenceEligibility.None))
                throw new ArgumentException("A timed-out wait is a successful non-evidentiary event observation.", nameof(waitTimedOut));
            WaitTimedOut = waitTimedOut;
            Operation = operation;
        }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool WaitTimedOut { get; private set; }

        public static ToolExecutionProgress Capture(ToolExecutionRecord record)
        {
            string fingerprint = null;
            try { if (record.Result != null) fingerprint = ToolPackSnapshot.JsonFingerprint(record.Result.DataJson); }
            catch (ArgumentException)
            {
                // Invalid domain JSON is handled by result delivery. Optional
                // progress metadata must not prevent recording an actual effect.
            }
            return new ToolExecutionProgress(record.Outcome, record.Recovery, fingerprint,
                record.Context.Policy.IndependentLocalRead,
                record.Context.Policy.AdmissionRevision ?? record.Context.Policy.Revision, record.CompletedUtc,
                record.Context.Policy.Policy?.ExecutionClass == ToolExecutionClass.OpaqueAction,
                record.Context.Policy.Policy?.EvidenceEligibility ?? EvidenceEligibility.None,
                record.Context.Policy.Policy?.ExecutionClass == ToolExecutionClass.OpaqueAction &&
                    record.Outcome == ToolExecutionOutcome.Unknown && record.Evidence.InvocationCompleted,
                record.WaitTimedOut, record.ResourceEvidence.Select(item => item.OperationObservation?.Operation)
                    .FirstOrDefault(item => item != null && item.RunId == record.Context.RunId &&
                        item.CallId == record.Context.Call.Id && item.CallSignature == AgentProgressTracker.Signature(record.Context.Call)),
                record.Context.Policy.Policy?.ManualVerificationAfterUnknown == true,
                record.Evidence.Effect == ToolEffectEvidence.ObservedAfterInput, record.BusyRetries);
        }
    }

    public sealed class ToolExecutionContext
    {
        public ToolCall Call { get; private set; }
        public ToolPolicySnapshot Policy { get; private set; }
        public string RunId { get; private set; }
        public string TurnId { get; private set; }
        public string StepId { get; private set; }
        public DateTime StartedUtc { get; private set; }
        public bool IsConfirmed { get; private set; }
        public int RemainingToolSteps { get; private set; }
        public string PreparedStateJson { get; private set; }
        public string ExpectedContentSha256 { get; private set; }
        public bool ExpectedTargetAbsent { get; private set; }
        public string ExpectedArtifactId { get; private set; }
        public int? TargetOrdinal { get; private set; }

        [JsonConstructor]
        public ToolExecutionContext(ToolCall call, ToolPolicySnapshot policy, string runId, string turnId,
            string stepId, DateTime startedUtc, bool isConfirmed, int remainingToolSteps,
            string preparedStateJson = null, string expectedContentSha256 = null, bool expectedTargetAbsent = false, int? targetOrdinal = null,
            string expectedArtifactId = null)
        {
            if (call == null || policy == null || !string.Equals(call.Name, policy.ToolId, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(runId) || string.IsNullOrWhiteSpace(turnId) || string.IsNullOrWhiteSpace(stepId) || remainingToolSteps < 0)
                throw new ArgumentException("Incomplete tool execution context.");
            if (preparedStateJson != null &&
                preparedStateJson.Length > ToolPreparationResult.MaxPreparedStateChars)
                throw new ArgumentException("Prepared state exceeds the runtime bound.", nameof(preparedStateJson));
            if (targetOrdinal.HasValue && (targetOrdinal.Value < 0 || targetOrdinal.Value >= ResourcePatch.MaximumTargets))
                throw new ArgumentOutOfRangeException(nameof(targetOrdinal));
            Call = call;
            Policy = policy;
            RunId = runId;
            TurnId = turnId;
            StepId = stepId;
            StartedUtc = startedUtc;
            IsConfirmed = isConfirmed;
            RemainingToolSteps = remainingToolSteps;
            PreparedStateJson = preparedStateJson;
            ExpectedContentSha256 = expectedContentSha256;
            ExpectedTargetAbsent = expectedTargetAbsent;
            ExpectedArtifactId = expectedArtifactId;
            TargetOrdinal = targetOrdinal;
        }
    }

    // Runtime-only evidence. ModelResultJson is already prepared by the external
    // adapter and stays opaque here; it is not a new model-facing Tool Result format.
    public sealed class ToolExecutionRecord
    {
        public System.Collections.Generic.IReadOnlyList<ToolBusyRetry> BusyRetries { get; internal set; }
        public ToolExecutionContext Context { get; private set; }
        public ToolExecutionOutcome Outcome { get; private set; }
        public DateTime CompletedUtc { get; private set; }
        public string DocumentRuntimeId { get; private set; }
        public string Message { get; private set; }
        public string ModelResultJson { get; private set; }
        // True includes an ambiguous runtime entry; it does not assert that a
        // domain mutation actually happened. False certifies no dispatch.
        public bool MayHaveDispatched { get; private set; }
        public bool WasCancelled { get; private set; }
        public string PendingId { get; private set; }
        public string PreparedStateJson { get; private set; }
        public string ConfirmationDataJson { get; private set; }
        public bool AwaitingUser { get; private set; }
        public bool WaitTimedOut { get; private set; }
        public RNAssistant.Core.Models.AgentWaitCondition WaitCondition { get; private set; }
        public int ToolStepsConsumed { get; private set; }
        public ToolExecutionEvidence Evidence { get; private set; }
        public System.Collections.Generic.IReadOnlyList<RNAssistant.Core.Models.ResourceEvidence> ResourceEvidence { get; private set; }
        public RNAssistant.Core.Models.ResourceEffect ResourceEffect { get; private set; }
        public System.Collections.Generic.IReadOnlyList<RNAssistant.Core.Models.ResourceMutationReadBack> ResourceReadBack { get; private set; }
        public string AuthorityCommitId { get; private set; }
        public ToolRecoveryContract Recovery { get; private set; }
        [JsonIgnore]
        public Contracts.ToolResult Result { get; private set; }

        public ToolExecutionRecord(ToolExecutionContext context, ToolExecutionOutcome outcome, DateTime completedUtc,
            string message = null, string modelResultJson = null, bool mayHaveDispatched = true,
            string pendingId = null, bool awaitingUser = false, int toolStepsConsumed = 1, string documentRuntimeId = null,
            ToolExecutionEvidence evidence = null, Contracts.ToolResult result = null,
            string preparedStateJson = null, string confirmationDataJson = null,
            System.Collections.Generic.IReadOnlyList<RNAssistant.Core.Models.ResourceEvidence> resourceEvidence = null,
            RNAssistant.Core.Models.ResourceEffect resourceEffect = null, string authorityCommitId = null,
            System.Collections.Generic.IReadOnlyList<RNAssistant.Core.Models.ResourceMutationReadBack> resourceReadBack = null,
            ToolRecoveryContract recovery = null, bool wasCancelled = false, bool waitTimedOut = false, RNAssistant.Core.Models.AgentWaitCondition waitCondition = null)
        {
            if ((outcome == ToolExecutionOutcome.Waiting) != (waitCondition != null) ||
                waitCondition != null && (mayHaveDispatched || waitTimedOut || awaitingUser || result != null || modelResultJson != null ||
                    resourceEffect != null || authorityCommitId != null || recovery != null ||
                    (resourceEvidence != null && resourceEvidence.Count != 0) || (resourceReadBack != null && resourceReadBack.Count != 0) ||
                    evidence == null || evidence.Effect != ToolEffectEvidence.None))
                throw new ArgumentException("Waiting requires a pure unresolved observation.");
            if (waitCondition != null) new PendingToolWait(context, waitCondition);
            WaitCondition = waitCondition;
            Context = context ?? throw new ArgumentNullException(nameof(context));
            if (!Enum.IsDefined(typeof(ToolExecutionOutcome), outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
            if (completedUtc < context.StartedUtc) throw new ArgumentException("Completion precedes execution start.", nameof(completedUtc));
            if (toolStepsConsumed < 0) throw new ArgumentOutOfRangeException(nameof(toolStepsConsumed));
            if (outcome == ToolExecutionOutcome.AwaitingConfirmation &&
                (mayHaveDispatched || context.IsConfirmed || string.IsNullOrWhiteSpace(pendingId)))
                throw new ArgumentException("Pending confirmation requires an unexecuted call and a pending id.");
            if (outcome != ToolExecutionOutcome.AwaitingConfirmation && pendingId != null)
                throw new ArgumentException("Only a pending call has a pending id.", nameof(pendingId));
            if (outcome != ToolExecutionOutcome.AwaitingConfirmation &&
                (preparedStateJson != null || confirmationDataJson != null))
                throw new ArgumentException("Only a pending call can carry confirmation preparation.");
            if (preparedStateJson != null && preparedStateJson.Length > ToolPreparationResult.MaxPreparedStateChars)
                throw new ArgumentException("Prepared state exceeds the runtime bound.", nameof(preparedStateJson));
            if (confirmationDataJson != null &&
                confirmationDataJson.Length > ToolPreparationResult.MaxConfirmationDataChars)
                throw new ArgumentException("Confirmation data exceeds the runtime bound.", nameof(confirmationDataJson));
            if (outcome == ToolExecutionOutcome.NotDispatched && mayHaveDispatched)
                throw new ArgumentException("A non-dispatched call cannot have been dispatched.", nameof(mayHaveDispatched));
            if (wasCancelled && outcome != ToolExecutionOutcome.NotDispatched)
                throw new ArgumentException("Cancellation metadata requires a non-dispatched call.", nameof(wasCancelled));
            if (awaitingUser && outcome != ToolExecutionOutcome.Ok)
                throw new ArgumentException("Only a successful local interaction can await user input.", nameof(awaitingUser));
            if (recovery != null && outcome != ToolExecutionOutcome.Error &&
                !(outcome == ToolExecutionOutcome.Unknown && recovery.RetryPolicy == ToolRetryPolicy.None &&
                  recovery.ResourceIdentity != null && recovery.ReadScope == ToolRecoveryReadScope.Whole))
                throw new ArgumentException("Unknown execution permits only an exact inspection scope, never a retry policy.", nameof(recovery));
            var dispatch = mayHaveDispatched ? ToolDispatchEvidence.MayHaveDispatched : ToolDispatchEvidence.NotDispatched;
            if (evidence != null && evidence.Dispatch != dispatch)
                throw new ArgumentException("Dispatch evidence disagrees with the execution record.", nameof(evidence));
            Outcome = outcome;
            CompletedUtc = completedUtc;
            Message = message ?? string.Empty;
            ModelResultJson = modelResultJson;
            MayHaveDispatched = mayHaveDispatched;
            WasCancelled = wasCancelled;
            PendingId = pendingId;
            PreparedStateJson = preparedStateJson;
            ConfirmationDataJson = confirmationDataJson;
            AwaitingUser = awaitingUser;
            ToolStepsConsumed = outcome == ToolExecutionOutcome.NotDispatched ? 0 : Math.Max(1, toolStepsConsumed);
            DocumentRuntimeId = documentRuntimeId;
            Evidence = evidence ?? new ToolExecutionEvidence(dispatch, ToolEffectEvidence.Unreported);
            Result = result;
            ResourceEvidence = resourceEvidence ?? new RNAssistant.Core.Models.ResourceEvidence[0];
            ResourceEffect = resourceEffect;
            AuthorityCommitId = authorityCommitId;
            ResourceReadBack = resourceReadBack ?? new RNAssistant.Core.Models.ResourceMutationReadBack[0];
            Recovery = recovery;
            if (waitTimedOut && (outcome != ToolExecutionOutcome.Ok || context.Policy.MayHaveSideEffects ||
                context.Policy.RequiresConfirmation || context.Policy.IndependentLocalRead ||
                context.Policy.Policy == null || context.Policy.Policy.EvidenceEligibility != EvidenceEligibility.None ||
                Evidence.Effect != ToolEffectEvidence.None || awaitingUser || resourceEffect != null || authorityCommitId != null ||
                ResourceEvidence.Count != 0 || ResourceReadBack.Count != 0))
                throw new ArgumentException("A timed-out wait requires a read policy and no effect or resource evidence.", nameof(waitTimedOut));
            WaitTimedOut = waitTimedOut;
        }

        public ToolExecutionRecord WithAuthorityCommit(RNAssistant.Core.Models.ResourceAuthorityCommit commit,
            bool appendResultResources = true)
        {
            if (commit == null) return this;
            var committedResult = Result == null ? null : new RNAssistant.Core.Tools.Contracts.ToolResult(
                Result.Status, Result.Message, Result.SourceRead == null ? Result.DataJson : null, appendResultResources ? Result.Resources.Concat(commit.HeadChanges
                    .Where(change => change.After.Knowledge == RNAssistant.Core.Models.HeadKnowledge.Known)
                    .Select(change => change.After.Revision)).GroupBy(reference => reference.Uri + "@" + reference.Revision)
                    .Select(group => group.First()) : Result.Resources, Result.SourceRead);
            return new ToolExecutionRecord(Context, Outcome, CompletedUtc, Message, ModelResultJson,
                MayHaveDispatched, PendingId, AwaitingUser, ToolStepsConsumed, DocumentRuntimeId, Evidence,
                committedResult, PreparedStateJson, ConfirmationDataJson, ResourceEvidence, commit.Effect, commit.CommitId,
                ResourceReadBack, Recovery, WasCancelled, WaitTimedOut);
        }
    }
}
