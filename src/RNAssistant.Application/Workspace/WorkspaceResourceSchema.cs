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
        internal static string Description(bool find, bool allowSkills, bool allowOffice, bool allowBrowser)
        {
            if (find)
                return (allowSkills
                    ? "Browse workspace files and directories (default type=file, up to 200; explicit recursive/glob selectors return files only; recursive=true includes descendants) or enabled skills (type=skill, up to 50), or workspace Plans (type=plan, up to 50 from at most 100 heads). " +
                      "For workspace root omit directory or use null, never / or .; directory applies only to files. Narrow the query when incomplete."
                    : "Browse workspace files and directories, up to 200; explicit recursive/glob selectors return files only; recursive=true includes descendants. " +
                      "For workspace root omit directory or use null, never / or .; narrow the query when incomplete.") +
                    " Use type=chat to find bounded overviews of saved chats in this project without starting them; query filters title or agent address. " +
                    "Use type=attachment to find accepted message attachments in this chat." +
                    (allowOffice ? " Use type=office to discover resources in this run's exact Office document." : string.Empty) +
                    (allowBrowser ? " Use type=browser to discover local pages belonging to this chat." : string.Empty);

            return (allowSkills
                ? "Read a UTF-8 file (default type=file, target is its workspace-relative path) or published skill instructions (type=skill, target is the skill ID). referencePath belongs only to a listed skill reference. " +
                  "For a workspace Plan use type=plan, omit target for the selected plan or supply an exact unique title. " +
                  "Optional version reads history without selecting it; a current read selects its exact revision. " +
                  "File text delivery follows this run's model input budget; Plans and published skill sources use the same budget and excerpt selectors; reading an excerpt does not activate a skill. " +
                  "For large files use startLine and positive lineCount, or zero-based UTF-16 startChar and charCount for a long single line; each slice observes the current version. core.patch accepts structured substring edits and full-line context from a delivered excerpt of a UTF-8 source. " +
                  "No partial skill activation."
                : "Read UTF-8 text by workspace-relative target. " +
                  "File text delivery follows this run's model input budget; use startLine/positive lineCount or zero-based UTF-16 startChar/charCount for bounded excerpts of files.") +
                " For Markdown files (.md/.markdown), section selects a unique visible ATX or Setext heading, including descendants, within 32000 characters and the model budget. " +
                "Read resources.outline first; duplicate headings require line/character selectors. " +
                "Structure analysis supports complete sources up to 1048576 UTF-16 characters." +
                " For VBA files, procedure selects a unique procedure by name; optional procedureKind=sub/function/property-get/property-let/property-set disambiguates accessors. " +
                "Do not combine with line/character selectors." +
                " For PDF files, representation=text with startPage/pageCount reads consecutive complete pages within the model budget; nextPageIndex continues the range. " +
                "Use pageIndex with optional startChar/charCount for a long page. Extracted text may omit visual or scanned content." +
                " Use type=chat with target=Chat overview: <agent_id> from discovery, representation=text or metadata, and no history selectors to read a bounded historical overview without starting that chat. " +
                "Use type=attachment with the exact semantic target from discovery to read an immutable attachment; it does not authorize a source edit." +
                (allowOffice ? " Use type=office and a semantic target to read the pinned Office document; VBA source supports the same procedure selector with representation=source." : string.Empty) +
                (allowBrowser ? " Use type=browser and an exact discovered Browser target for text or bounded viewport media. Media is hydrated for the next model request only." : string.Empty);
        }

        internal static string OutlineDescription(bool allowOffice)
        {
            return "Navigate Markdown workspace files by heading level, parent heading and source line. target is a workspace-relative .md/.markdown path. " +
                "Complete structure analysis is bounded to 1048576 UTF-16 characters; larger sources remain readable by line/character windows. fromPart/limit paginate a 32000-character navigation map; core.read partNumber is for Office artifacts only, not workspace files. " +
                "Use core.read section for a unique visible heading; use startLine/lineCount for duplicates or nameTruncated=true. " +
                "This navigation result does not grant mutation evidence." +
                (allowOffice ? " Use type=office for an indexed document artifact target." : string.Empty);
        }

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
