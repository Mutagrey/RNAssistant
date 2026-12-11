using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Core.Models;
using System.Linq;

namespace RNAssistant.Core.Tools
{
    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum ToolFailureKind
    {
        RejectedNoEffect,
        ConflictNoEffect,
        BusyNoEffect,
        ToolDefect,
        UnconfirmedEffect,
        InspectionUnavailable,
        PostconditionNotMet
    }

    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum ToolRetryPolicy
    {
        None,
        Replan,
        RefreshRequired,
        RetryLater,
        ChangeRequired,
        FreshContinuation,
        MatchingSearch,
        DiscoveryRequired,
        ControlRequired
    }

    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public enum ToolRecoveryReadScope
    {
        None,
        Whole,
        RelevantLines
    }

    public interface IReplacementSearchOwner
    {
        bool HasMatchingSearch(Newtonsoft.Json.Linq.JObject arguments);
    }

    public interface IToolContinuationOwner
    {
        bool OwnsResult(string runId, string callId);
        bool CanContinue(IDictionary<string, object> arguments);
    }

    public sealed class ToolRecoveryContract
    {
        public ToolFailureKind FailureKind { get; private set; }
        public ToolRetryPolicy RetryPolicy { get; private set; }
        internal bool RequiresSameRun => RetryPolicy == ToolRetryPolicy.DiscoveryRequired || RetryPolicy == ToolRetryPolicy.ControlRequired;
        public ResourceIdentity ResourceIdentity { get; private set; }
        public string View { get; private set; }
        public string SemanticTarget { get; private set; }
        public string CurrentContent { get; private set; }
        public bool CurrentContentComplete { get; private set; }
        public string Diff { get; private set; }
        public ToolRecoveryReadScope ReadScope { get; private set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string InspectionEvidenceId { get; private set; }
        // Exact dependency versions of the failed observation. Runtime-only;
        // semantic targets, not these references, are delivered to the model.
        public IReadOnlyList<ResourceRef> ChangeDependencies { get; private set; }

        [Newtonsoft.Json.JsonConstructor]
        public ToolRecoveryContract(ToolFailureKind failureKind, ToolRetryPolicy retryPolicy,
            ResourceIdentity resourceIdentity = null, string view = null,
            string semanticTarget = null, string currentContent = null,
            bool currentContentComplete = false, string diff = null,
            IEnumerable<ResourceRef> changeDependencies = null,
            ToolRecoveryReadScope readScope = ToolRecoveryReadScope.None, string inspectionEvidenceId = null)
        {
            if (!Enum.IsDefined(typeof(ToolFailureKind), failureKind))
                throw new ArgumentOutOfRangeException(nameof(failureKind));
            if (!Enum.IsDefined(typeof(ToolRetryPolicy), retryPolicy))
                throw new ArgumentOutOfRangeException(nameof(retryPolicy));
            if (!Enum.IsDefined(typeof(ToolRecoveryReadScope), readScope) ||
                readScope != ToolRecoveryReadScope.None &&
                (resourceIdentity == null || string.IsNullOrWhiteSpace(semanticTarget)))
                throw new ArgumentException("A recovery read requires an exact state and semantic target.");
            if (failureKind == ToolFailureKind.PostconditionNotMet &&
                (retryPolicy != ToolRetryPolicy.Replan || resourceIdentity == null))
                throw new ArgumentException("An observed mismatch requires replanning against the exact affected resource.");
            if (failureKind == ToolFailureKind.ConflictNoEffect &&
                (resourceIdentity == null || string.IsNullOrWhiteSpace(view) ||
                 string.IsNullOrWhiteSpace(semanticTarget)))
                throw new ArgumentException("A conflict requires exact runtime identity, view and semantic target.");
            if (retryPolicy == ToolRetryPolicy.Replan && resourceIdentity != null &&
                string.IsNullOrWhiteSpace(semanticTarget))
                throw new ArgumentException("State-dependent replanning requires a semantic target.");
            if ((retryPolicy == ToolRetryPolicy.DiscoveryRequired || retryPolicy == ToolRetryPolicy.ControlRequired) &&
                (failureKind != ToolFailureKind.RejectedNoEffect ||
                resourceIdentity == null || string.IsNullOrWhiteSpace(semanticTarget)))
                throw new ArgumentException("Recovery requires the exact target of the refused call.");
            if (currentContent != null && currentContent.Length > 16384)
                throw new ArgumentException("Recovery content exceeds the bounded model projection.", nameof(currentContent));
            if (diff != null && diff.Length > 8192)
                throw new ArgumentException("Recovery diff exceeds the bounded model projection.", nameof(diff));
            var dependencies = (changeDependencies ?? new ResourceRef[0]).Take(33).ToArray();
            if (retryPolicy == ToolRetryPolicy.ChangeRequired)
            {
                if (dependencies.Length < 1 || dependencies.Length > 32 ||
                    dependencies.Any(item => item == null || !item.IsExact) ||
                    dependencies.Select(item => item.Uri).Distinct(StringComparer.Ordinal).Count() != dependencies.Length ||
                    resourceIdentity != null || string.IsNullOrWhiteSpace(semanticTarget))
                    throw new ArgumentException("Change recovery requires 1–32 distinct exact dependencies and a semantic target.");
            }
            else if (dependencies.Length != 0)
                throw new ArgumentException("Change dependencies require ChangeRequired recovery.");
            FailureKind = failureKind;
            RetryPolicy = retryPolicy;
            ResourceIdentity = resourceIdentity;
            View = view;
            SemanticTarget = semanticTarget;
            CurrentContent = currentContent;
            CurrentContentComplete = currentContentComplete;
            Diff = diff;
            ReadScope = readScope;
            if (inspectionEvidenceId != null && (failureKind != ToolFailureKind.UnconfirmedEffect ||
                retryPolicy != ToolRetryPolicy.None || readScope != ToolRecoveryReadScope.Whole ||
                string.IsNullOrWhiteSpace(inspectionEvidenceId)))
                throw new ArgumentException("Post-dispatch inspection requires an exact observation and an uncertain effect.");
            InspectionEvidenceId = inspectionEvidenceId;
            ChangeDependencies = Array.AsReadOnly(dependencies.Select(item => item.Copy()).ToArray());
        }

        internal ToolRecoveryContract InspectCurrent(Func<ResourceEvidence> read, out ResourceEvidence observed, out string detail)
        {
            observed = null;
            try
            {
                var candidate = ToolReadBackTiming.Measure(read);
                if (IsWholeObservation(candidate) && candidate.Payload != null && !string.IsNullOrWhiteSpace(candidate.EvidenceId))
                    observed = candidate;
                detail = observed == null ? "Whole-resource inspection was incomplete." :
                    "Runtime inspected the current state. Compare it with the requested change.";
            }
            catch (Exception error)
            {
                // Observation failure must preserve the already published uncertain outcome.
                var reason = error.Message;
                detail = "Current state inspection failed. " + (reason.Length <= 512 ? reason : reason.Substring(0, 512));
            }
            return new ToolRecoveryContract(observed == null ? ToolFailureKind.InspectionUnavailable :
                ToolFailureKind.UnconfirmedEffect, ToolRetryPolicy.None, ResourceIdentity, View, SemanticTarget,
                readScope: ToolRecoveryReadScope.Whole, inspectionEvidenceId: observed?.EvidenceId);
        }

        private bool IsWholeObservation(ResourceEvidence evidence)
        {
            return evidence != null && !evidence.Immutable && evidence.Complete && evidence.Resource.IsExact &&
                evidence.Coverage.Kind == ResourceCoverageKinds.Whole && evidence.View == View &&
                ResourceIdentity.Equals(evidence.Resource.Identity);
        }

        public bool MatchesInspection(ResourceEvidence evidence)
        {
            return InspectionEvidenceId != null && evidence?.EvidenceId == InspectionEvidenceId && IsWholeObservation(evidence);
        }

        public bool IsSatisfiedBy(ResourceEvidence evidence)
        {
            if (ResourceIdentity == null || evidence == null) return false;
            if (RetryPolicy == ToolRetryPolicy.ControlRequired)
                return evidence.BrowserInputAvailable && ResourceIdentity.Equals(evidence.BrowserObservationSource()?.Identity);
            if (RetryPolicy == ToolRetryPolicy.DiscoveryRequired || evidence.View != View) return false;
            if (RetryPolicy == ToolRetryPolicy.RefreshRequired && evidence.BrowserOrigin == BrowserObservationOrigin.ExplicitRead &&
                ResourceIdentity.Equals(evidence.BrowserObservationSource()?.Identity))
                return true;
            return (evidence.Complete && evidence.Coverage.Kind == ResourceCoverageKinds.Whole ||
                    ReadScope == ToolRecoveryReadScope.RelevantLines && evidence.Coverage.Kind == ResourceCoverageKinds.CharacterRange) &&
                ResourceIdentity.Equals(evidence.Resource.Identity);
        }

        public bool IsSatisfiedBy(IEnumerable<ResourceEvidence> observations, ResourceEffect effect,
            IEnumerable<ResourceRef> discovered = null)
        {
            if (RetryPolicy == ToolRetryPolicy.DiscoveryRequired)
                return discovered != null && discovered.Any(reference => reference?.IsExact == true && reference.Uri == ResourceIdentity.Uri);
            if (RetryPolicy == ToolRetryPolicy.ControlRequired)
                return observations != null && observations.Any(IsSatisfiedBy);
            if (RetryPolicy == ToolRetryPolicy.ChangeRequired)
            {
                // A fresh read, unrelated write, no-op or uncertain effect is not
                // a repair. Exact read-back must prove a new dependency revision.
                return effect != null && (effect.Outcome == ResourceEffectOutcome.VerifiedChanged ||
                    effect.Outcome == ResourceEffectOutcome.Restored) &&
                    effect.Impacts.Any(impact => impact.Relation == ResourceImpactRelation.Exact &&
                        impact.Coverage?.Kind == ResourceCoverageKinds.Whole &&
                        impact.Before?.IsExact == true && impact.After?.IsExact == true &&
                        impact.Identity.Equals(impact.Before.Identity) && impact.Identity.Equals(impact.After.Identity) &&
                        impact.Before.Revision != impact.After.Revision &&
                        ChangeDependencies.Any(dependency => dependency.Identity.Equals(impact.Identity) &&
                            dependency.Revision != impact.After.Revision));
            }
            // The owner can name the logical state behind a validation refusal,
            // including an absent state with no revision yet. Only a subsequent
            // verified change of that exact state permits the same call again.
            if (RetryPolicy == ToolRetryPolicy.Replan)
                return ResourceIdentity != null && effect != null &&
                    (effect.Outcome == ResourceEffectOutcome.VerifiedChanged || effect.Outcome == ResourceEffectOutcome.Restored) &&
                    effect.Impacts.Any(impact => impact.Identity.Equals(ResourceIdentity) &&
                        (FailureKind != ToolFailureKind.PostconditionNotMet || impact.Relation == ResourceImpactRelation.Exact));
            if (RetryPolicy != ToolRetryPolicy.RefreshRequired || ResourceIdentity == null) return false;
            return (observations ?? new ResourceEvidence[0]).Any(IsSatisfiedBy) ||
                effect != null && (effect.Outcome == ResourceEffectOutcome.VerifiedChanged ||
                    effect.Outcome == ResourceEffectOutcome.Restored || effect.Outcome == ResourceEffectOutcome.ExternalDriftObserved) &&
                effect.Impacts.Any(impact => impact.Identity.Equals(ResourceIdentity));
        }

        public Newtonsoft.Json.Linq.JObject ModelProjection()
        {
            var result = new Newtonsoft.Json.Linq.JObject
            {
                ["failureKind"] = FailureKind.ToString(),
                ["retryPolicy"] = (FailureKind == ToolFailureKind.BusyNoEffect ? ToolRetryPolicy.None : RetryPolicy).ToString()
            };
            if (!string.IsNullOrWhiteSpace(SemanticTarget)) result["target"] = SemanticTarget;
            if (!string.IsNullOrWhiteSpace(View)) result["representation"] = View;
            if (CurrentContent != null)
            {
                result["currentContent"] = CurrentContent;
                result["currentContentComplete"] = CurrentContentComplete;
            }
            if (!string.IsNullOrWhiteSpace(Diff)) result["changesSinceObservation"] = Diff;
            if (ReadScope != ToolRecoveryReadScope.None)
                result["readScope"] = ReadScope == ToolRecoveryReadScope.Whole ? "whole" : "relevant_lines";
            if (InspectionEvidenceId != null) result["inspection"] = "current_state_observed";
            return result;
        }
    }

    public interface IWaitingToolHandler
    {
        Task<ToolHandlerResult> CompleteWaitAsync(ToolHandlerContext context, AgentWaitCondition condition, CancellationToken cancellationToken);
    }

    public interface IToolHandler
    {
        Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken cancellationToken);
    }

    public interface IReadOnlyToolHandler : IToolHandler { }
    public interface IManagedMutationToolHandler : IToolHandler { }

    // The mutation journal must publish Unknown before a fresh live observation.
    internal interface IPostMutationInspection
    {
        ResourceEvidence Inspect(ToolRecoveryContract target, CancellationToken token);
    }
    // Trusted built-in planning handlers, including host-gated wrappers. This
    // marker grants an exception only with the exact planning id and binding.
    public interface IPlanningArtifactToolHandler : IManagedMutationToolHandler { }
    public interface IOpaqueActionToolHandler : IToolHandler { }

    // Preparation may read and validate live state, but it must not dispatch an
    // effect. Its opaque bounded state is persisted with the pending call and is
    // supplied back to the same exact handler only after confirmation.
    public interface IPreparableToolHandler : IToolHandler
    {
        Task<ToolPreparationResult> PrepareAsync(ToolHandlerContext context, CancellationToken cancellationToken);
    }

    public delegate Task<ToolExecutionRecord> PreparedTargetExecutor(IToolHandler owner,
        IDictionary<string, object> arguments, string state, int index, CancellationToken token);

    public sealed class ToolHandlerContext
    {
        private int _dispatchPossible;
        private int _lastDispatchedTarget = -1;
        private readonly Action _onDispatchPossible;
        private readonly Action<ToolHandlerResult> _onCompleted;
        private readonly PreparedTargetExecutor _executeTarget;
        public ToolExecutionContext Execution { get; private set; }
        public IDictionary<string, object> Arguments { get; private set; }
        public string PreparedStateJson { get; private set; }
        // Internal domain intent; never changes the accepted call or its exact runtime policy.
        public string DomainOperation { get; private set; }
        public bool MayHaveDispatched { get { return Volatile.Read(ref _dispatchPossible) != 0; } }

        public ToolHandlerContext(ToolExecutionContext execution, IDictionary<string, object> arguments,
            string preparedStateJson = null, Action onDispatchPossible = null,
            Action<ToolHandlerResult> onCompleted = null, string domainOperation = null, PreparedTargetExecutor executeTarget = null)
        {
            Execution = execution ?? throw new ArgumentNullException(nameof(execution));
            Arguments = ToolArgumentNormalizer.NormalizeDictionary(arguments ?? throw new ArgumentNullException(nameof(arguments)));
            PreparedStateJson = preparedStateJson;
            DomainOperation = domainOperation ?? execution.Call.Name;
            _onDispatchPossible = onDispatchPossible;
            _onCompleted = onCompleted;
            _executeTarget = executeTarget;
        }

        public Task<ToolExecutionRecord> ExecuteTargetAsync(IToolHandler owner, IDictionary<string, object> arguments,
            string state, int index, CancellationToken token)
        {
            if (_executeTarget == null) throw new InvalidOperationException("Prepared targets require ToolRuntime execution.");
            return _executeTarget(owner, arguments, state, index, token);
        }

        internal bool TargetMayHaveDispatched(int index) { return Volatile.Read(ref _lastDispatchedTarget) == index; }
        internal void MarkTargetDispatchPossible(int index)
        {
            MarkDispatchPossible();
            Volatile.Write(ref _lastDispatchedTarget, index);
        }

        // Domain owners call this while their guard/read-back gate is still held.
        // The callback publishes authority before the owner may release that gate.
        public ToolHandlerResult Complete(ToolHandlerResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (_onCompleted != null) _onCompleted(result);
            return result;
        }

        public void CompleteFailure(Exception error)
        {
            Complete(new ToolHandlerResult(MayHaveDispatched
                ? ToolResult.Unknown(error.Message) : ToolResult.Error(error.Message),
                MayHaveDispatched ? ToolEffectEvidence.Unknown : ToolEffectEvidence.None));
        }

        // A handler must mark this before the first possible effect, not after
        // awaiting an operation whose failure could have hidden its dispatch.
        public void MarkDispatchPossible()
        {
            if (Interlocked.CompareExchange(ref _dispatchPossible, 1, 0) != 0) return;
            try
            {
                if (_onDispatchPossible != null) _onDispatchPossible();
            }
            catch
            {
                Interlocked.Exchange(ref _dispatchPossible, 0);
                throw;
            }
        }
    }

    public sealed class ToolPreparationResult
    {
        public IReadOnlyList<ResourceEvidence> ResourceEvidence { get; private set; }
        public PatchTargetPlan PatchTarget { get; private set; }
        public PatchDiagnostic PatchDiagnostic { get; private set; }
        public const int MaxPreparedStateChars = 131072;
        public const int MaxConfirmationDataChars = 32768;

        public ToolResult Result { get; private set; }
        public string PreparedStateJson { get; private set; }
        public ToolRecoveryContract Recovery { get; private set; }

        public ToolPreparationResult(ToolResult result, string preparedStateJson = null,
            ToolRecoveryContract recovery = null, PatchTargetPlan patchTarget = null, PatchDiagnostic patchDiagnostic = null,
            IEnumerable<ResourceEvidence> resourceEvidence = null)
        {
            ResourceEvidence = Array.AsReadOnly((resourceEvidence ?? new ResourceEvidence[0]).ToArray());
            PatchTarget = patchTarget; PatchDiagnostic = patchDiagnostic;
            Result = result ?? throw new ArgumentNullException(nameof(result));
            if (result.Status == ToolResultStatus.Ok && string.IsNullOrWhiteSpace(preparedStateJson))
                throw new ArgumentException("Successful preparation requires opaque state.", nameof(preparedStateJson));
            if (result.Status != ToolResultStatus.Ok && preparedStateJson != null)
                throw new ArgumentException("Failed preparation cannot authorize prepared state.", nameof(preparedStateJson));
            if (preparedStateJson != null && preparedStateJson.Length > MaxPreparedStateChars)
                throw new ArgumentException("Prepared state exceeds the runtime bound.", nameof(preparedStateJson));
            if (result.Status == ToolResultStatus.Ok && recovery != null)
                throw new ArgumentException("Successful preparation cannot require recovery.", nameof(recovery));
            if (result.DataJson != null && result.DataJson.Length > MaxConfirmationDataChars)
                throw new ArgumentException("Confirmation data exceeds the runtime bound.", nameof(result));
            Result = result;
            PreparedStateJson = preparedStateJson;
            Recovery = recovery;
        }
    }

    public sealed class ToolHandlerResult
    {
        public ToolResult Result { get; private set; }
        public ToolEffectEvidence Effect { get; private set; }
        public bool AwaitingUser { get; private set; }
        public IReadOnlyList<ResourceEvidence> ResourceEvidence { get; private set; }
        public IReadOnlyList<ResourceMutationReadBack> ResourceReadBack { get; private set; }
        public ToolRecoveryContract Recovery { get; private set; }
        public ResourceAuthorityCommit AuthorityCommit { get; private set; }
        public ResourceEffect ResourceEffect { get; private set; }
        public bool InvocationCompleted { get; private set; }
        // A real bounded event wait reached its deadline. This is runtime
        // progress metadata, not a model claim or evidence of task completion.
        public bool WaitTimedOut { get; private set; }
        public AgentWaitCondition WaitCondition { get; private set; }

        public ToolHandlerResult(ToolResult result, ToolEffectEvidence effect = ToolEffectEvidence.Unreported,
            bool awaitingUser = false, IEnumerable<ResourceEvidence> resourceEvidence = null,
            IEnumerable<ResourceMutationReadBack> resourceReadBack = null,
            ToolRecoveryContract recovery = null, ResourceAuthorityCommit authorityCommit = null, ResourceEffect resourceEffect = null,
            bool invocationCompleted = false, bool waitTimedOut = false, AgentWaitCondition waitCondition = null)
        {
            Result = result ?? throw new ArgumentNullException(nameof(result));
            if (!Enum.IsDefined(typeof(ToolEffectEvidence), effect)) throw new ArgumentOutOfRangeException(nameof(effect));
            if (awaitingUser && result.Status != ToolResultStatus.Ok)
                throw new ArgumentException("Only a successful interaction can await user input.", nameof(awaitingUser));
            if (result.Status == ToolResultStatus.Ok && recovery != null)
                throw new ArgumentException("A successful result cannot require recovery.", nameof(recovery));
            if (invocationCompleted && result.Status != ToolResultStatus.Ok)
                throw new ArgumentException("Normal invocation completion requires an explicit successful return.", nameof(invocationCompleted));
            InvocationCompleted = invocationCompleted;
            Effect = effect;
            AwaitingUser = awaitingUser;
            ResourceEvidence = Array.AsReadOnly((resourceEvidence ?? new ResourceEvidence[0]).ToArray());
            ResourceReadBack = Array.AsReadOnly((resourceReadBack ?? new ResourceMutationReadBack[0]).ToArray());
            Recovery = recovery;
            if (authorityCommit != null && (result.Status != ToolResultStatus.Ok ||
                effect != ToolEffectEvidence.VerifiedChange || authorityCommit.Effect == null ||
                authorityCommit.Effect.Outcome != ResourceEffectOutcome.VerifiedChanged &&
                authorityCommit.Effect.Outcome != ResourceEffectOutcome.Restored))
                throw new ArgumentException("A direct authority commit requires a verified changed result.", nameof(authorityCommit));
            AuthorityCommit = authorityCommit;
            ResourceEffect = resourceEffect;
            if (waitTimedOut && (result.Status != ToolResultStatus.Ok || effect != ToolEffectEvidence.None ||
                awaitingUser || invocationCompleted || recovery != null || authorityCommit != null || resourceEffect != null ||
                ResourceEvidence.Count != 0 || ResourceReadBack.Count != 0))
                throw new ArgumentException("A timed-out wait must be a successful observation without effects or recovery.", nameof(waitTimedOut));
            if (waitCondition != null && (waitTimedOut || result.Status != ToolResultStatus.Ok || effect != ToolEffectEvidence.None ||
                awaitingUser || invocationCompleted || recovery != null || authorityCommit != null || resourceEffect != null ||
                ResourceEvidence.Count != 0 || ResourceReadBack.Count != 0 || result.Resources.Count != 0))
                throw new ArgumentException("Suspension cannot carry effects or a terminal result.");
            WaitCondition = waitCondition;
            WaitTimedOut = waitTimedOut;
        }
    }
}
