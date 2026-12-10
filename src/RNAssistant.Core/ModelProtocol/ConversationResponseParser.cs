using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Tools;

namespace RNAssistant.Core.ModelProtocol
{
    public sealed class ConversationResponseParser
    {
        public ConversationResponseParseResult Parse(string content, IEnumerable<ToolCatalogEntry> callableTools,
            IEnumerable<ToolCatalogEntry> runnableCatalog, ModelProtocolCallContext context, bool schemaTransport = false)
        {
            if (context == null || !context.IsComplete)
                return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidContext, "v8 requires a complete local sequential-batch context: " +
                    (context == null ? "missing context" : context.Error));
            if (callableTools == null || runnableCatalog == null)
                return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidContext, "v8 parsing requires explicit callable/catalog and sequential-batch context.");
            var parsed = ConversationResponseJson.Read(content, schemaTransport, context.ReflectionEnabled);
            if (!parsed.Success) return parsed;
            if ((parsed.Response.AfterChange != Models.ChangedFileCheck.None || parsed.Response.BeforeChange != null) && !context.WorkspaceFileChecks)
                return ConversationResponseParseResult.Fail(ConversationResponseError.WrongActionFields,
                    "before_change and after_change are available only for Workspace files.");

            var knownTools = callableTools.Where(tool => tool != null && !string.IsNullOrWhiteSpace(tool.Id))
                .GroupBy(tool => tool.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var catalog = runnableCatalog.Where(tool => tool != null && !string.IsNullOrWhiteSpace(tool.Id))
                .GroupBy(tool => tool.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            // Batching is opt-in from local authority. External or unresolved
            // effects must not be in this set; call identity belongs to runtime.
            var calls = parsed.Response.ToolCalls;
            if (calls.Count > 1)
            {
                var independentMessages = 0;
                var otherCalls = 0;
                var resolved = true;
                foreach (var call in calls)
                {
                    ToolCatalogEntry batchTool;
                    if (!knownTools.TryGetValue(call.Name, out batchTool)) { resolved = false; break; }
                    if (string.Equals(call.Name, AgentCommunicationToolCatalog.Send, StringComparison.Ordinal) &&
                        batchTool.Policy?.IndependentAgentMessage != true)
                        return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidBatch,
                            ModelProtocolWire.BatchGuidance + "The agent send tool requires its exact independent-message policy in a batch.");
                    if (batchTool.Policy?.IndependentAgentMessage == true) independentMessages++;
                    else otherCalls++;
                }
                if (resolved && independentMessages > 0 && otherCalls > 0)
                    return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidBatch,
                        ModelProtocolWire.BatchGuidance + "Independent agent messages cannot be mixed with other tools in one batch.");
            }
            var beforeChange = parsed.Response.BeforeChange;
            var afterChange = parsed.Response.AfterChange;
            var validatedCalls = new List<ConversationToolCall>();
            foreach (var call in calls)
            {
                ToolCatalogEntry tool;
                if (!knownTools.TryGetValue(call.Name, out tool))
                {
                    ToolCatalogEntry entry;
                    var known = catalog.TryGetValue(call.Name, out entry);
                    return ConversationResponseParseResult.Fail(known ? ConversationResponseError.SchemaNotLoaded : ConversationResponseError.UnknownTool, known
                        ? entry.Exposure == ToolExposure.Skill
                            ? "Tool schema is not loaded: " + call.Name + ". Select its published skill with core.skills.load, then wait for the next request before using its tools. If that load was refused, resolve its reported blocker before retrying; the rejected selection grants no tools."
                            : "Tool schema is not loaded: " + call.Name + ". Call core.tools.read with arguments " +
                            new JObject { ["id"] = call.Name }.ToString(Formatting.None) + ", wait for tool_pack_state with admitted=true, then call the tool when offered in a later request. A completed schema read alone does not grant admission."
                        : "Unknown tool: " + call.Name + ". Use an exact name from the current callable tools.");
                }
                if (calls.Count > 1 && !context.AllowsSequentialBatch(tool))
                    return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidBatch,
                        "tool_calls[" + validatedCalls.Count + "] (" + tool.Id + ") must be called alone. " +
                        "No calls from this response were executed and no skills were loaded. " +
                        "Submit standalone calls one at a time and wait for each result.");
                // A second search could consume or replace the first cursor and
                // replacement receipt before the model has seen either result.
                if (tool.Id == "core.search" && validatedCalls.Any(previous => previous.Name == tool.Id))
                    return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidBatch,
                        "Only one core.search per batch. Wait for the search result before another search. No calls were executed.");

                JObject schema;
                string error;
                if (!ToolSchemaSupport.TryParse(tool, out schema, out error))
                    return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidToolSchema, "Invalid callable tool schema for " + tool.Id + ": " + error);
                if (!schemaTransport) call.Arguments = ToolSchemaSupport.UnwrapModelArguments(tool.Id, call.Arguments, schema);
                var arguments = call.Arguments;
                // json_object providers sometimes put decision fields inside arguments.
                // Lift only reserved names outside the tool contract. Conflicts reject the whole decision.
                if (!schemaTransport && context.WorkspaceFileChecks && schema["properties"] is JObject properties &&
                    (arguments["before_change"] != null || arguments["after_change"] != null))
                {
                    var fields = new JObject();
                    foreach (var name in new[] { "before_change", "after_change" })
                    {
                        if (properties[name] != null || arguments[name] == null) continue;
                        fields[name] = arguments[name];
                        arguments.Remove(name);
                    }
                    error = ConversationResponseJson.ReadFileChecks(fields, ref beforeChange, ref afterChange);
                    if (error != null) return ConversationResponseParseResult.Fail(ConversationResponseError.WrongActionFields, error);
                }
                ToolSchemaSupport.RemoveOptionalNulls(arguments, schema);
                ToolSchemaSupport.NormalizeSingletonArrays(arguments, schema);
                if (!ToolSchemaSupport.ValidateArguments(arguments, schema, false, out error))
                    return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidArguments, "Invalid arguments for " + tool.Id + ": " + error);
                validatedCalls.Add(call);
            }
            return parsed.Response.Action == ConversationResponse.ExecuteAction
                ? ConversationResponseParseResult.Ok(new ConversationResponse(ConversationResponse.ExecuteAction,
                    parsed.Response.Reason, parsed.Response.Message, calls: validatedCalls, afterChange: afterChange, beforeChange: beforeChange))
                : parsed;
        }
    }
}
