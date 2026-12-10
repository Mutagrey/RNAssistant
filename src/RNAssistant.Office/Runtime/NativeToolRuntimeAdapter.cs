using RNAssistant.Application.Contracts;
using RNAssistant.Core.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Office.Runtime
{
    // Production composition for direct typed handlers.
    internal sealed class NativeToolRuntimeAdapter : IToolRuntime, IToolWaitRuntime
    {
        private readonly ToolRuntime _runtime;
        private readonly bool _trace;
        private readonly ChatSession _session;
        private readonly HashSet<string> _ownedToolIds;
        private readonly Dictionary<string, IToolHandler> _registeredHandlers =
            new Dictionary<string, IToolHandler>(StringComparer.Ordinal);
        private readonly object _projectionSync = new object();
        private readonly Dictionary<string, IReadOnlyList<ChatAttachment>> _resourceReadAttachments =
            new Dictionary<string, IReadOnlyList<ChatAttachment>>(StringComparer.Ordinal);

        internal NativeToolRuntimeAdapter(ResourceGatewayService gateway,
            ExcelReadToolAdapter excelReads,
            ExcelWriteToolAdapter excelWrites,
            ExcelFindReplaceToolAdapter excelFindReplace,
            ExcelSheetToolAdapter excelSheets,
            ExcelRangeMutationToolAdapter excelRangeMutations,
            ExcelTableToolAdapter excelTables,
            ExcelChartToolAdapter excelCharts,
            WordToolAdapter wordTools,
            PowerPointToolAdapter powerPointTools,
            OutlookToolAdapter outlookTools,
            HostRuntime hostRuntime, ChatSession session,
            ToolPackSnapshot snapshot, AppSettings settings, string mode,
            bool trace = true)
            : this(gateway, excelReads, excelWrites, excelFindReplace,
                excelSheets, excelRangeMutations, excelTables, excelCharts,
                wordTools, powerPointTools, outlookTools, null, null, null,
                null, null, null, null, null, false, false, hostRuntime,
                session, snapshot, settings, mode, null, trace)
        {
        }

        internal NativeToolRuntimeAdapter(ResourceGatewayService gateway, ExcelReadToolAdapter excelReads,
            ExcelWriteToolAdapter excelWrites, ExcelFindReplaceToolAdapter excelFindReplace,
            ExcelSheetToolAdapter excelSheets,
            ExcelRangeMutationToolAdapter excelRangeMutations,
            ExcelTableToolAdapter excelTables,
            ExcelChartToolAdapter excelCharts,
            WordToolAdapter wordTools,
            PowerPointToolAdapter powerPointTools,
            OutlookToolAdapter outlookTools,
            VbaToolExecutor vbaTools,
            HtmlWorkspaceToolService htmlWorkspaceTools,
            CapabilityCatalogService capabilityTools,
            PromptSettingsService promptTools,
            ToolAuthoringService toolAuthoring,
            SkillAuthoringService skillAuthoring,
            IReadOnlyList<ToolCatalogEntry> discoveryCatalog,
            IReadOnlyList<SkillDefinition> skillCatalog,
            bool manualRun, bool dryRun,
            HostRuntime hostRuntime, ChatSession session,
            ToolPackSnapshot snapshot, AppSettings settings, string mode,
            Func<ToolExecutionContext, ToolPreparationResult, string> pendingRegistrar = null,
            bool trace = true,
            IToolMutationObserver mutationObserver = null, MarkdownDocumentService markdownDocuments = null,
            ConversationRunPolicy runPolicy = null, Func<ToolExecutionContext, string> dispatchGuard = null,
            AuthoredFileService authoredFiles = null, SkillSelectionAdmission skillAdmission = null,
            RNAssistant.Application.Conversations.AgentCommunicationService agentCommunication = null,
            RNAssistant.Application.Conversations.ConversationInboxService agentInbox = null,
            Func<IBrowserReadSource> externalBrowser = null, Func<ChatSession, IDisposable> browserDocumentAccess = null)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var registry = new ToolHandlerRegistry();
            var chatCatalog = new RNAssistant.Application.Conversations.ConversationCatalogAccess(
                agentCommunication, session, settings.MaxCollaborationAgents);
            var searchObservation = new RNAssistant.Core.Services.ResourceSearchObservation();
            CapabilityToolHandler discovery = null;
            _ownedToolIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var registration in snapshot.Registrations.Where(OwnsRegistration))
            {
                if (settings?.EnableAgentJavaScript != true &&
                    (string.Equals(registration.Descriptor.Id, JsToolHandler.RunId, StringComparison.Ordinal) ||
                     JsToolHandler.Owns(registration)))
                    continue;
                var packageRegistration = VbaPackageToolHandler.Owns(registration) || JsToolHandler.Owns(registration);
                ToolBinding binding;
                IToolHandler handler;
                if (ResourceMutationToolCatalog.Owns(registration.Descriptor.Id))
                {
                    binding = ResourceMutationToolCatalog.BindingFor(registration.Descriptor.Id);
                    handler = new OfficeResourceMutationHandler(registration.Descriptor.Id, gateway, session,
                        vbaTools, hostRuntime, htmlWorkspaceTools, authoredFiles, markdownDocuments, searchObservation, promptTools, skillAuthoring);
                    if (registration.Descriptor.Id == ResourceMutationToolCatalog.Patch)
                        handler = new ResourcePatchBatchHandler((IPreparableToolHandler)handler);
                }
                else if (registration.Descriptor.Id == SkillLoadToolHandler.ToolId)
                {
                    binding = SkillLoadToolHandler.Binding;
                    handler = new SkillLoadToolHandler(session, () => new SkillCatalogSnapshot(skillCatalog), () => snapshot, settings, skillAdmission);
                }
                else if (ExternalBrowserToolHandler.Owns(registration.Descriptor.Id))
                {
                    binding = ExternalBrowserToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ExternalBrowserToolHandler(session, externalBrowser, browserDocumentAccess, gateway,
                        CaptureResourceReadAttachments, settings);
                }
                else if (string.Equals(registration.Descriptor.Id, ResourceToolCatalog.FindToolId, StringComparison.Ordinal))
                {
                    binding = ResourceFindToolHandler.Binding;
                    handler = new ResourceFindToolHandler(gateway, session, chatCatalog);
                }
                else if (string.Equals(registration.Descriptor.Id, ResourceToolCatalog.ReadToolId, StringComparison.Ordinal))
                {
                    binding = ResourceReadToolHandler.Binding;
                    handler = new ResourceReadToolHandler(gateway, session, CaptureResourceReadAttachments, settings, chatCatalog);
                }
                else if (string.Equals(registration.Descriptor.Id, ResourceToolCatalog.SearchToolId, StringComparison.Ordinal))
                {
                    binding = ResourceSearchToolHandler.Binding;
                    handler = new ResourceSearchToolHandler(gateway, session, searchObservation);
                }
                else if (string.Equals(registration.Descriptor.Id, ResourceToolCatalog.OutlineToolId, StringComparison.Ordinal))
                {
                    binding = ResourceOutlineToolHandler.Binding;
                    handler = new ResourceOutlineToolHandler(gateway, session);
                }
                else if (string.Equals(registration.Descriptor.Id, JsToolHandler.RunId, StringComparison.Ordinal))
                {
                    binding = JsToolHandler.Binding;
                    handler = new JsToolHandler(gateway, session);
                }
                else if (JsToolHandler.Owns(registration))
                {
                    binding = registration.Binding;
                    handler = new JsToolHandler(gateway, session, registration.PackageMetadata?.Source);
                }
                else if (ExcelPowerQueryToolCatalog.Owns(registration.Descriptor.Id))
                {
                    binding = ExcelPowerQueryToolCatalog.BindingFor(registration.Descriptor.Id);
                    handler = new ExcelPowerQueryToolHandler(registration.Descriptor.Id, gateway, hostRuntime, session);
                }
                else if (ExcelReadToolIds.Owns(registration.Descriptor.Id))
                {
                    if (excelReads == null || hostRuntime == null)
                        throw new InvalidOperationException("Excel read handler dependencies are unavailable.");
                    binding = ExcelReadToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ExcelReadToolHandler(registration.Descriptor.Id, excelReads, hostRuntime, session);
                }
                else if (ResourceDefinitionToolHandler.Owns(registration.Descriptor.Id))
                {
                    binding = ResourceDefinitionToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ResourceDefinitionToolHandler(gateway, session, registration.Descriptor.Id);
                }
                else if (ExcelFindReplaceToolIds.Owns(registration.Descriptor.Id))
                {
                    if (excelFindReplace == null || hostRuntime == null)
                        throw new InvalidOperationException("Excel find/replace handler dependencies are unavailable.");
                    binding = ExcelFindReplaceToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ExcelFindReplaceToolHandler(
                        registration.Descriptor.Id, excelFindReplace, hostRuntime, session, gateway);
                }
                else if (ExcelSheetToolIds.Owns(registration.Descriptor.Id))
                {
                    if (excelSheets == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "Excel sheet handler dependencies are unavailable.");
                    binding = ExcelSheetToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ExcelSheetToolHandler(
                        registration.Descriptor.Id, excelSheets, hostRuntime, session);
                }
                else if (ExcelRangeMutationToolIds.Owns(registration.Descriptor.Id))
                {
                    if (excelRangeMutations == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "Excel range mutation handler dependencies are unavailable.");
                    binding = ExcelRangeMutationToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = registration.Descriptor.Id == ExcelRangeMutationToolIds.DeleteRowsColumns
                        ? (IToolHandler)new ExcelDeleteRowsColumnsToolHandler(excelRangeMutations, hostRuntime, session)
                        : new ExcelRangeMutationToolHandler(registration.Descriptor.Id, excelRangeMutations, hostRuntime, session, gateway);
                }
                else if (ExcelTableToolIds.Owns(registration.Descriptor.Id))
                {
                    if (excelTables == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "Excel table handler dependencies are unavailable.");
                    binding = ExcelTableToolHandler.Binding;
                    handler = new ExcelTableToolHandler(
                        excelTables, hostRuntime, session);
                }
                else if (ExcelChartToolIds.Owns(registration.Descriptor.Id))
                {
                    if (excelCharts == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "Excel chart handler dependencies are unavailable.");
                    binding = ExcelChartToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ExcelChartToolHandler(
                        registration.Descriptor.Id, excelCharts,
                        hostRuntime, session);
                }
                else if (WordToolIds.Owns(registration.Descriptor.Id))
                {
                    if (wordTools == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "Word handler dependencies are unavailable.");
                    binding = WordToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new WordToolHandler(
                        registration.Descriptor.Id, wordTools,
                        hostRuntime, session, gateway);
                }
                else if (PowerPointToolIds.Owns(registration.Descriptor.Id))
                {
                    if (powerPointTools == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "PowerPoint handler dependencies are unavailable.");
                    binding = PowerPointToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new PowerPointToolHandler(
                        registration.Descriptor.Id, powerPointTools,
                        hostRuntime, session, gateway);
                }
                else if (OutlookToolIds.Owns(registration.Descriptor.Id))
                {
                    if (outlookTools == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "Outlook handler dependencies are unavailable.");
                    binding = OutlookToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new OutlookToolHandler(
                        registration.Descriptor.Id, outlookTools,
                        hostRuntime, session, gateway);
                }
                else if (VbaToolCatalog.Owns(registration.Descriptor.Id))
                {
                    if (vbaTools == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "VBA handler dependencies are unavailable.");
                    binding = VbaToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new VbaToolHandler(
                        registration.Descriptor.Id, vbaTools,
                        hostRuntime, session);
                }
                else if (string.Equals(registration.Descriptor.Id,
                    UserQuestionToolCatalog.AskToolId,
                    StringComparison.Ordinal))
                {
                    binding = UserQuestionToolHandler.Binding;
                    handler = new UserQuestionToolHandler();
                }
                else if (MarkdownDocumentToolCatalog.Owns(registration.Descriptor.Id))
                {
                    binding = MarkdownDocumentToolCatalog.BindingFor(registration.Descriptor.Id);
                    handler = new MarkdownDocumentToolHandler(markdownDocuments, session);
                }
                else if (AuthoredFileToolCatalog.Owns(registration.Descriptor.Id))
                {
                    binding = AuthoredFileToolCatalog.BindingFor(registration.Descriptor.Id);
                    handler = new AuthoredFileToolHandler(authoredFiles, session);
                }
                else if (registration.Descriptor.Id == ChatRenameToolHandler.ToolId)
                {
                    binding = ChatRenameToolHandler.Binding;
                    handler = new ChatRenameToolHandler(session, chatCatalog.Rename,
                        (mutationObserver as ResourceMutationAuthorityObserver)?.HasConversationOrigin == true);
                }
                else if (AgentCommunicationToolCatalog.Owns(registration.Descriptor.Id))
                {
                    binding = AgentCommunicationToolCatalog.Binding(registration.Descriptor.Id);
                    handler = new RNAssistant.Application.Conversations.AgentCommunicationToolHandler(
                        agentCommunication, agentInbox, session, settings.MaxCollaborationAgents);
                }
                else if (TaskListToolCatalog.Owns(
                    registration.Descriptor.Id))
                {
                    binding = TaskListToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new DocumentTaskListToolHandler(
                        registration.Descriptor.Id, session);
                }
                else if (HtmlWorkspaceToolCatalog.Owns(
                    registration.Descriptor.Id))
                {
                    if (htmlWorkspaceTools == null)
                        throw new InvalidOperationException(
                            "HTML workspace handler dependencies are unavailable.");
                    binding = HtmlWorkspaceToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new HtmlWorkspaceToolHandler(
                        registration.Descriptor.Id, session,
                        htmlWorkspaceTools);
                }
                else if (CapabilityToolCatalog.Owns(registration.Descriptor.Id))
                {
                    if (capabilityTools == null)
                        throw new InvalidOperationException(
                            "Capability handler dependencies are unavailable.");
                    binding = CapabilityToolCatalog.BindingFor(registration.Descriptor.Id);
                    if (discovery == null)
                        discovery = new CapabilityToolHandler(capabilityTools, discoveryCatalog, () => skillCatalog, manualRun);
                    handler = discovery;
                }
                else if (ToolAuthoringCatalog.Owns(
                    registration.Descriptor.Id))
                {
                    if (toolAuthoring == null)
                        throw new InvalidOperationException(
                            "Tool authoring handler dependencies are unavailable.");
                    binding = ToolAuthoringMutationToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new ToolAuthoringMutationToolHandler(
                        registration.Descriptor.Id, toolAuthoring);
                }
                else if (registration.Descriptor.Id == SkillAuthoringCatalog.UpsertToolId || registration.Descriptor.Id == SkillAuthoringCatalog.DeleteToolId)
                {
                    if (skillAuthoring == null)
                        throw new InvalidOperationException(
                            "Skill authoring handler dependencies are unavailable.");
                    binding = SkillAuthoringToolHandler.BindingFor(registration.Descriptor.Id);
                    handler = new SkillAuthoringToolHandler(
                        registration.Descriptor.Id, skillAuthoring);
                }
                else if (packageRegistration)
                {
                    if (vbaTools == null || hostRuntime == null)
                        throw new InvalidOperationException(
                            "VBA package handler dependencies are unavailable.");
                    binding = registration.Binding;
                    handler = new VbaPackageToolHandler(
                        ToolPackageSource.Capture(registration), vbaTools,
                        hostRuntime, session, dryRun);
                }
                else
                {
                    if (excelWrites == null || hostRuntime == null)
                        throw new InvalidOperationException("Excel write handler dependencies are unavailable.");
                    binding = ExcelWriteToolHandler.Binding;
                    handler = new ExcelWriteToolHandler(excelWrites, hostRuntime, session);
                }
                if (binding == null ||
                    !string.Equals(binding.HandlerId, registration.Binding.HandlerId, StringComparison.Ordinal) ||
                    !string.Equals(binding.EntryPoint, registration.Binding.EntryPoint, StringComparison.Ordinal))
                    throw new InvalidOperationException("Pinned native binding does not match its handler: " + registration.Descriptor.Id);
                registry.Register(registration, handler);
                _ownedToolIds.Add(registration.Descriptor.Id);
                _registeredHandlers.Add(registration.Descriptor.Id, handler);
            }
            var policy = manualRun ? ConversationRunPolicy.For(mode) : runPolicy ?? ConversationRunPolicy.ForSession(session);
            if (!manualRun && runPolicy != null) ConversationRunPolicy.ForAcceptedRun(session).RequireSame(runPolicy);
            if (policy.Mode != mode) throw new InvalidOperationException("The runtime intent differs from the bound session.");
            _runtime = new ToolRuntime(registry, policy.Mode,
                settings != null && settings.AutoConfirmToolActions,
                policy.AllowsConfirmation, pendingRegistrar, mutationObserver, manualRun ? null : policy, dispatchGuard,
                manualRun ? (Func<ToolCall, string>)null : call => SkillTaskService.AdmissionRevision(session, call, snapshot));
            _session = session;
            _trace = trace;
        }

        internal static bool Owns(string toolId)
        {
            return toolId == SkillLoadToolHandler.ToolId || string.Equals(toolId, ResourceToolCatalog.FindToolId, StringComparison.Ordinal) ||
                string.Equals(toolId, ResourceToolCatalog.ReadToolId, StringComparison.Ordinal) ||
                string.Equals(toolId, ResourceToolCatalog.SearchToolId, StringComparison.Ordinal) ||
                string.Equals(toolId, ResourceToolCatalog.OutlineToolId, StringComparison.Ordinal) ||
                string.Equals(toolId, JsToolHandler.RunId, StringComparison.Ordinal) ||
                ResourceMutationToolCatalog.Owns(toolId) || ResourceDefinitionToolHandler.Owns(toolId) ||
                ExcelReadToolIds.Owns(toolId) || ExcelWriteToolIds.Owns(toolId) || ExcelPowerQueryToolCatalog.Owns(toolId) ||
                ExcelFindReplaceToolIds.Owns(toolId) || ExcelSheetToolIds.Owns(toolId) ||
                ExcelRangeMutationToolIds.Owns(toolId) ||
                ExcelTableToolIds.Owns(toolId) || ExcelChartToolIds.Owns(toolId) ||
                WordToolIds.Owns(toolId) || PowerPointToolIds.Owns(toolId) ||
                OutlookToolIds.Owns(toolId) || VbaToolCatalog.Owns(toolId) ||
                string.Equals(toolId, UserQuestionToolCatalog.AskToolId,
                    StringComparison.Ordinal) ||
                MarkdownDocumentToolCatalog.Owns(toolId) || AuthoredFileToolCatalog.Owns(toolId) || ExternalBrowserToolHandler.Owns(toolId) ||
                TaskListToolCatalog.Owns(toolId) || AgentCommunicationToolCatalog.Owns(toolId) || toolId == ChatRenameToolHandler.ToolId ||
                HtmlWorkspaceToolCatalog.Owns(toolId) ||
                CapabilityToolCatalog.Owns(toolId) ||
                ToolAuthoringCatalog.Owns(toolId) ||
                toolId == SkillAuthoringCatalog.UpsertToolId || toolId == SkillAuthoringCatalog.DeleteToolId;
        }

        internal bool Handles(string exactToolId)
        {
            return exactToolId != null && _ownedToolIds.Contains(exactToolId);
        }

        internal IToolHandler HandlerFor(string exactToolId)
        {
            IToolHandler handler;
            return exactToolId != null && _registeredHandlers.TryGetValue(exactToolId, out handler) ? handler : null;
        }

        private static bool OwnsRegistration(ToolRegistration registration)
        {
            return registration != null && registration.Descriptor != null &&
                (Owns(registration.Descriptor.Id) ||
                 VbaPackageToolHandler.Owns(registration) || JsToolHandler.Owns(registration));
        }

        public ToolPolicySnapshot Describe(ToolCall call) { return _runtime.Describe(call); }

        public Task<ToolExecutionRecord> ExecuteAsync(ToolExecutionContext context, CancellationToken cancellationToken)
        {
            // A caller holding the gate cannot release it while waiting for this invocation.
            return ExecuteAsync(context, cancellationToken, !DocumentAccessGate.HasHeldAccess);
        }

        private async Task<ToolExecutionRecord> ExecuteAsync(ToolExecutionContext context, CancellationToken cancellationToken, bool retryBusy)
        {
            Trace(context, SessionEventKind.ToolExecutionStartedObservation, null);
            try
            {
                var record = await _runtime.ExecuteAsync(context, cancellationToken, retryBusy).ConfigureAwait(false);
                if (record.Outcome != ToolExecutionOutcome.Waiting)
                    Trace(context, SessionEventKind.ToolExecutionCompletedObservation, record.Outcome.ToString());
                return record;
            }
            catch (Exception ex)
            {
                Trace(context, SessionEventKind.ToolExecutionCompletedObservation,
                    ex is OperationCanceledException ? "cancelled" : "threw");
                throw;
            }
        }

        public async Task<ToolExecutionRecord> CompleteWaitAsync(PendingToolWait pending, CancellationToken token)
        {
            var record = await _runtime.CompleteWaitAsync(pending, token).ConfigureAwait(false);
            Trace(pending.Context, SessionEventKind.ToolExecutionCompletedObservation, record.Outcome.ToString());
            return record;
        }

        internal ToolRunResult ExecuteManual(ToolInvocation command,
            int remainingSteps, CancellationToken token)
        {
            return ExecuteManual(command, remainingSteps, false, token);
        }

        internal ToolRunResult ExecuteManual(ToolInvocation command,
            int remainingSteps, bool confirmed, CancellationToken token)
        {
            // Manual commands also cross the same schema/policy/handler boundary;
            // these transient identities do not create an accepted model response.
            var call = new ToolCall(string.IsNullOrWhiteSpace(command.ToolCallId) ? Guid.NewGuid().ToString("N") : command.ToolCallId,
                command.ToolId, JsonConvert.SerializeObject(command.Arguments, Formatting.None));
            var policy = Describe(call);
            if (policy == null) return ToolRunResult.Error(
                "No direct handler is available for this exact tool id.",
                null, "unknown_tool", false);
            var identity = Guid.NewGuid().ToString("N");
            var runId = _session == null || _session.LastRun == null ||
                string.IsNullOrWhiteSpace(_session.LastRun.RunId)
                    ? identity : _session.LastRun.RunId;
            var turnId = _session == null || _session.LastRun == null ||
                string.IsNullOrWhiteSpace(_session.LastRun.TurnId)
                    ? identity : _session.LastRun.TurnId;
            var context = new ToolExecutionContext(call, policy, runId, turnId,
                string.IsNullOrWhiteSpace(command.RuntimeStepId) ? identity : command.RuntimeStepId,
                DateTime.UtcNow, confirmed, remainingSteps,
                expectedContentSha256: command.ExpectedContentSha256, expectedTargetAbsent: command.ExpectedTargetAbsent,
                expectedArtifactId: command.ExpectedArtifactId);
            // Manual execution may synchronously occupy the Office STA.
            var record = ExecuteAsync(context, token, false).GetAwaiter().GetResult();
            var materialized = TakeMaterialization(record);
            return ToolRunResultFactory.Create(record, materialized);
        }

        internal ToolResultMaterialization TakeMaterialization(ToolExecutionRecord record)
        {
            if (record == null || record.Result == null) return null;
            IReadOnlyList<ChatAttachment> attachments = null;
            lock (_projectionSync)
            {
                _resourceReadAttachments.TryGetValue(record.Context.Call.Id, out attachments);
                _resourceReadAttachments.Remove(record.Context.Call.Id);
            }
            return new ToolResultMaterialization(record.Result, attachments, resourceEvidence: record.ResourceEvidence,
                resourceEffect: record.ResourceEffect, authorityCommitId: record.AuthorityCommitId);
        }

        private void CaptureResourceReadAttachments(string callId, IReadOnlyList<ChatAttachment> attachments)
        {
            if (string.IsNullOrWhiteSpace(callId) || attachments == null || attachments.Count == 0) return;
            var captured = attachments.Where(item => item != null).ToArray();
            if (captured.Length == 0) return;
            lock (_projectionSync)
            {
                _resourceReadAttachments[callId] = Array.AsReadOnly(captured);
            }
        }

        private void Trace(ToolExecutionContext context, SessionEventKind kind, string status)
        {
            if (!_trace) return;
            RunCausalTrace.Record(new CausalTraceRecord(kind)
            {
                StepId = context.StepId, ToolCallId = context.Call.Id,
                ToolId = context.Call.Name, Status = status, Boundary = "tool_runtime"
            });
        }
    }
}
