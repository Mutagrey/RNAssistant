"""Scripted endpoint: one batch narrative, bounded source and verified patch delivery."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_transport import message_body, tool_pairs, tool_receipts


def response(message, *calls):
    return ({"action": "execute", "reason": "Perform the checked step.", "tool_calls": list(calls), "message": message}
            if calls else {"finish_from_request": True, "message": message})


def call(name, **arguments):
    return {"name": name, "arguments": arguments}


def main():
    with TemporaryDirectory(prefix="rna-stabilization-") as folder, Scenario(Path(folder)) as scenario:
        workspace = scenario.workspace
        original = ("".join(f"line {i:04d} untouched\r\n" for i in range(1000)) +
                    ("x" * 8192 + "\r\n") * 256 + "TARGET_OLD\n尾😀\r\n")
        target = workspace / "large.txt"
        target.write_bytes(original.encode())
        for i in range(4):
            (workspace / f"small{i}.txt").write_text(f"small source {i}")
        replies = [
            response("BATCH_NARRATION_ONCE", call("core.read", target="large.txt", startLine=1257, lineCount=2),
                     *(call("core.read", target=f"small{i}.txt") for i in range(4))),
            response("Attempt whole replacement from a partial read.", call("core.write", target="large.txt", content="UNSAFE")),
            response("Patch the observed tail.", call("core.patch", targets=[
                {"target": "large.txt", "edits": [{"old": "TARGET_OLD", "new": "TARGET_NEW"}]}])),
            response("Patch the related file.", call("core.patch", targets=[
                {"target": "small0.txt", "edits": [{"old": "small source 0", "new": "small updated 0"}]}])),
            response("Read the changed tail before the dependent patch.", call("core.read", target="large.txt", startLine=1257, lineCount=2)),
            response("Patch the newly observed source.", call("core.patch", targets=[{'target': 'large.txt', 'edits': [{'old': 'TARGET_NEW', 'new': 'TARGET_FINAL'}]}])),
            response("Verified patches complete."),
        ]
        scenario.responses.extend(replies)
        requests = scenario.requests
        result = scenario.json("run", "--message", "Read five files, reject whole replacement from partial source, then patch.",
                               "--max-iterations", "7", "--max-tool-steps", "10", code=3, timeout=60)
        for expected, code in (("large.txt", 3), ("small0.txt", 3), ("large.txt", 0)):
            assert result["pendingTool"] == "core.patch", result
            assert [row["target"] for row in result["patchPreview"]["targets"]] == [expected], result
            result = scenario.json("approve", "--session", result["SessionId"], "--pending", result["pendingId"],
                                   code=code, timeout=60)
        assert len(requests) == len(replies)
        batch = requests[1]["messages"]
        assert sum("BATCH_NARRATION_ONCE" in str(m.get("content", "")) for m in batch) == 1, batch
        pairs = tool_pairs(requests[1])
        assert len(pairs) == 5 and all(result["status"] == "ok" for _, result in pairs)
        failure = tool_receipts(requests[2])[-1]
        assert failure["data"]["code"] == "source_observation_required", failure
        assert "TARGET_NEW" in tool_receipts(requests[5])[-1]["data"]["text"]
        assert any(body.get("type") == "resource_observation" and body.get("target") == "small0.txt"
                   and body.get("text") == "small updated 0" for body in map(message_body, requests[4]["messages"]))
        assert target.read_bytes() == original.replace("TARGET_OLD", "TARGET_FINAL").encode(), target.read_bytes()
        assert (workspace / "small0.txt").read_text() == "small updated 0"
        assert "rna://" not in json.dumps(requests), "Runtime references leaked"
        assert result["ToolCounts"]["WriteOk"] == 3 and result["ToolCounts"]["WriteUnknown"] == 0, result
        print("PASS bounded read, whole-write refusal, separate approvals across restart, per-target after-source, dependent read/patch")


if __name__ == "__main__":
    main()
