"""Scripted endpoints emit the selected production conversation transport."""
import json
import re


def conversation_content(request, logical):
    if isinstance(logical, dict) and logical.get("finish_from_request"):
        logical = finish(request, logical.get("message", "Finished."), logical.get("assessment", "satisfied"),
                         historical=logical.get("historical_evidence", False))
    content = logical if isinstance(logical, str) else json.dumps(logical)
    response_format = request.get("response_format", {})
    if (response_format.get("type") == "json_schema" and
            response_format.get("json_schema", {}).get("name") == "rnassistant_conversation_response_v8"):
        # Preserve intentionally invalid fixture bytes, including duplicate keys.
        return '{"response":' + content + '}'
    return content


def schema_branches(schema, node):
    """Yield concrete alternatives from the local definitions in the v8 schema."""
    if "$ref" in node:
        prefix, name = node["$ref"].rsplit("/", 1)
        assert prefix == "#/$defs", node
        yield from schema_branches(schema, schema["$defs"][name])
    elif "anyOf" in node:
        for branch in node["anyOf"]:
            yield from schema_branches(schema, branch)
    else:
        yield node


def tool_schemas(request):
    schema = request["response_format"]["json_schema"]["schema"]
    result = {}
    for response in schema_branches(schema, schema["properties"]["response"]):
        calls = response["properties"].get("tool_calls")
        if calls is None:
            continue
        for batch in schema_branches(schema, calls):
            for call in schema_branches(schema, batch["items"]):
                fields = call["properties"]
                result[fields["name"]["const"]] = list(schema_branches(schema, fields["arguments"]))
    return result


def message_body(message):
    content = message.get("content")
    if isinstance(content, str):
        try:
            value = json.loads(content)
        except ValueError:
            return {}
        if isinstance(value, dict):
            return value
    return {}


def tool_pairs(request):
    """Check every accepted batch and return calls paired by index, in call order."""
    pairs = []
    pending = None
    for message in request["messages"]:
        role = message["role"]
        assert role != "tool" and "tool_calls" not in message and "tool_call_id" not in message
        body = message_body(message)
        if body.get("type") == "tool_results":
            assert role == "user" and pending, "Orphan result batch"
            results = body["results"]
            assert len(results) == len(pending), "Incomplete result batch"
            indexed = {}
            for result in results:
                index = result["call_index"]
                assert type(index) is int and 0 <= index < len(pending) and index not in indexed
                assert "tool_call_id" not in result and "id" not in result
                assert result["name"] == pending[index]["name"]
                indexed[index] = result
            pairs.extend((call, indexed[i]) for i, call in enumerate(pending))
            pending = None
        else:
            assert pending is None, "Interrupted call batch"
            if role == "assistant" and body.get("action") == "execute":
                pending = body["tool_calls"]
                assert pending and all(set(call) == {"name", "arguments"} and
                                       isinstance(call["arguments"], dict) for call in pending)
    assert pending is None, "Missing result batch"
    return pairs


def message_receipts(body):
    if body.get("type") == "tool_results":
        return body["results"]
    if body.get("type") == "completed_operation":
        return [body.get("result", body)]
    return []


def tool_receipts(request, historical=False):
    """Read grouped v8 results and compacted operations in conversation order."""
    receipts = []
    for item in request["messages"]:
        content = item.get("content")
        if item.get("role") != "user" or not isinstance(content, str):
            continue
        body = message_body(item)
        if not historical and not body and not content.startswith(("# RUNTIME_CONTEXT", "SELECTED_SKILL",
                                                                   "CONTEXT_REQUIREMENTS:", "RESOURCE_OBSERVATION:\n")):
            receipts.clear()
        receipts.extend(message_receipts(body))
    return receipts


def evidence_ids(request, successful_only=False):
    references = []
    for receipt in tool_receipts(request, historical=True):
        if successful_only and receipt.get("status", receipt.get("outcome", "")).lower() != "ok":
            continue
        reference = receipt.get("evidence")
        if reference and reference not in references:
            references.append(reference)
    return references


def finish(request, message="Finished.", assessment="satisfied", direct=False, historical=False):
    """Cite the latest terminal receipt visible to the scripted model."""
    evidence = []
    last_outcome = None
    if not direct:
        for receipt in reversed(tool_receipts(request, historical)):
            reference = receipt.get("evidence", "")
            if re.fullmatch(r"E[1-9][0-9]*", reference):
                evidence = [reference]
                last_outcome = receipt.get("status", receipt.get("outcome", "")).lower()
                break
    if assessment == "satisfied" and last_outcome in ("error", "unknown"):
        assessment = "not_satisfied"
    return {"action": "finish", "reason": "Report the observed outcome.",
            "outcome": {"satisfied": "completed", "partially_satisfied": "partial", "unverified": "unable_to_complete", "not_satisfied": "unable_to_complete"}[assessment],
            "results": [{"criterion": message, "evidence": evidence, "assessment": assessment}] if evidence or assessment != "satisfied" else [],
            "message": message}


def reply_to_title(handler, request, capture=None, raw=None):
    """Title generation is not a conversation step and consumes no scripted decision."""
    if "response_format" in request:
        return False
    body = json.dumps({"choices": [{"message": {"role": "assistant", "content": "Fixture title"}}]}).encode()
    if capture is not None:
        capture(raw, body)
    handler.send_response(200)
    handler.send_header("Content-Type", "application/json")
    handler.send_header("Content-Length", str(len(body)))
    handler.end_headers()
    handler.wfile.write(body)
    return True


def runtime_metadata(content):
    """Read owned YAML metadata with JSON values from a captured request."""
    block = content.split("```yaml\n", 1)[1].split("\n```", 1)[0]
    return {key: json.loads(value) for key, value in
            (line.split(": ", 1) for line in block.splitlines() if ": " in line)}
