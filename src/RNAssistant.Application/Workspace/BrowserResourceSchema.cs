using Newtonsoft.Json.Linq;
using RNAssistant.Core.Services;

namespace RNAssistant.Runtime
{
    internal static class BrowserResourceSchema
    {
        internal static JObject Create(bool find)
        {
            var properties = new JObject { ["type"] = new JObject { ["type"] = "string", ["enum"] = new JArray("browser") } };
            var required = new JArray("type");
            properties[find ? "query" : "target"] = new JObject { ["type"] = "string", ["minLength"] = find ? 0 : 1, ["maxLength"] = find ? 500 : 1000 };
            if (!find)
            {
                required.Add("target");
                properties["representation"] = new JObject { ["type"] = "string", ["enum"] = new JArray("inspect", "text", "media") };
                properties["region"] = ResourceModelReadSchema.BrowserRegion();
                properties["waitFor"] = ResourceModelReadSchema.BrowserCondition(30000, "dialog", "download");
            }
            return new JObject { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false };
        }
    }
}
