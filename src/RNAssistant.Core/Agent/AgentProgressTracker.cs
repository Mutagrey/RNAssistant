using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Tools;

namespace RNAssistant.Core.Agent
{
    // Request-local projection of accepted terminal facts. No tool names, domain
    // arguments or result JSON shapes are interpreted by the kernel.
    internal sealed class AgentProgressTracker
    {
        private sealed class Failure
        {
            internal int Attempts;
            internal ToolRecoveryContract Recovery;
            internal string Message;
            internal string AdmissionRevision;
        }
        private sealed class PendingInspection
        {
            internal ResourceIdentity Target;
            internal string View;
            internal ToolOperationReference Operation;
            internal DateTime? AfterUtc;
            internal bool ManualVerification;
            internal bool InspectionUnavailable;
        }
        private readonly List<PendingInspection> _inspections = new List<PendingInspection>();
        private readonly HashSet<string> _unknown = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _opaqueUnknown = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, ToolExecutionProgress> _nativeUnknown =
            new Dictionary<string, ToolExecutionProgress>(StringComparer.Ordinal);
        private readonly Dictionary<string, Failure> _failures = new Dictionary<string, Failure>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _seenResults = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _unchanged = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, ResourceIdentity[]> _mutableReadTargets = new Dictionary<string, ResourceIdentity[]>(StringComparer.Ordinal);
        private int _rejectedSteps;
        private bool _stepRejected;
        private bool _stepDispatched;

        // Count model responses, not calls in a read batch. A rejected call must
        // reach the model before it can be judged to have ignored that feedback.
        internal void BeginStep()
        {
            _rejectedSteps = _stepRejected && !_stepDispatched ? _rejectedSteps + 1 : 0;
            _stepRejected = _stepDispatched = false;
        }

        internal bool RecoveryIgnored => _stepRejected && !_stepDispatched && _rejectedSteps >= 2;

        // Equal results are a planning signal, not proof of unsafe replay. Live
        // reads and new authorized actions still pass the normal runtime gates.
        // Rebuild this advisory from the same terminal facts on continuation.
        internal string NoProgressFeedback => _unchanged.Values.Any(count => count >= 3)
            ? "Identical calls have returned the same observable result at least three times. Reuse current evidence or change the approach unless the task requires another live observation or a new authorized action. Existing recovery and uncertain-effect restrictions still apply."
            : null;

        internal void ObserveUserInput()
        {
            // New instructions can require revisiting identical observations.
            // They never resolve uncertain dispatch or a failed-call recovery.
            _seenResults.Clear(); _unchanged.Clear();
            _rejectedSteps = 0;
            _stepRejected = _stepDispatched = false;
        }

        // A workflow floor, not proof that the requested state was achieved.
        // Reconstructed from terminal facts; never clears unknown replay guards.
        internal bool InspectionRequired => _inspections.Count != 0;
        internal bool RequiresManualInspection => InspectionRequired && _inspections.All(item =>
            (item.ManualVerification || item.InspectionUnavailable) && item.Operation == null);
        internal string InspectionGuidance => RequiresManualInspection ? ModelProtocolWire.ManualInspectionGuidance : ModelProtocolWire.UnknownEffectGuidance;

        internal void RetainReplayGuard(ToolCall call, ToolExecutionProgress progress)
        {
            if (progress == null) return;
            if (progress.Outcome != ToolExecutionOutcome.Unknown || progress.OpaqueActionCompleted)
                throw new InvalidOperationException("A replay guard must identify an unresolved dispatch.");
            var key = Signature(call);
            _unknown.Add(key);
            if (progress.Operation != null) _nativeUnknown[key] = progress;
            else _nativeUnknown.Remove(key);
            if (progress.OpaqueAction) _opaqueUnknown.Add(key);
        }

        internal bool CanDispatch(ToolCall call, out string reason, out string message, out int delayMilliseconds,
            ToolPolicySnapshot policy = null)
        {
            reason = message = null; delayMilliseconds = 0;
            var key = Signature(call);
            if (_unknown.Contains(key))
            {
                // An opaque action can run again only through a fresh, explicit
                // confirmation. Auto-confirmed policies keep the replay guard.
                if (_opaqueUnknown.Contains(key) && policy?.RequiresConfirmation == true &&
                    policy.Policy?.ExecutionClass == ToolExecutionClass.OpaqueAction) return true;
                reason = "repeated_unknown_tool_call";
                message = "This call was not dispatched: the previous identical call may have had an effect. Inspect its actual state or choose another operation; do not repeat the uncertain effect.";
                return false;
            }
            Failure previous;
            if (!_failures.TryGetValue(key, out previous)) return true;
            if (previous.Recovery?.RetryPolicy == ToolRetryPolicy.FreshContinuation && policy?.HasLiveContinuation == true ||
                previous.Recovery?.RetryPolicy == ToolRetryPolicy.MatchingSearch && policy?.HasMatchingSearch == true)
            {
                _failures.Remove(key);
                return true;
            }
            var admission = policy?.AdmissionRevision ?? policy?.Revision;
            // A new tool catalog can repair an admission refusal. An observed
            // mismatch needs a verified change of the target itself.
            if (previous.Recovery?.RetryPolicy == ToolRetryPolicy.Replan &&
                previous.Recovery.FailureKind != ToolFailureKind.PostconditionNotMet &&
                previous.AdmissionRevision != null && admission != null && previous.AdmissionRevision != admission)
            {
                _failures.Remove(key);
                return true; // The normal runtime still checks exposure, policy and live bindings.
            }
            if (previous.Recovery?.RetryPolicy == ToolRetryPolicy.RetryLater &&
                previous.Recovery.FailureKind != ToolFailureKind.BusyNoEffect && previous.Attempts < 3)
            {
                delayMilliseconds = 250 * previous.Attempts;
                return true;
            }
            reason = "repeated_tool_failure";
            message = "This call was not dispatched: the same call already failed without relevant progress. Choose another tool, correct the input or satisfy its recovery before retrying. Previous error: " + previous.Message;
            return false;
        }

        internal void Observe(ToolCall call, ToolExecutionProgress progress, string message,
            IEnumerable<ResourceEvidence> evidence, ResourceEffect effect, IEnumerable<ResourceRef> resources = null)
        {
            if (progress == null || progress.Outcome == ToolExecutionOutcome.AwaitingConfirmation) return;
            if (progress.Outcome == ToolExecutionOutcome.NotDispatched) { _stepRejected = true; return; }
            _stepDispatched = true;
            var key = Signature(call);
            if (progress.Outcome == ToolExecutionOutcome.Unknown)
            {
                if (!progress.OpaqueActionCompleted)
                {
                    _unknown.Add(key);
                    if (progress.Operation != null) _nativeUnknown[key] = progress;
                    else _nativeUnknown.Remove(key);
                    if (progress.OpaqueAction) _opaqueUnknown.Add(key);
                }
                // A partial batch only owes inspection for its uncertain members.
                // Older terminals may retain the exact source without a child effect.
                var affected = effect?.Targets?.Count > 0
                    ? effect.Targets.Where(item => item.Status == ResourceTargetStatus.Unknown)
                        .SelectMany(item => item.Effect?.Impacts.Count > 0
                            ? item.Effect.Impacts.Select(impact => impact.Identity)
                            : new[] { item.Source?.Identity }).Where(identity => identity != null)
                    : (effect?.Impacts ?? new ResourceImpact[0]).Select(impact => impact.Identity);
                var targets = affected
                    .Concat(progress.Recovery?.ResourceIdentity == null ? new ResourceIdentity[0] :
                        new[] { progress.Recovery.ResourceIdentity }).Distinct().ToArray();
                // Native work owns an exact status scope, not a whole-table scan.
                if (progress.Operation != null) targets = new[] { progress.Operation.StatusResource };
                else if (progress.Recovery?.ReadScope == ToolRecoveryReadScope.Whole)
                    targets = new[] { progress.Recovery.ResourceIdentity };
                // Earlier identical reads describe the state BEFORE this possible
                // effect. Permit fresh inspection; immutable/schema repetitions
                // remain advisory, while failed calls and the uncertain operation's
                // replay guard are not released.
                foreach (var read in _mutableReadTargets)
                    if (targets.Length == 0 || read.Value.Any(target => targets.Contains(target)))
                    {
                        _unchanged.Remove(read.Key);
                        _seenResults.Remove(read.Key);
                    }
                // Opaque impacts invalidate potentially affected caches; they are
                // not a finite read-back contract. Document/subtree invalidation
                // must not become an impossible full-resource finish requirement.
                if (!progress.OpaqueAction)
                {
                    if (targets.Length == 0) targets = new ResourceIdentity[] { null };
                    foreach (var target in targets)
                    {
                        var recovery = progress.Recovery;
                        var exact = target != null && target.Equals(recovery?.ResourceIdentity);
                        if (exact && progress.Operation == null && evidence != null && evidence.Any(recovery.MatchesInspection))
                            continue;
                        _inspections.Add(new PendingInspection { Target = target, AfterUtc = progress.CompletedUtc,
                            Operation = progress.Operation, ManualVerification = progress.ManualVerificationRequired || target == null,
                            InspectionUnavailable = exact && recovery.FailureKind == ToolFailureKind.InspectionUnavailable,
                            View = progress.Operation != null ? progress.Operation.StatusView :
                                exact ? recovery.View : null });
                    }
                }
                if (!progress.OpaqueActionCompleted) return;
                // A new model-proposed invocation after normal return is allowed
                // by policy. Equal results advise planning; run limits still apply.
            }
            var observations = (evidence ?? new ResourceEvidence[0]).Where(e => e != null).ToArray();
            if (progress.IndependentLocalRead)
            {
                foreach (var pending in _inspections.Where(item => item.Target != null && item.Operation == null))
                {
                    if ((progress.Recovery?.FailureKind == ToolFailureKind.InspectionUnavailable &&
                        pending.Target.Equals(progress.Recovery.ResourceIdentity)) ||
                        observations.Any(item => item.ScopeId.Kind == "file" && pending.Target.Equals(item.Resource.Identity) &&
                            !item.Immutable && !item.Complete && item.ReadMetadata?.RequestedCoverage?.Kind == ResourceCoverageKinds.Whole &&
                            item.ObservedAt > pending.AfterUtc))
                        pending.InspectionUnavailable = true;
                }
            }
            if (progress.ObservedAfterInput)
            {
                _unchanged.Clear();
                _seenResults.Clear();
            }
            if (progress.Outcome == ToolExecutionOutcome.Ok)
                foreach (var observed in observations.Where(item => item.OperationObservation != null &&
                    (progress.IndependentLocalRead || item.OperationObservation.BrowserInspectionComplete)))
                    ObserveOperationResolution(observed);
            if (progress.Outcome == ToolExecutionOutcome.Error)
            {
                Failure previous;
                if (!_failures.TryGetValue(key, out previous)) _failures.Add(key, previous = new Failure());
                previous.Attempts++; previous.Recovery = progress.Recovery; previous.Message = message;
                previous.AdmissionRevision = progress.AdmissionRevision;
                if (progress.Recovery?.RetryPolicy == ToolRetryPolicy.RefreshRequired &&
                    progress.Recovery.ResourceIdentity != null)
                    foreach (var read in _mutableReadTargets.Where(read => read.Value.Contains(progress.Recovery.ResourceIdentity)))
                    {
                        _unchanged.Remove(read.Key);
                        _seenResults.Remove(read.Key);
                    }
                if (progress.Recovery?.RetryPolicy == ToolRetryPolicy.RefreshRequired && progress.Recovery.IsSatisfiedBy(observations, null))
                    _failures.Remove(key);
                else return;
            }
            if (progress.Outcome == ToolExecutionOutcome.Ok && progress.IndependentLocalRead)
            {
                var mutable = observations.Where(observation => !observation.Immutable)
                    .Select(observation => observation.Resource.Identity).Distinct().ToArray();
                if (mutable.Length > 0) _mutableReadTargets[key] = mutable;
                else _mutableReadTargets.Remove(key);
            }
            if (progress.Outcome == ToolExecutionOutcome.Ok && progress.IndependentLocalRead)
                _inspections.RemoveAll(pending => !pending.ManualVerification && pending.Target != null && pending.AfterUtc.HasValue &&
                    observations.Any(observation => pending.Target.Equals(observation.Resource.Identity) &&
                        (pending.View == null || string.Equals(pending.View, observation.View, StringComparison.Ordinal)) &&
                        !observation.Immutable && observation.ObservedAt > pending.AfterUtc.Value &&
                        observation.Complete && observation.Coverage.Kind == ResourceCoverageKinds.Whole));
            var discovered = progress.Outcome == ToolExecutionOutcome.Ok ? ResourceFindPage.DeliveredReferences(call.Name, resources) : null;
            foreach (var pair in _failures.ToArray())
                if ((progress.Outcome == ToolExecutionOutcome.Ok || pair.Value.Recovery?.RequiresSameRun != true) &&
                    pair.Value.Recovery?.IsSatisfiedBy(observations, effect, discovered) == true)
                    _failures.Remove(pair.Key);
            if (effect != null && (effect.Outcome == ResourceEffectOutcome.VerifiedChanged ||
                effect.Outcome == ResourceEffectOutcome.Restored || effect.Outcome == ResourceEffectOutcome.ExternalDriftObserved))
            {
                _unchanged.Clear(); _seenResults.Clear();
                return;
            }
            // Equal timeout receipts describe separate elapsed wait intervals,
            // not rereading one unchanged snapshot. Do not count them as unchanged
            // results; waiting neither inspects nor repairs effects.
            if (progress.WaitTimedOut) return;
            var resultFingerprint = effect?.Outcome == ResourceEffectOutcome.VerifiedNoChange
                ? "verified-no-change" : progress.ResultFingerprint;
            if (string.IsNullOrEmpty(resultFingerprint)) return;
            var observationKey = string.Join("\n", observations.Select(e => e.Resource.Uri + "@" + e.Resource.Revision +
                ":" + e.View + ":" + JsonConvert.SerializeObject(e.Coverage)).OrderBy(x => x, StringComparer.Ordinal));
            var fingerprint = resultFingerprint + "\n" + observationKey;
            string previousResult;
            if (!_seenResults.TryGetValue(key, out previousResult) || previousResult != fingerprint)
            {
                _seenResults[key] = fingerprint;
                _unchanged.Clear(); // New information is progress, including read-only work.
                return;
            }
            int previousCount;
            var repeats = _unchanged.TryGetValue(key, out previousCount) ? previousCount + 1 : 2;
            _unchanged[key] = repeats;
        }

        internal ToolOperationReference PendingNativeOperation(ToolCall call)
        {
            ToolExecutionProgress pending;
            return _nativeUnknown.TryGetValue(Signature(call), out pending) ? pending.Operation : null;
        }

        internal void ObserveOperationResolution(ResourceEvidence evidence)
        {
            var observation = evidence?.OperationObservation;
            if (observation == null) return;
            var key = observation.Operation.CallSignature;
            ToolExecutionProgress pending;
            if (!_nativeUnknown.TryGetValue(key, out pending) || !observation.Resolves(pending, evidence)) return;
            if (observation.SafeToInvokeAgain) { _unknown.Remove(key); _opaqueUnknown.Remove(key); }
            _nativeUnknown.Remove(key);
            _inspections.RemoveAll(item => item.Operation != null && item.Operation.Matches(pending.Operation));
        }

        internal void Restore(IEnumerable<AgentMessage> messages)
        {
            var calls = new Dictionary<string, ToolCall>(StringComparer.Ordinal);
            foreach (var message in messages)
            {
                if (message.Kind == AgentMessageKind.User) ObserveUserInput();
                if (message.Kind == AgentMessageKind.Assistant) BeginStep();
                foreach (var call in message.ToolCalls) calls[call.Id] = call;
                ToolCall completed;
                if (message.Kind == AgentMessageKind.ToolResult && calls.TryGetValue(message.ToolCallId, out completed))
                    Observe(completed, message.Progress, message.Text, message.ResourceEvidence, message.ResourceEffect, message.ResourceRefs);
            }
        }

        internal static string Signature(ToolCall call)
        { return call.Name + "\n" + ToolPackSnapshot.JsonFingerprint(call.ArgumentsJson); }

    }
}
