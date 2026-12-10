using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Tools;

namespace RNAssistant.Core.Storage
{
    public sealed partial class ChatStore
    {
        private static void ApplyToolCallReference(JObject root, JToken message)
        {
            var reference = message?["ToolCallReference"]?.ToObject<ModelReference>();
            if (reference == null) return;
            if (reference.Kind != ModelReferenceKind.ToolCall ||
                reference.Ordinal <= ((long?)root["ToolCallReferenceSequence"] ?? 0))
                throw new JsonException("Duplicate or out-of-order execution reference.");
            root["ToolCallReferenceSequence"] = reference.Ordinal;
        }

        private static void ApplyEvidenceReference(JObject root, JToken message)
        {
            var reference = message?["EvidenceReference"]?.ToObject<ModelReference>();
            if (reference == null) return;
            var progress = message["ExecutionProgress"]?.ToObject<ToolExecutionProgress>();
            if (reference.Kind != ModelReferenceKind.Evidence || progress == null ||
                progress.Outcome == ToolExecutionOutcome.AwaitingConfirmation ||
                progress.EvidenceEligibility != EvidenceEligibility.Eligible ||
                reference.Ordinal <= ((long?)root["EvidenceReferenceSequence"] ?? 0))
                throw new JsonException("Invalid or duplicate terminal evidence reference.");
            root["EvidenceReferenceSequence"] = reference.Ordinal;
        }

        private static void ApplyResourceReferences(JObject root, JToken message)
        {
            if (message?.Type != JTokenType.Object) return;
            var additions = message?["ResourceModelReferences"]?.ToObject<List<ModelResourceReference>>();
            if (additions == null || additions.Count == 0) return;
            var index = root["ResourceReferenceIndex"]?.ToObject<List<ModelResourceReference>>() ?? new List<ModelResourceReference>();
            foreach (var reference in additions)
            {
                var existing = index.FirstOrDefault(item => item.ExactKey == reference.ExactKey);
                if (existing != null)
                {
                    if (existing.Alias != reference.Alias) throw new JsonException("Resource reference was renamed.");
                    continue;
                }
                var logical = index.Where(item => item.LogicalKey == reference.LogicalKey).ToArray();
                if (logical.Length == 0)
                {
                    if (reference.Reference.Ordinal != index.Select(item => item.Reference.Ordinal).DefaultIfEmpty(0).Max() + 1 || reference.Version != 1)
                        throw new JsonException("Invalid new resource reference ordinal.");
                }
                else if (logical[0].Reference.Alias != reference.Reference.Alias || reference.Version != logical.Max(item => item.Version) + 1)
                    throw new JsonException("Invalid resource revision reference.");
                index.Add(reference);
            }
            root["ResourceReferenceIndex"] = JArray.FromObject(index);
        }

        // One allocator for message observations and saved request observations.
        // The index is reconstructed from their existing append-only events.

    }
}
