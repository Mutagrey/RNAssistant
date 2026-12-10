using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Services;
using RuntimeResult = RNAssistant.Core.Tools.Contracts.ToolResult;

namespace RNAssistant.Office.Tools
{
    internal sealed class ResourceFindToolHandler : ResourceToolHandlerBase
    {
        private readonly RNAssistant.Application.Conversations.ConversationCatalogAccess _chats;
        internal static readonly ToolDescriptor Descriptor = new ToolDescriptor(
            ResourceToolCatalog.FindToolId,
            "Discover semantic targets, representations and usage for core.read. Queries filter results. Exact Office and qualified HTML targets give point lookups. Read workspace structure for member targets. " +
            "Use scope=chats explicitly for saved peer overviews, document with query=Excel query for Power Query, backups for VBA journal entries. For module inventory read the bound VBA project as structure or find it with scope=vba and no query.",
            ResourceModelFindSchema.Office().ToString(Formatting.None));
        internal static readonly ToolPolicy Policy = new ToolPolicy(
            ToolEffect.Read,
            ToolVerification.None,
            false,
            true,
            new[] { "agent", "plan", "chat" }, evidenceEligibility: EvidenceEligibility.None);
        internal static readonly ToolBinding Binding =
            new ToolBinding("resources.find.v1");

        internal ResourceFindToolHandler(
            ResourceGatewayService gateway,
            RNAssistant.Core.Models.ChatSession session,
            RNAssistant.Application.Conversations.ConversationCatalogAccess chats = null)
            : base(gateway, session)
        {
            _chats = chats;
        }

        protected override ToolHandlerResult Execute(ToolHandlerContext context, System.Threading.CancellationToken cancellationToken)
        {
            var scope = ToolArgumentReader.String(context.Arguments, "scope", "all");
            if (scope == "chats" && _chats == null)
                throw new ResourceRequestException("Chat overview is unavailable.", "chat_catalog_unavailable", false);
            var result = scope == "chats" ? _chats.Find(ToolArgumentReader.String(context.Arguments, "query", string.Empty)) : Gateway.Find(
                Session,
                ToolArgumentReader.String(context.Arguments, "query", string.Empty),
                scope);
            return new ToolHandlerResult(RuntimeResult.Ok(
                ResourceFindProjection.Message(result),
                ResourceFindProjection.Serialize(result),
                ExactReferences(result.ResourceRefs)), ToolEffectEvidence.None, resourceEvidence: result.Items.SelectMany(item => item.Evidence ??
                    new RNAssistant.Core.Models.ResourceEvidence[0]));
        }


    }
}
