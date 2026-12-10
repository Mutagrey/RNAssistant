using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Tools;

namespace RNAssistant.Core.ModelProtocol
{
    public static class ConversationResponseSchemaBuilder
    {
        public const string SchemaName = "rnassistant_conversation_response_v8";
        public const int MaximumToolCalls = 32;

        public static string Build(IEnumerable<ToolCatalogEntry> callableTools, ModelProtocolCallContext context)
        {
            if (context == null || !context.IsComplete)
                throw new System.ArgumentException("V8 schema requires a complete local sequential-batch context.", nameof(context));
            if (callableTools == null) throw new System.ArgumentNullException(nameof(callableTools));
            var batches = new JArray();
            var agentBatches = new JArray();
            var singleCalls = new JArray();
            foreach (var tool in callableTools.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, System.StringComparer.Ordinal).Select(group => group.First()))
            {
                JObject parameters;
                string error;
                if (!ToolSchemaSupport.TryParse(tool, out parameters, out error)) continue;
                var options = !context.AllowsSequentialBatch(tool) ? singleCalls :
                    tool.Policy?.IndependentAgentMessage == true ? agentBatches : batches;
                options.Add(ClosedObject(new JObject
                {
                    ["name"] = new JObject { ["type"] = "string", ["const"] = tool.Id },
                    ["arguments"] = ToolSchemaSupport.ForStructuredOutput(parameters, keepDescriptions: true)
                }));
            }
            var branches = new JArray();
            var definitions = new JObject();
            // Each argument contract occurs once; only locally authorized calls can share a batch.
            if (batches.Count > 0 || agentBatches.Count > 0 || singleCalls.Count > 0)
            {
                var arrays = new JArray();
                if (singleCalls.Count > 0) arrays.Add(CallArray(singleCalls, 1));
                if (batches.Count > 0) arrays.Add(CallArray(batches, MaximumToolCalls));
                if (agentBatches.Count > 0) arrays.Add(CallArray(agentBatches, MaximumToolCalls));
                var calls = arrays.Count == 1 ? (JObject)arrays[0] : new JObject { ["anyOf"] = arrays };
                // The request carries the full protocol guidance once. Keep branch hints local.
                calls["description"] = "Supply actual calls. Batch only independent calls allowed by the current policies.";
                definitions["calls"] = calls;
                AddOptionalMessageBranches(branches, ConversationResponse.ExecuteAction, "tool_calls",
                    new JObject { ["$ref"] = "#/$defs/calls" });
                if (context.WorkspaceFileChecks)
                {
                    AddOptionalMessageBranches(branches, ConversationResponse.ExecuteAction, "tool_calls",
                        new JObject { ["$ref"] = "#/$defs/calls" }, withFileCheck: true);
                    AddOptionalMessageBranches(branches, ConversationResponse.ExecuteAction, "tool_calls",
                        new JObject { ["$ref"] = "#/$defs/calls" }, withPageCheck: true);
                    AddOptionalMessageBranches(branches, ConversationResponse.ExecuteAction, "tool_calls",
                        new JObject { ["$ref"] = "#/$defs/calls" }, withFileCheck: true, withPageCheck: true);
                }
            }
            if (context.ReflectionEnabled)
                AddOptionalMessageBranches(branches, ConversationResponse.ReflectionAction, "decision",
                    new JObject(NonblankString()) { ["description"] = "Brief decision and next check. Omit private reasoning." });
            branches.Add(Branch(ConversationResponse.FinishAction, "results", new JObject
            {
                ["type"] = "array",
                ["items"] = ClosedObject(new JObject
                {
                    ["criterion"] = new JObject(NonblankString()) { ["description"] = ModelProtocolWire.CriterionGuidance },
                    ["evidence"] = new JObject
                    {
                        ["type"] = "array", ["items"] = NonblankString(),
                        ["description"] = "Copy delivered tool evidence (E1, E2) or the message_id of a marked assignment reply from this chat."
                    },
                    ["assessment"] = new JObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JArray("satisfied", "partially_satisfied", "unverified", "not_satisfied")
                    }
                })
            }));
            // Structured Outputs requires an object root; the closed action union
            // lives inside an explicit transport envelope, never a permissive root.
            var root = ClosedObject(new JObject
            {
                ["response"] = new JObject { ["anyOf"] = branches }
            });
            ShareRepeatedFields(root, definitions);
            if (definitions.Count > 0) root["$defs"] = definitions;
            return root.ToString(Formatting.None);
        }

        private const string DefinitionPrefix = "#/$defs/";
        private const string FieldPrefix = "field";

        private static bool IsScalar(JObject field)
        {
            return field["type"] != null && field["properties"] == null &&
                field["items"] == null && field["anyOf"] == null;
        }

        private static void ShareRepeatedFields(JObject root, JObject definitions)
        {
            // Only scalar schemas can be shared. Each reference resolves in one step,
            // and defaults, enum values and properties named like keywords stay data.
            var fields = new List<JObject>();
            ToolSchemaSupport.VisitSchemaNodes(definitions["calls"] as JObject, fields.Add);
            ToolSchemaSupport.VisitSchemaNodes(root, fields.Add);
            foreach (var group in fields.Where(IsScalar).GroupBy(field => field.ToString(Formatting.None)))
            {
                var count = group.Count();
                if (count < 2) continue;
                var name = FieldPrefix + definitions.Count;
                var reference = new JObject { ["$ref"] = DefinitionPrefix + name };
                // One definition key (quotes, colon, comma) and a reference per use.
                var overhead = name.Length + 4 + (long)count * reference.ToString(Formatting.None).Length;
                if ((long)(count - 1) * group.Key.Length <= overhead) continue;
                definitions[name] = group.First().DeepClone();
                foreach (var field in group) field.Replace(reference.DeepClone());
            }
        }

        // Only expand our one-hop scalar references in the private comparison copy.
        // Unknown or changed contracts must fail the caller's exact schema comparison.
        internal static void ExpandSharedFields(JObject calls, JObject definitions)
        {
            if (definitions == null) return;
            ToolSchemaSupport.VisitSchemaNodes(calls, node =>
            {
                if (node.Count != 1 || node["$ref"]?.Type != JTokenType.String) return;
                var reference = (string)node["$ref"];
                if (!reference.StartsWith(DefinitionPrefix + FieldPrefix, System.StringComparison.Ordinal)) return;
                var name = reference.Substring(DefinitionPrefix.Length);
                if (name.Length == FieldPrefix.Length || name.Skip(FieldPrefix.Length).Any(c => c < '0' || c > '9')) return;
                if (definitions[name] is JObject field && IsScalar(field))
                    node.Replace(field.DeepClone());
            });
        }

        private static void AddOptionalMessageBranches(JArray branches, string action, string field, JObject schema, bool withFileCheck = false, bool withPageCheck = false)
        {
            var withMessage = Branch(action, field, schema);
            if (withPageCheck)
            {
                withMessage["properties"]["before_change"] = new JObject(NonblankString()) {
                    ["description"] = "Relative HTML entry path. Declare before editing only when the user requires a browser check of the original page."
                };
                ((JArray)withMessage["required"]).Add("before_change");
            }
            if (withFileCheck)
            {
                withMessage["properties"]["after_change"] = new JObject {
                    ["type"] = "string", ["enum"] = new JArray("read", "read_then_verify"),
                    ["description"] = "Omit for ordinary verification. Use read only for a user-required separate reading of saved changes. Use read_then_verify only for that reading followed by a required browser check."
                };
                ((JArray)withMessage["required"]).Add("after_change");
            }
            var withoutMessage = (JObject)withMessage.DeepClone();
            ((JObject)withoutMessage["properties"]).Remove("message");
            withoutMessage["required"] = new JArray(((JObject)withoutMessage["properties"]).Properties().Select(item => item.Name));
            branches.Add(withoutMessage);
            branches.Add(withMessage);
        }

        private static JObject Branch(string action, string field, JObject schema)
        {
            var properties = new JObject
            {
                ["action"] = new JObject { ["type"] = "string", ["const"] = action },
                ["reason"] = new JObject(NonblankString()) { ["description"] = "One short sentence explaining this action." }
            };
            if (action == ConversationResponse.FinishAction)
                properties["outcome"] = new JObject { ["type"] = "string",
                    ["enum"] = new JArray("completed", "partial", "unable_to_complete"),
                    ["description"] = "Assess the requested results using delivered evidence. Preserve failed and uncertain effects." };
            properties[field] = schema;
            var message = action == ConversationResponse.FinishAction ? NonblankString() : new JObject { ["type"] = "string" };
            message["description"] = action == ConversationResponse.FinishAction
                ? "Give the final answer, including relevant limits."
                : "Progress message is optional. Omit routine narration.";
            properties["message"] = message;
            return ClosedObject(properties);
        }

        private static JObject ClosedObject(JObject properties)
        {
            return new JObject
            {
                ["type"] = "object", ["properties"] = properties,
                ["required"] = new JArray(properties.Properties().Select(property => property.Name)),
                ["additionalProperties"] = false
            };
        }

        private static JObject NonblankString()
        {
            // Spell out Char.IsWhiteSpace's set; regex engines disagree on \\s (e.g. U+FEFF).
            return new JObject { ["type"] = "string", ["pattern"] = @"[^\t\n\v\f\r \u0085\u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]" };
        }

        private static JObject CallArray(JArray options, int maxItems)
        {
            return new JObject
            {
                ["type"] = "array", ["items"] = new JObject { ["anyOf"] = options },
                ["minItems"] = 1, ["maxItems"] = maxItems
            };
        }
    }
}
