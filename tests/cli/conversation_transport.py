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


def tool_receipts(request, historical=False):
    """Read grouped v8 results and compacted operations in conversation order."""
    receipts = []
    for item in request["messages"]:
        content = item.get("content")
        if item.get("role") != "user" or not isinstance(content, str):
            continue
        try:
            body = json.loads(content)
        except ValueError:
            if not historical and not content.startswith(("# RUNTIME_CONTEXT", "SELECTED_SKILL", "CONTEXT_REQUIREMENTS:")):
                receipts.clear()
            continue
        if isinstance(body, dict):
            if body.get("type") == "tool_results":
                receipts.extend(body["results"])
            elif body.get("type") == "completed_operation":
                receipts.append(body)
    return receipts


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
