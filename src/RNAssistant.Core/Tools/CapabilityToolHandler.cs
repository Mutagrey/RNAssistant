using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Tools.Contracts;

namespace RNAssistant.Core.Tools
{
    public sealed class CapabilityToolHandler : IReadOnlyToolHandler
    {
        private readonly CapabilityCatalogService _service;
        private readonly IReadOnlyList<ToolCatalogEntry> _catalog;
        private readonly Func<IReadOnlyList<SkillDefinition>> _skills;
        private readonly bool _manualRun;

        public CapabilityToolHandler(CapabilityCatalogService service, IReadOnlyList<ToolCatalogEntry> catalog,
            Func<IReadOnlyList<SkillDefinition>> skills, bool manualRun)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _catalog = catalog;
            _skills = skills ?? throw new ArgumentNullException(nameof(skills));
            _manualRun = manualRun;
        }

        public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = _service.Execute(context.Execution.Call.Name, context.Arguments, _catalog, _skills(), _manualRun);
            var result = outcome.Status == CapabilityOutcomeStatus.Ok
                ? ToolResult.Ok(outcome.Message, outcome.DataJson)
                : ToolResult.Error(outcome.Message, ErrorData(outcome));
            return Task.FromResult(new ToolHandlerResult(result, ToolEffectEvidence.None, recovery: outcome.Recovery));
        }

        private static string ErrorData(CapabilityToolOutcome outcome)
        {
            JObject data;
            try
            {
                data = string.IsNullOrWhiteSpace(outcome.DataJson)
                    ? new JObject() : JObject.Parse(outcome.DataJson);
            }
            catch (JsonException)
            {
                data = new JObject { ["details"] = outcome.DataJson };
            }
            data["code"] = outcome.ErrorCode;
            data["retryable"] = outcome.Retryable;
            return data.ToString(Formatting.None);
        }
    }
}
