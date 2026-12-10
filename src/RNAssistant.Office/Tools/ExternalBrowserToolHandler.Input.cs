using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;

namespace RNAssistant.Office.Tools
{
    internal sealed partial class ExternalBrowserToolHandler
    {
        internal static void ValidateCondition(BrowserCondition condition, bool addressed)
        {
            var needsValue = condition.Kind == BrowserConditionKind.Text || condition.Kind == BrowserConditionKind.Value ||
                condition.Kind == BrowserConditionKind.Selected;
            var needsState = condition.Kind == BrowserConditionKind.Checked || condition.Kind == BrowserConditionKind.Pressed ||
                condition.Kind == BrowserConditionKind.Expanded;
            var native = condition.Kind == BrowserConditionKind.Dialog || condition.Kind == BrowserConditionKind.Download;
            if (condition.Kind == BrowserConditionKind.Text && condition.Value == null)
                throw Error("For visible page text use {\"kind\":\"text\",\"value\":\"expected text\"}. Only add name to scope the check to one named element.", "browser_action_invalid");
            if (needsValue != (condition.Value != null) || needsState != condition.State.HasValue ||
                native && condition.Name != null || (!native && !addressed && condition.Kind != BrowserConditionKind.Text && string.IsNullOrWhiteSpace(condition.Name)))
                throw Error("The Browser condition requires a semantic target and the value or state appropriate for its kind.", "browser_action_invalid");
        }

        private static void AddPointerSchema(Dictionary<string, object> properties)
        {
            properties["button"] = new { type = "string", description = "Native pointer button.", @enum = new[] { "left", "right", "middle" } };
            properties["count"] = new { type = "integer", description = "One click or one native double-click sequence.", minimum = 1, maximum = 2 };
            properties["durationMs"] = new { type = "integer", description = "Bounded hold duration; the same call releases the button.", minimum = 0, maximum = 1500 };
            properties["modifiers"] = new { type = "array", description = "Bounded native pointer modifiers; no held state survives this call.", maxItems = 3,
                items = new { type = "string", @enum = new[] { "Alt", "Control", "Shift" } } };
        }
        private static void AddCoordinateSchema(Dictionary<string, object> properties, bool drag = false)
        {
            var point = new { type = "object", description = "Pixel coordinates in the latest image actually delivered for this page. Supply point or name. Origin is the image's top-left corner.",
                properties = new { x = new { type = "number", minimum = 0, maximum = 4095 }, y = new { type = "number", minimum = 0, maximum = 4095 } },
                required = new[] { "x", "y" }, additionalProperties = false };
            properties["point"] = point; if (drag) properties["toPoint"] = point;
        }
        private static IEnumerable<ToolCatalogEntry> InputCatalog()
        {
            foreach (var id in new[] { Drag, Hover, Scroll, PressKey, Select, Check, Focus, Type, SelectText, Upload })
            {
                var properties = new Dictionary<string, object> {
                    ["target"] = new { type = "string", description = "Exact live Browser page from core.find/read in this conversation.", minLength = 1, maxLength = 240 },
                    ["name"] = new { type = "string", description = "Exact observed element or scroll region name; viewport only if delivered by the page observation.", minLength = 1, maxLength = 160 }
                };
                var required = new List<string> { "target" };
                if (id == Drag || id == Hover || id == Scroll) AddCoordinateSchema(properties, id == Drag);
                else if (id != PressKey) required.Add("name");
                if (id == Drag)
                {
                    AddPointerSchema(properties);
                    properties["durationMs"] = new { type = "integer", description = "Target movement duration across all strokes.", minimum = 0, maximum = 5000 };
                    properties["toName"] = new { type = "string", description = "Exact observed destination element; use toPoint for a coordinate drag.", minLength = 1, maxLength = 160 };
                    properties["surface"] = new { type = "string", description = "Exact canvas label from the observation. Required with path or strokes.", minLength = 1, maxLength = 160 };
                    var sample = new { type = "array", description = "One [x, y] pair in delivered image pixels.", minItems = 2, maxItems = 2,
                        items = new { type = "number", minimum = 0, maximum = 4095 } };
                    var stroke = new { type = "array", description = "One continuous path of 2 to 256 points on the named canvas.",
                        minItems = 2, maxItems = 256, items = sample };
                    properties["path"] = stroke;
                    properties["strokes"] = new { type = "array", description = "One to 16 paths, with at most 256 points total. Supply path or strokes.",
                        minItems = 1, maxItems = 16, items = stroke };
                }
                if (id == Hover) properties["durationMs"] = new { type = "integer", description = "Maximum hover duration in this call.", minimum = 0, maximum = 1500 };
                if (id == Scroll) {
                    properties["deltaX"] = new { type = "integer", description = "Horizontal CSS-pixel wheel delta.", minimum = -2000, maximum = 2000 };
                    properties["deltaY"] = new { type = "integer", description = "Vertical CSS-pixel wheel delta.", minimum = -2000, maximum = 2000 }; required.Add("deltaY");
                }
                if (id == PressKey) {
                    properties["name"] = new { type = "string", description = "Exact observed element. Omit to use the in-page focus from the delivered observation.", minLength = 1, maxLength = 160 };
                    properties["key"] = new { type = "string", description = "Allowlisted in-page key/chord. OS, browser chrome and file-dialog shortcuts are forbidden.",
                        @enum = new[] { "Enter", "Escape", "Tab", "Shift+Tab", "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Home", "End", "PageUp", "PageDown", "Backspace", "Delete", "Space", "Control+A", "Control+Z", "Control+Y", "Control+Shift+Z", "Shift+ArrowLeft", "Shift+ArrowRight", "Shift+Home", "Shift+End" } };
                    properties["count"] = new { type = "integer", description = "Bounded repeat count; keys are released in the same call.", minimum = 1, maximum = 5 }; required.Add("key");
                }
                if (id == Select) { properties["value"] = new { type = "string", description = "Exact observed option name to select.", minLength = 1, maxLength = 160 }; required.Add("value"); }
                if (id == Check) { properties["checked"] = new { type = "boolean", description = "Desired observed checkbox/radio state." }; required.Add("checked"); }
                if (id == Type) { properties["value"] = new { type = "string", description = "Unicode text to insert at the caret, replacing only the selection.", minLength = 1, maxLength = 1024 }; required.Add("value"); }
                if (id == SelectText)
                {
                    properties["selectionText"] = new { type = "string", description = "Select a unique literal occurrence in the editor.", minLength = 1, maxLength = 1024 };
                    properties["start"] = new { type = "integer", description = "Zero-based UTF-16 selection start. Supply length with start.", minimum = 0, maximum = 32000 };
                    properties["length"] = new { type = "integer", description = "UTF-16 characters to select. Omit start, length and selectionText to select all.", minimum = 0, maximum = 32000 };
                }
                if (id == Upload)
                {
                    properties["files"] = new { type = "array", description = "Exact attachment or retained Browser download resource targets. Limit eight files and 16 MiB total.",
                        minItems = 1, maxItems = 8, items = new { type = "string", minLength = 1, maxLength = 512 } };
                    required.Add("files");
                }
                var action = id == Focus ? "Focus the element without activating it. " : id == Type ? "Insert text at the caret in an editable control. " :
                    id == SelectText ? "Select text within one editor. " : id == PressKey ? "Send a keyboard chord without a pointer click. " :
                    id == Upload ? "Select explicitly supplied resources in the observed file input. The receipt verifies selection only. " : "";
                var descriptor = new ToolDescriptor(id, action + "Bounded native input on one owned local page. Requires a fresh delivered observation of the target and current control/layout. " +
                    "The result reports completed input with observations or a verified condition. All held input releases before returning.",
                    JsonConvert.SerializeObject(new { type = "object", properties, required, additionalProperties = false }));
                yield return ControllerToolCatalogEntry.CreateTypedProjection(descriptor,
                    InputPolicy(), BindingFor(id), scope: "session", mutatesLocalState: true);
            }
        }

        private static string[] UploadTargets(ToolHandlerContext context)
        {
            var files = context.Arguments["files"];
            return (files as JArray ?? JArray.FromObject(files)).Values<string>().ToArray();
        }

        private ResourceDescriptor WorkspaceUploadAttachment(string target)
        {
            if (!string.IsNullOrEmpty(_session.DocumentAuthorityId) || string.IsNullOrEmpty(_session.WorkspaceId) ||
                !target.StartsWith(ChatMessageAttachmentService.TargetPrefix, StringComparison.Ordinal)) return null;
            var binding = ChatMessageAttachmentService.ResolveWorkspace(_session, target);
            var attachment = binding.Attachment;
            return new ResourceDescriptor { Reference = binding.Reference, Provider = "chat", Title = attachment.FileName,
                MimeType = attachment.ContentType, ByteLength = attachment.ContentByteLength,
                Payload = new PayloadRef(attachment.ContentSha256, attachment.ContentByteLength.Value, attachment.ContentType) };
        }

        private void VerifyUploadSources(ToolHandlerContext context, ResourceRef[] prepared)
        {
            var targets = UploadTargets(context);
            if (targets.Length != prepared.Length) throw Error("The prepared upload selection changed.", "browser_upload_unavailable");
            for (var index = 0; index < prepared.Length; index++)
            {
                var reference = prepared[index];
                var current = WorkspaceUploadAttachment(targets[index])?.Reference ?? _gateway.Resolve(_session, reference.Uri).Resource.Reference;
                if (current.Uri != reference.Uri || current.Revision != reference.Revision)
                    throw Error("An upload resource changed before Browser input.", "browser_upload_unavailable");
            }
        }

        private BrowserUploadFile[] ResolveUploadFiles(ToolHandlerContext context, System.Threading.CancellationToken token)
        {
            if (_gateway == null) throw Error("Browser upload requires the existing resource authority.", "browser_upload_unavailable");
            var files = new List<BrowserUploadFile>();
            var totalBytes = 0L;
            foreach (var name in UploadTargets(context))
            {
                token.ThrowIfCancellationRequested();
                var workspace = WorkspaceUploadAttachment(name);
                var selected = workspace ?? _gateway.ResolveIntentTarget(_session, name).Descriptor;
                if (selected.Provider != "chat" && selected.Provider != "browser" || selected.ByteLength == null ||
                    selected.ByteLength.Value > BrowserCompletedDownload.MaximumBytes - totalBytes)
                    throw Error("Choose bounded attachment or retained Browser download resources.", "browser_upload_unavailable");
                var payload = workspace?.Payload ?? _gateway.Read(_session, new ResourceReadRequest {
                    Reference = selected.Reference, Representation = ResourceRepresentations.Raw }, token).Result.Binary?.Payload;
                if (payload == null || payload.ByteLength != selected.ByteLength)
                    throw Error("The exact upload bytes are unavailable.", "browser_upload_unavailable");
                var bytes = _gateway.BrowserUploadBytes(payload);
                if (bytes == null) throw Error("The exact upload bytes are unavailable.", "browser_upload_unavailable");
                totalBytes += payload.ByteLength;
                files.Add(new BrowserUploadFile { Reference = selected.Reference.Copy(), Name = selected.Title, MediaType = selected.MimeType, Bytes = bytes });
            }
            return files.ToArray();
        }
        private static BrowserActionRequest InputRequest(ToolHandlerContext context, string name, string locator)
        {
            var request = JsonConvert.DeserializeObject<BrowserActionRequest>(JsonConvert.SerializeObject(context.Arguments));
            request.Action = context.Execution.Call.Name.Substring("browser.".Length); request.Name = name; request.Locator = locator;
            if (request.Expect != null) ValidateCondition(request.Expect, request.Point == null);
            if (request.Action == "select_text" && (request.SelectionStart.HasValue != request.SelectionLength.HasValue ||
                request.SelectionText != null && request.SelectionStart.HasValue))
                throw Error("Choose a literal fragment, a UTF-16 range, or the entire editor.", "browser_action_invalid");
            if (request.Modifiers == null || request.Modifiers.Distinct(StringComparer.Ordinal).Count() != request.Modifiers.Length)
                throw Error("Duplicate native modifiers are not allowed.", "browser_action_invalid");
            if (request.Action == "scroll" && request.DeltaX == 0 && request.DeltaY == 0) throw Error("Scroll requires a nonzero delta.", "browser_action_invalid");
            if (request.Path != null || request.Strokes != null || request.Surface != null)
            {
                if (request.Action != "drag" || string.IsNullOrWhiteSpace(request.Surface) ||
                    (request.Path == null) == (request.Strokes == null) || !string.IsNullOrEmpty(name) || request.Point != null ||
                    request.ToPoint != null || request.ToName != null || request.Count != 1)
                    throw Error("Supply a canvas surface and exactly one path or set of strokes.", "browser_action_invalid");
                request.Strokes = request.Strokes ?? new[] { request.Path };
                request.Path = null;
                if (request.Strokes.Sum(stroke => stroke.Length) > 256)
                    throw Error("Canvas input is limited to 256 points across all strokes.", "browser_action_invalid");
                return request;
            }
            if (!PageCommand(context.Execution.Call.Name) && request.Action != "navigate" && request.Action != "press_key" && (string.IsNullOrEmpty(name) == (request.Point == null)) ||
                request.Point != null && request.Action != "click" && request.Action != "drag" && request.Action != "hover" && request.Action != "scroll" ||
                request.Action == "drag" && (request.Point == null ? string.IsNullOrEmpty(request.ToName) || request.ToPoint != null : request.ToPoint == null || request.ToName != null))
                throw Error("Supply one semantic name or one viewport point, with a destination of the same kind for drag.", "browser_action_invalid");
            return request;
        }
    }
}
