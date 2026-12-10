using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application.Contracts;
using RNAssistant.Application.Conversations;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Runtime
{
    internal sealed class WorkspaceToolRegistration
    {
        private readonly ConversationRunPolicy _mode;
        private readonly WorkspaceOfficeCapabilitySet _office;
        private readonly BrowserCapabilitySet _browser;
        private readonly ResourceSearchObservation _searchObservation = new ResourceSearchObservation();
        private readonly List<ToolCatalogEntry> _entries = new List<ToolCatalogEntry>();
        internal ToolHandlerRegistry Registry { get; } = new ToolHandlerRegistry();
        internal IReadOnlyList<ToolCatalogEntry> Entries => _entries;

        internal WorkspaceToolRegistration(ConversationRunPolicy mode, WorkspaceOfficeCapabilitySet office,
            BrowserCapabilitySet browser, SkillLoadToolHandler loadSkill)
        {
            _mode = mode;
            _office = office;
            _browser = browser;
            Add(SkillLoadToolHandler.Entry(), loadSkill);
        }

        internal IToolContinuationOwner AddResourceReads(WorkspaceFileResourceProvider files, AppSettings settings,
            SkillPublicationService publications, Func<SkillCatalogSnapshot> skills, WorkspacePlanService plans,
            WorkspaceChatAttachmentResourceProvider attachments, ConversationCatalogAccess chats)
        {
            var maximumCharacters = Math.Min(WorkspaceFileService.MaximumWindowTextCharacters,
                ModelContextBudget.ApproximateTextCharacterCapacity(ModelContextBudget.InputBudgetTokens(settings), settings));
            var hasOffice = _office != null;
            var hasBrowser = _browser != null;
            void AddResource(bool find)
            {
                AddRead(find ? "core.find" : "core.read",
                    WorkspaceResourceSchema.Description(find, _mode.AllowsSkills, hasOffice, hasBrowser),
                    WorkspaceResourceSchema.Create(find, _mode.AllowsSkills, hasOffice, maximumCharacters, hasBrowser),
                    new WorkspaceResourceHandler(files, publications, skills, find, plans, maximumCharacters,
                        find ? _office?.ResourceFind : _office?.ResourceRead, attachments, chats,
                        find ? _browser?.ResourceFind : _browser?.ResourceRead));
            }

            AddResource(find: true);
            AddResource(find: false);
            var hasOutline = _office?.ResourceOutline != null;
            AddRead("resources.outline", WorkspaceResourceSchema.OutlineDescription(hasOutline),
                WorkspaceResourceSchema.MarkdownOutline(hasOutline), new WorkspaceMarkdownOutlineHandler(files, _office?.ResourceOutline));
            var search = new WorkspaceSearchHandler(files, _office?.ResourceSearch, _searchObservation, _browser?.ResourceSearch);
            AddRead("core.search", ResourceModelSearchSchema.Description,
                ResourceModelSearchSchema.Create(true, hasOffice, hasBrowser), search, independentRead: false);
            return search;
        }

        internal void AddWebVerification(IReadOnlyToolHandler handler)
        {
            AddRead("web.verify", "Load an immutable local HTML/CSS/JS snapshot in an isolated browser; check asset/runtime errors and any functional checks fixed by the accepted task contract.",
                WorkspaceResourceSchema.WebVerification(), handler, requiresConfirmation: true, independentRead: false, executesCode: true);
        }

        internal void AddMutations(WorkspaceFileService files, WorkspaceDescriptor workspace,
            IReadOnlyDictionary<string, ResourceEvidence> delivered, PlanResourceToolHandler plan,
            Func<ToolExecutionContext, ResourceMutationOrigin> mutationOrigin)
        {
            var maximumTargets = mutationOrigin != null ? 1 : ResourcePatch.MaximumTargets;
            foreach (var entry in ResourceMutationToolCatalog.GetTools(maximumTargets))
            {
                var officeHandler = _office?.Tools?.FirstOrDefault(item => item.Entry.Id == entry.Id)?.Handler;
                var handler = new WorkspaceFileMutationHandler(files, workspace, entry.Id, _searchObservation,
                    officeHandler, delivered, plan, mutationOrigin);
                Add(entry, entry.Id == ResourceMutationToolCatalog.Patch
                    ? (IToolHandler)new ResourcePatchBatchHandler(handler, maximumTargets) : handler);
            }
        }

        internal void AddConversationTools(ChatSession session, ConversationCatalogAccess chats,
            AgentCommunicationService agents, ConversationInboxService inbox, int limit, bool addressedRenameEnabled)
        {
            if (agents != null && agents.IsEnabled(limit))
            {
                var handler = new AgentCommunicationToolHandler(agents, inbox, session, limit);
                foreach (var entry in AgentCommunicationToolCatalog.GetTools()) Add(entry, handler);
            }
            Add(ChatRenameToolHandler.Entry(addressedRenameEnabled),
                new ChatRenameToolHandler(session, chats.Rename, addressedRenameEnabled));
            Add(UserQuestionToolCatalog.GetTools().Single(), new UserQuestionToolHandler());
            Add(TaskListToolCatalog.GetTools().Single(), new TaskListToolHandler(TaskListToolCatalog.SetToolId, session));
        }

        internal ToolPackSnapshot Complete(IEnumerable<WorkspaceToolContribution> extraTools,
            SkillCatalogService catalog, Func<SkillCatalogSnapshot> skills)
        {
            AddContributions(extraTools);
            AddContributions(_browser?.Tools);
            AddContributions(_office?.Tools, preferExisting: true);
            var discovery = new WorkspaceCapabilityHandler(catalog, _entries, skills);
            foreach (var entry in CapabilityToolCatalog.GetTools()) Add(entry, discovery);
            return new ToolPackSnapshot("workspace", _mode.Mode, "Workspace", _entries.Select(entry => Registry.Find(entry.Id)));
        }

        private void AddRead(string id, string description, string schema, IToolHandler handler,
            bool requiresConfirmation = false, bool independentRead = true, bool executesCode = false)
        {
            var eligibility = id == "core.find" || id == "core.search" || id == "resources.outline"
                ? EvidenceEligibility.None : EvidenceEligibility.Eligible;
            var policy = new ToolPolicy(ToolEffect.Read, ToolVerification.None, requiresConfirmation, independentRead,
                new[] { ChatModes.Chat, ChatModes.Plan, ChatModes.Agent }, 0, executesCode, eligibility);
            Add(new ToolCatalogEntry
            {
                Id = id, Host = "Common", Name = id, Description = description, ArgumentSchemaJson = schema,
                Policy = policy, Binding = new ToolBinding(id, scope: "workspace", host: "Common"),
                AgentCanRun = true, BuiltIn = true, Enabled = true, RequiresConfirmation = requiresConfirmation
            }, handler);
        }

        private void Add(ToolCatalogEntry entry, IToolHandler handler)
        {
            entry = _mode.SelectTool(entry);
            if (entry == null) return;
            if (entry.Id == "web.verify") entry.Exposure = ToolExposure.Skill;
            if (Registry.TryRegisterCatalogEntry(entry, handler)) _entries.Add(entry);
        }

        private void AddContributions(IEnumerable<WorkspaceToolContribution> tools, bool preferExisting = false)
        {
            if (tools == null) return;
            foreach (var tool in tools)
            {
                if (preferExisting && Registry.Find(tool.Entry.Id) != null) continue;
                Add(tool.Entry, tool.Handler);
            }
        }

        private sealed class WorkspaceCapabilityHandler : IReadOnlyToolHandler
        {
            private readonly CapabilityCatalogService _service;
            private readonly IReadOnlyList<ToolCatalogEntry> _catalog;
            private readonly Func<SkillCatalogSnapshot> _skills;

            internal WorkspaceCapabilityHandler(SkillCatalogService catalog, IReadOnlyList<ToolCatalogEntry> entries,
                Func<SkillCatalogSnapshot> skills)
            {
                _service = new CapabilityCatalogService(catalog);
                _catalog = entries;
                _skills = skills;
            }

            public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var outcome = _service.Execute(context.Execution.Call.Name, context.Arguments, _catalog, _skills().Skills, false);
                var data = string.IsNullOrWhiteSpace(outcome.DataJson) ? new JObject() : JObject.Parse(outcome.DataJson);
                ToolResult result;
                if (outcome.Status == CapabilityOutcomeStatus.Ok)
                    result = ToolResult.Ok(outcome.Message, data.ToString(Formatting.None));
                else
                {
                    data["code"] = outcome.ErrorCode;
                    data["retryable"] = outcome.Retryable;
                    result = ToolResult.Error(outcome.Message, data.ToString(Formatting.None));
                }
                return Task.FromResult(new ToolHandlerResult(result, ToolEffectEvidence.None, recovery: outcome.Recovery));
            }
        }
    }
}
