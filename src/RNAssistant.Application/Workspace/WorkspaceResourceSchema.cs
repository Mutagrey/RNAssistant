using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;

namespace RNAssistant.Runtime
{
    internal static class WorkspaceResourceSchema
    {
        internal static string WebVerification()
        {
            return Schema("entryPath", true).ToString(Formatting.None);
        }

        private static JObject Schema(string first, bool required, string optional = null)
        {
            var properties = new JObject { [first] = StringProperty(first) };
            if (optional != null) properties[optional] = StringProperty(optional);
            return new JObject { ["type"] = "object", ["properties"] = properties,
                ["required"] = required ? new JArray(first) : new JArray(), ["additionalProperties"] = false };
        }

        private static JObject StringProperty(string name)
        {
            return new JObject { ["type"] = "string", ["description"] = name };
        }

        internal static string MarkdownOutline(bool allowOffice)
        {
            var types = new JArray("file");
            if (allowOffice) types.Add("office");
            return new JObject { ["type"] = "object", ["additionalProperties"] = false,
                ["required"] = new JArray("target"), ["properties"] = new JObject {
                    ["type"] = new JObject { ["type"] = "string", ["enum"] = types },
                    ["target"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024,
                        ["description"] = "Discovered workspace-relative Markdown path; for type=office, the exact artifact target." },
                    ["fromPart"] = new JObject { ["type"] = "integer", ["minimum"] = 1 },
                    ["limit"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 50 }
                } }.ToString(Formatting.None);
        }

        internal static string Create(bool find, bool allowSkills, bool allowOffice,
            int maximumFileReadCharacters, bool allowBrowser = false)
        {
            var files = ResourceVariant(find, false, maximumFileReadCharacters);
            // Complete alternatives: the exact runtime gate and structured output
            // must reject selectors belonging to the other resource kind.
            var variants = new JArray(files, AttachmentResourceVariant(find, maximumFileReadCharacters), ChatResourceVariant(find));
            if (allowSkills) { variants.Add(ResourceVariant(find, true, maximumFileReadCharacters)); variants.Add(PlanResourceVariant(find, maximumFileReadCharacters)); }
            if (allowOffice) variants.Add(OfficeResourceVariant(find));
            if (allowBrowser) variants.Add(BrowserResourceSchema.Create(find));
            return new JObject { ["type"] = "object", ["properties"] = new JObject(),
                ["required"] = new JArray(), ["additionalProperties"] = false,
                ["anyOf"] = variants }.ToString(Formatting.None);
        }

        private static JObject ChatResourceVariant(bool find)
        {
            var schema = find ? Schema("query", false) : Schema("target", true);
            var properties = (JObject)schema["properties"];
            properties["type"] = new JObject { ["type"] = "string", ["enum"] = new JArray("chat") };
            ((JArray)schema["required"]).Add("type");
            if (!find) properties["representation"] = new JObject { ["type"] = "string",
                ["enum"] = new JArray("text", "metadata") };
            return schema;
        }

        private static JObject AttachmentResourceVariant(bool find, int maximumTextCharacters)
        {
            var schema = find ? Schema("query", false) : Schema("target", true);
            var properties = (JObject)schema["properties"];
            properties["type"] = new JObject { ["type"] = "string", ["enum"] = new JArray("attachment") };
            ((JArray)schema["required"]).Add("type");
            if (find)
            {
                properties["query"]["description"] = "Optional search within accepted message attachments in this chat.";
                return schema;
            }
            properties["target"]["description"] = "Exact message attachment target returned by type=attachment discovery.";
            properties["representation"] = new JObject { ["type"] = "string",
                ["enum"] = new JArray(ResourceRepresentations.Text) };
            return TextReadSelectorAlternatives(schema, maximumTextCharacters);
        }

        private static JObject OfficeResourceVariant(bool find)
        {
            if (find) return ResourceModelFindSchema.BoundOffice();
            var schema = JObject.Parse(ResourceModelReadSchema.Office());
            var properties = (JObject)schema["properties"];
            properties["type"] = new JObject { ["type"] = "string", ["enum"] = new JArray("office") };
            ((JArray)schema["required"]).Add("type");
            foreach (var branch in ((JArray)schema["anyOf"]).OfType<JObject>())
            {
                ((JObject)branch["properties"])["type"] = properties["type"].DeepClone();
                ((JArray)branch["required"]).Add("type");
            }
            return schema;
        }

        private static void AddMarkdownSectionVariant(JObject alternatives, JObject file)
        {
            var section = (JObject)file.DeepClone();
            var properties = (JObject)section["properties"];
            properties["representation"] = new JObject { ["type"] = "string", ["enum"] = new JArray("text") };
            properties["section"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 200,
                ["description"] = "Exact unique visible ATX or Setext heading title from resources.outline; includes descendants. Markdown sources up to 1048576 UTF-16 characters, selected section up to 32000 and the model budget." };
            ((JArray)section["required"]).Add("section");
            ((JArray)alternatives["anyOf"]).Add(section);
        }

        private static void AddProcedureVariant(JObject alternatives, JObject file)
        {
            var procedure = (JObject)file.DeepClone();
            var properties = (JObject)procedure["properties"];
            AddProcedureSelectors(properties);
            ((JArray)procedure["required"]).Add("procedure");
            ((JArray)alternatives["anyOf"]).Add(procedure);
        }

        private static void AddTreeVariant(JObject alternatives, JObject file)
        {
            var tree = (JObject)file.DeepClone();
            var properties = (JObject)tree["properties"];
            properties["representation"] = new JObject { ["type"] = "string", ["enum"] = new JArray("tree") };
            properties["pointer"] = new JObject { ["type"] = "string",
                ["description"] = "RFC 6901-style JSON/YAML pointer; empty string selects the root." };
            properties["depth"] = new JObject { ["type"] = "integer", ["minimum"] = 0 };
            properties["offset"] = new JObject { ["type"] = "integer", ["minimum"] = 0 };
            properties["limit"] = new JObject { ["type"] = "integer", ["minimum"] = 1 };
            ((JArray)tree["required"]).Add("representation");
            ((JArray)tree["required"]).Add("pointer");
            ((JArray)alternatives["anyOf"]).Add(tree);
        }

        private static void AddPdfPageVariant(JObject alternatives, JObject file)
        {
            var variants = (JArray)alternatives["anyOf"];
            var page = (JObject)file.DeepClone();
            var properties = (JObject)page["properties"];
            properties["representation"] = new JObject { ["type"] = "string", ["enum"] = new JArray("text") };
            properties["pageIndex"] = new JObject { ["type"] = "integer", ["minimum"] = 0,
                ["description"] = "Zero-based page of an exact PDF original; extracted text may omit visual content." };
            ((JArray)page["required"]).Add("representation");
            ((JArray)page["required"]).Add("pageIndex");
            var window = (JObject)page.DeepClone();
            var windowProperties = (JObject)window["properties"];
            // TextReadSelectorAlternatives starts with whole, lines, chars.
            var characterProperties = (JObject)((JObject)variants[2])["properties"];
            windowProperties["startChar"] = characterProperties["startChar"].DeepClone();
            windowProperties["charCount"] = characterProperties["charCount"].DeepClone();
            ((JArray)window["required"]).Add("startChar");
            ((JArray)window["required"]).Add("charCount");
            var range = (JObject)page.DeepClone();
            var rangeProperties = (JObject)range["properties"];
            rangeProperties.Remove("pageIndex");
            rangeProperties["startPage"] = new JObject { ["type"] = "integer", ["minimum"] = 0,
                ["description"] = "Zero-based first PDF page." };
            rangeProperties["pageCount"] = new JObject { ["type"] = "integer", ["minimum"] = 1,
                ["description"] = "Consecutive complete pages; nextPageIndex continues when the model budget fills." };
            ((JArray)range["required"]).Single(item => (string)item == "pageIndex").Remove();
            ((JArray)range["required"]).Add("startPage");
            ((JArray)range["required"]).Add("pageCount");
            variants.Add(page);
            variants.Add(window);
            variants.Add(range);
        }

        private static void AddProcedureSelectors(JObject properties)
        {
            properties["procedure"] = new JObject { ["type"] = "string", ["minLength"] = 1,
                ["description"] = "Unique VBA procedure name, case-insensitive, without brackets. Reads the declaration through its terminator from one exact source revision." };
            properties["procedureKind"] = new JObject { ["type"] = "string",
                ["enum"] = new JArray("sub", "function", "property-get", "property-let", "property-set"),
                ["description"] = "Optional kind to disambiguate property accessors; conditional duplicate declarations require line/character selectors." };
        }

        private static JObject PlanResourceVariant(bool find, int maximumFileReadCharacters)
        {
            var schema = find ? Schema("query", false) : Schema("target", false);
            var properties = (JObject)schema["properties"];
            properties["type"] = new JObject { ["type"] = "string", ["enum"] = new JArray("plan") };
            ((JArray)schema["required"]).Add("type");
            if (!find)
            {
                properties["target"]["description"] = "Exact plan: target from discovery; omit for the selected plan. Source (default) includes title/status; text is the Markdown body only.";
                properties["representation"] = new JObject { ["type"] = "string", ["enum"] = new JArray("source", "text") };
                properties["version"] = new JObject { ["type"] = "integer", ["minimum"] = 1,
                    ["description"] = "Optional user-visible historical version; a historical read never changes the selected plan." };
                return TextReadSelectorAlternatives(schema, maximumFileReadCharacters);
            }
            return schema;
        }

        private static JObject ResourceVariant(bool find, bool skill, int maximumFileReadCharacters)
        {
            var schema = find
                ? (skill ? Schema("query", false) : Schema("directory", false, "query"))
                : (skill ? Schema("target", true, "referencePath") : Schema("target", true));
            var properties = (JObject)schema["properties"];
            properties["type"] = new JObject { ["type"] = "string", ["enum"] = new JArray(skill ? "skill" : "file"),
                ["description"] = skill ? "Select published skills explicitly." : "Resource kind; defaults to file when omitted or null." };
            if (skill) ((JArray)schema["required"]).Add("type");
            if (find)
            {
                properties["query"]["description"] = skill ? "Optional skill search text." : "Optional file-name search text within this directory.";
                if (!skill)
                {
                    ResourceModelSearchSchema.AddPathFilters(properties);
                    // Presence selects file-only discovery in WorkspaceResourceHandler.
                    // Do not let runtime defaults turn ordinary directory browsing into that route.
                    ((JObject)properties["recursive"]).Property("default").Remove();
                    properties["recursive"]["description"] = "True includes nested files; false selects immediate files only. Omit recursive and both glob selectors to browse files and directories.";
                }
                if (!skill) properties["directory"]["description"] = "Workspace-relative directory. Omit or use null/empty for workspace root; never /, ., .. or an absolute path.";
            }
            else
            {
                properties["target"]["description"] = skill ? "Enabled skill ID from discovery or the catalog." : "Workspace-relative file path, for example notes.txt or src/app.js.";
                if (skill) properties["referencePath"]["description"] = "One listed reference path of this skill. Omit or use null to read its core instructions.";
                var alternatives = TextReadSelectorAlternatives(schema, maximumFileReadCharacters);
                if (!skill)
                {
                    AddMarkdownSectionVariant(alternatives, schema);
                    AddProcedureVariant(alternatives, schema);
                    AddTreeVariant(alternatives, schema);
                    AddPdfPageVariant(alternatives, schema);
                }
                return alternatives;
            }
            return schema;
        }

        private static JObject TextReadSelectorAlternatives(JObject whole, int maximumFileReadCharacters)
        {
            var lines = (JObject)whole.DeepClone();
            var lineProperties = (JObject)lines["properties"];
            lineProperties["startLine"] = new JObject { ["type"] = "integer", ["minimum"] = 1,
                ["description"] = "First line, 1-based; use only with lineCount." };
            lineProperties["lineCount"] = new JObject { ["type"] = "integer", ["minimum"] = 1,
                ["maximum"] = int.MaxValue,
                ["description"] = "Number of lines; the selected text must fit this run's model input budget." };
            ((JArray)lines["required"]).Add("startLine");
            ((JArray)lines["required"]).Add("lineCount");

            var chars = (JObject)whole.DeepClone();
            var charProperties = (JObject)chars["properties"];
            charProperties["startChar"] = new JObject { ["type"] = "integer", ["minimum"] = 0,
                ["maximum"] = WorkspaceFileService.MaximumWindowTextCharacters,
                ["description"] = "Zero-based UTF-16 character offset; use only with charCount." };
            charProperties["charCount"] = new JObject { ["type"] = "integer", ["minimum"] = 1,
                ["maximum"] = maximumFileReadCharacters,
                ["description"] = "Maximum UTF-16 characters in the selected excerpt." };
            ((JArray)chars["required"]).Add("startChar");
            ((JArray)chars["required"]).Add("charCount");

            return new JObject { ["type"] = "object", ["properties"] = new JObject(),
                ["required"] = new JArray(), ["additionalProperties"] = false,
                ["anyOf"] = new JArray(whole, lines, chars) };
        }
    }
}
