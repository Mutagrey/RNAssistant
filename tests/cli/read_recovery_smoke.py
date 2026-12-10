"""Read prerequisites reach the kernel as typed, target-bound recovery."""

from conversation_transport import conversation_content, message_body, tool_receipts, reply_to_title
import json
import os
import subprocess
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from tempfile import TemporaryDirectory


REPO = Path(__file__).resolve().parents[2]
CLI = REPO / "src/RNAssistant.Cli/bin/Debug/net8.0/RNAssistant.Cli.dll"


def call(name, **arguments):
    return {"message": "Execute the next checked step.", "action": "execute", "reason": "Perform the checked step.",
            "tool_calls": [{"name": name, "arguments": arguments}]}


DONE = {"message": "Verified.", "finish_from_request": True}


def run_case(root, operation, restart=False):
    workspace = root / "workspace"
    workspace.mkdir(parents=True)
    target = workspace / "app.txt"
    initial = "original" * 2100 if restart else "original"
    expected_source = "external" if operation == "copy" else initial
    target.write_text(initial, encoding="utf-8")
    (workspace / "other.txt").write_text("unrelated", encoding="utf-8")
    arguments = {'target': "app.txt"}
    if operation == "replace":
        arguments["content"] = "updated"
    elif operation == "patch":
        arguments = {"targets": [{'target': 'app.txt', 'edits': [{'old': 'original', 'new': 'updated'}]}]}
    elif operation in ("copy", "move"):
        arguments["destination"] = "destination.txt"
    mutation = call({"replace": "core.write", "patch": "core.patch", "copy": "resources.copy", "move": "resources.move", "delete": "resources.delete"}[operation], **arguments)
    admission = []
    if operation in ("copy", "move", "delete"):
        admission.append(call("core.tools.read", id=mutation["tool_calls"][0]["name"]))
    if operation == "copy":
        admission.append(call("core.read", target="app.txt"))
    if restart:
        admission.append(call("core.tools.read", id="resources.delete"))
    responses = admission + [mutation, call("core.read", target="other.txt")]
    if restart:
        responses.append(call("resources.delete", target="other.txt"))
    # A bounded refusal can already deliver the exact source. A larger source
    # requires an explicit read, even across approval of an unrelated operation.
    if restart:
        responses += [mutation, call("core.read", target="app.txt")]
    responses += [mutation, DONE]
    requests = []

    class Handler(BaseHTTPRequestHandler):
        def do_POST(self):
            assert self.path == "/v1/chat/completions", self.path
            request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            if reply_to_title(self, request): return
            requests.append(request)
            index = len(requests) - 1
            if operation == "copy" and index == len(admission):
                target.write_text(expected_source, encoding="utf-8")
            response = responses[index] if index < len(responses) else DONE
            body = json.dumps({"choices": [{"message": {"role": "assistant",
                "content": conversation_content(requests[-1], response)}}]}).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def log_message(self, *_args):
            pass

    server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    env = dict(os.environ, RNA_STATE_ROOT=str(root / "state"),
               RNA_BASE_URL=f"http://127.0.0.1:{server.server_port}",
               RNA_MODEL="scripted", RNA_API_KEY="ollama")
    env.pop("RNA_TOOL_RESULT_ROLE", None)

    def cli(*args):
        return subprocess.run(["dotnet", str(CLI), *args, "--jsonl"], cwd=REPO,
            env=env, text=True, capture_output=True, timeout=45, check=False)

    try:
        run = cli("run", "--workspace", str(workspace), "--message", "Execute the checked file task.",
                  "--min-writes", "2" if restart else "1", "--max-iterations", "10", "--max-tool-steps", "10")
        assert len(requests) >= 2, (run.stdout, run.stderr)
        failure = tool_receipts(requests[len(admission) + 1])[-1]
        assert failure["status"] == "error", failure
        if operation == "patch":
            assert not failure["data"]["writeStarted"], failure
            assert failure["data"]["targets"][0]["diagnostic"]["code"] == "observation_required", failure
        else:
            assert failure["data"]["code"] == ("target_conflict" if operation == "copy" else "source_observation_required"), failure
        expected_recovery = {
            "failureKind": "RejectedNoEffect", "retryPolicy": "RefreshRequired",
            "target": "app.txt", "representation": "text"}
        expected_recovery["readScope"] = "whole" if operation == "replace" else "relevant_lines"
        assert failure["data"].get("recovery") == expected_recovery, failure
        views = [body for body in map(message_body, requests[len(admission) + 1]["messages"])
                 if body.get("type") == "resource_observation" and body.get("target") == "app.txt"]
        if not restart:
            assert any(body.get("complete") and body.get("text") == expected_source for body in views), views
        approvals = 0
        while run.returncode == 3 and approvals < (2 if restart else 1):
            pending = json.loads(run.stdout.splitlines()[-1])["data"]
            if pending["pendingTool"] == "core.patch":
                assert [row["target"] for row in pending["patchPreview"]["targets"]] == ["app.txt"], pending
            else:
                assert pending["pendingPath"] == ("other.txt" if restart and approvals == 0 else "app.txt"), pending
            if operation in ("copy", "move"):
                assert pending["pendingTargetPath"] == "destination.txt", pending
            assert target.read_text() == expected_source, "No effect before approval"
            run = cli("approve", "--workspace", str(workspace), "--session", pending["SessionId"],
                      "--pending", pending["pendingId"])
            approvals += 1
        assert run.returncode == 0, (run.stdout, run.stderr)
        assert len(requests) == len(responses), (len(requests), len(responses))
        final = json.loads(run.stdout.splitlines()[-1])["data"]
        assert final["reason"] == "model_finish" and final["acceptance"] == "passed", final
        assert final["ToolCounts"]["WriteOk"] == (2 if restart else 1), final
        if operation in ("copy", "move"):
            inspected = cli("inspect", "--workspace", str(workspace), "--session", final["SessionId"])
            assert inspected.returncode == 0, inspected.stderr
            saved = json.loads(inspected.stdout.splitlines()[-1])["data"]
            assert saved["Presentation"] == final["presentation"]
            change, = saved["Presentation"]["Files"]
            assert (change["Path"], change["TargetPath"]) == ("app.txt", "destination.txt"), change
        if restart:
            rejected = tool_receipts(requests[len(admission) + 4])[-1]
            assert rejected["data"]["code"] == "repeated_tool_failure", rejected
        assert tool_receipts(requests[-1])[-1]["status"] == "ok", requests[-1]
        assert "rna://" not in json.dumps(requests), "Runtime identity leaked into model context"
        if operation in ("replace", "patch"):
            assert target.read_text() == "updated"
        elif operation == "copy":
            assert target.read_text() == expected_source and (workspace / "destination.txt").read_text() == expected_source
        elif operation == "move":
            assert not target.exists() and (workspace / "destination.txt").read_text() == "original"
        else:
            assert not target.exists()
        if restart:
            assert not (workspace / "other.txt").exists()
        print("PASS", operation, "restored recovery" if restart else "target-bound read recovery")
    finally:
        server.shutdown()
        server.server_close()
        thread.join()


def main():
    if not CLI.is_file():
        raise SystemExit("Build src/RNAssistant.Cli/RNAssistant.Cli.csproj first.")
    with TemporaryDirectory(prefix="rna-read-recovery-") as folder:
        root = Path(folder)
        for operation in ("replace", "patch", "copy", "move", "delete"):
            run_case(root / operation, operation)
        run_case(root / "restart", "replace", restart=True)


if __name__ == "__main__":
    main()
