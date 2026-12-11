using RNAssistant.Application.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;
using RNAssistant.Office.WebView;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private sealed class HarnessBrowserActionSource : HarnessBrowserReadSource, IBrowserActionSource, IBrowserOpenSource
        {
            public IReadOnlyList<BrowserOpenableTarget> OpenableTargetsFor(BrowserOwnerScope owner) { return new[] { new BrowserOpenableTarget {
                Target = new BrowserTargetDescriptor { DisplayLocator = "/projects/workspace/source/index.html", OwnerScope = owner } } }; }
            public Task<BrowserPageStateDto> OpenAgentAsync(BrowserAgentOpenRequest request, Action dispatch, CancellationToken token) { throw new NotSupportedException(); }
            public void BlockAgentOpen(string operationId) { }
            internal int Dispatches, Preparations;
            internal Action BeforeDispatch, AfterDispatch;
            internal Action<BrowserActionEffect> OnPresent;
            internal BrowserActionEffect Effect = BrowserActionEffect.VerifiedChange;
            internal string Code = "browser_verified";
            internal bool Blocked;
            public void BlockActions(BrowserPageHandle target) { Blocked = true; }
            public void PresentResult(BrowserPageHandle target, string preparationId, BrowserActionEffect effect) { OnPresent?.Invoke(effect); }
            private string _prepared;
            internal BrowserActionRequest LastRequest;
            public Task PrepareAsync(BrowserPageHandle target, string revision, string preparationId,
                BrowserActionRequest request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); Preparations++;
                LastRequest = request;
                if (!target.Matches(Target) || revision != ExternalBrowserResourceProvider.Revision(Target, Content))
                    throw ExternalBrowserResourceProvider.Error("Read the page again.", "browser_observation_stale");
                _prepared = preparationId;
                return Task.CompletedTask;
            }
            public Task<BrowserActionResult> ActAsync(BrowserPageHandle target, string preparationId,
                Action beforeDispatch, CancellationToken token, bool navigation = false)
            {
                token.ThrowIfCancellationRequested();
                AssertTrue(target.Matches(Target) && preparationId == _prepared, "exact native preparation reaches dispatch");
                BeforeDispatch?.Invoke(); beforeDispatch(); Dispatches++; AfterDispatch?.Invoke();
                if (navigation && Effect == BrowserActionEffect.VerifiedChange)
                    Target = new BrowserPageHandle(target.ChatId, target.SessionId, target.DocumentGeneration + 1);
                var observation = ReadAsync(Target, token).GetAwaiter().GetResult();
                return Task.FromResult(new BrowserActionResult { Effect = Effect, Code = Code, NavigationTarget = navigation ? Target : null,
                    Inspection = new BrowserInspection { Observation = observation, Info = new BrowserReadInfo { Region = "Viewport", SemanticInputAvailable = true } } });
            }
        }

        private static void ExternalBrowserActionsUseDeliveredRead()
        {
            var input = new List<string>();
            var held = new List<string>();
            BrowserKeySequence.PressAsync("Enter", 1, () => {
                input.Add("focus"); return Task.FromResult(true);
            }, (phase, key, modifiers) => {
                input.Add(phase + ":" + key); return Task.CompletedTask;
            }, held, CancellationToken.None).GetAwaiter().GetResult();
            AssertTrue(input.SequenceEqual(new[] { "focus", "keyDown:Enter", "keyUp:Enter" }) && held.Count == 0,
                "one Enter uses the production keyboard sequence after non-activating focus");
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                AssertTrue(!executor.GetControllerTools().Any(tool => ExternalBrowserToolHandler.Owns(tool.Id)), "actions stay hidden without the native pilot");
                var session = NewSession(adapter);
                var source = new HarnessBrowserActionSource { Target = new BrowserPageHandle(session.Id, "page", 1) };
                executor.ExternalBrowserReadSource = source;
                ToolPreparationResult pendingPreparation = null;
                var runtime = executor.CreateNativeRuntime(session, executor.GetControllerTools().ToArray(),
                    new AppSettings(), ChatModes.Agent, false,
                    (context, prepared) => { pendingPreparation = prepared; return "pending"; });
                var journal = executor.ResourceAuthority.Mutations;
                BrowserActionEffect? presented = null;
                source.OnPresent = effect => {
                    AssertEqual(0, journal.Unresolved().Count, "presentation follows the published terminal");
                    presented = effect;
                };
                var sequence = 0;
                Func<string, object, IReadOnlyList<ResourceEvidence>, ToolExecutionRecord> execute = (name, arguments, evidence) => {
                    var step = "step-" + (++sequence);
                    var call = new ToolCall(Guid.NewGuid().ToString("N"), name, JsonConvert.SerializeObject(arguments));
                    if (evidence != null) session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ToolCallId = call.Id,
                        AcceptedCallOrigin = new AcceptedToolCallOrigin(step, "attempt", 0), ResourceEvidence = evidence.ToList() });
                    var result = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", step,
                        DateTime.UtcNow, false, 1), CancellationToken.None).GetAwaiter().GetResult();
                    if (result.Outcome == ToolExecutionOutcome.AwaitingConfirmation)
                        result = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", step,
                            DateTime.UtcNow, true, 1, pendingPreparation.PreparedStateJson), CancellationToken.None).GetAwaiter().GetResult();
                    session.Messages.Add(new ChatMessage { Role = "user", RunId = "run", ToolName = name, ToolCallId = call.Id,
                        ResourceEvidence = result.ResourceEvidence.ToList() });
                    return result;
                };
                var args = new { target = ExternalBrowserResourceProvider.Target, name = "Name", value = "Test" };
                var read = execute(ResourceToolCatalog.ReadToolId, new { target = args.target }, null);
                AssertEqual(ToolExecutionOutcome.Ok, read.Outcome, "core.read creates the actual observation evidence");
                var missing = execute(ExternalBrowserToolHandler.Fill, args, null);
                AssertEqual(ToolExecutionOutcome.Error, missing.Outcome, "a successful but undelivered read cannot authorize an action");
                AssertEqual(0, source.Preparations, "omitted evidence does not reach the native preparation");
                var snapshotTarget = (string)Newtonsoft.Json.Linq.JObject.Parse(read.Result.DataJson)["snapshotTarget"];
                var historical = execute(ResourceToolCatalog.ReadToolId, new { target = snapshotTarget }, null);
                AssertEqual(ToolExecutionOutcome.Ok, historical.Outcome, "captured facts can be reread");
                var refresh = new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                    new ResourceIdentity(ResourceUri.Create("browser", session.Id, "page")), "text", args.target);
                AssertTrue(refresh.IsSatisfiedBy(read.ResourceEvidence, null), "explicit inspection refreshes the exact live page");
                AssertTrue(!refresh.IsSatisfiedBy(historical.ResourceEvidence, null), "retained snapshot cannot refresh ambiguous input");
                var otherPage = new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                    new ResourceIdentity(ResourceUri.Create("browser", session.Id, "another-page")), "text", args.target);
                AssertTrue(!otherPage.IsSatisfiedBy(read.ResourceEvidence, null), "the same label on another page cannot satisfy recovery");
                AssertEqual(ToolExecutionOutcome.Error, execute(ExternalBrowserToolHandler.Fill, args, historical.ResourceEvidence).Outcome,
                    "historical reads cannot authorize live actions, even while that observation is still the latest");
                AssertEqual(0, source.Preparations, "a historical read cannot reach native preparation");
                source.BeforeDispatch = () => {
                    AssertEqual(MutationAttemptState.Prepared, journal.Unresolved().Single().State, "prepared fact exists before effects");
                    AssertEqual(read.ResourceEvidence.Single().Dependencies.Single().Resource.Revision,
                        journal.Unresolved().Single().ExpectedRevision, "journal pins the live provenance of the delivered observation");
                };
                source.AfterDispatch = () => AssertEqual(MutationAttemptState.DispatchMayHaveOccurred,
                    journal.Unresolved().Single().State, "dispatch boundary is durable before native effect");
                var filled = execute(ExternalBrowserToolHandler.Fill, args, read.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Ok, filled.Outcome, filled.Message);
                AssertEqual(ToolEffectEvidence.VerifiedChange, filled.Evidence.Effect, "verified native effect reaches runtime");
                AssertEqual(BrowserActionEffect.VerifiedChange, presented.Value, "only published success reaches presentation");
                AssertTrue(filled.AuthorityCommitId != null, "existing authority publishes the terminal");
                AssertEqual(0, journal.Unresolved().Count, "terminal closes the attempt");
                source.BeforeDispatch = null; source.AfterDispatch = null;
                source.Effect = BrowserActionEffect.ObservedAfterInput;
                source.Code = "browser_input_observed";
                var clickArgs = new { target = args.target, name = "Save" };
                var observed = execute(ExternalBrowserToolHandler.Click, clickArgs, filled.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Ok, observed.Outcome, observed.Message);
                AssertEqual(ToolEffectEvidence.ObservedAfterInput, observed.Evidence.Effect, "after-observation survives the runtime");
                AssertEqual(ResourceEffectOutcome.ObservedAfterInput, observed.ResourceEffect.Outcome, "authority retains observed input");
                AssertTrue(observed.ResourceEvidence.Any(item => item.BrowserOrigin == BrowserObservationOrigin.AfterAction),
                    "action publishes immutable typed observation");
                source.Code = "postcondition_not_met";
                var missed = execute(ExternalBrowserToolHandler.Click, new { target = args.target, name = "Save", expect = new { kind = "text", value = "Saved" } },
                    observed.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Error, missed.Outcome, "unmet postcondition is an error");
                AssertEqual(ResourceEffectOutcome.ObservedAfterInput, missed.ResourceEffect.Outcome, "an unmet expectation preserves observed input");
                AssertTrue(ToolExecutionProgress.Capture(missed).ObservedAfterInput && missed.ResourceEvidence.Count > 0, "mismatch retains progress and observation");
                source.Effect = BrowserActionEffect.VerifiedChange;
                source.Code = "browser_verified";
                var continued = execute(ExternalBrowserToolHandler.Fill, args, missed.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Ok, continued.Outcome, continued.Message);
                AssertTrue(!source.Blocked, "an observed mismatch allows new input using the resulting page observation");
                var retry = missed.Context.Call;
                var mismatchProgress = JsonConvert.DeserializeObject<ToolExecutionProgress>(
                    JsonConvert.SerializeObject(ToolExecutionProgress.Capture(missed)));
                AssertEqual(ToolFailureKind.PostconditionNotMet, mismatchProgress.Recovery.FailureKind, "observed failure survives replay");
                var mismatchTracker = new AgentProgressTracker();
                mismatchTracker.Observe(retry, mismatchProgress, missed.Message, missed.ResourceEvidence, missed.ResourceEffect);
                var changedCatalog = new ToolPolicySnapshot(retry.Name, "different-catalog", true);
                AssertTrue(!mismatchTracker.CanDispatch(retry, out _, out _, out _, changedCatalog),
                    "a catalog change cannot satisfy an observed page mismatch");
                mismatchTracker.Observe(continued.Context.Call, ToolExecutionProgress.Capture(continued), continued.Message,
                    continued.ResourceEvidence, continued.ResourceEffect);
                AssertTrue(mismatchTracker.CanDispatch(retry, out _, out _, out _),
                    "a verified change of the same page permits a new model-proposed input");
                AssertEqual(ToolExecutionOutcome.Error, execute(ExternalBrowserToolHandler.Navigate,
                    new { target = args.target, locator = "https://example.com/" }, continued.ResourceEvidence).Outcome, "network address is rejected before native preparation");
                AssertEqual(ToolExecutionOutcome.Error, execute(ExternalBrowserToolHandler.Navigate,
                    new { target = args.target, locator = "https://rnassistant.local-resource/v1/private-lease" }, continued.ResourceEvidence).Outcome,
                    "internal HTTPS is a scoped byte transport, not a model navigation capability");
                var navigated = execute(ExternalBrowserToolHandler.Navigate, new { target = args.target, locator = "/projects/workspace/source/index.html" }, continued.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Ok, navigated.Outcome, "verified navigation accepts the next generation of the same owned page");
                AssertEqual(2L, source.Target.DocumentGeneration, "navigation intentionally advances the document generation");
                read = execute(ResourceToolCatalog.ReadToolId, new { target = args.target }, null);
                AssertEqual(ToolExecutionOutcome.Error, execute(ExternalBrowserToolHandler.Navigate,
                    new { target = args.target, locator = "/projects/workspace/source/index.html", linkName = "Help" }, read.ResourceEvidence).Outcome,
                    "a local locator and observed link cannot compete for authority");
                var followed = execute(ExternalBrowserToolHandler.Navigate, new { target = args.target, linkName = "Help" }, read.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Ok, followed.Outcome, "semantic link uses the existing navigation runtime");
                AssertTrue(source.LastRequest.Locator == null && source.LastRequest.Name == "Help", "model supplies a name, never an inferred hidden href");
                execute(ResourceToolCatalog.ReadToolId, new { target = args.target }, null);
                AssertEqual(ToolExecutionOutcome.Error, execute(ExternalBrowserToolHandler.Fill, args, read.ResourceEvidence).Outcome,
                    "older delivered read cannot replace the current exact native observation");
                AssertEqual(6, source.Dispatches, "stale observation causes no additional effect");
                read = execute(ResourceToolCatalog.ReadToolId, new { target = args.target }, null);
                source.AfterDispatch = () => { throw new TimeoutException("Simulated channel loss after dispatch."); };
                var unknown = execute(ExternalBrowserToolHandler.Click, clickArgs, read.ResourceEvidence);
                AssertEqual(ToolExecutionOutcome.Unknown, unknown.Outcome, "transport loss after dispatch is never no-effect or success");
                AssertEqual(ToolEffectEvidence.Unknown, unknown.Evidence.Effect, "unknown effect is retained");
                AssertTrue(source.Blocked, "lost terminal evidence blocks further native mutations");
                AssertEqual(BrowserActionEffect.Unknown, presented.Value, "channel loss never paints success");
                AssertEqual(0, journal.Unresolved().Count, "unknown is a terminal fact, not a replay request");
                var tracker = new AgentProgressTracker();
                var progress = JsonConvert.DeserializeObject<ToolExecutionProgress>(JsonConvert.SerializeObject(ToolExecutionProgress.Capture(unknown)));
                tracker.Observe(unknown.Context.Call, progress, unknown.Message, unknown.ResourceEvidence, unknown.ResourceEffect);
                AssertTrue(tracker.RequiresManualInspection, "persisted Browser Unknown requires manual verification");
                string reason, feedback; int delay;
                AssertTrue(!tracker.CanDispatch(unknown.Context.Call, out reason, out feedback, out delay), "same Browser action stays blocked");
                var attempts = source.Dispatches;
                read = execute(ResourceToolCatalog.ReadToolId, new { target = args.target }, null);
                source.AfterDispatch = null;
                adapter.DocumentKeyValue = "another-document"; adapter.RuntimeDocumentKeyValue = "another-runtime";
                AssertEqual(ToolExecutionOutcome.Error, execute(ExternalBrowserToolHandler.Fill, args, read.ResourceEvidence).Outcome, "document mismatch blocks action preparation");
                AssertEqual(attempts, source.Dispatches, "another Office document receives no effect");
            });
        }

        private static void ExternalBrowserWorkspaceAction(bool withOffice)
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths), paths: paths);
                var session = new ChatSession { Id = "workspace-browser", WorkspaceId = "workspace" };
                var office = withOffice ? new WorkspaceOfficeCapabilityService(adapter, executor, paths) : null;
                var officeSet = office?.ForTarget(office.CaptureCurrentTarget(), session, new AppSettings(), "run");
                if (withOffice) AssertTrue(officeSet.Available && officeSet.MutationObserver != null, "Office contributes its own bound observer");
                var source = new HarnessBrowserActionSource { Target = new BrowserPageHandle(session.Id, "page", 1) };
                executor.ExternalBrowserReadSource = source;
                var bound = new BrowserCapabilityService(() => source).ForOwner(new BrowserOwnerScope {
                    Kind = BrowserOwnerKind.Workspace, ScopeId = session.WorkspaceId, ChatId = session.Id },
                    session, new AppSettings(), "run", null, executor.ResourceAuthority.Store, executor.ResourceAuthority.Revisions,
                    executor.ResourceAuthority.Mutations, executor.Payloads);
                var registry = new ToolHandlerRegistry();
                foreach (var contribution in bound.Tools)
                    registry.Register(ToolPackSnapshot.Capture(new ToolDescriptor(contribution.Entry.Id,
                        contribution.Entry.Description, contribution.Entry.ArgumentSchemaJson),
                        contribution.Entry.Policy, contribution.Entry.Binding), contribution.Handler);
                var runtime = new ToolRuntime(registry, "agent", true, true, mutationObserver:
                    new RNAssistant.Runtime.WorkspacePlanningObserver(null, null, officeSet?.MutationObserver,
                        officeSet?.Tools.Select(tool => tool.Entry.Id), bound));
                var readCall = new ToolCall("read", "core.read", "{}");
                var read = bound.ResourceRead.ExecuteAsync(new ToolHandlerContext(new ToolExecutionContext(readCall,
                    new ToolPolicySnapshot(readCall.Name, "test", ResourceReadToolHandler.Policy), "run", "turn", "read-step", DateTime.UtcNow, false, 1),
                    new Dictionary<string, object> { ["target"] = ExternalBrowserResourceProvider.Target }), CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok, read.Result.Status, read.Result.Message);
                session.Messages.Add(new ChatMessage { Role = "user", RunId = "run", ToolName = "core.read", ResourceEvidence = read.ResourceEvidence.ToList() });
                adapter.DocumentKeyValue = "unrelated-office-document";
                var call = new ToolCall("fill", ExternalBrowserToolHandler.Fill,
                    JsonConvert.SerializeObject(new { target = ExternalBrowserResourceProvider.Target, name = "Name", value = "Test" }));
                session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ToolCallId = call.Id,
                    AcceptedCallOrigin = new AcceptedToolCallOrigin("step", "attempt", 0), ResourceEvidence = read.ResourceEvidence.ToList() });
                if (withOffice) source.AfterDispatch = () => { throw new System.IO.IOException("Browser acknowledgement lost"); };
                var result = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "step", DateTime.UtcNow, false, 1),
                    CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(withOffice ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Ok, result.Outcome, result.Message);
                AssertTrue(result.AuthorityCommitId != null, "Workspace observer publishes the Browser terminal");
                if (withOffice) AssertTrue(ToolExecutionProgress.Capture(result).ManualVerificationRequired,
                    "a bound Office target cannot turn a lost Browser acknowledgement into success");
                AssertEqual(1, source.Dispatches, "bound Workspace shares the same native action owner and runtime evidence");
            });
        }

        private static void ExternalBrowserConfirmationRechecksOwner()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var source = new HarnessBrowserActionSource { Target = new BrowserPageHandle(session.Id, "page", 1) };
                executor.ExternalBrowserReadSource = source;
                ToolPreparationResult prepared = null;
                var runtime = executor.CreateNativeRuntime(session, executor.GetControllerTools().ToArray(), new AppSettings(), ChatModes.Agent,
                    false, (context, value) => { prepared = value; return "pending"; });
                var readCall = new ToolCall("read", ResourceToolCatalog.ReadToolId, JsonConvert.SerializeObject(new { target = ExternalBrowserResourceProvider.Target }));
                var read = runtime.ExecuteAsync(new ToolExecutionContext(readCall, runtime.Describe(readCall), "run", "turn", "read-step",
                    DateTime.UtcNow, false, 1), CancellationToken.None).GetAwaiter().GetResult();
                session.Messages.Add(new ChatMessage { Role = "user", RunId = "run", ToolName = "core.read", ResourceEvidence = read.ResourceEvidence.ToList() });
                var call = new ToolCall("fill", ExternalBrowserToolHandler.Fill,
                    JsonConvert.SerializeObject(new { target = ExternalBrowserResourceProvider.Target, name = "Name", value = "Test" }));
                session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "run", ToolCallId = call.Id,
                    AcceptedCallOrigin = new AcceptedToolCallOrigin("action-step", "attempt", 0), ResourceEvidence = read.ResourceEvidence.ToList() });
                var pending = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "action-step",
                    DateTime.UtcNow, false, 1), CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolExecutionOutcome.AwaitingConfirmation, pending.Outcome, "existing policy confirmation is retained");
                AssertEqual(0, source.Dispatches, "confirmation waiting has no effect or held native operation");
                source.Target = new BrowserPageHandle(session.Id, "new-page", 1);
                var changed = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "action-step",
                    DateTime.UtcNow, true, 1, prepared.PreparedStateJson), CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolExecutionOutcome.Error, changed.Outcome, "confirmation cannot retarget a reopened page");
                AssertTrue(!changed.MayHaveDispatched, "changed owner fails before dispatch");
                AssertEqual(0, source.Dispatches, "no native mutation after owner replacement");
                AssertEqual(0, executor.ResourceAuthority.Mutations.Unresolved().Count, "rejected preparation leaves no unresolved attempt");
            });
        }
    }
}
