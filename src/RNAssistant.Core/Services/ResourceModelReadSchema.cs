using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RNAssistant.Core.Services
{
    // Exact Office model read schema, shared by its direct tool and CLI binding.
    public static class ResourceModelReadSchema
    {
        public static JObject SemanticTarget()
        { return new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024,
            ["description"] = "Exact semantic target or binding sourceTarget. Never use a URI or guess from a title." }; }

        public static JObject RecordPath()
        { return new JObject { ["type"] = "string", ["maxLength"] = 256, ["pattern"] = @"^\$(?:\.[A-Za-z_][A-Za-z0-9_]*)*$",
            ["description"] = "JSON array path ($ or e.g. $.records). Omit for Office." }; }

        public static JObject BrowserRegion() => new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 160,
            ["description"] = "Exact semantic region from the local Browser observation." };

        public static JObject BrowserCondition(int maximumTimeout, params string[] nativeKinds) => new JObject { ["type"] = "object",
            ["description"] = "Check an observed Browser state. For exact visible page text use {\"kind\":\"text\",\"value\":\"Ready\"}.", ["properties"] = new JObject {
            ["kind"] = new JObject { ["type"] = "string", ["description"] = "The state to check.", ["enum"] = new JArray("visible", "hidden", "text", "value", "checked", "selected", "pressed", "expanded", "focus", nativeKinds) },
            ["name"] = new JObject { ["type"] = "string", ["description"] = "Optional element name for text. Omit to match anywhere in the observation. Other element conditions can default to the clicked target.", ["minLength"] = 1, ["maxLength"] = 160 },
            ["value"] = new JObject { ["type"] = "string", ["description"] = "Required for text, value and selected. Supply the exact expected text, textbox value or option label.", ["maxLength"] = 1024 },
            ["state"] = new JObject { ["type"] = "boolean", ["description"] = "Desired checked, pressed or expanded state." },
            ["timeoutMs"] = new JObject { ["type"] = "integer", ["description"] = "Maximum wait in milliseconds.", ["minimum"] = 0, ["maximum"] = maximumTimeout }
        }, ["required"] = new JArray("kind"), ["additionalProperties"] = false };

        public static string Office()
        {
            var target = "\"target\":" + SemanticTarget().ToString(Formatting.None);
            const string representation = "\"representation\":{\"type\":\"string\",\"description\":\"Representation to read. Complete views cannot be combined with table/tree selectors.\",\"enum\":[\"metadata\",\"text\",\"structure\",\"source\",\"media\",\"inspect\",\"formulas\",\"bindings\",\"dependencies\",\"status\",\"table\",\"tree\"]}";
            var browser = "\"region\":" + BrowserRegion().ToString(Formatting.None) + ",\"waitFor\":" + BrowserCondition(30000, "dialog", "download").ToString(Formatting.None);
            const string procedure = "\"procedure\":{\"type\":\"string\",\"minLength\":1,\"description\":\"Unique name without brackets, case insensitive. Includes declaration through End.\"},\"procedureKind\":{\"type\":\"string\",\"enum\":[\"sub\",\"function\",\"property-get\",\"property-let\",\"property-set\"],\"description\":\"Disambiguate accessors. For conditional duplicates use lines or characters.\"}";
            const string section = "\"section\":{\"type\":\"string\",\"description\":\"Unique ATX/Setext title from outline, without markers. Includes subsections, up to 32000 characters.\",\"minLength\":1,\"maxLength\":200}";
            const string part = "\"partNumber\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"One-based part, up to 32000 characters. Indexed artifacts only.\"}";
            const string lines = "\"startLine\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"First line, one-based.\"},\"lineCount\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":2147483647,\"description\":\"Lines within the read budget.\"}";
            const string chars = "\"startChar\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"First UTF-16 offset, zero-based.\"},\"charCount\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":2147483647,\"description\":\"UTF-16 units within budget. Keep surrogate pairs intact.\"}";
            const string page = "\"pageIndex\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"PDF page, zero-based. Extraction can miss scans and visuals.\"}";
            const string pageRange = "\"startPage\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"Zero-based first PDF page.\"},\"pageCount\":{\"type\":\"integer\",\"minimum\":1,\"description\":\"Whole pages. Resume at nextPageIndex or use pageIndex with character offsets.\"}";
            const string treeSelector = "\"pointer\":{\"type\":\"string\",\"description\":\"Empty root or RFC 6901 path. Escape ~ as ~0 and / as ~1.\"},\"depth\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"Child levels, default 1.\"}";
            var selectors = "\"limit\":{\"type\":\"integer\",\"description\":\"Maximum rows in this table batch.\",\"minimum\":1,\"maximum\":5000},\"offset\":{\"type\":\"integer\",\"description\":\"Zero-based table row offset.\",\"minimum\":0}" + ",\"path\":" + RecordPath().ToString(Formatting.None) + ",\"fields\":{\"type\":\"array\",\"description\":\"Exact keys from returned columns.\",\"maxItems\":128,\"items\":{\"type\":\"string\",\"maxLength\":128}}";
            return "{\"type\":\"object\",\"properties\":{" + target + "," + representation + "," + section + "," + procedure + "," + part + "," + page + "," + pageRange + "," + selectors + "," + lines + "," + chars + "," + treeSelector + "," + browser +
                "},\"required\":[\"target\"],\"additionalProperties\":false,\"anyOf\":[" +
                "{\"type\":\"object\",\"description\":\"Live Browser, optional region and wait.\",\"properties\":{" + target + "," + browser +
                ",\"representation\":{\"type\":\"string\",\"description\":\"inspect includes available images. media requires one.\",\"enum\":[\"inspect\",\"text\",\"media\"]}},\"required\":[\"target\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Whole resource when it fits.\",\"properties\":{" + target + "," +
                "\"representation\":{\"type\":\"string\",\"description\":\"Omit for automatic selection.\",\"enum\":[\"metadata\",\"text\",\"structure\",\"source\",\"media\",\"formulas\",\"bindings\",\"dependencies\",\"status\"]}},\"required\":[\"target\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Table rows.\",\"properties\":{" + target + "," +
                "\"representation\":{\"type\":\"string\",\"description\":\"Table view.\",\"enum\":[\"table\"]}," +
                selectors +
                "},\"required\":[\"target\",\"representation\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"JSON/YAML tree from complete text.\",\"properties\":{" + target + "," + treeSelector + "," +
                "\"representation\":{\"type\":\"string\",\"enum\":[\"tree\"]},\"offset\":{\"type\":\"integer\",\"minimum\":0},\"limit\":{\"type\":\"integer\",\"minimum\":1}" +
                "},\"required\":[\"target\",\"representation\",\"pointer\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Line excerpt.\",\"properties\":{" + target + "," + lines + ",\"representation\":{\"type\":\"string\",\"enum\":[\"source\",\"text\"]}},\"required\":[\"target\",\"representation\",\"startLine\",\"lineCount\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Character excerpt.\",\"properties\":{" + target + "," + chars + ",\"representation\":{\"type\":\"string\",\"enum\":[\"source\",\"text\"]}},\"required\":[\"target\",\"representation\",\"startChar\",\"charCount\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"PDF page text.\",\"properties\":{" + target + "," + page + ",\"representation\":{\"type\":\"string\",\"enum\":[\"text\"]}},\"required\":[\"target\",\"representation\",\"pageIndex\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"PDF page excerpt.\",\"properties\":{" + target + "," + page + "," + chars + ",\"representation\":{\"type\":\"string\",\"enum\":[\"text\"]}},\"required\":[\"target\",\"representation\",\"pageIndex\",\"startChar\",\"charCount\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Consecutive PDF pages.\",\"properties\":{" + target + "," + pageRange + ",\"representation\":{\"type\":\"string\",\"enum\":[\"text\"]}},\"required\":[\"target\",\"representation\",\"startPage\",\"pageCount\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"VBA procedure.\",\"properties\":{" + target + "," + procedure + ",\"representation\":{\"type\":\"string\",\"enum\":[\"source\"]}},\"required\":[\"target\",\"representation\",\"procedure\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Indexed artifact part.\",\"properties\":{" + target + "," + part + ",\"representation\":{\"type\":\"string\",\"enum\":[\"source\",\"text\"]}},\"required\":[\"target\",\"representation\",\"partNumber\"],\"additionalProperties\":false}," +
                "{\"type\":\"object\",\"description\":\"Markdown/Plan section.\",\"properties\":{" + target + "," + section + "," +
                "\"representation\":{\"type\":\"string\",\"enum\":[\"text\"]}},\"required\":[\"target\",\"representation\",\"section\"],\"additionalProperties\":false}]}";
        }

    }
}
