using System;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Services;
using RuntimeResult = RNAssistant.Core.Tools.Contracts.ToolResult;

namespace RNAssistant.Office.Tools
{
    internal sealed partial class ExternalBrowserToolHandler
    {
        private static ToolCatalogEntry OpenCatalog()
        {
            var descriptor = new ToolDescriptor(Open,
                "Open one exact local Browser source returned by core.find in this run. The source belongs to this conversation; opening grants no extra data access and neither saves nor activates a version. " +
                "A result confirms the visible Dock tab only; execution/read/input availability is explicit. Unknown opens must not be retried; close the tab manually first.",
                "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":512,\"description\":\"Exact Browser source semantic target returned by core.find in this run.\"}},\"required\":[\"target\"],\"additionalProperties\":false}");
            return ControllerToolCatalogEntry.CreateTypedProjection(descriptor,
                new ToolPolicy(ToolEffect.Write, ToolVerification.Tool, true, false, new[] { "agent" }, 1, manualVerificationAfterUnknown: true),
                BindingFor(Open), scope: "session", mutatesLocalState: true);
        }

        private ToolPreparationResult PrepareActivation(ToolHandlerContext context)
        {
            var source = _source?.Invoke();
            var name = ToolArgumentReader.String(context.Arguments, "target", "");
            var owner = ExternalBrowserResourceProvider.Owner(_session);
            var pages = source?.TargetsFor(_session.Id).Where(item => item.Target == name && item.OwnerScope?.Matches(owner) == true).ToArray();
            if (!(source is IBrowserOpenSource) || pages?.Length != 1)
                throw Error("Select one exact available Browser page belonging to this chat.", "browser_page_unavailable");
            var target = pages[0];
            return new ToolPreparationResult(RuntimeResult.Ok("Activate the existing Browser tab."),
                JsonConvert.SerializeObject(new ExternalBrowserPrepared { Target = target, Visual = true,
                    Observation = new ResourceRef(ResourceUri.Create("browser", target.ChatId, target.SessionId), null),
                    Open = new BrowserAgentOpenRequest { OwnerScope = owner, ExistingPage = target,
                        OperationId = Guid.NewGuid().ToString("N"), RunId = context.Execution.RunId, CallId = context.Execution.Call.Id } }));
        }
        private ToolPreparationResult PrepareOpen(ToolHandlerContext context, CancellationToken token)
        {
            var source = _source?.Invoke() as IBrowserOpenSource;
            var owner = ExternalBrowserResourceProvider.Owner(_session);
            var name = ToolArgumentReader.String(context.Arguments, "target", "");
            if (IsRelativePathTarget(name))
                throw Error("target is a file path, not a Browser source. Run discovery and pass the exact returned target: " +
                    DiscoveryHint(name) + ". " + ResourceFindToolHandler.WorkspaceBrowserSourceHint(_session), "browser_target_path");
            var targets = source?.OpenableTargetsFor(owner).Where(t => t.SemanticTarget == name).ToArray() ?? new BrowserOpenableTarget[0];
            if (targets.Length > 1) throw Error("Several sources share this name. Select an unambiguous source; no active-tab fallback is allowed. " + DiscoveryHint(name), "resource_target_ambiguous");
            if (targets.Length != 1) throw Error("No exact local Browser source matches this target in the current owner. " + DiscoveryHint(name) +
                ". " + ResourceFindToolHandler.WorkspaceBrowserSourceHint(_session), "browser_source_unavailable");
            var selected = targets[0]; var reference = ExternalBrowserResourceProvider.SourceReference(_session, selected);
            if (!_session.Messages.Any(m => m.RunId == context.Execution.RunId && m.ProtocolMessage && m.Role == ToolResultRoles.User &&
                m.ToolResultRole == ToolResultRoles.User && m.ExecutionProgress?.Outcome == ToolExecutionOutcome.Ok &&
                ResourceFindPage.DeliveredReferences(m.ToolName, m.ResourceRefs).Any(r => r.Uri == reference.Uri)))
                return new ToolPreparationResult(RuntimeResult.Error("Discover this Browser source in the current run with " +
                    DiscoveryHint(selected.Target.RelativePath ?? selected.Target.EntryPath) + " and open its returned target.",
                    Code("browser_discovery_required")), recovery: new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect,
                        ToolRetryPolicy.DiscoveryRequired, reference.Identity, semanticTarget: name));
            using (_documentAccess?.Invoke(_session)) { }
            token.ThrowIfCancellationRequested();
            var operation = "browser-open-" + TextPatternEngine.Sha256(_session.Id + "\n" + context.Execution.RunId + "\n" + context.Execution.StepId + "\n" + context.Execution.Call.Id);
            return new ToolPreparationResult(RuntimeResult.Ok("The exact local source is prepared for visible Dock attachment."),
                JsonConvert.SerializeObject(new ExternalBrowserPrepared {
                    Open = new BrowserAgentOpenRequest { OwnerScope = owner, Target = selected.Target, OperationId = operation,
                        RunId = context.Execution.RunId, CallId = context.Execution.Call.Id } }));
        }
        private ToolHandlerResult ExecuteOpen(ToolHandlerContext context, CancellationToken token)
        {
            var source = _source?.Invoke() as IBrowserOpenSource;
            ExternalBrowserPrepared prepared = null;
            try
            {
                prepared = JsonConvert.DeserializeObject<ExternalBrowserPrepared>(context.PreparedStateJson);
                if (source == null || prepared?.Open?.OwnerScope?.ChatId != _session.Id || prepared.Open.RunId != context.Execution.RunId ||
                    prepared.Open.CallId != context.Execution.Call.Id || !prepared.Open.OwnerScope.Matches(ExternalBrowserResourceProvider.Owner(_session)))
                    throw Error("The prepared Browser source belongs to another run or conversation.", "browser_document_stale");
                using (_documentAccess?.Invoke(_session)) { }
                var page = source.OpenAgentAsync(prepared.Open, context.MarkDispatchPossible, token).GetAwaiter().GetResult();
                token.ThrowIfCancellationRequested();
                if (source != _source() || !page.Attached || page.Status == BrowserPageStatus.Closed || page.Target?.State != BrowserTargetState.Ready ||
                    page.OperationId != prepared.Open.OperationId || !page.OwnerScope.Matches(prepared.Open.OwnerScope) ||
                    (prepared.Open.ExistingPage == null
                        ? page.Target.SavedVersionId != prepared.Open.Target.SavedVersionId || page.Url != prepared.Open.Target.DisplayLocator
                        : page.SessionId != prepared.Open.ExistingPage.SessionId || page.BrowserTabId != prepared.Open.ExistingPage.BrowserTabId ||
                            page.DocumentGeneration != prepared.Open.ExistingPage.DocumentGeneration))
                    throw Error("The exact Browser attachment could not be verified.", "browser_effect_unknown");
                using (_documentAccess?.Invoke(_session)) { }
                var ready = page.Status == BrowserPageStatus.Ready;
                var liveSource = source as IBrowserReadSource;
                var target = ready ? liveSource?.TargetsFor(_session.Id).SingleOrDefault(item =>
                    item.SessionId == page.SessionId && item.BrowserTabId == page.BrowserTabId && item.DocumentGeneration == page.DocumentGeneration) : null;
                ResourceReadSelection observation = null;
                string inspectionError = null;
                if (target != null && _provider != null)
                {
                    try
                    {
                        var inspection = _provider.Inspect(liveSource, target, null, null, _includeImages, token);
                        if (!liveSource.TargetsFor(_session.Id).Any(target.Matches)) throw Error("The page changed during initial inspection.", "browser_document_stale");
                        observation = _provider.PublishAfterAction(_session, target, inspection);
                    }
                    catch (Exception error) when (error is ResourceRequestException || error is InvalidOperationException)
                    { inspectionError = error.Message; }
                }
                // Only a newly loaded and inspected working page can establish the original state.
                var project = page.Target;
                var workingPage = observation != null && prepared.Open.ExistingPage == null &&
                    project.Kind == BrowserTargetKind.WorkspaceHtmlProject && project.SavedVersionId == null &&
                    target.SavedVersionId == null && !string.IsNullOrEmpty(target.ContentRevision) &&
                    target.ContentRevision == project.ContentRevision
                    ? new WorkspacePageSource(project.WorkspaceId, project.RelativePath ?? project.EntryPath, target.ContentRevision)
                    : null;
                var result = new ToolHandlerResult(RuntimeResult.Ok(ready ? "The exact Browser tab is attached." :
                    "The exact source tab is attached. Page execution, semantic page reads, media and input are unavailable in the current host.",
                    JsonConvert.SerializeObject(new OpenResult { Status = ready ? "ready" : "source_only", ExecutionAvailable = ready,
                        EntryPath = workingPage?.EntryPath, Target = target?.Target, Observation = ProjectInspection(observation, target), InspectionError = inspectionError }), observation?.ResourceRefs),
                    ToolEffectEvidence.VerifiedChange, resourceEvidence: ObservationEvidence(observation, context.Execution.Call.Id, workingPage),
                    resourceReadBack: LiveReadBack(observation));
                return context.Complete(result);
            }
            catch (Exception error)
            {
                if (context.MayHaveDispatched) source?.BlockAgentOpen(prepared?.Open?.OperationId);
                context.CompleteFailure(error); throw;
            }
        }

        private static bool IsRelativePathTarget(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && !value.StartsWith("Browser source: ", StringComparison.Ordinal) &&
                (value.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                 value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0);
        }

        private string DiscoveryHint(string target)
        {
            var query = target ?? string.Empty;
            var separator = Math.Max(query.LastIndexOf('/'), query.LastIndexOf('\\'));
            if (separator >= 0) query = query.Substring(separator + 1);
            if (query.Length > 120) query = query.Substring(0, 120);
            var request = string.IsNullOrWhiteSpace(_session.WorkspaceId)
                ? new Newtonsoft.Json.Linq.JObject { ["scope"] = "browser", ["query"] = query }
                : new Newtonsoft.Json.Linq.JObject { ["type"] = "browser", ["query"] = query };
            return "core.find " + request.ToString(Formatting.None);
        }

        private sealed class OpenResult
        {
            [JsonProperty("status")] public string Status { get; set; }
            [JsonProperty("entryPath", NullValueHandling = NullValueHandling.Ignore)] public string EntryPath { get; set; }
            [JsonProperty("executionAvailable")] public bool ExecutionAvailable { get; set; }
            [JsonProperty("target", NullValueHandling = NullValueHandling.Ignore)] public string Target { get; set; }
            [JsonProperty("observation", NullValueHandling = NullValueHandling.Ignore)] public ResourceReadProjection Observation { get; set; }
            [JsonProperty("inspectionError", NullValueHandling = NullValueHandling.Ignore)] public string InspectionError { get; set; }
        }
    }
}
