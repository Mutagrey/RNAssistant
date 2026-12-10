using System.Collections.Generic;
using System.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Runtime
{
    internal sealed class WorkspaceToolRegistration
    {
        private readonly ConversationRunPolicy _mode;
        private readonly List<ToolCatalogEntry> _entries = new List<ToolCatalogEntry>();
        internal ToolHandlerRegistry Registry { get; } = new ToolHandlerRegistry();
        internal IReadOnlyList<ToolCatalogEntry> Entries => _entries;

        internal WorkspaceToolRegistration(ConversationRunPolicy mode)
        {
            _mode = mode;
        }

        internal void AddRead(string id, string description, string schema, IToolHandler handler,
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

        internal void Add(ToolCatalogEntry entry, IToolHandler handler)
        {
            if (entry == null || handler == null || !ToolSchemaSupport.TryParse(entry, out _, out _)) return;
            entry = _mode.SelectTools(new[] { entry }).SingleOrDefault();
            if (entry == null) return;
            if (entry.Id == "web.verify") entry.Exposure = ToolExposure.Skill;
            var descriptor = new ToolDescriptor(entry.Id, entry.Description, entry.ArgumentSchemaJson,
                entry.Exposure, entry.ContractVersion);
            Registry.Register(ToolPackSnapshot.Capture(descriptor, entry.Policy, entry.Binding), handler);
            _entries.Add(entry);
        }

        internal void AddContributions(IEnumerable<WorkspaceToolContribution> tools, bool preferExisting = false)
        {
            if (tools == null) return;
            foreach (var tool in tools)
            {
                if (preferExisting && Registry.Find(tool.Entry.Id) != null) continue;
                Add(tool.Entry, tool.Handler);
            }
        }

        internal ToolPackSnapshot Snapshot()
        {
            return new ToolPackSnapshot("workspace", _mode.Mode, "Workspace", _entries.Select(entry => Registry.Find(entry.Id)));
        }
    }
}
