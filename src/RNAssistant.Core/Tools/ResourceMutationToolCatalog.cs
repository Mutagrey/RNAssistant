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
                    description = "Create missing text/source or replace completely observed existing source. Runtime pins existence and revision; concurrent changes fail without overwrite. Use core.patch for partial edits. VBA, files and authored sources share this contract. " + RNAssistant.Core.Services.PlanSourceDocument.Instructions;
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
                    description = "Edit existing observed source. Each edit has exact nonempty old and literal replacement new; new: \"\" deletes. " +
                        "For insertion, replace a unique existing nearby fragment with itself plus inserted text, including intended newlines. " +
                        "Copy old and full-line anchors from delivered current source. Anchors may be distant but must lie strictly before or after old; never invent lines or reuse old as its own anchor. " +
                        "For repeated VBA End Sub/End Function, prefer a unique procedure tail in old. Otherwise put the procedure header in anchors_before and add a distinctive line near its end in anchors_before or the next declaration in anchors_after. A header does not scope a terminator; require one matching location and read more source if unsure. " +
                        "All edits for each target resolve against one original observed snapshot, not intermediate edits. No line numbers, regex or operation types. " +
                        "Read current source or reuse delivered verified after-source. Use core.write for creation/full overwrite and core.replace for bulk replacement. " +
                        "At most 262144 JSON characters. All targets prepare before sequential writes. Wait for tool_results and inspect each target: " +
                        "Changed/Unchanged are verified; Rejected/NotStarted were not applied; Unknown needs inspection. Never replay a partial or unknown package automatically.";
                    if (maximumPatchTargets == 1) description += " This runtime accepts one target per call. Split independent resources into separate calls.";

                }
                else if (id == Replace)
                {
                    properties["query"] = String("Literal or line-oriented regex to replace in one exact target.");
                    properties["replacement"] = String("Literal text, or .NET replacement groups in regex mode.", false);
                    properties["mode"] = new JObject { ["description"] = "Matching mode, literal or line-oriented regex.", ["type"] = "string", ["enum"] = new JArray("literal", "regex"), ["default"] = "literal" };
                    properties["matchCase"] = new JObject { ["description"] = "Case sensitivity; default false.", ["type"] = "boolean" };
                    properties["expectedMatches"] = new JObject { ["description"] = "Optional exact count from a completed core.search. With this field the search receipt must match; omitting it enables guarded in-runtime preflight limited to 100 matches.", ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 10000 };
                    required.Add("query"); required.Add("replacement");
                    description = "Replace in one exact resource. With expectedMatches, require a separate completed matching core.search and its exact count. Without expectedMatches, runtime performs a complete exact-source preflight (1–100 matches) within this call; no preliminary model search needed. Both modes require confirmation, unchanged-source guards, and owner read-back. Zero matches, >100 implicit matches, ambiguous targets, changed source or incomplete source fail before writing. Never retry an unknown effect. " + ResourceTextMatcher.LineSearchGuidance + " Text replacement may affect comments/strings and is not semantic rename.";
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
                        property.Name == "anchors_before" ? "Observed complete lines without EOL, in order before old; may be distant. For VBA, a function header can be one anchor but does not scope End Function. Add a distinguishing line if needed; never invent lines or include old itself." :
                        "Observed complete lines without EOL, in order after old; may be distant. A following declaration can distinguish a repeated VBA terminator. Never invent lines or include old itself.";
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
