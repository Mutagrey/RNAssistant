using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Tools
{
    public static class TaskListToolCatalog
    {
        public const string SetToolId = "task.list.set";

        public static bool Owns(string toolId)
        {
            return string.Equals(toolId, SetToolId, StringComparison.Ordinal);
        }

        public static IEnumerable<ToolCatalogEntry> GetTools()
        {
            yield return Projection(SetToolId,
                "Task list: Save or revise your plan, update progress and durable step notes by current 1-based index, or record an outcome. Statuses express your assessment, not verified tool effects. An open list does not prevent a final answer. Runtime owns list and step identity.",
                Schema(), "task_list_set");
        }

        private static ToolCatalogEntry Projection(
            string id, string description, string schema, string name)
        {
            return new ToolCatalogEntry
            {
                Id = id, Host = "Common", Name = name, Description = description,
                ArgumentSchemaJson = schema, BuiltIn = true, Enabled = true,
                Scope = "session", AgentCanRun = true, MutatesLocalState = true,
                Policy = new ToolPolicy(ToolEffect.Write, ToolVerification.Tool,
                    false, false, new[] { "agent", "plan" }),
                Binding = TaskListToolHandler.BindingFor(id)
            };
        }

        private static JObject NoteSchema()
        {
            return new JObject { ["type"] = "string", ["maxLength"] = TaskListService.MaxStepCharacters,
                ["description"] = "Finding, evidence, uncertainty and dependencies. Keep unresolved conflicts. Omit to retain, empty clears." };
        }

        public static string Schema()
        {
            var action = new JObject
            {
                ["type"] = "string",
                ["description"] = "Use save to create or revise goal and stages, update_statuses for progress, or close for an outcome or blocker.",
                ["enum"] = new JArray("save", "update_statuses", "close")
            };
            var steps = new JObject
            {
                ["type"] = "array",
                ["description"] = "Full revised plan. Only unique unchanged steps retain omitted progress.",
                ["minItems"] = 1,
                ["maxItems"] = TaskListService.MaxSteps,
                ["items"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["text"] = new JObject { ["type"] = "string", ["description"] = "Concise user-visible step description.", ["minLength"] = 1, ["maxLength"] = TaskListService.MaxStepCharacters },
                        ["status"] = new JObject { ["type"] = "string", ["description"] = "Omit to preserve an existing stage status; a new stage defaults to pending.", ["enum"] = new JArray("pending", "in_progress", "completed", "blocked", "cancelled") },
                        ["note"] = NoteSchema()
                    },
                    ["required"] = new JArray("text"),
                    ["additionalProperties"] = false
                }
            };
            var properties = new JObject
            {
                ["action"] = action,
                ["goal"] = new JObject { ["type"] = "string", ["description"] = "Goal. On update, checks the active list.", ["minLength"] = 1, ["maxLength"] = TaskListService.MaxGoalCharacters },
                ["steps"] = steps,
                ["updates"] = new JObject
                {
                    ["type"] = "array",
                    ["description"] = "Current 1-based positions. Repeat status for note-only changes. Other steps stay unchanged.",
                    ["minItems"] = 1,
                    ["maxItems"] = TaskListService.MaxSteps,
                    ["items"] = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["index"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = TaskListService.MaxSteps },
                            ["status"] = new JObject { ["type"] = "string", ["enum"] = new JArray("pending", "in_progress", "completed", "blocked", "cancelled") },
                            ["note"] = NoteSchema()
                        },
                        ["required"] = new JArray("index", "status"),
                        ["additionalProperties"] = false
                    }
                },
                ["outcome"] = new JObject { ["type"] = "string", ["enum"] = new JArray("completed", "cancelled", "superseded", "blocked"), ["description"] = "Your assessment. blocked retains the plan, other outcomes archive it. No edit required." },
                ["reason"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 500, ["description"] = "Explain a plan revision or outcome; required only for outcome=blocked." }
            };
            var saveProperties = new JObject
            {
                ["action"] = new JObject { ["type"] = "string", ["const"] = "save", ["description"] = "Save the complete active checklist." },
                ["goal"] = properties["goal"].DeepClone(),
                ["steps"] = steps.DeepClone(),
                ["reason"] = properties["reason"].DeepClone()
            };
            var closeProperties = new JObject
            {
                ["action"] = new JObject { ["type"] = "string", ["const"] = "close", ["description"] = "Record outcome and optional updates." },
                ["outcome"] = properties["outcome"].DeepClone(),
                ["updates"] = properties["updates"].DeepClone(),
                ["reason"] = properties["reason"].DeepClone()
            };
            var statusProperties = new JObject
            {
                ["action"] = new JObject { ["type"] = "string", ["const"] = "update_statuses", ["description"] = "Update progress or notes." },
                ["goal"] = properties["goal"].DeepClone(),
                ["updates"] = properties["updates"].DeepClone()
            };
            return new JObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = new JArray("action"),
                ["additionalProperties"] = false,
                ["anyOf"] = new JArray(
                    new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = saveProperties,
                        ["required"] = new JArray("action", "goal", "steps"),
                        ["additionalProperties"] = false
                    },
                    new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = statusProperties,
                        ["required"] = new JArray("action", "updates"),
                        ["additionalProperties"] = false
                    },
                    new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = closeProperties,
                        ["required"] = new JArray("action", "outcome"),
                        ["additionalProperties"] = false
                    })
            }.ToString(Formatting.None);
        }
    }
}
