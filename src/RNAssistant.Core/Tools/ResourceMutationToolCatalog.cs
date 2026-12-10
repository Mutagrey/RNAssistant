using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RNAssistant.Core.Tools
{
    public static class ResourceMutationToolCatalog
    {
        public const string Write = "core.write", Patch = "core.patch", Replace = "core.replace";
        public const string Move = "resources.move", Copy = "resources.copy", Delete = "resources.delete", Restore = "resources.restore";
        public static bool Owns(string id) { return id == Write || id == Patch || id == Replace || id == Move || id == Copy || id == Delete || id == Restore; }
        public static ToolBinding BindingFor(string id) { return Owns(id) ? new ToolBinding(id + (id == Patch ? ".resource.v6" : id == Replace ? ".resource.v3" : ".resource.v2")) : null; }

        public static string ContractVersion(string id)
        {
            if (id == Patch) return "3";
            if (id == Replace) return "2";
            return "1";
        }

        public static IEnumerable<ToolCatalogEntry> GetTools(int maximumPatchTargets = ResourcePatch.MaximumTargets)
        {
            if (maximumPatchTargets < 1 || maximumPatchTargets > ResourcePatch.MaximumTargets)
                throw new ArgumentOutOfRangeException(nameof(maximumPatchTargets));
            foreach (var id in new[] { Write, Patch, Replace, Move, Copy, Delete, Restore })
            {
                var properties = new JObject { ["target"] = String("Exact semantic resource target, or an explicit destination for creation. Workspace: relative path; Office: VBA module: Name, HTML file: path, or an exact discovered target.") };
                var required = new JArray("target");
                string description;
                if (id == Write)
                {
                    properties["content"] = String("Complete content. Existing source requires a complete current observation.", false);
                    properties["resourceType"] = new JObject { ["description"] = "Optional creation kind; VBA component type is resolved by the owner.", ["type"] = "string", ["enum"] = new JArray("text", "StdModule", "ClassModule", "MSForm") };
                    required.Add("content");
                    description = "Create or overwrite complete source with revision checks. For partial edits use core.patch. " + RNAssistant.Core.Services.PlanSourceDocument.Instructions;
                }
                else if (id == Patch)
                {
                    properties.Remove("target"); required.Clear();
                    var lines = new JObject { ["type"] = "array", ["maxItems"] = 100, ["items"] = new JObject { ["type"] = "string", ["pattern"] = "^[^\\r\\n]*$" } };
                    var edit = Object(new JObject {
                        ["old"] = String("Exact nonempty fragment from delivered current source. For a repeated VBA terminator, prefer a distinctive procedure tail including that terminator."),
                        ["new"] = String("Literal replacement; empty deletes. For insertion, include old plus added text and explicit newlines.", false),
                        ["anchors_before"] = lines.DeepClone(), ["anchors_after"] = lines.DeepClone()
                    }, new JArray("old", "new"));
                    properties["targets"] = new JObject { ["type"] = "array", ["minItems"] = 1, ["maxItems"] = maximumPatchTargets,
                        ["items"] = Object(new JObject { ["target"] = String("Exact existing semantic target; never URI/revision/hash."),
                            ["edits"] = new JObject { ["type"] = "array", ["minItems"] = 1, ["maxItems"] = 100,
                                ["items"] = edit } }, new JArray("target", "edits")) };
                    DescribePatchProperties(properties);
                    required.Add("targets");
                    description = "Patch current reads or verified after-source. Supply exact old and literal replacement new (empty deletes). " +
                        "Match once in the original snapshot. Insert by retaining old in new. " +
                        "Copy ordered full-line anchors strictly outside old. They may be distant. A VBA header alone does not scope End Sub. " +
                        "All targets prepare before sequential writes (262144 JSON characters total). Check each result. " +
                        "Changed/Unchanged are verified, Rejected/NotStarted unapplied. Inspect Unknown. Never replay partial or uncertain writes. " +
                        "Use core.write for creation and core.replace for bulk changes.";
                    if (maximumPatchTargets == 1) description += " This runtime accepts one target per call. Split independent resources into separate calls.";

                }
                else if (id == Replace)
                {
                    properties["query"] = String("Literal or line-oriented regex to replace in one exact target.");
                    properties["replacement"] = String("Literal text, or .NET replacement groups in regex mode.", false);
                    properties["mode"] = new JObject { ["description"] = "Matching mode, literal or line-oriented regex.", ["type"] = "string", ["enum"] = new JArray("literal", "regex"), ["default"] = "literal" };
                    properties["matchCase"] = new JObject { ["description"] = "Case sensitivity; default false.", ["type"] = "boolean" };
                    properties["expectedMatches"] = new JObject { ["description"] = "Exact count from matching completed core.search. Omit for automatic preflight (1–100 matches).", ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 10000 };
                    required.Add("query"); required.Add("replacement");
                    description = "Replace all matches on one unchanged source after confirmation, including matches in comments and strings. " +
                        "Check read-back. Never retry unknown effects. " + ResourceTextMatcher.LineSearchGuidance;
                }
                else if (id == Move || id == Copy)
                {
                    properties["destination"] = String("Explicit new semantic destination; never overwrite an existing target."); required.Add("destination");
                    description = id == Move ? "Move or rename an observed resource through its owner. Source and destination are verified; unsupported cross-owner moves fail explicitly." : "Copy to a new destination without overwriting. For a known workspace file path call directly. Runtime pins the current source. Office sources require a current observation.";
                }
                else if (id == Restore)
                {
                    properties["version"] = new JObject { ["type"] = "integer", ["minimum"] = 1,
                        ["description"] = "Historical document version when the owner exposes numbered history. For a VBA backup use its exact discovered target; workspace files restore the latest managed deletion." };
                    description = "Restore a selected retained version through its owner. Runtime pins recovery source and current state before confirmation. Workspace files restore their latest managed deletion without overwriting an existing path.";
                }
                else description = id == Delete ? "Delete the observed exact resource through its owner, retaining managed recovery history. A changed source is a conflict." : "Restore a retained resource version through its owner without silently overwriting changed current state.";
                yield return new ToolCatalogEntry { Id = id, Name = id, Host = "Common", Description = description,
                    ArgumentSchemaJson = Object(properties, required).ToString(Formatting.None),
                    BuiltIn = true, Enabled = true, AgentCanRun = true, MutatesLocalState = true,
                    Policy = new ToolPolicy(ToolEffect.Write, ToolVerification.Tool, true, false, (id == Write || id == Patch ? new[] { "agent", "plan" } : new[] { "agent" }), 1),
                    RequiresConfirmation = true, RiskLevel = 1, Binding = BindingFor(id), ContractVersion = ContractVersion(id) };
            }
        }

        private static void DescribePatchProperties(JObject properties)
        {
            foreach (var property in properties.Properties())
            {
                var schema = (JObject)property.Value;
                if (schema["description"] == null)
                    schema["description"] = property.Name == "targets" ? "Existing sources and their structured edits." :
                        property.Name == "edits" ? "Edits against one original snapshot." :
                        property.Name == "anchors_before" ? "Exact preceding lines without EOL. Include a distinguishing line for repeated matches." :
                        "Exact following lines without EOL, e.g. the next declaration.";
                foreach (var child in schema.DescendantsAndSelf().OfType<JObject>().Where(o => o["properties"] is JObject).ToArray())
                    DescribePatchProperties((JObject)child["properties"]);
            }
        }

        private static JObject String(string description, bool nonempty = true)
        { var value = new JObject { ["type"] = "string", ["description"] = description }; if (nonempty) value["minLength"] = 1; return value; }
        private static JObject Object(JObject properties, JArray required)
        { return new JObject { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false }; }
    }
}
