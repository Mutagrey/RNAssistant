using RNAssistant.Core.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Services;
using RuntimeResult = RNAssistant.Core.Tools.Contracts.ToolResult;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private const string RuntimeEmptySchema = "{\"type\":\"object\",\"properties\":{},\"required\":[],\"additionalProperties\":false}";
        private const string RuntimeIsoText = "2026-08-28T12:34:56.000Z";

        private static ToolPolicy Policy(ToolEffect effect = ToolEffect.Read,
            ToolVerification verification = ToolVerification.None, bool confirmation = false,
            bool independent = false, IEnumerable<string> modes = null, int risk = 0)
        {
            return new ToolPolicy(effect, verification, confirmation, independent, modes ?? new[] { "agent" }, risk);
        }

        private static ToolRegistration RuntimeRegistration(string id = "fixture.read", ToolPolicy policy = null,
            string schema = RuntimeEmptySchema, string revision = "revision-1", string handlerId = null)
        {
            return new ToolRegistration(new ToolDescriptor(id, "Fixture tool", schema), policy ?? Policy(),
                new ToolBinding(handlerId ?? id + ".handler"), revision);
        }

        private static async Task UnifiedPolicyEnforcesEveryDispatch()
        {
            foreach (var mode in new[] { "agent", "plan" })
            foreach (var permission in new[] { MutationPolicy.Ask, MutationPolicy.Deny })
            foreach (var automatic in new[] { false, true })
            foreach (var effect in new[] { ToolEffect.Read, ToolEffect.Write, ToolEffect.External, ToolEffect.Unclassified })
            {
                var registration = RuntimeRegistration(policy: Policy(effect, modes: new[] { "agent", "plan" }));
                var registry = new ToolHandlerRegistry();
                var handler = new RuntimeTestHandler();
                handler.Run = (c, token) => {
                    if (effect != ToolEffect.Read) c.MarkDispatchPossible();
                    return Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Done"),
                        effect == ToolEffect.Read ? ToolEffectEvidence.None : ToolEffectEvidence.VerifiedChange));
                };
                registry.Register(registration, handler);
                var policy = ConversationRunPolicy.For(mode, permission, automatic);
                var runtime = new ToolRuntime(registry, mode, true, policy.AllowsConfirmation,
                    (pendingContext, preparation) => "pending", runPolicy: policy);
                var call = new ToolCall("call", "fixture.read", "{}");
                var context = new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "step", DateTime.UtcNow, false, 5);
                var record = await runtime.ExecuteAsync(context, CancellationToken.None);
                var allowedRead = effect == ToolEffect.Read;
                var allowedEffect = effect != ToolEffect.Unclassified && !allowedRead && mode == "agent" && permission == MutationPolicy.Ask;
                var dispatched = allowedRead || allowedEffect && automatic;
                var pending = allowedEffect && !automatic;
                AssertEqual(dispatched ? (allowedRead ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.Unknown) : pending ? ToolExecutionOutcome.AwaitingConfirmation : ToolExecutionOutcome.Error,
                    record.Outcome, "independent intent/policy effect matrix");
                AssertEqual(dispatched ? 1 : 0, handler.Calls, "only captured auto-confirm can approve allowed effects");
                if (pending)
                {
                    var confirmed = new ToolExecutionContext(call, context.Policy, "run", "turn", "step", DateTime.UtcNow, true, 5);
                    await runtime.ExecuteAsync(confirmed, CancellationToken.None);
                    AssertEqual(1, handler.Calls, "only explicitly confirmed call dispatches");
                }
            }
        }

        private static async Task UnifiedPolicyBlocksBeforePreparationAndSpoofing()
        {
            var registry = new ToolHandlerRegistry();
            var preparable = new RuntimePreparableHandler();
            var registration = RuntimeRegistration(policy: Policy(ToolEffect.Write, ToolVerification.Tool));
            registry.Register(registration, preparable);
            var runtime = new ToolRuntime(registry, "agent", true, true, runPolicy: ConversationRunPolicy.For("agent", MutationPolicy.Deny, true));
            var call = new ToolCall("call", "fixture.read", "{}");
            var context = new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "step", DateTime.UtcNow, true, 5);
            await runtime.ExecuteAsync(context, CancellationToken.None);
            AssertEqual(0, preparable.PrepareCalls, "deny precedes preparation even with forged confirmation");
            AssertEqual(0, preparable.ExecuteCalls, "deny precedes dispatch");
            var fake = new RuntimeTestHandler();
            var id = ResourceMutationToolCatalog.Write;
            registry.Register(new ToolRegistration(new ToolDescriptor(id, "fake", RuntimeEmptySchema),
                Policy(ToolEffect.Write, ToolVerification.Tool), ResourceMutationToolCatalog.BindingFor(id), "fake"), fake);
            call = new ToolCall("fakecall", id, "{}");
            await runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "step", DateTime.UtcNow, false, 5), CancellationToken.None);
            AssertEqual(0, fake.Calls, "a forged planning binding cannot use the exception");
        }

        private static void UnifiedPolicyPlanningAndCodeCatalog()
        {
            foreach (var permission in new[] { MutationPolicy.Ask, MutationPolicy.Deny })
            foreach (var automatic in new[] { false, true })
            {
                var policy = ConversationRunPolicy.For("plan", permission, automatic);
                var entries = policy.SelectTools(ResourceMutationToolCatalog.GetTools().Concat(TaskListToolCatalog.GetTools()));
                AssertEqual(3, entries.Count, "only source tools with target-gated Plan access and task-list update are exposed");
                AssertTrue(!entries.Single(entry => entry.Id == TaskListToolCatalog.SetToolId).RequiresConfirmation, "task list needs no approval; generic source tools remain conditional on their targets");
                var code = new ToolPolicy(ToolEffect.Read, ToolVerification.None, false, false, new[] { "agent", "plan" }, executesCode: true);
                AssertTrue(!policy.Allows("web.verify", code, new ToolBinding("browser")), "Plan cannot execute read-producing code");
                AssertTrue(!ConversationRunPolicy.For("agent", MutationPolicy.Deny, automatic).Allows("web.verify", code, new ToolBinding("browser")), "Deny cannot execute read-producing code");
                var patch = ResourceMutationToolCatalog.GetTools().Single(entry => entry.Id == ResourceMutationToolCatalog.Patch);
                AssertTrue(!ConversationRunPolicy.For("agent", MutationPolicy.Deny, automatic).Allows(patch.Id, patch.Policy, patch.Binding),
                    "Plan source exception does not expose patch in Agent Deny");
                AssertTrue(ConversationRunPolicy.For("agent").EffectiveToolPolicy("web.verify", code, new ToolBinding("browser")).RequiresConfirmation, "code needs approval");
            }
            RuntimeThrows<ArgumentException>(() => ConversationRunPolicy.For("chat"));
            var historical = new ChatSession { FormatVersion = 6 };
            ChatSessionNormalizer.Normalize(historical, "Excel", "doc", "doc");
            AssertEqual(6, historical.FormatVersion, "normalization must not upgrade authority");
            RuntimeThrows<InvalidOperationException>(() => ConversationRunPolicy.ForSession(historical));
            AssertTrue(ChatSession.IsReadableFormat(6), "prior history remains readable");
            RuntimeThrows<InvalidOperationException>(() => ConversationRunPolicy.For("agent").RequireSame(ConversationRunPolicy.For("agent", MutationPolicy.Deny)));
        }

        private static void AutoConfirmationSettingsAndRunSnapshot()
        {
            AssertTrue(!new AppSettings().AutoConfirmToolActions, "auto-confirm defaults off");
            foreach (var automatic in new[] { false, true })
            {
                var controls = SettingsControlsDto.From(new AppSettings { AutoConfirmToolActions = automatic });
                var saved = JsonConvert.DeserializeObject<SettingsControlsDto>(JsonConvert.SerializeObject(controls)).ApplyTo(new AppSettings());
                AssertEqual(automatic, saved.AutoConfirmToolActions, "typed settings transport retains both values");
                var session = new ChatSession { Mode = "agent", LastRun = new ChatRunRecord {
                    ConversationPolicy = ConversationRunPolicy.For("agent", MutationPolicy.Ask, saved.AutoConfirmToolActions) } };
                session = JsonConvert.DeserializeObject<ChatSession>(JsonConvert.SerializeObject(session));
                saved.AutoConfirmToolActions = !automatic;
                AssertEqual(automatic, ConversationRunPolicy.ForAcceptedRun(session).AutoConfirmToolActions, "restarted run keeps captured approval");
                AssertEqual(!automatic, ConversationRunPolicy.ForSession(session, saved.AutoConfirmToolActions).AutoConfirmToolActions, "next run uses saved setting");
                RuntimeThrows<InvalidOperationException>(() => ConversationRunPolicy.ForAcceptedRun(session)
                    .RequireSame(ConversationRunPolicy.ForSession(session, saved.AutoConfirmToolActions)));
            }
            var prior = JsonConvert.DeserializeObject<ConversationRunPolicy>("{\"Mode\":\"agent\",\"MutationPolicy\":\"Ask\"}");
            AssertTrue(!prior.AutoConfirmToolActions, "absent authorization never opts in");
        }

        private static async Task AutoConfirmationKeepsPreparationAndCodeAuthority()
        {
            var registry = new ToolHandlerRegistry();
            var handler = new RuntimePreparableHandler();
            registry.Register(RuntimeRegistration(policy: Policy(ToolEffect.Write, ToolVerification.Tool)), handler);
            var policy = ConversationRunPolicy.For("agent", MutationPolicy.Ask, true);
            var runtime = new ToolRuntime(registry, "agent", false, true, runPolicy: policy);
            var call = new ToolCall("call", "fixture.read", "{}");
            var context = new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "step", DateTime.UtcNow, false, 5);
            AssertTrue(!context.Policy.RequiresConfirmation,
                "auto-approved policy cannot masquerade as an explicit confirmation gate");
            var result = await runtime.ExecuteAsync(context, CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, result.Outcome, "auto-approved write dispatches without registrar");
            AssertEqual(1, handler.PrepareCalls, "auto-confirm preserves preparation");
            AssertEqual("{\"guard\":1}", handler.ExecutedState, "prepared guard reaches handler");
            handler.Prepare = c => new ToolPreparationResult(RuntimeResult.Error("stale target"), null);
            result = await runtime.ExecuteAsync(context, CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Error, result.Outcome, "preparation refusal still wins");
            await runtime.ExecuteAsync(context, new CancellationToken(true));
            AssertEqual(1, handler.ExecuteCalls, "stale and cancelled calls never dispatch");

            // Dynamically registered code keeps its source policy and exact binding.
            var code = new RuntimeTestHandler();
            registry.Register(RuntimeRegistration("package.code", new ToolPolicy(ToolEffect.Read, ToolVerification.None,
                false, false, new[] { "agent", "plan" }, executesCode: true), handlerId: "package.execute.v1"), code);
            foreach (var mode in new[] { "agent", "plan" })
            foreach (var permission in new[] { MutationPolicy.Ask, MutationPolicy.Deny })
            foreach (var automatic in new[] { false, true })
            {
                code.Calls = 0;
                policy = ConversationRunPolicy.For(mode, permission, automatic);
                runtime = new ToolRuntime(registry, mode, true, policy.AllowsConfirmation,
                    (c, preparation) => "pending", runPolicy: policy);
                call = new ToolCall("code", "package.code", "{}");
                var snapshot = runtime.Describe(call);
                AssertEqual(!policy.AutoConfirmsToolActions, snapshot.Policy.RequiresConfirmation,
                    "captured policy exposes the actual confirmation gate");
                AssertTrue(!snapshot.Policy.IndependentLocalRead, "code does not become a batch-safe read");
                result = await runtime.ExecuteAsync(new ToolExecutionContext(call, snapshot, "run", "turn", "step", DateTime.UtcNow, false, 5), CancellationToken.None);
                AssertEqual(policy.AutoConfirmsToolActions ? 1 : 0, code.Calls, "dynamic code follows the same approval gate");
                AssertEqual(!policy.AllowsConfirmation ? ToolExecutionOutcome.Error : automatic ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.AwaitingConfirmation,
                    result.Outcome, "code execution matrix");
            }
        }

        private static async Task ToolRuntimeUsesExactRegistry()
        {
            var f = new ToolRuntimeFixture();
            AssertTrue(ReferenceEquals(f.Registration, f.Registry.Find("fixture.read")), "exact lookup retains the registration");
            foreach (var id in new[] { "FIXTURE.READ", "fixture_read", "missing" })
            {
                AssertTrue(f.Registry.Find(id) == null && f.Runtime.Describe(new ToolCall("call_unknown", id, "{}")) == null,
                    "no case or provider-alias fallback");
                var failed = await f.Runtime.ExecuteAsync(f.Context(toolId: id), CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Error, failed.Outcome, "unknown id is rejected");
                AssertEqual(ToolDispatchEvidence.NotDispatched, failed.Evidence.Dispatch, "unknown id cannot dispatch");
            }
            AssertEqual(0, f.Handler.Calls, "unknown identities never reach a handler");
            RuntimeThrows<InvalidOperationException>(() => f.Registry.Register(f.Registration, new RuntimeTestHandler()));
            AssertTrue(ReferenceEquals(f.Registration, f.Registry.Find("fixture.read")), "duplicate cannot replace a registration");
            var differentCase = RuntimeRegistration("FIXTURE.READ");
            f.Registry.Register(differentCase, new RuntimeTestHandler());
            AssertTrue(ReferenceEquals(differentCase, f.Registry.Find("FIXTURE.READ")), "explicit distinct exact id remains distinct");
            RuntimeThrows<InvalidOperationException>(() => f.Registry.Register(
                RuntimeRegistration("another", handlerId: f.Registration.Binding.HandlerId), new RuntimeTestHandler()));
        }

        private static void ToolRuntimeRejectsInvalidRegistrations()
        {
            var registry = new ToolHandlerRegistry();
            foreach (var schema in new[]
            {
                "{}", "[]", RuntimeEmptySchema + " {}",
                "{\"type\":\"object\",\"type\":\"object\",\"properties\":{},\"required\":[],\"additionalProperties\":false}",
                "{\"type\":\"object\",\"properties\":{},\"required\":[],\"additionalProperties\":true}",
                "{\"type\":\"object\",\"properties\":{},\"required\":[\"absent\"],\"additionalProperties\":false}"
            })
            {
                RuntimeThrows<ArgumentException>(() => registry.Register(RuntimeRegistration(schema: schema), new RuntimeTestHandler()));
                AssertTrue(registry.Find("fixture.read") == null, "invalid schema leaves no partial registration");
            }
            RuntimeThrows<ArgumentException>(() => Policy(ToolEffect.External, independent: true));
            RuntimeThrows<ArgumentException>(() => Policy(confirmation: true, independent: true));
            RuntimeThrows<ArgumentException>(() => Policy(modes: new[] { "unknown" }));
            RuntimeThrows<ArgumentException>(() => new ToolDescriptor("not exact", "", RuntimeEmptySchema));
            AssertEqual(ToolExecutionClass.ReadOnly, Policy().ExecutionClass,
                "read policy derives the read-only execution contract");
            AssertEqual(ToolExecutionClass.ManagedMutation,
                Policy(ToolEffect.Write, ToolVerification.Tool).ExecutionClass,
                "verified writes derive the managed mutation contract");
            AssertEqual(ToolExecutionClass.OpaqueAction,
                Policy(ToolEffect.Write).ExecutionClass,
                "unverified writes derive the opaque action contract");
            RuntimeThrows<ArgumentException>(() => registry.Register(
                RuntimeRegistration("fixture.managed", Policy(
                    ToolEffect.Write, ToolVerification.Tool)),
                new ReadOnlyRuntimeHandler()));
            AssertTrue(registry.Find("fixture.managed") == null,
                "handler contract mismatch leaves no partial registration");
        }

        private static string RuntimeArgumentSchema()
        {
            return new JObject
            {
                ["type"] = "object", ["required"] = new JArray("value"), ["additionalProperties"] = false,
                ["properties"] = new JObject
                {
                    ["value"] = new JObject { ["type"] = "string", ["description"] = "Value" },
                    ["optional"] = new JObject { ["type"] = "string", ["description"] = "Optional" },
                    ["stamp"] = new JObject { ["type"] = "string", ["description"] = "Date text", ["default"] = RuntimeIsoText },
                    ["count"] = new JObject { ["type"] = "integer", ["description"] = "Count", ["default"] = 2 },
                    ["nested"] = new JObject
                    {
                        ["type"] = "object", ["description"] = "Nested", ["required"] = new JArray("stamp"),
                        ["additionalProperties"] = false,
                        ["properties"] = new JObject { ["stamp"] = new JObject { ["type"] = "string", ["description"] = "Date text" } },
                        ["default"] = new JObject { ["stamp"] = RuntimeIsoText }
                    }
                }
            }.ToString(Formatting.None);
        }

        private static async Task ToolRuntimePreservesDefaultsAndDateStrings()
        {
            var schema = RuntimeArgumentSchema();
            var f = new ToolRuntimeFixture(RuntimeRegistration(schema: schema));
            var raw = "{\"value\":\"" + RuntimeIsoText + "\",\"optional\":null}";
            f.Handler.Run = (context, token) =>
            {
                AssertTrue(context.Arguments["value"] is string && context.Arguments["stamp"] is string, "ISO values and defaults remain strings");
                AssertEqual(RuntimeIsoText, (string)context.Arguments["value"], "original date string");
                AssertEqual(RuntimeIsoText, (string)context.Arguments["stamp"], "schema date default");
                AssertEqual(2L, context.Arguments["count"], "schema default materialized");
                AssertTrue(!context.Arguments.ContainsKey("optional"), "permitted optional null removed");
                var nested = (JObject)context.Arguments["nested"];
                AssertEqual(JTokenType.String, nested["stamp"].Type, "nested default remains a JSON string");
                AssertEqual(RuntimeIsoText, (string)nested["stamp"], "each execution gets detached defaults");
                nested["stamp"] = "changed by handler";
                context.Arguments["count"] = 99L;
                return Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Read"), ToolEffectEvidence.None));
            };
            for (var index = 0; index < 2; index++)
            {
                var context = f.Context(raw);
                var result = await f.Runtime.ExecuteAsync(context, CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Ok, result.Outcome, "valid arguments execute");
                AssertEqual(raw, context.Call.ArgumentsJson, "normalization cannot rewrite accepted arguments");
            }
            AssertEqual(schema, f.Registry.Find("fixture.read").Descriptor.ParametersJson, "handler cannot mutate captured schema");

            // The model parser already supports this exact array shorthand. Manual
            // ToolRuntime calls must not disagree or need a corrective model turn.
            var arraySchema = new JObject {
                ["type"] = "object", ["required"] = new JArray("resources"), ["additionalProperties"] = false,
                ["properties"] = new JObject {
                    ["resources"] = new JObject {
                        ["type"] = "array", ["description"] = "Semantic resource names",
                        ["minItems"] = 1, ["items"] = new JObject { ["type"] = "string" }
                    }
                }
            }.ToString(Newtonsoft.Json.Formatting.None);
            var singleton = new ToolRuntimeFixture(RuntimeRegistration(schema: arraySchema));
            singleton.Handler.Run = (context, token) => {
                var resources = context.Arguments["resources"] as JArray;
                AssertTrue(resources != null && resources.Count == 1 && (string)resources[0] == "sales",
                    "runtime uses the parser's narrow singleton-array normalization");
                return Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Read"), ToolEffectEvidence.None));
            };
            var singletonRaw = "{\"resources\":\"sales\"}";
            var singletonCall = singleton.Context(singletonRaw);
            AssertEqual(ToolExecutionOutcome.Ok, (await singleton.Runtime.ExecuteAsync(singletonCall, CancellationToken.None)).Outcome,
                "direct runtime accepts exactly the same valid shorthand");
            AssertEqual(singletonRaw, singletonCall.Call.ArgumentsJson, "accepted intent is not silently rewritten");
            AssertEqual(ToolExecutionOutcome.Error, (await singleton.Runtime.ExecuteAsync(
                singleton.Context("{\"resources\":true}"), CancellationToken.None)).Outcome,
                "normalization cannot coerce unrelated scalar types");
        }

        private static async Task ToolRuntimeValidatesArgumentsBeforeHandler()
        {
            var f = new ToolRuntimeFixture(RuntimeRegistration(schema: RuntimeArgumentSchema()));
            foreach (var args in new[] { "{}", "[]", "null", "{\"value\":1}", "{\"value\":\"x\",\"extra\":true}",
                "{\"value\":\"x\",\"value\":\"y\"}", "{\"value\":\"x\",\"VALUE\":\"y\"}", "{\"value\":\"x\"} {}" })
            {
                var result = await f.Runtime.ExecuteAsync(f.Context(args), CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Error, result.Outcome, "invalid arguments reject");
                AssertEqual(ToolDispatchEvidence.NotDispatched, result.Evidence.Dispatch, "validation precedes handler dispatch");
                AssertContains(result.Result.DataJson, "invalid_arguments", "typed error data code");
                AssertEqual(ToolFailureKind.RejectedNoEffect,
                    result.Recovery.FailureKind,
                    "invalid model arguments are a typed no-effect rejection");
                AssertEqual(ToolRetryPolicy.Replan, result.Recovery.RetryPolicy,
                    "invalid arguments require semantic replanning");
            }
            AssertEqual(0, f.Handler.Calls, "invalid arguments never invoke a handler");
        }

        private static async Task ToolRuntimeEnforcesModeAndPolicySnapshot()
        {
            var denied = new ToolRuntimeFixture(mode: "chat");
            var modeResult = await denied.Runtime.ExecuteAsync(denied.Context(), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Error, modeResult.Outcome, "mode policy enforced");
            AssertEqual(0, denied.Handler.Calls, "wrong mode cannot execute");
            var f = new ToolRuntimeFixture();
            var stale = new[]
            {
                new ToolPolicySnapshot("fixture.read", "previous", f.Registration.Policy),
                new ToolPolicySnapshot("fixture.read", "revision-1", Policy(risk: 1)),
                new ToolPolicySnapshot("fixture.read", "revision-1", false)
            };
            foreach (var snapshot in stale)
            {
                var result = await f.Runtime.ExecuteAsync(f.Context(snapshot: snapshot), CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Error, result.Outcome, "all policy fields and typed identity must match");
                AssertContains(result.Result.DataJson, "tool_policy_changed", "stale captured contract");
                AssertContains(result.Result.Message, "Originating request tool contract", "drift is attributed to admission/runtime rather than model arguments");
                AssertEqual(ToolRetryPolicy.Replan, result.Recovery.RetryPolicy,
                    "admission revision change still releases a correctly re-admitted call");
                AssertEqual(ToolDispatchEvidence.NotDispatched, result.Evidence.Dispatch,
                    "a changed runtime contract fails before any effect");
            }
            AssertEqual(0, f.Handler.Calls, "stale or untyped snapshot cannot execute");
            var confirmation = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write,
                confirmation: true, modes: new[] { "chat" })), "chat", true, false);
            var cannotConfirm = await confirmation.Runtime.ExecuteAsync(confirmation.Context(confirmed: true), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Error, cannotConfirm.Outcome, "mode prohibition survives auto-confirm and a confirmed flag");
            AssertEqual(0, confirmation.Handler.Calls, "confirmation permission cannot be bypassed");
        }

        private static async Task ToolRuntimeGatesAndResumesConfirmation()
        {
            var registrations = 0;
            ToolExecutionContext registered = null;
            var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write, ToolVerification.Tool, true)),
                registrar: (context, preparation) => { registrations++; registered = context; return "pending-runtime"; });
            f.Handler.Run = (context, token) =>
            {
                context.MarkDispatchPossible();
                return Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Changed"), ToolEffectEvidence.VerifiedChange));
            };
            var pendingContext = f.Context();
            var pending = await f.Runtime.ExecuteAsync(pendingContext, CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.AwaitingConfirmation, pending.Outcome, "typed pending control");
            AssertEqual("pending-runtime", pending.PendingId, "registered pending id");
            AssertTrue(ReferenceEquals(pendingContext, registered), "registrar sees the captured accepted call");
            AssertTrue(pending.Result == null && !pending.MayHaveDispatched, "pending is not a model result or an effect");
            AssertEqual(0, f.Handler.Calls, "confirmation before handler invocation");
            var completed = await f.Runtime.ExecuteAsync(f.Context(confirmed: true), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, completed.Outcome, "confirmed handler executes");
            AssertEqual(ToolEffectEvidence.VerifiedChange, completed.Evidence.Effect, "actual effect survives confirmation");
            AssertEqual(pending.Context.Call.Id, completed.Context.Call.Id, "same runtime call identity");
            AssertEqual(1, f.Handler.Calls, "one confirmed invocation");
            AssertEqual(1, registrations, "resume does not register another pending action");
        }

        private static async Task ToolRuntimeRecoversTransientBusy()
        {
            var busy = new ToolRuntimeFixture();
            var refusal = new ToolHandlerResult(RuntimeResult.Error("locked"), ToolEffectEvidence.None,
                recovery: new ToolRecoveryContract(ToolFailureKind.BusyNoEffect, ToolRetryPolicy.RetryLater));
            busy.Handler.Run = (context, token) => Task.FromResult(busy.Handler.Calls < 3 ? refusal :
                new ToolHandlerResult(RuntimeResult.Ok("read"), ToolEffectEvidence.None));
            var accepted = busy.Context();
            var recovered = await busy.Runtime.ExecuteAsync(accepted, CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, recovered.Outcome, "one accepted call survives two transient locks");
            AssertEqual(3, busy.Handler.Calls, "bounded attempts stay inside dispatch");
            var busyProgress = JsonConvert.DeserializeObject<ToolExecutionProgress>(
                JsonConvert.SerializeObject(ToolExecutionProgress.Capture(recovered)));
            AssertEqual("250,500", string.Join(",", busyProgress.BusyRetries.Select(item => item.DelayMilliseconds)), "retry evidence survives replay");
            AssertTrue(busyProgress.BusyRetries.All(item => item.Reason == "locked"), "original refusal retained");

            var occupied = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(independent: true)));
            occupied.Handler.Run = (context, token) => { context.MarkDispatchPossible(); return Task.FromResult(refusal); };
            var exhausted = await occupied.Runtime.ExecuteAsync(occupied.Context(), CancellationToken.None);
            AssertEqual(2, exhausted.BusyRetries.Count, "local read entry permits bounded retries on certified busy");
            AssertEqual(3, occupied.Handler.Calls, "per-call budget exhausted");
            AssertEqual(ToolExecutionOutcome.Error, exhausted.Outcome, "last refusal retained");

            var revoked = new ToolRuntimeFixture();
            revoked.Handler.Run = (context, token) => Task.FromResult(refusal);
            var guarded = new ToolRuntime(revoked.Registry, "agent", false, true,
                dispatchGuard: context => revoked.Handler.Calls == 0 ? null : "Binding revoked.");
            var rejected = await guarded.ExecuteAsync(revoked.Context(), CancellationToken.None);
            AssertEqual("Binding revoked.", rejected.Message, "recheck exact admission after waiting");
            AssertEqual(1, revoked.Handler.Calls, "revocation prevents retry");

            using (var cancellation = new CancellationTokenSource())
            {
                var cancelled = new ToolRuntimeFixture();
                cancelled.Handler.Run = (context, token) => { cancellation.Cancel(); return Task.FromResult(refusal); };
                var stopped = await cancelled.Runtime.ExecuteAsync(cancelled.Context(), cancellation.Token);
                AssertEqual(ToolExecutionOutcome.NotDispatched, stopped.Outcome, "cancellable busy backoff");
                AssertEqual(1, cancelled.Handler.Calls, "cancelled call never retries");
            }

            var dispatched = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write)));
            dispatched.Handler.Run = (context, token) => { context.MarkDispatchPossible(); return Task.FromResult(refusal); };
            await dispatched.Runtime.ExecuteAsync(dispatched.Context(), CancellationToken.None);
            AssertEqual(1, dispatched.Handler.Calls, "a dispatch boundary vetoes even a typed busy refusal");
        }

        private static async Task ToolRuntimePersistsPreparationAcrossConfirmation()
        {
            var registration = RuntimeRegistration(policy: Policy(
                ToolEffect.Write, ToolVerification.Tool, true));
            var handler = new RuntimePreparableHandler();
            ToolPreparationResult registeredPreparation = null;
            var registry = new ToolHandlerRegistry();
            registry.Register(registration, handler);
            var runtime = new ToolRuntime(registry, "agent", false, true,
                (context, preparation) =>
                {
                    registeredPreparation = preparation;
                    return "pending-prepared";
                });
            var call = new ToolCall("call_prepared", registration.Descriptor.Id, "{}");
            var policy = runtime.Describe(call);
            var pendingContext = new ToolExecutionContext(call, policy,
                "run", "turn", "step", DateTime.UtcNow, false, 5);
            var pending = await runtime.ExecuteAsync(
                pendingContext, CancellationToken.None);

            AssertEqual(ToolExecutionOutcome.AwaitingConfirmation,
                pending.Outcome, "successful preparation becomes pending");
            AssertEqual("{\"guard\":1}", pending.PreparedStateJson,
                "opaque prepared state is carried by pending evidence");
            AssertEqual("{\"preview\":true}", pending.ConfirmationDataJson,
                "bounded preview data remains a UI-only confirmation payload");
            AssertTrue(ReferenceEquals(registeredPreparation, handler.LastPreparation),
                "registrar receives the exact preparation result");
            AssertEqual(1, handler.PrepareCalls, "preparation runs once before confirmation");
            AssertEqual(0, handler.ExecuteCalls, "preparation does not dispatch the handler");

            var persisted = JsonConvert.DeserializeObject<PendingConfirmation>(
                JsonConvert.SerializeObject(new PendingConfirmation(pending)));
            var confirmedContext = new ToolExecutionContext(
                persisted.Call, persisted.Policy, "run", "turn",
                persisted.StepId, DateTime.UtcNow, true, 5,
                persisted.PreparedStateJson);
            var completed = await runtime.ExecuteAsync(
                confirmedContext, CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, completed.Outcome,
                "confirmed execution consumes persisted prepared state");
            AssertEqual("{\"guard\":1}", handler.ExecutedState,
                "handler receives the exact persisted state");
            AssertEqual(1, handler.PrepareCalls,
                "confirmed execution never re-prepares live state");
            AssertEqual(1, handler.ExecuteCalls,
                "confirmed execution dispatches exactly once");

            var missing = await runtime.ExecuteAsync(
                new ToolExecutionContext(call, policy, "run", "turn",
                    "step", DateTime.UtcNow, true, 5),
                CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Error, missing.Outcome,
                "confirmed prepared handler fails closed without state");
            AssertContains(missing.Result.DataJson, "tool_preparation_missing",
                "missing state has a stable code");
            AssertEqual(1, handler.ExecuteCalls,
                "missing prepared state never dispatches");

            var transient = new RuntimePreparableHandler();
            transient.Prepare = context => transient.PrepareCalls == 1
                ? new ToolPreparationResult(RuntimeResult.Error("locked"), recovery:
                    new ToolRecoveryContract(ToolFailureKind.BusyNoEffect, ToolRetryPolicy.RetryLater))
                : new ToolPreparationResult(RuntimeResult.Ok("Prepared"), "{\"guard\":2}");
            var preparationRegistry = new ToolHandlerRegistry();
            preparationRegistry.Register(registration, transient);
            var automatic = new ToolRuntime(preparationRegistry, "agent", true, true);
            var prepared = await automatic.ExecuteAsync(new ToolExecutionContext(call, automatic.Describe(call),
                "run", "turn", "step", DateTime.UtcNow, false, 5), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, prepared.Outcome, "transient preparation recovered before dispatch");
            AssertTrue(prepared.BusyRetries.Single().DuringPreparation, "preparation refusal recorded");
            AssertEqual(1, transient.ExecuteCalls, "one dispatch after preparation retry");
            AssertEqual("{\"guard\":2}", transient.ExecutedState, "use the successfully prepared guard");

            var unsafeHandler = new RuntimePreparableHandler
            {
                Prepare = context =>
                {
                    context.MarkDispatchPossible();
                    throw new InvalidOperationException("unsafe preparation");
                }
            };
            var unsafeRegistry = new ToolHandlerRegistry();
            unsafeRegistry.Register(registration, unsafeHandler);
            var unsafeRuntime = new ToolRuntime(
                unsafeRegistry, "agent", true, true);
            var unsafeResult = await unsafeRuntime.ExecuteAsync(
                new ToolExecutionContext(call, unsafeRuntime.Describe(call),
                    "run", "turn", "step", DateTime.UtcNow, false, 5),
                CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Unknown, unsafeResult.Outcome,
                "a preparation that crosses an effect boundary is unknown");
            AssertTrue(unsafeResult.MayHaveDispatched,
                "unsafe preparation cannot certify non-dispatch");

            var oversizedState = new string('x',
                ToolPreparationResult.MaxPreparedStateChars + 1);
            RuntimeThrows<ArgumentException>(() => new ToolPreparationResult(
                RuntimeResult.Ok("Prepared"), oversizedState));
            RuntimeThrows<ArgumentException>(() => new ToolPreparationResult(
                RuntimeResult.Ok("Prepared", new string('x',
                    ToolPreparationResult.MaxConfirmationDataChars + 1)),
                "{}"));
            RuntimeThrows<ArgumentException>(() => new ToolExecutionContext(
                call, policy, "run", "turn", "step", DateTime.UtcNow,
                true, 5, oversizedState));
            RuntimeThrows<ArgumentException>(() => new PendingConfirmation(
                "pending", call, policy, "step", 1, oversizedState));
        }

        private static async Task ToolRuntimeHandlesUnavailableAndAutomaticConfirmation()
        {
            var registration = RuntimeRegistration(policy: Policy(ToolEffect.Write, confirmation: true));
            foreach (var registrar in new Func<ToolExecutionContext, ToolPreparationResult, string>[]
                { null, (context, preparation) => "", (context, preparation) => { throw new InvalidOperationException("registration failed"); } })
            {
                var f = new ToolRuntimeFixture(registration, registrar: registrar);
                var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Error, result.Outcome, "unavailable registrar rejects");
                AssertTrue(!result.MayHaveDispatched && result.PendingId == null, "failed registration cannot invent pending execution");
                AssertEqual(0, f.Handler.Calls, "failed registration never executes");
            }
            var automatic = new ToolRuntimeFixture(registration, autoConfirm: true);
            automatic.Handler.Run = (context, token) => Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Already equal"), ToolEffectEvidence.VerifiedNoChange));
            var autoResult = await automatic.Runtime.ExecuteAsync(automatic.Context(), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Ok, autoResult.Outcome, "explicit auto-confirm permits handler");
            AssertEqual(1, automatic.Handler.Calls, "automatic confirmation does not retry");
        }

        private static async Task ToolRuntimeNormalizesReadResults()
        {
            foreach (var status in new[] { ToolResultStatus.Ok, ToolResultStatus.Error, ToolResultStatus.Unknown })
            {
                var f = new ToolRuntimeFixture();
                f.Handler.Run = (context, token) => Task.FromResult(new ToolHandlerResult(new RuntimeResult(status, "Read result"), ToolEffectEvidence.None));
                var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(status == ToolResultStatus.Ok ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.Error, result.Outcome, "unreliable reads are errors");
                AssertEqual(status == ToolResultStatus.Ok ? ToolResultStatus.Ok : ToolResultStatus.Error, result.Result.Status, "read terminal status");
                AssertEqual(ToolEffectEvidence.None, result.Evidence.Effect, "read result does not certify a write");
                AssertEqual(1, f.Handler.Calls, "no automatic read retry");
            }
            foreach (var evidence in new[] { ToolEffectEvidence.None, ToolEffectEvidence.Unreported, ToolEffectEvidence.VerifiedNoChange })
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(verification: ToolVerification.Tool)));
                f.Handler.Run = (context, token) => Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Read"), evidence));
                var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(evidence == ToolEffectEvidence.VerifiedNoChange ? ToolExecutionOutcome.Ok : ToolExecutionOutcome.Error,
                    result.Outcome, "read verification requirements also need actual evidence");
                AssertEqual(evidence, result.Evidence.Effect, "read policy cannot fabricate verification");
            }
        }

        private static async Task ToolRuntimeSeparatesWriteEffects()
        {
            var cases = new[]
            {
                new { Effect = ToolEffectEvidence.VerifiedChange, Status = ToolResultStatus.Ok, Dispatch = true, Expected = ToolExecutionOutcome.Ok },
                new { Effect = ToolEffectEvidence.VerifiedNoChange, Status = ToolResultStatus.Ok, Dispatch = false, Expected = ToolExecutionOutcome.Ok },
                new { Effect = ToolEffectEvidence.VerifiedNoChange, Status = ToolResultStatus.Ok, Dispatch = true, Expected = ToolExecutionOutcome.Ok },
                new { Effect = ToolEffectEvidence.Unreported, Status = ToolResultStatus.Ok, Dispatch = true, Expected = ToolExecutionOutcome.Unknown },
                new { Effect = ToolEffectEvidence.None, Status = ToolResultStatus.Ok, Dispatch = true, Expected = ToolExecutionOutcome.Unknown },
                new { Effect = ToolEffectEvidence.ObservedAfterInput, Status = ToolResultStatus.Ok, Dispatch = true, Expected = ToolExecutionOutcome.Unknown },
                new { Effect = ToolEffectEvidence.Unknown, Status = ToolResultStatus.Unknown, Dispatch = true, Expected = ToolExecutionOutcome.Unknown },
                new { Effect = ToolEffectEvidence.VerifiedChange, Status = ToolResultStatus.Error, Dispatch = true, Expected = ToolExecutionOutcome.Error },
                new { Effect = ToolEffectEvidence.None, Status = ToolResultStatus.Error, Dispatch = true, Expected = ToolExecutionOutcome.Error },
                new { Effect = ToolEffectEvidence.Unreported, Status = ToolResultStatus.Error, Dispatch = true, Expected = ToolExecutionOutcome.Unknown }
            };
            foreach (var item in cases)
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write, ToolVerification.Tool)));
                f.Handler.Run = (context, token) =>
                {
                    if (item.Dispatch) context.MarkDispatchPossible();
                    return Task.FromResult(new ToolHandlerResult(new RuntimeResult(item.Status, "Domain result", "{\"partial\":true}"), item.Effect));
                };
                var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(item.Expected, result.Outcome, "effect evidence owns write classification");
                AssertEqual(item.Expected == ToolExecutionOutcome.Unknown ? ToolEffectEvidence.Unknown : item.Effect, result.Evidence.Effect, "no-op and known partial change remain distinct");
                AssertEqual("{\"partial\":true}", result.Result.DataJson, "classification preserves domain data");
                AssertEqual(1, f.Handler.Calls, "unknown/error effects are never retried");
            }
            foreach (var effectKind in new[] { ToolEffect.Write, ToolEffect.External, ToolEffect.Unclassified })
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(effectKind)));
                f.Handler.Run = (context, token) =>
                {
                    context.MarkDispatchPossible();
                    return Task.FromResult(new ToolHandlerResult(
                        RuntimeResult.Ok("Claimed success", "{\"returnValue\":true}"),
                        ToolEffectEvidence.VerifiedChange, invocationCompleted: true));
                };
                var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Unknown, result.Outcome,
                    "opaque dispatch cannot certify its own effect");
                AssertEqual(ToolEffectEvidence.Unknown, result.Evidence.Effect,
                    "opaque dispatch retains unknown effect evidence");
                AssertTrue(result.Evidence.InvocationCompleted && ToolExecutionProgress.Capture(result).OpaqueActionCompleted,
                    "normal opaque return is recorded separately from effect verification");
                AssertEqual("{\"returnValue\":true}", result.Result.DataJson,
                    "opaque classification preserves domain diagnostics");
                AssertEqual(1, f.Handler.Calls,
                    "opaque actions are never retried automatically");
                f.Handler.Run = (context, token) => {
                    context.MarkDispatchPossible();
                    return Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("unqualified success"), ToolEffectEvidence.Unknown));
                };
                var unqualified = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertTrue(!unqualified.Evidence.InvocationCompleted,
                    "an arbitrary opaque handler's ok alone cannot enable repeated invocation");
                f.Handler.Run = (context, token) => {
                    context.MarkDispatchPossible();
                    return Task.FromResult(new ToolHandlerResult(RuntimeResult.Unknown("interrupted"), ToolEffectEvidence.Unknown));
                };
                var interrupted = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertTrue(!interrupted.Evidence.InvocationCompleted && !ToolExecutionProgress.Capture(interrupted).OpaqueActionCompleted,
                    "uncertain return cannot acquire normal-return evidence");
            }
            var missing = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write, ToolVerification.Tool)));
            var noEvidence = await missing.Runtime.ExecuteAsync(missing.Context(), CancellationToken.None);
            AssertEqual(ToolExecutionOutcome.Error, noEvidence.Outcome, "verification policy cannot supply actual evidence before dispatch");
            AssertTrue(!noEvidence.MayHaveDispatched, "unexecuted failure is not an unknown effect");
        }

        private static async Task ToolRuntimeClassifiesExceptionsAndMissingResults()
        {
            foreach (var failureCheck in new[] { 1, 2 })
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write)));
                var checks = 0;
                var runtime = new ToolRuntime(f.Registry, "agent", true, true, dispatchGuard: context =>
                {
                    if (++checks == failureCheck) throw new InvalidOperationException("catalog unavailable");
                    return null;
                });
                var rejected = await runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(ToolExecutionOutcome.Error, rejected.Outcome, "guard exceptions are pre-dispatch refusals");
                AssertEqual(ToolEffectEvidence.None, rejected.Evidence.Effect, "guard failure cannot create unknown effect");
                AssertEqual(0, f.Handler.Calls, "guard exception never reaches the writer");
            }
            foreach (var write in new[] { false, true })
            foreach (var dispatch in new[] { false, true })
            foreach (var missing in new[] { false, true })
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(write ? ToolEffect.Write : ToolEffect.Read)));
                f.Handler.Run = (context, token) =>
                {
                    if (dispatch) context.MarkDispatchPossible();
                    if (missing) return Task.FromResult<ToolHandlerResult>(null);
                    throw new InvalidOperationException("handler failed");
                };
                var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
                AssertEqual(write && dispatch ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Error, result.Outcome, "exceptions respect the dispatch boundary");
                AssertEqual(dispatch, result.MayHaveDispatched, "precise dispatch evidence");
                AssertEqual(1, f.Handler.Calls, "exceptions and missing results do not retry");
            }
        }

        private static async Task ToolRuntimePreservesCancellationEvidence()
        {
            using (var source = new CancellationTokenSource())
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write, confirmation: true)),
                    registrar: (context, preparation) => { source.Cancel(); throw new OperationCanceledException(source.Token); });
                var result = await f.Runtime.ExecuteAsync(f.Context(), source.Token);
                AssertEqual(ToolExecutionOutcome.NotDispatched, result.Outcome, "cancelled registration does not become an execution error");
                AssertTrue(result.WasCancelled, "cancelled registration carries explicit cancellation");
                AssertEqual("cancelled", ToolRunResultFactory.Create(result).Status, "real cancellation remains visible");
                AssertEqual(0, f.Handler.Calls, "cancelled registration cannot reach the handler");
            }
            foreach (var write in new[] { false, true })
            foreach (var dispatch in new[] { false, true })
            using (var source = new CancellationTokenSource())
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(write ? ToolEffect.Write : ToolEffect.Read)));
                f.Handler.Run = (context, token) =>
                {
                    if (dispatch) context.MarkDispatchPossible();
                    source.Cancel();
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("unreachable");
                };
                var result = await f.Runtime.ExecuteAsync(f.Context(), source.Token);
                AssertEqual(!dispatch ? ToolExecutionOutcome.NotDispatched : write ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Error,
                    result.Outcome, "cancellation cannot hide a possible write");
                AssertEqual(dispatch, result.MayHaveDispatched, "cancellation retains dispatch evidence");
                AssertEqual(!dispatch, result.WasCancelled, "post-dispatch uncertainty cannot become an ordinary cancellation");
                AssertEqual(1, f.Handler.Calls, "cancellation never retries");
            }
            using (var source = new CancellationTokenSource())
            {
                var f = new ToolRuntimeFixture();
                source.Cancel();
                var result = await f.Runtime.ExecuteAsync(f.Context(), source.Token);
                AssertEqual(ToolExecutionOutcome.NotDispatched, result.Outcome, "pre-cancelled call remains unexecuted");
                AssertEqual(0, f.Handler.Calls, "pre-cancellation prevents invocation");
            }
            using (var source = new CancellationTokenSource())
            {
                var f = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write, ToolVerification.Tool)));
                f.Handler.Run = (context, token) =>
                {
                    context.MarkDispatchPossible();
                    source.Cancel();
                    return Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Verified"), ToolEffectEvidence.VerifiedChange));
                };
                var result = await f.Runtime.ExecuteAsync(f.Context(), source.Token);
                AssertEqual(ToolExecutionOutcome.Ok, result.Outcome, "late cancellation does not erase a known terminal effect");
                AssertEqual(ToolEffectEvidence.VerifiedChange, result.Evidence.Effect, "verified evidence survives cancellation");
            }
        }

        private static async Task ToolRuntimePreservesResourcesAndAwaitingUser()
        {
            var reference = new ResourceRef("rna://chat/session/artifact/body?revision=7", "7");
            var references = new List<ResourceRef> { reference };
            var typed = RuntimeResult.Ok("Question", "{\"value\":null}", references);
            reference = new ResourceRef("changed");
            references.Clear();
            var exposed = typed.Resources[0];
            exposed = new ResourceRef(exposed.Uri, "changed");
            var f = new ToolRuntimeFixture();
            f.Handler.Run = (context, token) => Task.FromResult(new ToolHandlerResult(typed, ToolEffectEvidence.None, awaitingUser: true));
            var result = await f.Runtime.ExecuteAsync(f.Context(), CancellationToken.None);
            AssertTrue(result.AwaitingUser && result.Outcome == ToolExecutionOutcome.Ok, "awaiting-user is separate typed control");
            AssertEqual("rna://chat/session/artifact/body?revision=7", result.Result.Resources.Single().Uri, "exact resource URI retained");
            AssertEqual("7", result.Result.Resources.Single().Revision, "resource revision snapshot retained");
            AssertEqual("{\"value\":null}", result.Result.DataJson, "terminal data retained");
            RuntimeThrows<ArgumentException>(() => new ToolHandlerResult(RuntimeResult.Error("Failed"), awaitingUser: true));
        }

        private static void ToolRuntimeContractsRoundTrip()
        {
            var modes = new[] { "agent", "plan" };
            var policy = Policy(ToolEffect.Write, ToolVerification.Tool, true, modes: modes, risk: 3);
            modes[0] = "chat";
            AssertTrue(policy.AllowedModes.SequenceEqual(new[] { "agent", "plan" }), "policy snapshots caller-owned modes");
            var snapshot = new ToolPolicySnapshot("fixture.write", "revision-1", policy);
            var restored = JsonConvert.DeserializeObject<ToolPolicySnapshot>(JsonConvert.SerializeObject(snapshot));
            AssertTrue(restored.Policy != null && snapshot.Matches(restored), "typed policy survives the explicit JSON constructor");
            AssertEqual(ToolVerification.Tool, restored.Policy.Verification, "verification requirement retained");
            AssertEqual(ToolEffect.Write, restored.Policy.Effect, "typed effect policy retained");
            RuntimeThrows<JsonSerializationException>(() => JsonConvert.DeserializeObject<ToolPolicy>("{\"AllowedModes\":[\"agent\"]}"));
            foreach (var field in new[] { "Effect", "Verification", "RequiresConfirmation", "IndependentLocalRead", "RiskLevel" })
            {
                var incomplete = JObject.FromObject(policy);
                incomplete.Remove(field);
                RuntimeThrows<JsonSerializationException>(() => JsonConvert.DeserializeObject<ToolPolicy>(incomplete.ToString(Formatting.None)));
            }
            var old = new ToolPolicySnapshot("fixture.write", "revision", true, true);
            var oldJson = JObject.FromObject(old);
            oldJson.Remove("Policy");
            var restoredOld = JsonConvert.DeserializeObject<ToolPolicySnapshot>(oldJson.ToString(Formatting.None));
            AssertTrue(restoredOld.Policy == null && old.Matches(restoredOld), "legacy bool snapshot remains readable without fabricated typed policy");
            var context = new ToolExecutionContext(new ToolCall("call_roundtrip", "fixture.write", "{}"), snapshot,
                "run", "turn", "step", DateTime.UtcNow, true, 1);
            var record = new ToolExecutionRecord(context, ToolExecutionOutcome.Ok, context.StartedUtc,
                evidence: new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, ToolEffectEvidence.VerifiedNoChange),
                result: RuntimeResult.Ok("No change", "{\"large_payload\":true}"));
            var json = JsonConvert.SerializeObject(record);
            AssertTrue(JObject.Parse(json)["Result"] == null, "runtime record does not duplicate terminal model payload");
            var replay = JsonConvert.DeserializeObject<ToolExecutionRecord>(json);
            AssertEqual(ToolEffectEvidence.VerifiedNoChange, replay.Evidence.Effect, "compact no-op evidence round-trips");
            AssertTrue(replay.Context.Policy.Matches(snapshot), "nested execution policy round-trips");
            var recoveryIdentity = new ResourceIdentity(
                "rna://vba/document/component/module1");
            var recovery = new ToolRecoveryContract(
                ToolFailureKind.ConflictNoEffect,
                ToolRetryPolicy.RefreshRequired,
                recoveryIdentity,
                ResourceRepresentations.Source,
                "VBA module: Module1");
            var failed = new ToolExecutionRecord(context,
                ToolExecutionOutcome.Error, context.StartedUtc, "Conflict",
                result: RuntimeResult.Error("Conflict"), recovery: recovery);
            var failedReplay = JsonConvert.DeserializeObject<ToolExecutionRecord>(
                JsonConvert.SerializeObject(failed));
            AssertEqual(ToolFailureKind.ConflictNoEffect,
                failedReplay.Recovery.FailureKind,
                "typed recovery class survives durable replay");
            AssertTrue(failedReplay.Recovery.ResourceIdentity.Equals(
                    recoveryIdentity) &&
                failedReplay.Recovery.View == ResourceRepresentations.Source,
                "exact recovery evidence requirement survives durable replay");
            var legacyRecord = JObject.FromObject(record);
            legacyRecord.Remove("Evidence");
            var legacyReplay = JsonConvert.DeserializeObject<ToolExecutionRecord>(legacyRecord.ToString(Formatting.None));
            AssertEqual(ToolEffectEvidence.Unreported, legacyReplay.Evidence.Effect, "legacy records never acquire fabricated verification");
            foreach (var malformed in new[] { "{}", "{\"Effect\":\"VerifiedNoChange\"}", "{\"Dispatch\":\"NotDispatched\"}" })
                RuntimeThrows<JsonSerializationException>(() => JsonConvert.DeserializeObject<ToolExecutionEvidence>(malformed));
            RuntimeThrows<ArgumentException>(() => new ToolExecutionEvidence(ToolDispatchEvidence.NotDispatched, ToolEffectEvidence.VerifiedChange));
        }

        private static void ToolRunResultProjectsTerminalStates()
        {
            var context = new ToolRuntimeFixture().Context();
            var cases = new[]
            {
                new { Outcome = ToolExecutionOutcome.Ok, Result = RuntimeResult.Ok("read", "{\"value\":1}"), Status = "ok" },
                new { Outcome = ToolExecutionOutcome.Error, Result = RuntimeResult.Error("rejected", "{\"code\":\"write_rejected\",\"retryable\":true}"), Status = "error" },
                new { Outcome = ToolExecutionOutcome.Unknown, Result = RuntimeResult.Unknown("uncertain", "{\"code\":\"effect_unknown\"}"), Status = "unknown" }
            };
            foreach (var item in cases)
            {
                var record = new ToolExecutionRecord(context, item.Outcome,
                    context.StartedUtc, item.Result.Message,
                    result: item.Result);
                var projection = ToolRunResultFactory.Create(record);
                AssertEqual(ToolRunResult.ContractType, projection.Type,
                    "manual result type is explicit");
                AssertEqual(ToolRunResult.CurrentContractVersion,
                    projection.ContractVersion, "manual result version is explicit");
                AssertEqual(item.Status, projection.Status,
                    "typed runtime outcome owns local status");
                AssertEqual(item.Result.DataJson, projection.DataJson,
                    "terminal data is not rewritten");
            }
        }

        private static void ToolRunResultProjectsRuntimePauses()
        {
            var context = new ToolRuntimeFixture().Context();
            var pending = new ToolExecutionRecord(context,
                ToolExecutionOutcome.AwaitingConfirmation,
                context.StartedUtc, "Confirm", mayHaveDispatched: false,
                pendingId: "pending");
            var pendingUi = ToolRunResultFactory.Create(pending);
            AssertEqual("awaiting_confirmation", pendingUi.Status,
                "confirmation is an explicit local control state");
            AssertEqual("pending", pendingUi.PendingId,
                "pending identity stays in runtime/UI");
            AssertEqual(context.Policy.Revision, pendingUi.CatalogRevision,
                "confirmation pins the exact catalog revision");
            AssertTrue(pending.Result == null,
                "confirmation does not fabricate a terminal result");
            var awaiting = new ToolExecutionRecord(context,
                ToolExecutionOutcome.Ok, context.StartedUtc, "Answer",
                awaitingUser: true,
                result: RuntimeResult.Ok("Question", "{}"));
            AssertEqual("awaiting_user",
                ToolRunResultFactory.Create(awaiting).Status,
                "user-input control remains separate from terminal status");
        }

        private static void ToolRunResultPreservesErrorMetadata()
        {
            var context = new ToolRuntimeFixture().Context();
            var data = new JObject
            {
                ["code"] = "runtime_code",
                ["retryable"] = true,
                ["stamp"] = RuntimeIsoText,
                ["literal"] = "\\n\t\"quoted\""
            }.ToString(Formatting.None);
            var record = new ToolExecutionRecord(context,
                ToolExecutionOutcome.Error, context.StartedUtc, "Failed",
                result: RuntimeResult.Error("Failed", data));
            var projection = ToolRunResultFactory.Create(record);
            AssertEqual("runtime_code", projection.ErrorCode,
                "typed error code is projected without prose inference");
            AssertEqual(true, projection.Retryable,
                "typed retry metadata is retained");
            AssertEqual(data, projection.DataJson,
                "literal payload bytes are retained");
            AssertEqual(JTokenType.String,
                RuntimeData(projection.DataJson)["stamp"].Type,
                "ISO text is not converted into a date token");
        }

        private static void ToolRunResultDistinguishesCancellationFromRejection()
        {
            var context = new ToolRuntimeFixture().Context();
            foreach (var code in new[] { "repeated_unknown_tool_call", "repeated_tool_failure", "repeated_tool_no_progress", (string)null })
            {
                var record = new ToolExecutionRecord(context, ToolExecutionOutcome.NotDispatched, context.StartedUtc,
                    "Not dispatched; cancellation wording is not evidence.", mayHaveDispatched: false,
                    result: code == null ? null : RuntimeResult.Error("Blocked repeat", new JObject { ["code"] = code }.ToString()));
                var projection = ToolRunResultFactory.Create(record);
                AssertEqual("error", projection.Status, "runtime rejection is not a cancellation");
                AssertEqual(code ?? "tool_not_dispatched", projection.ErrorCode, "exact rejection reason survives projection");
                AssertEqual(0, projection.ToolStepsConsumed, "rejected calls do not become executed attempts");
                var activity = RNAssistant.Office.AgentTranscript.CreateToolActivity(new ToolInvocation { ToolId = context.Call.Name }, projection, "tool");
                AssertEqual("failed", activity.Status, "UI receives the failure channel with its reason");
            }
            var cancelled = new ToolExecutionRecord(context, ToolExecutionOutcome.NotDispatched, context.StartedUtc,
                "Stopped", mayHaveDispatched: false, wasCancelled: true);
            var materialized = new ToolResultMaterialization(RuntimeResult.Error("Stopped", "{\"code\":\"tool_not_dispatched\"}"));
            AssertEqual("cancelled", ToolRunResultFactory.Create(cancelled, materialized).Status,
                "terminal materialization cannot erase an actual cancellation");
        }

        private static void ToolRunResultProjectionCannotChangeExecution()
        {
            var cases = new[]
            {
                new { Outcome = ToolExecutionOutcome.Ok, Status = ToolResultStatus.Ok, Effect = ToolEffectEvidence.VerifiedNoChange },
                new { Outcome = ToolExecutionOutcome.Error, Status = ToolResultStatus.Error, Effect = ToolEffectEvidence.VerifiedChange },
                new { Outcome = ToolExecutionOutcome.Unknown, Status = ToolResultStatus.Unknown, Effect = ToolEffectEvidence.Unknown }
            };
            foreach (var item in cases)
            {
                var context = new ToolRuntimeFixture(RuntimeRegistration(policy: Policy(ToolEffect.Write))).Context();
                var original = new RuntimeResult(item.Status, "Executed", "{\"stamp\":\"" + RuntimeIsoText + "\"}");
                var evidence = new ToolExecutionEvidence(ToolDispatchEvidence.MayHaveDispatched, item.Effect);
                var record = new ToolExecutionRecord(context, item.Outcome, context.StartedUtc, "Executed", evidence: evidence, result: original);
                var before = JsonConvert.SerializeObject(record);
                var materialized = new ToolResultMaterialization(record.Result);
                var reference = new ResourceRef("rna://chat/session/artifact/full/revision/1", "1");
                materialized.IncludeResultResource(reference, ChatArtifactKinds.ToolResult);
                materialized.ReplaceResult(new RuntimeResult(item.Status, "Projection message", "{\"loaded\":false}", materialized.Result.Resources));
                var parsedData = materialized.Data;
                var ui = ToolRunResultFactory.Create(record, materialized);
                ui.Success = !ui.Success;
                ui.Status = "prepared";
                ui.Message = "UI only";
                ui.DataJson = "UI_ONLY";
                AssertEqual(null, typeof(ResourceRef).GetProperty("Uri").GetSetMethod(false), "resource identity is immutable");
                AssertEqual(null, typeof(ResourceRef).GetProperty("Revision").GetSetMethod(false),
                    "exact resource references cannot be mutated by UI consumers");
                var wire = ToolResultWire.Read(AgentJsonProtocol.BuildToolResult(
                    new ToolInvocation { ToolCallId = context.Call.Id, ToolId = context.Call.Name }, materialized));
                AssertTrue(ReferenceEquals(parsedData, materialized.Data),
                    "request-local materialization owns one parsed result tree");
                AssertTrue(wire.Success, "UI mutation cannot invalidate the model resource relation");
                AssertEqual(item.Status, wire.Result.Status, "projection keeps the terminal status");
                AssertEqual("Projection message", wire.Result.Message, "UI prose is not model data");
                AssertEqual(reference.Uri, wire.ResultResource.Uri, "UI references do not alias model references");
                AssertEqual("1", wire.ResultResource.Revision, "UI cannot change the model result revision");
                AssertEqual(before, JsonConvert.SerializeObject(record), "projection does not rewrite counts or execution evidence");
                AssertTrue(ReferenceEquals(original, record.Result) && ReferenceEquals(evidence, record.Evidence),
                    "the immutable executed result and evidence remain the originals");
            }
        }

        private static void ToolRunResultRejectsMissingExecutionRecord()
        {
            var projection = ToolRunResultFactory.Create(null);
            AssertEqual("error", projection.Status,
                "missing runtime record is a definite projection failure");
            AssertEqual("missing_execution_record", projection.ErrorCode,
                "missing runtime record has an exact code");
        }

        private static JToken RuntimeData(string json)
        {
            return JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
        }

        private static TException RuntimeThrows<TException>(Action action) where TException : Exception
        {
            try { action(); }
            catch (TException ex) { return ex; }
            throw new InvalidOperationException("Expected " + typeof(TException).Name);
        }

        private sealed class RuntimeTestHandler : IReadOnlyToolHandler, IManagedMutationToolHandler, IOpaqueActionToolHandler
        {
            internal int Calls;
            internal Func<ToolHandlerContext, CancellationToken, Task<ToolHandlerResult>> Run;
            public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken cancellationToken)
            {
                Calls++;
                return Run == null ? Task.FromResult(new ToolHandlerResult(RuntimeResult.Ok("Read"), ToolEffectEvidence.None)) : Run(context, cancellationToken);
            }
        }

        private sealed class ReadOnlyRuntimeHandler : IReadOnlyToolHandler
        {
            public Task<ToolHandlerResult> ExecuteAsync(
                ToolHandlerContext context, CancellationToken cancellationToken)
            {
                return Task.FromResult(new ToolHandlerResult(
                    RuntimeResult.Ok("Read"), ToolEffectEvidence.None));
            }
        }

        private sealed class RuntimePreparableHandler : IPreparableToolHandler, IManagedMutationToolHandler, IOpaqueActionToolHandler
        {
            internal int PrepareCalls;
            internal int ExecuteCalls;
            internal string ExecutedState;
            internal ToolPreparationResult LastPreparation;
            internal Func<ToolHandlerContext, ToolPreparationResult> Prepare;

            public Task<ToolPreparationResult> PrepareAsync(
                ToolHandlerContext context, CancellationToken cancellationToken)
            {
                PrepareCalls++;
                if (Prepare != null)
                    return Task.FromResult(Prepare(context));
                LastPreparation = new ToolPreparationResult(
                    RuntimeResult.Ok("Prepared", "{\"preview\":true}"),
                    "{\"guard\":1}");
                return Task.FromResult(LastPreparation);
            }

            public Task<ToolHandlerResult> ExecuteAsync(
                ToolHandlerContext context, CancellationToken cancellationToken)
            {
                ExecuteCalls++;
                ExecutedState = context.PreparedStateJson;
                context.MarkDispatchPossible();
                return Task.FromResult(new ToolHandlerResult(
                    RuntimeResult.Ok("Changed"),
                    ToolEffectEvidence.VerifiedChange));
            }
        }

        private sealed class ToolRuntimeFixture
        {
            internal readonly ToolRegistration Registration;
            internal readonly ToolHandlerRegistry Registry = new ToolHandlerRegistry();
            internal readonly RuntimeTestHandler Handler = new RuntimeTestHandler();
            internal readonly ToolRuntime Runtime;

            internal ToolRuntimeFixture(ToolRegistration registration = null, string mode = "agent", bool autoConfirm = false,
                bool allowsConfirmation = true,
                Func<ToolExecutionContext, ToolPreparationResult, string> registrar = null)
            {
                Registration = registration ?? RuntimeRegistration();
                Registry.Register(Registration, Handler);
                Runtime = new ToolRuntime(Registry, mode, autoConfirm, allowsConfirmation, registrar);
            }

            internal ToolExecutionContext Context(string arguments = "{}", bool confirmed = false,
                ToolPolicySnapshot snapshot = null, string toolId = null)
            {
                var call = new ToolCall("call_fixture", toolId ?? Registration.Descriptor.Id, arguments);
                return new ToolExecutionContext(call, snapshot ?? Runtime.Describe(call) ??
                    new ToolPolicySnapshot(call.Name, Registration.Revision, Registration.Policy),
                    "run", "turn", "step", DateTime.UtcNow, confirmed, 5);
            }
        }
    }
}
