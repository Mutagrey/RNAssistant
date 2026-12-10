using RNAssistant.Core.Tools;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.Services
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum MutationPolicy { Ask, Deny }

    // One per-run decision, independent of model output and tool descriptions.
    public sealed class ConversationRunPolicy
    {
        public string Mode { get; private set; }
        public MutationPolicy MutationPolicy { get; private set; }
        public bool AutoConfirmToolActions { get; private set; }
        [JsonConstructor]
        public ConversationRunPolicy(string mode, MutationPolicy mutationPolicy = MutationPolicy.Ask,
            bool autoConfirmToolActions = false)
        {
            if (mode != ChatModes.Agent && mode != ChatModes.Plan)
                throw new ArgumentException("New runs support agent or plan only.", nameof(mode));
            if (!Enum.IsDefined(typeof(MutationPolicy), mutationPolicy))
                throw new ArgumentOutOfRangeException(nameof(mutationPolicy));
            Mode = mode;
            MutationPolicy = mutationPolicy;
            AutoConfirmToolActions = autoConfirmToolActions;
        }
        public bool AllowsSkills { get { return true; } }
        public bool AllowsConfirmation { get { return Mode == ChatModes.Agent && MutationPolicy == MutationPolicy.Ask; } }
        [JsonIgnore]
        public bool AutoConfirmsToolActions { get { return AllowsConfirmation && AutoConfirmToolActions; } }
        public static ConversationRunPolicy For(string mode, MutationPolicy mutationPolicy = MutationPolicy.Ask,
            bool autoConfirmToolActions = false)
        { return new ConversationRunPolicy(mode, mutationPolicy, autoConfirmToolActions); }
        public static ConversationRunPolicy ForSession(ChatSession session, bool autoConfirmToolActions = false)
        {
            RequireCurrentSession(session);
            return For(session.Mode, session.MutationPolicy, autoConfirmToolActions);
        }
        public static ConversationRunPolicy ForAcceptedRun(ChatSession session)
        {
            RequireCurrentSession(session);
            var accepted = session.LastRun?.ConversationPolicy;
            if (accepted == null) throw new InvalidOperationException("The accepted run has no recorded permissions. Submit a new turn.");
            ForSession(session, accepted.AutoConfirmToolActions).RequireSame(accepted);
            return accepted;
        }
        // Peer data can restrict a run, never grant permissions or approval.
        public ConversationRunPolicy ForPeerInput(AgentCommunicationContext context)
        {
            if (context?.Sender == null) return this;
            var ceiling = context.Policy;
            if (ceiling == null || !FitsPeerRestrictions(ceiling))
                throw new InvalidOperationException("Peer input has no compatible recorded permissions. Remove it or use a chat with matching restrictions.");
            return For(Mode, MutationPolicy, AutoConfirmToolActions && ceiling.AutoConfirmsToolActions);
        }
        private bool FitsPeerRestrictions(ConversationRunPolicy ceiling)
        {
            return (ceiling.Mode != ChatModes.Plan || Mode == ChatModes.Plan) &&
                (ceiling.MutationPolicy != MutationPolicy.Deny || MutationPolicy == MutationPolicy.Deny);
        }
        public bool CanIncludePeerInput(AgentCommunicationContext context)
        {
            return context?.Sender != null && context.Policy != null && FitsPeerRestrictions(context.Policy) &&
                (!AutoConfirmsToolActions || context.Policy.AutoConfirmsToolActions);
        }
        public static void RequireCurrentSession(ChatSession session)
        {
            if (session == null || !session.UsesCurrentProtocol)
                throw new InvalidOperationException("This chat is read-only history. Create a new chat to continue.");
            For(session.Mode, session.MutationPolicy);
            if (string.Equals(Environment.GetEnvironmentVariable("RNA_DISABLE_UNIFIED_AGENT"), "1", StringComparison.Ordinal))
                throw new InvalidOperationException("Unified agent execution is disabled. History remains available.");
        }
        public void RequireSame(ConversationRunPolicy other)
        {
            if (other == null || Mode != other.Mode || MutationPolicy != other.MutationPolicy ||
                AutoConfirmToolActions != other.AutoConfirmToolActions)
                throw new InvalidOperationException("The accepted run permissions changed. Submit a new turn.");
        }
        public static bool IsPlanningArtifact(string id, ToolBinding binding)
        {
            return binding != null && id == TaskListToolCatalog.SetToolId &&
                binding.HandlerId == TaskListToolHandler.BindingFor(id).HandlerId && string.IsNullOrEmpty(binding.EntryPoint);
        }
        public static bool IsPlanSourceTool(string id, ToolBinding binding)
        {
            return (id == ResourceMutationToolCatalog.Write || id == ResourceMutationToolCatalog.Patch) &&
                binding != null && binding.HandlerId == ResourceMutationToolCatalog.BindingFor(id).HandlerId &&
                string.IsNullOrEmpty(binding.EntryPoint);
        }
        public bool Allows(string id, ToolPolicy policy, ToolBinding binding)
        {
            if (policy == null || policy.Effect == ToolEffect.Unclassified) return false;
            if (!policy.AllowedModes.Contains(Mode, StringComparer.Ordinal)) return false;
            return (!policy.MayHaveSideEffects && !policy.ExecutesCode && !policy.RequiresConfirmation) ||
                IsPlanningArtifact(id, binding) || IsAgentCoordination(id, binding) || IsChatRename(id, binding) || (Mode == ChatModes.Plan && IsPlanSourceTool(id, binding)) || AllowsConfirmation;
        }
        public ToolPolicy EffectiveToolPolicy(string id, ToolPolicy policy, ToolBinding binding)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var confirmation = !IsPlanningArtifact(id, binding) && !IsAgentCoordination(id, binding) && !IsChatRename(id, binding) && (policy.RequiresConfirmation || policy.MayHaveSideEffects || policy.ExecutesCode);
            return new ToolPolicy(policy.Effect, policy.Verification, confirmation,
                policy.IndependentLocalRead && !confirmation, policy.AllowedModes, policy.RiskLevel, policy.ExecutesCode, policy.EvidenceEligibility,
                policy.IndependentAgentMessage && !confirmation, policy.AllowSequentialBatch, policy.ManualVerificationAfterUnknown);
        }
        public ToolCatalogEntry SelectTool(ToolCatalogEntry tool)
        {
            if (tool == null || !tool.AgentCanRun || !Allows(tool.Id, tool.Policy, tool.Binding)) return null;
            var copy = tool.Clone();
            copy.Policy = EffectiveToolPolicy(copy.Id, copy.Policy, copy.Binding);
            copy.RequiresConfirmation = copy.Policy.RequiresConfirmation;
            return copy;
        }

        public List<ToolCatalogEntry> SelectTools(IEnumerable<ToolCatalogEntry> tools)
        {
            return (tools ?? new ToolCatalogEntry[0]).Select(SelectTool).Where(tool => tool != null).ToList();
        }
        private static bool IsAgentCoordination(string id, ToolBinding binding)
        { return (id == AgentCommunicationToolCatalog.Send || id == AgentCommunicationToolCatalog.Spawn || id == AgentCommunicationToolCatalog.Cancel || id == AgentCommunicationToolCatalog.Pause || id == AgentCommunicationToolCatalog.Resume || id == AgentCommunicationToolCatalog.Resolve) && binding != null &&
            binding.HandlerId == AgentCommunicationToolCatalog.Binding(id).HandlerId && string.IsNullOrEmpty(binding.EntryPoint); }
        private static bool IsChatRename(string id, ToolBinding binding)
        { return id == ChatRenameToolHandler.ToolId && binding != null &&
            binding.HandlerId == ChatRenameToolHandler.Binding.HandlerId && string.IsNullOrEmpty(binding.EntryPoint); }
        public List<SkillDefinition> SelectSkills(IEnumerable<SkillDefinition> skills)
        { return (skills ?? new SkillDefinition[0]).Where(skill => skill != null && skill.Enabled).ToList(); }
    }
}
