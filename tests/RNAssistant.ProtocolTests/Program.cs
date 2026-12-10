using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Tools;

internal static class Program
{
    private static readonly ToolCatalogEntry[] Tools = CreateTools();
    private static readonly ModelProtocolCallContext Context = new ModelProtocolCallContext(new[] { "probe.read", "probe.write", "probe.load" });
    private static readonly List<JObject> Cases = new List<JObject>();
    private static int _assertions;

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && (args[0] == "--validate" || args[0] == "--validate-schema"))
            {
                var parsed = ModelProtocolWire.Parse(File.ReadAllText(args[1]), Tools, Tools, Context, args[0] == "--validate-schema");
                Console.WriteLine(parsed.Success ? ModelProtocolWire.Write(parsed.Response) : parsed.ErrorCode + ": " + parsed.Error);
                return parsed.Success ? 0 : 1;
            }
            Check(args.Length == 0 || args.Length == 2 && args[0] == "--export", "usage: [--export directory | --validate response.json]");
            Forms();
            FinishOutcomes();
            Calls();
            JsonSyntax();
            WriterAndStream();
            Repair();
            if (args.Length == 2)
            {
                Directory.CreateDirectory(args[1]);
                File.WriteAllText(Path.Combine(args[1], "schema.json"), ConversationResponseSchemaBuilder.Build(Tools, Context));
                File.WriteAllText(Path.Combine(args[1], "schema-no-tools.json"), ConversationResponseSchemaBuilder.Build(new ToolCatalogEntry[0], Context));
                File.WriteAllText(Path.Combine(args[1], "cases.json"), new JArray(Cases).ToString(Formatting.Indented));
                File.WriteAllText(Path.Combine(args[1], "schema-guidance.txt"), ModelProtocolWire.SchemaGuidance + " " + ModelProtocolWire.MessageGuidance);
                File.WriteAllText(Path.Combine(args[1], "guidance.txt"), ModelProtocolWire.JsonObjectGuidance + " " + ModelProtocolWire.MessageGuidance);
            }
            Console.WriteLine("PASS protocol v8: " + Cases.Count + " response cases; " + _assertions + " assertions (codec, authority, immutable snapshots, streaming, repair content).");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("FAIL " + ex); return 1; }
    }

    private static void Forms()
    {
        foreach (var action in new[] { "execute", "reflection", "finish" })
        {
            var valid = Envelope(action);
            Case(action, valid);
            Case(action + " empty message", Change(valid, "message", ""), action == "finish" ? "empty_finish_message" : null);
            foreach (var name in new[] { "action", "reason", "message" })
            {
                var code = name == "action" ? "invalid_action" : "missing_" + name;
                var optional = name == "message" && action != "finish";
                Case(action + " missing " + name, Remove(valid, name), optional ? null : code);
                Case(action + " null " + name, Change(valid, name, JValue.CreateNull()), optional ? null : code, schemaValid: false);
                Case(action + " wrong type " + name, Change(valid, name, new JObject()), code);
            }
            foreach (var field in new[] { "tool_calls", "decision", "results", "outcome", "id", "final", "status", "criterion_ref" })
                if (valid[field] == null) Case(action + " extra " + field, Change(valid, field, JValue.CreateNull()), "wrong_action_fields");
            foreach (var blank in new[] { "", " \t\n", "\u0085\u00a0\u1680\u2000\u2028\u202f\u205f\u3000" })
                Case(action + " blank reason " + blank.Length, Change(valid, "reason", blank), "missing_reason");
            // U+FEFF is not Char.IsWhiteSpace; independent schema must agree.
            Case(action + " FEFF reason", Change(valid, "reason", "\ufeff"));
            var reordered = new JObject(valid.Properties().Reverse().Select(property => new JProperty(property.Name, property.Value.DeepClone())));
            Case(action + " reordered", reordered);
        }
        foreach (var old in new[] { "tool", "done", "blocked", "needs_input", "Execute", "", "finish " })
            Case("invalid action " + old, Change(Envelope("finish"), "action", old), "invalid_action");
        Case("v7 envelope", new JObject { ["message"] = "later", ["action"] = "done", ["tool_calls"] = new JArray() }, "invalid_action");
        foreach (var value in new JToken[] { JValue.CreateNull(), new JArray(), new JValue(0), new JValue(" \n") })
            Case("bad decision " + value.Type, Change(Envelope("reflection"), "decision", value), "missing_decision");
        Case("missing decision", Remove(Envelope("reflection"), "decision"), "missing_decision");
        Case("missing results", Remove(Envelope("finish"), "results"), "missing_finish_results");
        foreach (var value in new JToken[] { JValue.CreateNull(), new JValue("[]") })
            Case("bad results " + value.Type, Change(Envelope("finish"), "results", value), "missing_finish_results");
        Case("empty singleton result", Change(Envelope("finish"), "results", new JObject()), "invalid_finish_results");
        Case("singleton result normalized", Change(Finish(Claim("satisfied")), "results", Claim("satisfied")), schemaValid: false);
        foreach (var assessment in new[] { "satisfied", "partially_satisfied", "unverified", "not_satisfied" })
        {
            Case("claim " + assessment, Finish(Claim(assessment)));
            Case("claim without refs " + assessment, Finish(Change(Claim(assessment), "evidence", new JArray())));
        }
        Case("one terminal supports distinct claims", Finish(Claim("satisfied"), Change(Claim("unverified"), "criterion", "Another claim")));
        // Local shape validation deliberately cannot resolve whether this terminal exists.
        Case("unknown evidence is kernel concern", Finish(Change(Claim("unverified"), "evidence", new JArray("foreign-call"))));
        foreach (var field in new[] { "criterion", "evidence", "assessment" })
        {
            var code = field == "assessment" ? "invalid_assessment" : "invalid_finish_results";
            Case("claim missing " + field, Finish(Remove(Claim("satisfied"), field)), code);
            Case("claim null " + field, Finish(Change(Claim("satisfied"), field, JValue.CreateNull())), code);
        }
        foreach (var bad in new JToken[] { JValue.CreateNull(), new JArray(), new JValue("C1") })
            Case("bad claim " + bad.Type, Finish(bad), "invalid_finish_results");
        Case("legacy summary forbidden", Finish(Change(Claim("satisfied"), "summary", "Old result")), "invalid_finish_results");
        Case("empty criterion", Finish(Change(Claim("satisfied"), "criterion", " \t")), "invalid_finish_results");
        Case("singleton evidence normalized", Finish(Change(Claim("satisfied"), "evidence", "call-1")), schemaValid: false);
        foreach (var bad in new JToken[] { new JArray(" "), new JArray(1), new JArray(JValue.CreateNull()) })
            Case("bad evidence " + bad.ToString(Formatting.None), Finish(Change(Claim("satisfied"), "evidence", bad)), "invalid_finish_results");
        Case("duplicate evidence case", Finish(Change(Claim("satisfied"), "evidence", new JArray("E1", "e1"))), "duplicate_evidence", schemaValid: true);
        Case("duplicate evidence", Finish(Change(Claim("satisfied"), "evidence", new JArray("call-1", "call-1"))), "duplicate_evidence", schemaValid: true);
        foreach (var bad in new JToken[] { new JValue("ok"), new JValue("Satisfied"), new JValue(0) })
            Case("bad assessment " + bad, Finish(Change(Claim("satisfied"), "assessment", bad)), "invalid_assessment");
        Case("claim basis field is not part of the wire", Finish(Change(Claim("satisfied"), "basis", "result")), "invalid_finish_results");
    }

    private static void FinishOutcomes()
    {
        foreach (var value in new JToken[] { JValue.CreateNull(), new JValue("unknown"), new JValue("Completed"), new JValue(1) })
            Case("bad outcome " + value, Change(Envelope("finish"), "outcome", value), "invalid_outcome");
        Case("missing outcome", Remove(Envelope("finish"), "outcome"), "invalid_outcome");
        foreach (var blank in new[] { "", " \r\n\t", "\u0085\u00a0\u1680\u2000\u2028\u202f\u205f\u3000" })
            Case("blank finish " + blank.Length, Change(Envelope("finish"), "message", blank), "empty_finish_message");
        Case("direct unable", Change(Envelope("finish"), "outcome", "unable_to_complete"));
        Case("partial empty", Change(Envelope("finish"), "outcome", "partial"), "contradictory_outcome", schemaValid: true);
        foreach (var assessment in new[] { "satisfied", "partially_satisfied", "unverified", "not_satisfied" })
        foreach (var outcome in new[] { "completed", "partial", "unable_to_complete" })
        {
            var valid = outcome == "completed" ? assessment == "satisfied" : outcome == "partial"
                ? assessment == "partially_satisfied" : assessment == "unverified" || assessment == "not_satisfied";
            Case("outcome " + outcome + " with " + assessment, Change(Finish(Claim(assessment)), "outcome", outcome),
                valid ? null : "contradictory_outcome", schemaValid: true);
        }
        Case("mixed partial", Change(Finish(Claim("satisfied"), Claim("not_satisfied")), "outcome", "partial"));
        var mixed = Change(Finish(Claim("satisfied"), Claim("not_satisfied")), "outcome", "completed");
        Case("mixed completed", mixed, "contradictory_outcome", schemaValid: true);
        var conflict = Parse(mixed.ToString()).Error;
        Check(conflict.Contains("results[1].assessment=not_satisfied") && conflict.Contains("outcome=partial"),
            "repair identifies the conflicting assessment and consistent outcome");
        foreach (var schemaTransport in new[] { false, true })
        {
            var wire = Change(Envelope("finish"), "message", "").ToString(Formatting.None);
            if (schemaTransport) wire = "{\"response\":" + wire + "}";
            Check(ModelProtocolWire.Parse(wire, Tools, Tools, Context, schemaTransport).ErrorCode == "empty_finish_message",
                "both transports reject silent finish");
        }
        Throws(() => ModelProtocolWire.WriteAcceptedDecision("finish", "Reason", "", results: new ConversationResultClaim[0], outcome: ConversationOutcome.Completed),
            "writer rejects silent finish");
        Throws(() => ModelProtocolWire.WriteAcceptedDecision("finish", "Reason", "Answer.", results: new ConversationResultClaim[0]),
            "writer cannot infer missing outcome");
        Check(ModelProtocolWire.SchemaGuidance.Contains(ModelProtocolWire.FinishGuidance) &&
            ModelProtocolWire.JsonObjectGuidance.Contains(ModelProtocolWire.FinishGuidance), "both modes receive assertion/question policy");
    }

    private static void Calls()
    {
        var execute = Envelope("execute");
        Case("missing calls", Remove(execute, "tool_calls"), "empty_execute_calls");
        foreach (var value in new JToken[] { new JArray(), JValue.CreateNull(), new JValue("[]") })
            Case("empty calls " + value.Type, Change(execute, "tool_calls", value), "empty_execute_calls");
        Case("empty singleton call", Change(execute, "tool_calls", new JObject()), "invalid_tool_call");
        Case("singleton call normalized", Change(execute, "tool_calls", Call("probe.read")), schemaValid: false);
        foreach (var count in new[] { 2, 32, 33 })
            Case(count + " reads", Change(execute, "tool_calls", new JArray(Enumerable.Range(0, count).Select(i => Call("probe.read")))), count > 32 ? "too_many_calls" : null);
        Case("single mutation", Change(execute, "tool_calls", new JArray(Call("probe.write"))));
        Case("mutation batch", Change(execute, "tool_calls", new JArray(Call("probe.write"), Call("probe.write"))));
        Case("mixed batch", Change(execute, "tool_calls", new JArray(Call("probe.read"), Call("probe.write"))));
        Case("selection batch", Change(execute, "tool_calls", new JArray(Call("probe.load"), Call("probe.load"), Call("probe.read"))));
        Case("opaque batch rejected", Change(execute, "tool_calls", new JArray(Call("probe.read"), Call("probe.external"))), "invalid_batch");
        foreach (var field in new[] { "id", "tool_call_id", "status" })
            Case("call extra " + field, Change(execute, "tool_calls", new JArray(Change(Call("probe.read"), field, "model-id"))), "invalid_tool_call");
        foreach (var field in new[] { "name", "arguments" })
        {
            Case("call missing " + field, Change(execute, "tool_calls", new JArray(Remove(Call("probe.read"), field))), "invalid_tool_call");
            Case("call null " + field, Change(execute, "tool_calls", new JArray(Change(Call("probe.read"), field, JValue.CreateNull()))), "invalid_tool_call");
        }
        Case("call array arguments", Change(execute, "tool_calls", new JArray(Change(Call("probe.read"), "arguments", new JArray()))), "invalid_tool_call");
        Case("unknown tool", Change(execute, "tool_calls", new JArray(Call("probe.unknown"))), "unknown_tool");
        Case("schema not loaded", Change(execute, "tool_calls", new JArray(Call("probe.unloaded"))), "schema_not_loaded");
        var wrappedArguments = new JObject { ["arguments"] = new JObject { ["kind"] = "sheets" } };
        var unwrapped = Case("single redundant argument envelope", Change(execute, "tool_calls",
            new JArray(Change(Call("probe.read"), "arguments", wrappedArguments))), schemaValid: false);
        Check(JToken.DeepEquals(unwrapped.ToolCalls.Single().Arguments, wrappedArguments["arguments"]), "only schema arguments survive");
        var declared = JObject.Parse(@"{'type':'object','additionalProperties':false,'required':['arguments'],
            'properties':{'arguments':{'type':'object'}}}");
        Check(ReferenceEquals(wrappedArguments, ToolSchemaSupport.UnwrapModelArguments("probe.read", wrappedArguments, declared)),
            "a declared arguments field belongs to the tool");
        var named = Change(wrappedArguments, "name", "probe.read");
        var namedCall = Change(execute, "tool_calls", new JArray(Change(Call("probe.read"), "arguments", named)));
        var normalized = Case("exact repeated call", namedCall, schemaValid: false);
        Check(JToken.DeepEquals(normalized.ToolCalls.Single().Arguments, named["arguments"]), "content echo becomes ordinary arguments");
        Check(!ModelProtocolWire.Parse(new JObject { ["response"] = namedCall }.ToString(), Tools, Tools, Context, true).Success,
            "strict transport rejects the extra call envelope");
        var branch = JObject.Parse(Tools.First(tool => tool.Id == "probe.read").ArgumentSchemaJson);
        var alternatives = new JObject { ["anyOf"] = new JArray(branch, branch.DeepClone()) };
        Check(JToken.DeepEquals(named["arguments"], ToolSchemaSupport.UnwrapModelArguments("probe.read", named, alternatives)),
            "overlapping alternatives with identical effective arguments are unambiguous");
        alternatives["anyOf"][1]["properties"]["limit"] = JObject.Parse("{type:'integer',default:2}");
        Check(ReferenceEquals(named, ToolSchemaSupport.UnwrapModelArguments("probe.read", named, alternatives)),
            "different branch defaults prevent unwrapping");
        alternatives["anyOf"][0]["properties"]["limit"] = JObject.Parse("{type:'integer',default:2}");
        var literal = ToolSchemaSupport.UnwrapModelArguments("probe.read", named, alternatives);
        Check(literal.Count == 1 && (string)literal["kind"] == "sheets", "matching defaults stay out of accepted arguments");
        alternatives["anyOf"][1]["properties"]["name"] = JObject.Parse("{type:'string'}");
        Check(ReferenceEquals(named, ToolSchemaSupport.UnwrapModelArguments("probe.read", named, alternatives)),
            "a declared name in any branch can be business data");
        foreach (var args in new[] { new JObject(), new JObject { ["kind"] = "wrong" }, new JObject { ["kind"] = "sheets", ["extra"] = 1 },
            new JObject { ["arguments"] = wrappedArguments }, Change(wrappedArguments, "extra", 1) })
            Case("bad dynamic args " + args, Change(execute, "tool_calls", new JArray(Change(Call("probe.read"), "arguments", args))), "invalid_arguments");
        var optional = Change(Call("probe.optional"), "arguments", new JObject { ["kind"] = "sheets", ["limit"] = JValue.CreateNull() });
        var response = Case("nullable optional transport", Change(execute, "tool_calls", new JArray(optional)));
        Check(response.ToolCalls[0].Arguments.Property("limit") == null, "optional null is removed before runtime");
        // Existing strict transport requires nullable optionals; json_object may omit them.
        Case("omitted optional logical form", Change(execute, "tool_calls", new JArray(Call("probe.optional"))), schemaValid: false);
        Check(!Parse(execute.ToString(Formatting.None), null).Success, "missing local authority fails closed");
        var strictContext = new ModelProtocolCallContext(new string[0]);
        Check(!Parse(Change(execute, "tool_calls", new JArray(Call("probe.read"), Call("probe.read"))).ToString(Formatting.None), strictContext).Success, "read name does not grant batching");
        var bad = new ToolCatalogEntry { Id = "probe.broken", ArgumentSchemaJson = "{}" };
        var parsed = ModelProtocolWire.Parse(Change(execute, "tool_calls", new JArray(Call(bad.Id))).ToString(Formatting.None), new[] { bad }, new[] { bad }, Context);
        Check(parsed.ErrorCode == "invalid_tool_schema", "invalid captured schema rejected");
        var empty = ModelProtocolWire.Parse(execute.ToString(Formatting.None), new ToolCatalogEntry[0], new ToolCatalogEntry[0], Context);
        Check(empty.ErrorCode == "unknown_tool", "execute unavailable with empty catalog");
    }

    private static void JsonSyntax()
    {
        var json = Envelope("finish").ToString(Formatting.None);
        foreach (var raw in new[] { "```json\n" + json + "\n```", json + json, json + " trailing", json.Insert(1, "// comment\n"), json.Insert(json.Length - 1, ","), json.Replace("\"action\"", "'action'"), json.Replace("\"action\"", "action"), json.Replace("\"reason\":\"Reason\"", "\"reason\":NaN"), json.Replace("\"reason\":\"Reason\"", "\"reason\":undefined"), json.Insert(1, "\"reason\":\"duplicate\","), json.Replace("Reason", "bad\\x41"), json.Replace("Reason", "line\nbreak") })
            Case("strict json " + Cases.Count, raw, "invalid_json", syntaxOnly: true);
        var duplicateArg = Envelope("execute").ToString(Formatting.None).Replace("\"kind\":\"sheets\"", "\"kind\":\"sheets\",\"kind\":\"sheets\"");
        Case("duplicate argument", duplicateArg, "invalid_json", syntaxOnly: true);
        var nested = new string('[', 70) + "0" + new string(']', 70);
        Case("depth limit", json.Replace("\"results\":[]", "\"results\":" + nested), "invalid_json", syntaxOnly: true);
    }

    private static void WriterAndStream()
    {
        Check(ConversationResponse.ProtocolVersion == 8, "integer protocol version");
        foreach (var value in new[] { Envelope("execute"), Envelope("reflection"), Finish(Claim("unverified")) })
        {
            value["message"] = "Готово\n\\path \"{}\" 😀";
            var response = Parse(value.ToString(Formatting.None)).Response;
            var wire = ModelProtocolWire.Write(response);
            var root = JObject.Parse(wire);
            Check(root.Properties().First().Name == "action" && root.Properties().Skip(1).First().Name == "reason" && root.Properties().Last().Name == "message", "canonical field order " + response.Action);
            Check(ModelProtocolWire.Write(Parse(wire).Response) == wire, "round trip " + response.Action);
            Stream(wire, response.Message);
            value["message"] = "";
            Stream(value.ToString(Formatting.None), "");
        }
        Stream("{\"action\":\"reflection\",\"reason\":\"message hidden\",\"decision\":\"hidden\",\"message\":\"\\uD83D\\uDE00\"}", "😀");
        Stream("{\"action\":\"execute\",\"reason\":\"hidden\",\"tool_calls\":[{\"name\":\"probe.read\",\"arguments\":{\"message\":\"hidden { }\"}}],\"message\":\"visible\"}", "visible");
        var draft = Call("probe.read");
        var call = new ConversationToolCall { Name = (string)draft["name"], Arguments = (JObject)draft["arguments"] };
        var snapshot = new ConversationResponse("execute", "Reason", "", calls: new[] { call });
        var before = snapshot.ToJson();
        call.Arguments["kind"] = "changed";
        snapshot.ToolCalls[0].Arguments["kind"] = "changed-again";
        snapshot.ToolCalls[0].Name = "changed";
        Check(snapshot.ToJson() == before, "accepted call snapshot is immutable");
        Throws(() => new ConversationResponse("finish", "Reason", "", results: null), "writer cannot omit results");
        Throws(() => new ConversationResponse("execute", "Reason", "", calls: new ConversationToolCall[0]), "writer cannot emit empty execute");
        Throws(() => new ConversationResponse("reflection", "Reason", "", decision: " "), "writer cannot omit decision");
        Throws(() => new ConversationResponse("reflection", "Reason", "", decision: "read", calls: new ConversationToolCall[0]), "writer cannot leak empty calls to reflection");
        Throws(() => new ConversationResultClaim("ok", new[] { "call-1", "call-1" }, ConversationAssessment.Satisfied), "claim cannot duplicate evidence");
    }

    private static void Stream(string raw, string expected)
    {
        for (var split = 0; split <= raw.Length; split++)
        {
            var reader = new ConversationMessageStreamExtractor();
            var output = reader.Add(raw.Substring(0, split)) + reader.Add(raw.Substring(split)) + reader.Complete();
            Check(output == expected && reader.MessageCompleted, "stream at split " + split);
        }
        var incremental = new ConversationMessageStreamExtractor();
        var beforeMessage = raw.LastIndexOf("\"message\":", StringComparison.Ordinal);
        var all = "";
        for (var i = 0; i < raw.Length; i++)
        {
            var part = incremental.Add(raw[i].ToString());
            if (i < beforeMessage) Check(part == "", "reason/decision/calls do not stream");
            all += part;
        }
        Check(all + incremental.Complete() == expected, "character streaming");
    }

    private static void Repair()
    {
        foreach (ConversationResponseError kind in Enum.GetValues(typeof(ConversationResponseError)))
        {
            if (kind == ConversationResponseError.None) continue;
            var rejected = new string('x', ModelProtocolWire.MaximumFormatRepairResponseBytes + 1);
            var content = ModelProtocolWire.FormatRepairContent(kind,
                new string('"', ModelProtocolWire.MaximumFormatRepairErrorBytes), 2, 3,
                rejected, "json_schema", true);
            var root = JObject.Parse(content);
            Check((string)root["type"] == "format_repair" && !(bool)root["dispatched"], "repair is unexecuted diagnostic data");
            Check((string)root["code"] == ConversationResponseParseResult.Code(kind), "repair exact code " + kind);
            Check((bool)root["error_truncated"] && Encoding.UTF8.GetByteCount(JsonConvert.ToString((string)root["error"]))
                <= ModelProtocolWire.MaximumFormatRepairErrorBytes, "repair error bounds include JSON escaping");
            var quote = (JObject)root["rejected_response"];
            Check((string)quote["response_format"] == "json_schema" && (bool)quote["native_tool_calls_observed"],
                "repair preserves rejected transport metadata");
            Check((bool)quote["content_truncated"] && rejected.StartsWith((string)quote["content"], StringComparison.Ordinal) &&
                Encoding.UTF8.GetByteCount(JsonConvert.ToString((string)quote["content"])) <= ModelProtocolWire.MaximumFormatRepairResponseBytes,
                "repair marks a bounded rejected prefix");
            Check((int)root["attempt"] == 2 && (int)root["max_attempts"] == 3, "repair preserves budget information");
            var instruction = (string)root["instruction"];
            if (kind == ConversationResponseError.ContradictoryOutcome)
                Check(instruction.Contains("Match outcome to the actual remaining work") &&
                    instruction.Contains("all requirements are satisfied"), "outcome repair explains the completion condition");
            else
                Check(instruction.Contains(ModelProtocolWire.RepairResponseGuidance(false, true)), "repair uses canonical guidance");
            Check(!content.Contains("conversation-response-v7") && !content.Contains("action=done"), "no old wire instructions");
        }
    }

    private static ConversationResponse Case(string name, JObject value, string code = null, bool? schemaValid = null)
    { return Case(name, value.ToString(Formatting.None), code, false, schemaValid); }

    private static ConversationResponse Case(string name, string raw, string code = null, bool syntaxOnly = false, bool? schemaValid = null)
    {
        var parsed = Parse(raw);
        Check(parsed.ErrorCode == code && parsed.Success == (code == null), name + ": expected " + (code ?? "accepted") + ", got " + parsed.ErrorCode + " " + parsed.Error);
        Cases.Add(new JObject { ["name"] = name, ["raw"] = raw, ["parser_valid"] = code == null, ["schema_valid"] = schemaValid ?? code == null, ["syntax_only"] = syntaxOnly, ["error_code"] = code });
        return parsed.Response;
    }

    private static ConversationResponseParseResult Parse(string raw)
    { return Parse(raw, Context); }
    private static ConversationResponseParseResult Parse(string raw, ModelProtocolCallContext context)
    { return ModelProtocolWire.Parse(raw, Tools, Tools.Concat(new[] { new ToolCatalogEntry { Id = "probe.unloaded", Exposure = ToolExposure.Skill } }), context); }
    private static JObject Change(JObject value, string name, JToken field)
    { var clone = (JObject)value.DeepClone(); clone[name] = field.DeepClone(); return clone; }
    private static JObject Remove(JObject value, string name)
    { var clone = (JObject)value.DeepClone(); clone.Property(name).Remove(); return clone; }
    private static JObject Envelope(string action)
    {
        var root = new JObject { ["action"] = action, ["reason"] = "Reason" };
        if (action == "execute") root["tool_calls"] = new JArray(Call("probe.read"));
        else if (action == "reflection") root["decision"] = "Read the current state before changing it.";
        else { root["outcome"] = "completed"; root["results"] = new JArray(); }
        root["message"] = action == "finish" ? "Answer." : "";
        return root;
    }
    private static JObject Call(string name)
    { return new JObject { ["name"] = name, ["arguments"] = new JObject { ["kind"] = "sheets" } }; }
    private static JObject Claim(string assessment)
    { return new JObject { ["criterion"] = "Sheet inspected", ["evidence"] = new JArray("call-1"), ["assessment"] = assessment }; }
    private static JObject Finish(params JToken[] claims)
    {
        var root = Change(Envelope("finish"), "results", new JArray(claims));
        var assessments = claims.OfType<JObject>().Select(claim => (string)claim["assessment"]).ToArray();
        root["outcome"] = assessments.All(value => value == "satisfied") ? "completed" :
            assessments.Any(value => value == "satisfied" || value == "partially_satisfied") ? "partial" : "unable_to_complete";
        return root;
    }
    private static void Check(bool condition, string name)
    { _assertions++; if (!condition) throw new InvalidOperationException(name); }
    private static void Throws(Action action, string name)
    { try { action(); } catch (ArgumentException) { _assertions++; return; } throw new InvalidOperationException(name); }
    private static ToolCatalogEntry[] CreateTools()
    {
        var schema = new JObject
        {
            ["type"] = "object", ["properties"] = new JObject
            {
                ["kind"] = new JObject { ["type"] = "string", ["enum"] = new JArray("sheets", "charts"), ["description"] = "Object kind to inspect." }
            },
            ["required"] = new JArray("kind"), ["additionalProperties"] = false
        };
        var optionalSchema = (JObject)schema.DeepClone();
        optionalSchema["properties"]["limit"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 10, ["description"] = "Maximum items." };
        return new[]
        {
            new ToolCatalogEntry { Id = "probe.read", ArgumentSchemaJson = schema.ToString(Formatting.None) },
            new ToolCatalogEntry { Id = "probe.write", MutatesDocument = true, ArgumentSchemaJson = schema.ToString(Formatting.None),
                Policy = new ToolPolicy(ToolEffect.Write, ToolVerification.Tool, true, false, new[] { "agent" }) },
            new ToolCatalogEntry { Id = "probe.load", ArgumentSchemaJson = schema.ToString(Formatting.None),
                Policy = new ToolPolicy(ToolEffect.Read, ToolVerification.None, false, false, new[] { "agent" }, allowSequentialBatch: true) },
            new ToolCatalogEntry { Id = "probe.external", ArgumentSchemaJson = schema.ToString(Formatting.None),
                Policy = new ToolPolicy(ToolEffect.External, ToolVerification.None, false, false, new[] { "agent" }) },
            new ToolCatalogEntry { Id = "probe.optional", ArgumentSchemaJson = optionalSchema.ToString(Formatting.None) }
        };
    }
}
