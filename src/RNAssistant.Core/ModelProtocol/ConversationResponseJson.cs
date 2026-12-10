using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.ModelProtocol
{
    internal static class ConversationResponseJson
    {
        internal static JObject ReadObject(string raw)
        {
            ProtocolJsonSyntax.Validate(raw);
            using (var reader = new JsonTextReader(new StringReader(raw))
            {
                DateParseHandling = DateParseHandling.None,
                MaxDepth = 64
            })
            {
                var value = JObject.Load(reader, new JsonLoadSettings
                {
                    DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                });
                if (reader.Read()) throw new JsonReaderException("More than one JSON value.");
                if (value.Descendants().OfType<JValue>().Any(item => item.Type == JTokenType.Float &&
                    item.Value is double && (double.IsNaN((double)item.Value) || double.IsInfinity((double)item.Value))))
                    throw new JsonReaderException("Non-finite numbers are not supported.");
                return value;
            }
        }

        internal static ConversationResponseParseResult Read(string content, bool schemaTransport = false, bool reflectionEnabled = true)
        {
            var raw = (content ?? string.Empty).Trim(' ', '\t', '\r', '\n');
            if (!raw.StartsWith("{", StringComparison.Ordinal) || !raw.EndsWith("}", StringComparison.Ordinal))
                return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidJson, "Conversation response must be one JSON object without markdown or surrounding prose.");

            JObject root;
            try
            {
                root = ReadObject(raw);
            }
            catch (JsonException ex)
            {
                return ConversationResponseParseResult.Fail(ConversationResponseError.InvalidJson, "Conversation response is invalid JSON: " + ex.Message);
            }

            if (schemaTransport)
            {
                if (root.Properties().Count() != 1 || !(root["response"] is JObject))
                    return Fail(ConversationResponseError.InvalidJson,
                        "json_schema transport requires exactly one root field response containing the v8 object.");
                root = (JObject)root["response"];
            }
            var action = root["action"] != null && root["action"].Type == JTokenType.String ? (string)root["action"] : null;
            if (!reflectionEnabled && action == ConversationResponse.ReflectionAction)
                return Fail(ConversationResponseError.ReflectionDisabled,
                    "Reflection is disabled for this run. Only execute and finish are available.");
            string specialized;
            switch (action)
            {
                case ConversationResponse.ExecuteAction: specialized = "tool_calls"; break;
                case ConversationResponse.ReflectionAction: specialized = "decision"; break;
                case ConversationResponse.FinishAction: specialized = "results"; break;
                default: return Fail(ConversationResponseError.InvalidAction, reflectionEnabled
                    ? "action must be execute, reflection or finish." : "action must be execute or finish.");
            }
            var unsupported = root.Properties().FirstOrDefault(property =>
                property.Name != "action" && property.Name != "reason" && property.Name != "message" && property.Name != specialized &&
                !(action == ConversationResponse.ExecuteAction && (property.Name == "after_change" || property.Name == "before_change")) &&
                !(action == ConversationResponse.FinishAction && property.Name == "outcome"));
            if (unsupported != null)
                return Fail(ConversationResponseError.WrongActionFields, "action=" + action + " forbids root field " + unsupported.Name + ".");
            if (!Nonblank(root["reason"]))
                return Fail(ConversationResponseError.MissingReason, "A nonblank string reason is required.");
            if (action != ConversationResponse.FinishAction && root["message"]?.Type == JTokenType.Null)
                root.Remove("message"); // Optional narration: null and omission carry no content.
            if (root["message"] != null && root["message"].Type != JTokenType.String ||
                action == ConversationResponse.FinishAction && root["message"] == null)
                return Fail(ConversationResponseError.MissingMessage, action == ConversationResponse.FinishAction
                    ? "finish requires a nonblank string message containing the answer."
                    : "message is optional; omit it when no update is needed, or provide a string.");
            var reason = (string)root["reason"];
            var message = (string)root["message"];
            if (action == ConversationResponse.ExecuteAction) return ReadExecute(root, reason, message,
                schemaTransport ? "response.tool_calls" : "tool_calls");
            if (action == ConversationResponse.FinishAction) return ReadFinish(root, reason, message);
            if (!Nonblank(root["decision"]))
                return Fail(ConversationResponseError.MissingDecision, "reflection requires a nonblank string decision.");
            return ConversationResponseParseResult.Ok(new ConversationResponse(action, reason, message, decision: (string)root["decision"]));
        }

        private static ConversationResponseParseResult ReadExecute(JObject root, string reason, string message, string callsPath)
        {
            var calls = ReadArray(root["tool_calls"], JTokenType.Object);
            if (calls == null || calls.Count == 0)
                return Fail(ConversationResponseError.EmptyExecuteCalls,
                    "execute requires a nonempty tool_calls array inside the decision JSON. action/reason/message alone is invalid.");
            if (calls.Count > ConversationResponseSchemaBuilder.MaximumToolCalls)
                return Fail(ConversationResponseError.TooManyCalls, "tool_calls exceeds the maximum of " + ConversationResponseSchemaBuilder.MaximumToolCalls + ".");
            var parsedCalls = new List<ConversationToolCall>();
            for (var index = 0; index < calls.Count; index++)
            {
                var token = calls[index];
                var path = callsPath + "[" + index + "]";
                var call = token as JObject;
                if (call == null)
                    return Fail(ConversationResponseError.InvalidToolCall, path + " must be an object with name and arguments; received " + TokenKind(token) + "." +
                        (token.Type == JTokenType.String ? " Do not JSON-encode a call as a string inside the decision JSON." : string.Empty));
                var unsupported = call.Properties().Where(property => property.Name != "name" && property.Name != "arguments")
                    .Select(property => property.Name).ToArray();
                if (unsupported.Length > 0)
                    return Fail(ConversationResponseError.InvalidToolCall, path + " has unsupported fields " + DescribeFieldNames(unsupported) +
                        ". Each new call contains only name and arguments (an object). IDs and native function wrappers belong to history/transport, not new content calls.");
                if (!Nonblank(call["name"]))
                    return Fail(ConversationResponseError.InvalidToolCall, path + ".name must be a nonblank string; received " + TokenKind(call["name"]) + ".");
                var arguments = call["arguments"] as JObject;
                if (arguments == null)
                    return Fail(ConversationResponseError.InvalidToolCall, path + ".arguments must be an object; received " + TokenKind(call["arguments"]) + "." +
                        (call["arguments"]?.Type == JTokenType.String ? " Put the object directly inside the decision JSON; only native function.arguments uses a JSON-encoded string." : string.Empty));
                var duplicate = arguments.Properties().GroupBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(group => group.Count() > 1);
                if (duplicate != null)
                    return Fail(ConversationResponseError.InvalidToolCall, path + ".arguments contains duplicate names differing only by case: " +
                        DescribeFieldNames(duplicate.Select(property => property.Name)) + ".");
                parsedCalls.Add(new ConversationToolCall { Name = (string)call["name"], Arguments = arguments });
            }
            string beforeChange = null;
            var afterChange = ChangedFileCheck.None;
            var error = ReadFileChecks(root, ref beforeChange, ref afterChange);
            if (error != null) return Fail(ConversationResponseError.WrongActionFields, error);
            return ConversationResponseParseResult.Ok(new ConversationResponse(ConversationResponse.ExecuteAction, reason, message,
                calls: parsedCalls, afterChange: afterChange, beforeChange: beforeChange));
        }

        internal static string ReadFileChecks(JObject fields, ref string beforeChange, ref ChangedFileCheck afterChange)
        {
            if (fields.TryGetValue("before_change", out var page))
            {
                var path = page.Type == JTokenType.String ? (string)page : null;
                if (!ConversationResponse.IsPagePath(path) || beforeChange != null && beforeChange != path)
                    return "Declare one before_change beside tool_calls with the exact relative HTML entry path for a requested original browser check.";
                beforeChange = path;
            }
            if (fields.TryGetValue("after_change", out var check))
            {
                ChangedFileCheck required;
                switch (check.Type == JTokenType.String ? (string)check : null)
                {
                    case "read": required = ChangedFileCheck.Read; break;
                    case "read_then_verify": required = ChangedFileCheck.ReadThenVerify; break;
                    default: return "Use after_change=read or read_then_verify only for a required separate file read. Otherwise omit it.";
                }
                if (afterChange != ChangedFileCheck.None && afterChange != required)
                    return "Conflicting after_change declarations. Supply one value beside tool_calls.";
                afterChange = required;
            }
            return null;
        }

        private static string TokenKind(JToken token)
        { return token == null ? "missing" : token.Type.ToString().ToLowerInvariant(); }

        // Diagnostics/repair identify the offending shape without copying argument
        // values or allowing arbitrary model property names to flood the UI/prompt.
        private static string DescribeFieldNames(IEnumerable<string> names)
        {
            var bounded = names.Take(4).ToArray();
            return string.Join(", ", bounded.Take(3).Select(name => JsonConvert.ToString(
                name.Length > 32 ? name.Substring(0, 32) + "…" : name))) + (bounded.Length > 3 ? ", …" : string.Empty);
        }

        private static ConversationResponseParseResult ReadFinish(JObject root, string reason, string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return Fail(ConversationResponseError.EmptyFinishMessage, "finish requires a nonblank message with the answer, concise explanation and any remaining limitations; questions go through the question tool.");
            ConversationOutcome outcome;
            if (root["outcome"] == null || root["outcome"].Type != JTokenType.String ||
                !ConversationFinishContract.TryRead((string)root["outcome"], out outcome))
                return Fail(ConversationResponseError.InvalidOutcome, "finish requires outcome: completed, partial or unable_to_complete. This is a model claim, not runtime proof.");
            var results = ReadArray(root["results"], JTokenType.Object);
            if (results == null)
                return Fail(ConversationResponseError.MissingFinishResults, "finish requires a results array, even for a direct answer without tools.");
            var claims = new List<ConversationResultClaim>();
            foreach (var token in results)
            {
                var claim = token as JObject;
                if (claim == null || claim.Properties().Any(property => property.Name != "criterion" && property.Name != "evidence" && property.Name != "assessment"))
                    return Fail(ConversationResponseError.InvalidFinishResults, "Each result contains only criterion, evidence and assessment.");
                var evidence = ReadArray(claim["evidence"], JTokenType.String);
                if (!Nonblank(claim["criterion"]) || evidence == null || evidence.Any(item => !Nonblank(item)))
                    return Fail(ConversationResponseError.InvalidFinishResults, "Each result requires a nonblank criterion and evidence array of nonblank strings.");
                if (evidence.Values<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count() != evidence.Count)
                    return Fail(ConversationResponseError.DuplicateEvidence, "Evidence references must be unique within each claim.");
                ConversationAssessment assessment;
                if (claim["assessment"] == null || claim["assessment"].Type != JTokenType.String ||
                    !ConversationResultClaim.TryReadAssessment((string)claim["assessment"], out assessment))
                    return Fail(ConversationResponseError.InvalidAssessment, "assessment must be satisfied, partially_satisfied, unverified or not_satisfied.");
                claims.Add(new ConversationResultClaim((string)claim["criterion"], evidence.Values<string>(), assessment));
            }
            var contradiction = ConversationFinishContract.Contradiction(outcome, claims.Select(claim => claim.Assessment));
            if (contradiction != null) return Fail(ConversationResponseError.ContradictoryOutcome, contradiction);
            // Referential/run/terminal checks belong to kernel admission, before acceptance.
            return ConversationResponseParseResult.Ok(new ConversationResponse(ConversationResponse.FinishAction, reason, message, results: claims, outcome: outcome));
        }

        private static bool Nonblank(JToken token)
        {
            return token != null && token.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)token);
        }

        // Repair only an unambiguous missing array wrapper. All item, authority,
        // count and cross-field checks still run; null/missing is never an empty list.
        private static JArray ReadArray(JToken token, JTokenType itemType)
        {
            return token as JArray ?? (token?.Type == itemType ? new JArray(token) : null);
        }

        private static ConversationResponseParseResult Fail(ConversationResponseError kind, string message)
        {
            return ConversationResponseParseResult.Fail(kind, message);
        }

        // Json.NET also accepts JavaScript syntax. Reject those extensions before its
        // structural/depth/duplicate checks, without changing strings or argument bytes.

    }
}
