using RNAssistant.Application.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Services;
using RuntimeResult = RNAssistant.Core.Tools.Contracts.ToolResult;

namespace RNAssistant.Office.Tools
{
    internal sealed class ExternalBrowserPrepared
    {
        public BrowserPageHandle Target { get; set; }
        public ResourceRef Observation { get; set; }
        public string PreparationId { get; set; }
        public BrowserAgentOpenRequest Open { get; set; }
        public bool Visual { get; set; }
        public BrowserDialogResponse Dialog { get; set; }
        public ResourceRef[] UploadResources { get; set; }

        internal ResourceIdentity MutationTarget => Observation?.Identity ??
            new ResourceIdentity(ResourceUri.Create("browser", Open.OwnerScope.ChatId, "open", Open.OperationId));
    }

    // Semantic admission and existing runtime evidence; native Page owns element bindings/effects.
    internal sealed partial class ExternalBrowserToolHandler : IPreparableToolHandler, IManagedMutationToolHandler
    {
        internal const string Open = "browser.open", Fill = "browser.fill", Click = "browser.click", Navigate = "browser.navigate", Drag = "browser.drag", Hover = "browser.hover", Scroll = "browser.scroll", PressKey = "browser.press_key", Select = "browser.select", Check = "browser.check";
        internal const string Focus = "browser.focus", Type = "browser.type", SelectText = "browser.select_text";
        internal const string Activate = "browser.activate", Back = "browser.back", Forward = "browser.forward", Reload = "browser.reload", Close = "browser.close";
        internal const string Dialog = "browser.dialog";
        internal const string Upload = "browser.upload";
        private static bool PageCommand(string id) => id == Back || id == Forward || id == Reload || id == Close;
        internal static bool Owns(string id) { return id == Open || id == Fill || id == Click || id == Navigate || id == Drag || id == Hover || id == Scroll ||
            id == PressKey || id == Select || id == Check || id == Focus || id == Type || id == SelectText || id == Activate ||
            id == Dialog || id == Upload || PageCommand(id); }
        internal static ToolBinding BindingFor(string id) { return new ToolBinding(id + ".v6"); }
        private readonly ChatSession _session;
        private readonly Func<IBrowserReadSource> _source;
        private readonly Func<ChatSession, IDisposable> _documentAccess;
        private readonly ExternalBrowserResourceProvider _provider;
        private readonly ResourceGatewayService _gateway;
        private readonly Action<string, IReadOnlyList<ChatAttachment>> _captureMedia;
        private readonly bool _includeImages;

        internal ExternalBrowserToolHandler(ChatSession session, Func<IBrowserReadSource> source,
            Func<ChatSession, IDisposable> documentAccess, ResourceGatewayService gateway = null,
            Action<string, IReadOnlyList<ChatAttachment>> captureMedia = null, AppSettings settings = null)
        { _session = session; _source = source; _documentAccess = documentAccess; _gateway = gateway; _provider = gateway?.BrowserProvider;
            _captureMedia = captureMedia; _includeImages = captureMedia != null && ResourceMediaMessages.BrowserImagesEnabled(settings); }

        private static ToolPolicy InputPolicy() => new ToolPolicy(ToolEffect.Write, ToolVerification.ObservedInput,
            true, false, new[] { "agent" }, 1, manualVerificationAfterUnknown: true);

        internal static IEnumerable<ToolCatalogEntry> Catalog()
        {
            yield return OpenCatalog();
            yield return ControllerToolCatalogEntry.CreateTypedProjection(new ToolDescriptor(Dialog,
                "Answer the latest pending native dialog on the exact Browser page. Use accept=false to dismiss; text is optional when accepting a prompt.",
                "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":240,\"description\":\"The Browser page with the observed pending dialog.\"},\"accept\":{\"type\":\"boolean\",\"description\":\"Accept or dismiss the observed dialog.\"},\"text\":{\"type\":\"string\",\"maxLength\":1024,\"description\":\"Text to supply to an accepted prompt.\"}},\"required\":[\"target\",\"accept\"],\"additionalProperties\":false}"),
                NavigationPolicy(), BindingFor(Dialog), scope: "session", mutatesLocalState: true);
            yield return ControllerToolCatalogEntry.CreateTypedProjection(new ToolDescriptor(Activate,
                "Show the existing exact Browser tab and inspect it.",
                "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":240,\"description\":\"Exact live Browser page target returned from discovery.\"}},\"required\":[\"target\"],\"additionalProperties\":false}"),
                NavigationPolicy(), BindingFor(Activate), scope: "session", mutatesLocalState: true);
            foreach (var operation in new[] { Back, Forward, Reload, Close })
                yield return ControllerToolCatalogEntry.CreateTypedProjection(new ToolDescriptor(operation,
                    "Apply " + operation.Substring("browser.".Length) + " to the exact observed local Browser page. History stays inside its existing owner scope.",
                    "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":240,\"description\":\"Exact live Browser page target.\"}},\"required\":[\"target\"],\"additionalProperties\":false}"),
                    NavigationPolicy(), BindingFor(operation), scope: "session", mutatesLocalState: true);
            foreach (var entry in InputCatalog()) yield return entry;
            foreach (var id in new[] { Fill, Click, Navigate })
            {
                var properties = new Dictionary<string, object> {
                    ["target"] = new { type = "string", description = "Exact Browser page target returned by core.find/read in this conversation.", minLength = 1, maxLength = 240 },
                    ["name"] = new { type = "string", description = "Exact observed textbox or button name; must identify one visible element.", minLength = 1, maxLength = 160 }
                };
                if (id == Fill) properties["value"] = new { type = "string", description = "Replacement textbox value; read-back compares it internally.",
                    minLength = 0, maxLength = 1024 };
                if (id == Navigate) {
                    properties.Remove("name");
                    properties["locator"] = new { type = "string", description = "Exact local locator from current Browser discovery. Network URLs are refused.", minLength = 1, maxLength = 2048 };
                    properties["linkName"] = new { type = "string", description = "Exact observed name of one visible HTML link. Follow its bound href in this tab. Provide either locator or linkName, never both.", minLength = 1, maxLength = 160 };
                }
                if (id == Click) { AddPointerSchema(properties); AddCoordinateSchema(properties); properties["expect"] = ResourceModelReadSchema.BrowserCondition(2000, "download"); }
                var schema = JsonConvert.SerializeObject(new { type = "object", properties,
                    required = id == Fill ? new[] { "target", "name", "value" } : new[] { "target" }, additionalProperties = false });
                if (id == Navigate) {
                    var shape = JObject.Parse(schema);
                    shape["anyOf"] = new JArray(new JObject { ["required"] = new JArray("locator") }, new JObject { ["required"] = new JArray("linkName") });
                    schema = shape.ToString(Formatting.None);
                }
                var descriptor = new ToolDescriptor(id,
                    id == Navigate ? "Navigate the exact owned Browser page to a discovered local locator or observed local link. Supply exactly one of locator/linkName and use a fresh delivered observation. " +
                    "The result verifies committed local navigation and returns the destination observation. Manual control blocks agent navigation." :
                    "Requires a fresh delivered observation of the owned local page. The resulting observation can be used for the next action. " +
                    (id == Fill ? "Fill one visible textbox with the exact observed name; verify its value internally. " :
                    "Click a visible observed element. Optional expect checks a specific state after input. A click without expect returns completed input and a fresh observation. For links use browser.navigate with linkName. ") +
                    "Rejects stale, ambiguous, disabled, sensitive, user-edited or incompletely observed targets. A changed document or missing read-back is unknown and must not be retried.", schema);
                yield return ControllerToolCatalogEntry.CreateTypedProjection(descriptor,
                    id == Navigate ? NavigationPolicy() : InputPolicy(),
                    BindingFor(id), scope: "session", mutatesLocalState: true);
            }
        }

        private static ToolPolicy NavigationPolicy() => new ToolPolicy(ToolEffect.Write, ToolVerification.Tool, true, false,
            new[] { "agent" }, 1, manualVerificationAfterUnknown: true);

        public Task<ToolPreparationResult> PrepareAsync(ToolHandlerContext context, CancellationToken token)
        {
            return Task.Run(() =>
            {
                ExternalBrowserPrepared prepared = null;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (context.Execution.Call.Name == Open) return PrepareOpen(context, token);
                    if (context.Execution.Call.Name == Activate) return PrepareActivation(context);
                    var source = _source?.Invoke() as IBrowserActionSource;
                    var name = ToolArgumentReader.String(context.Arguments, "target", "");
                    var matches = source?.TargetsFor(_session?.Id).Where(item => item.Target == name).ToArray() ?? new BrowserPageHandle[0];
                    if (matches.Length > 1) throw Error("The browser page is ambiguous. Select an exact page from discovery.", "resource_target_ambiguous");
                    var target = matches.SingleOrDefault();
                    if (target == null) throw Error(source is IBrowserOpenSource ? "Native Browser execution/input is unavailable. A source-only tab does not grant page actions." :
                        "Open the Browser page from this chat first.", source is IBrowserOpenSource ? "browser_execution_unavailable" : "browser_page_unavailable");
                    if (context.Execution.Call.Name == Dialog) return PrepareDialog(context, source, target, token);
                    var accepted = _session.Messages.SingleOrDefault(message => message.Role == "assistant" &&
                        message.ToolCallId == context.Execution.Call.Id && message.RunId == context.Execution.RunId &&
                        message.AcceptedCallOrigin?.StepId == context.Execution.StepId);
                    var uri = ResourceUri.Create("browser", target.ChatId, target.SessionId);
                    var coordinate = context.Arguments.ContainsKey("point") || context.Arguments.ContainsKey("path") || context.Arguments.ContainsKey("strokes");
                    var observation = accepted?.ResourceEvidence?.Where(evidence => evidence.Immutable &&
                        evidence.ReadMetadata?.DescriptorAtRead?.Kind == ExternalBrowserResourceProvider.Kind &&
                        evidence.Resource.IsExact && evidence.View == (coordinate ? "media" : "text") && evidence.Payload != null &&
                        evidence.Payload.Sha256 == evidence.ContentSha256 && (coordinate || evidence.Coverage?.Start == 0) &&
                        _session.Messages.Any(message => message.Role != "assistant" && message.RunId == context.Execution.RunId &&
                            (message.ResourceEvidence ?? new List<ResourceEvidence>()).Any(item => item.EvidenceId == evidence.EvidenceId &&
                                (item.BrowserOrigin.HasValue && item.BrowserOrigin == evidence.BrowserOrigin || message.ToolName == "core.read" && !item.BrowserOrigin.HasValue))) &&
                        evidence.ReadMetadata?.RepresentationComplete == true &&
                        evidence.ReadMetadata.RequestedCoverage?.Kind == ResourceCoverageKinds.Whole)
                        .OrderBy(evidence => evidence.ObservedAt).SelectMany(evidence => evidence.Dependencies).LastOrDefault(dependency =>
                            dependency.Kind == "immutable-snapshot" && dependency.View == (coordinate ? "media" : "text") &&
                            dependency.Resource.Uri == uri && dependency.Resource.IsExact)?.Resource;
                    if (observation == null)
                        return new ToolPreparationResult(RuntimeResult.Error(coordinate ? "Read the current viewport as media in this run before coordinate input; retained or omitted pixels do not authorize it." :
                            "Read the current browser page in this conversation before acting; an omitted read does not authorize an action.", Code("browser_observation_required")),
                            recovery: new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                                new ResourceIdentity(uri), coordinate ? "media" : "text", target.Target));
                    using (DocumentAccessGate.BeginOperation()) using (_documentAccess?.Invoke(_session)) { }
                    prepared = new ExternalBrowserPrepared { Target = target, Observation = observation, Visual = coordinate,
                        PreparationId = Guid.NewGuid().ToString("N") };
                    var navigate = context.Execution.Call.Name == Navigate;
                    var url = ToolArgumentReader.String(context.Arguments, "locator", null);
                    var link = ToolArgumentReader.String(context.Arguments, "linkName", null);
                    if (navigate && ((url == null) == (link == null)))
                        throw Error("Provide exactly one of locator or linkName.", "browser_action_invalid");
                    RNAssistant.Application.BrowserLocalLocator local = null;
                    if (navigate && url != null && !RNAssistant.Application.BrowserLocalLocator.TryParse(url, out local))
                        throw Error("Browser navigation accepts local locators only.", "browser_action_invalid");
                    if (navigate && url != null && !((_source() as IBrowserOpenSource)?.OpenableTargetsFor(ExternalBrowserResourceProvider.Owner(_session))
                        .Any(item => item.Target.DisplayLocator == local.ContentLocator) ?? false))
                        throw Error("Select a local destination issued by the current source catalog.", "browser_source_unavailable");
                    var request = InputRequest(context, navigate ? link : ToolArgumentReader.String(context.Arguments, "name", ""), url);
                    if (context.Execution.Call.Name == Upload)
                    {
                        request.UploadFiles = ResolveUploadFiles(context, token);
                        prepared.UploadResources = request.UploadFiles.Select(file => file.Reference).ToArray();
                    }
                    if (request.Expect?.Kind == BrowserConditionKind.Download)
                    {
                        if (_provider == null) throw Error("The Browser download resource owner is unavailable.", "browser_download_unavailable");
                        request.PublishDownload = _provider.BindDownload(_session, target);
                    }
                    if (!navigate && !PageCommand(context.Execution.Call.Name) && source is IBrowserDialogSource)
                        request.Operation = ToolOperationReference.Capture(context.Execution, target.SessionId,
                            target.DocumentGeneration.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            new ResourceIdentity(ResourceUri.Create("browser-dialog", target.ChatId, target.SessionId, context.Execution.Call.Id)), "status");
                    request.IncludeImage = _includeImages && (coordinate || request.Action == "click" || request.Action == "drag" ||
                        request.Action == "scroll" || navigate || PageCommand(context.Execution.Call.Name));
                    source.PrepareAsync(target, observation.Revision, prepared.PreparationId, request, token).GetAwaiter().GetResult();
                    if (source != _source() || !source.TargetsFor(_session.Id).Any(target.Matches)) throw Error("The browser owner changed.", "browser_document_stale");
                    using (DocumentAccessGate.BeginOperation()) using (_documentAccess?.Invoke(_session)) { }
                    return new ToolPreparationResult(RuntimeResult.Ok("Browser action prepared; its exact target and user control will be checked again before dispatch."), JsonConvert.SerializeObject(prepared));
                }
                catch (ResourceRequestException error)
                {
                    return new ToolPreparationResult(RuntimeResult.Error(error.Message, Code(error.ErrorCode)), recovery: RefusalRecovery(error, prepared));
                }
            }, token);
        }

        private static ToolRecoveryContract RefusalRecovery(ResourceRequestException error, ExternalBrowserPrepared prepared)
        {
            if ((error.ErrorCode == "browser_page_unavailable" || error.ErrorCode == "browser_user_control") && prepared?.Observation != null)
                return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.ControlRequired,
                    prepared.Observation.Identity, semanticTarget: prepared.Target.Target);
            if (prepared?.Observation != null)
                switch (error.ErrorCode)
                {
                    case "browser_target_ambiguous" when !prepared.Visual:
                    case "browser_observation_stale":
                    case "browser_preparation_stale":
                    case "browser_document_changed":
                    case "browser_layout_changed":
                        return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                            prepared.Observation.Identity, prepared.Visual ? "media" : "text", prepared.Target.Target);
                }
            return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect,
                error.ErrorCode == "browser_effect_unknown" ? ToolRetryPolicy.None : ToolRetryPolicy.Replan);
        }

        public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken token)
        { return Task.Run(() => context.Execution.Call.Name == Open || context.Execution.Call.Name == Activate
            ? ExecuteOpen(context, token) : ExecuteBound(context, token), token); }

        private ToolHandlerResult ExecuteBound(ToolHandlerContext context, CancellationToken token)
        {
            // Confirmed resumption can arrive on the UI thread too. Keep the synchronous document
            // gate on one worker through dispatch, read-back and terminal publication.
            token.ThrowIfCancellationRequested();
            using (DocumentAccessGate.BeginOperation())
            using (_documentAccess?.Invoke(_session))
            {
                ToolHandlerResult completed;
                ExternalBrowserPrepared prepared = null;
                var visualEffect = BrowserActionEffect.Rejected;
                var source = _source?.Invoke() as IBrowserActionSource;
                try
                {
                    prepared = JsonConvert.DeserializeObject<ExternalBrowserPrepared>(context.PreparedStateJson);
                    if (prepared?.Target == null || source == null || prepared.Target.ChatId != _session.Id ||
                        !source.TargetsFor(_session.Id).Any(prepared.Target.Matches)) throw Error("The prepared browser owner changed.", "browser_document_stale");
                    if (prepared.UploadResources != null) VerifyUploadSources(context, prepared.UploadResources);
                    var navigation = context.Execution.Call.Name == Navigate || PageCommand(context.Execution.Call.Name);
                    var native = prepared.Dialog == null
                        ? source.ActAsync(prepared.Target, prepared.PreparationId, context.MarkDispatchPossible, token, navigation).GetAwaiter().GetResult()
                        : ((IBrowserDialogSource)source).ReplyDialogAsync(prepared.Target, prepared.Dialog, context.MarkDispatchPossible, token).GetAwaiter().GetResult();
                    visualEffect = native.Effect;
                    if (navigation && !native.Closed && native.Effect == BrowserActionEffect.VerifiedChange &&
                        (native.NavigationTarget == null || native.NavigationTarget.DocumentGeneration <= prepared.Target.DocumentGeneration))
                        throw Error("Navigation has no fresh document evidence.", "browser_effect_unknown");
                    var after = navigation && native.NavigationTarget != null ? native.NavigationTarget : prepared.Target;
                    if (source != _source() || after.ChatId != prepared.Target.ChatId || after.SessionId != prepared.Target.SessionId ||
                        native.Closed == source.TargetsFor(_session.Id).Any(after.Matches)) throw Error("The browser owner changed after dispatch.", "browser_effect_unknown");
                    using (_documentAccess?.Invoke(_session)) { } // User/host changes outside our gate must also fail closed.
                    completed = ActionResult(native, after, context.Execution.Call.Id, context.MayHaveDispatched);
                }
                catch (Exception error)
                {
                    if (context.MayHaveDispatched) source?.BlockActions(prepared?.Target);
                    try
                    {
                        if (!context.MayHaveDispatched && error is ResourceRequestException refusal)
                            return context.Complete(new ToolHandlerResult(RuntimeResult.Error(refusal.Message, Code(refusal.ErrorCode)),
                                ToolEffectEvidence.None, recovery: RefusalRecovery(refusal, prepared)));
                        context.CompleteFailure(error);
                    }
                    finally { source?.PresentResult(prepared?.Target, prepared?.PreparationId,
                        context.MayHaveDispatched ? BrowserActionEffect.Unknown : BrowserActionEffect.Rejected); }
                    throw;
                }
                // A renderer read-back alone must not paint success before runtime accepts its terminal.
                try
                {
                    var terminal = context.Complete(completed);
                    source.PresentResult(prepared.Target, prepared.PreparationId,
                        terminal.Effect == ToolEffectEvidence.Unknown ? BrowserActionEffect.Unknown : visualEffect);
                    return terminal;
                }
                catch
                {
                    source.BlockActions(prepared.Target);
                    source.PresentResult(prepared.Target, prepared.PreparationId, BrowserActionEffect.Unknown);
                    throw;
                }
            }
        }

        private ToolPreparationResult PrepareDialog(ToolHandlerContext context, IBrowserActionSource source, BrowserPageHandle target, CancellationToken token)
        {
            if (!(source is IBrowserDialogSource dialogs))
                throw Error("The current Browser host does not support native dialog responses.", "browser_execution_unavailable");
            var operation = dialogs.CurrentDialogAsync(target, token).GetAwaiter().GetResult();
            if (operation == null || operation.RunId != context.Execution.RunId ||
                !_session.Messages.Any(message => message.Role != "assistant" && message.RunId == operation.RunId &&
                    message.ToolCallId == operation.CallId && (message.ResourceEvidence ?? new List<ResourceEvidence>()).Any(item =>
                        item.OperationObservation?.Operation.Matches(operation) == true && item.OperationObservation.State == ToolOperationState.Running)))
                throw Error("The current run has no observed pending dialog on this page.", "browser_dialog_stale");
            return new ToolPreparationResult(RuntimeResult.Ok("Reply to the observed Browser dialog."),
                JsonConvert.SerializeObject(new ExternalBrowserPrepared { Target = target, Visual = true,
                    Observation = new ResourceRef(operation.StatusResource.Uri, null),
                    Dialog = new BrowserDialogResponse { Operation = operation, Accept = ToolArgumentReader.Boolean(context.Arguments, "accept", false),
                        Text = ToolArgumentReader.String(context.Arguments, "text", null) } }));
        }

        private ToolHandlerResult ActionResult(BrowserActionResult native, BrowserPageHandle target, string callId, bool dispatched)
        {
            var read = native.Inspection?.Observation != null ? _provider?.PublishAfterAction(_session, target, native.Inspection, !dispatched) : null;
            var report = new BrowserActionReport { Code = ExternalBrowserPolicy.SafeActionCode(native.Code), Target = target.Target,
                Observation = ProjectInspection(read, target), CompletedPoints = native.CompletedPoints, CompletedStrokes = native.CompletedStrokes,
                Dialog = native.Dialog };
            var data = JsonConvert.SerializeObject(report);
            var resources = read?.ResourceRefs;
            RuntimeResult result;
            ToolEffectEvidence effect;
            ToolRecoveryContract recovery = null;
            var page = new ResourceIdentity(ResourceUri.Create("browser", target.ChatId, target.SessionId));
            switch (native.Effect)
            {
                case BrowserActionEffect.VerifiedChange:
                case BrowserActionEffect.VerifiedNoChange:
                    effect = native.Effect == BrowserActionEffect.VerifiedChange ? ToolEffectEvidence.VerifiedChange : ToolEffectEvidence.VerifiedNoChange;
                    result = RuntimeResult.Ok(native.Closed ? "The Browser page session was closed." :
                        read == null ? "The browser action passed its read-back check. Inspect the page before another action." :
                        "The browser action passed its read-back check. The observation describes the current page.", data, resources);
                    break;
                case BrowserActionEffect.ObservedAfterInput when read != null:
                    effect = ToolEffectEvidence.ObservedAfterInput;
                    if (native.Code == "postcondition_not_met")
                    {
                        recovery = new ToolRecoveryContract(ToolFailureKind.PostconditionNotMet, ToolRetryPolicy.Replan,
                            page, semanticTarget: target.Target);
                        result = RuntimeResult.Error("Browser input completed. The requested condition did not match. " +
                            "Use the observation to reassess. The same input can be requested again after a verified page change.", data, resources);
                    }
                    else result = RuntimeResult.Ok("Browser input completed and the resulting page state was observed.", data, resources);
                    break;
                case BrowserActionEffect.Rejected:
                    effect = ToolEffectEvidence.None;
                    result = RuntimeResult.Error("The prepared target changed or was unavailable before input. Inspect the page before choosing another action.", data, resources);
                    break;
                default:
                    effect = ToolEffectEvidence.Unknown;
                    result = RuntimeResult.Unknown(native.Dialog != null
                        ? "The Browser input is suspended at the observed native dialog. Use browser.dialog on the same page."
                        : "The browser result is unknown. Inspect the page and do not repeat the action.", data, resources);
                    break;
            }
            var evidence = ObservationEvidence(read, callId);
            var readBack = native.Closed ? new[] { new ResourceMutationReadBack(page, false) } :
                effect == ToolEffectEvidence.Unknown ? new ResourceMutationReadBack[0] : LiveReadBack(read);
            if (native.Operation != null && _provider != null)
            {
                var operation = _provider.PublishOperation(_session, native.Operation, native.Dialog);
                evidence = evidence.Concat(new[] { operation });
                if (effect == ToolEffectEvidence.VerifiedChange)
                    readBack = readBack.Concat(new[] { new ResourceMutationReadBack(operation.Resource.Identity, true,
                        operation.View, operation.ContentSha256, operation.Payload, operation.Coverage, revision: operation.Resource) });
            }
            return new ToolHandlerResult(result, effect, resourceEvidence: evidence, resourceReadBack: readBack, recovery: recovery);
        }

        private static ResourceReadProjection ProjectInspection(ResourceReadSelection selection, BrowserPageHandle target)
        {
            if (selection == null) return null;
            var projection = ResourceReadProjection.From(selection.Result, target.Target, "Browser", "browser");
            projection.Representation = ResourceRepresentations.Inspect;
            projection.SnapshotTarget = selection.Result.Resource.SnapshotTarget;
            return projection;
        }

        private IEnumerable<ResourceEvidence> ObservationEvidence(ResourceReadSelection selection, string callId,
            WorkspacePageSource workingPage = null)
        {
            if (selection == null) return new ResourceEvidence[0];
            var text = _provider.BrowserEvidence(_session, selection.Result, BrowserObservationOrigin.AfterAction, workingPage);
            if (selection.BrowserMediaEvidence == null) return new[] { text };
            _captureMedia?.Invoke(callId, selection.ModelAttachments);
            return new[] { text, selection.BrowserMediaEvidence };
        }

        private static IEnumerable<ResourceMutationReadBack> LiveReadBack(ResourceReadSelection selection)
        {
            var result = selection?.Result;
            var live = result?.Resource.Dependencies.SingleOrDefault(item => item.View == "text" && item.Kind == "immutable-snapshot");
            if (live == null) yield break;
            yield return new ResourceMutationReadBack(live.Resource.Identity, true, "text", result.ContentSha256,
                result.Payload, result.Coverage, revision: live.Resource);
        }

        private sealed class BrowserActionReport
        {
            [JsonProperty("code")] public string Code { get; set; }
            [JsonProperty("target")] public string Target { get; set; }
            [JsonProperty("observation", NullValueHandling = NullValueHandling.Ignore)] public ResourceReadProjection Observation { get; set; }
            [JsonProperty("completedPoints", NullValueHandling = NullValueHandling.Ignore)] public int? CompletedPoints { get; set; }
            [JsonProperty("completedStrokes", NullValueHandling = NullValueHandling.Ignore)] public int? CompletedStrokes { get; set; }
            [JsonProperty("dialog", NullValueHandling = NullValueHandling.Ignore)] public BrowserDialogInfo Dialog { get; set; }
        }

        private sealed class Failure { [JsonProperty("code")] public string Code { get; set; } }
        private static string Code(string value) { return JsonConvert.SerializeObject(new Failure { Code = value }); }
        private static ResourceRequestException Error(string message, string code) { return ExternalBrowserResourceProvider.Error(message, code); }
    }
}
