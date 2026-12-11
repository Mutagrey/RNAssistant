"""Offline UI transport check. Scripted answers are never benchmark scores."""
import argparse
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
from pathlib import Path
import re
import threading

from conversation_transport import finish, tool_receipts
from html_comparison import MODES, VISUAL_TASKS, prompts, run_mode
from team_workflow_smoke import call


def document(turn):
    return f"<!doctype html>\r\n<html><body>Проверка {turn}</body></html>"


def decision(request, mode, case):
    messages = [m["content"] for m in request["messages"] if m["role"] == "user"]
    incoming = next((m for m in messages if m.startswith("[Message from another agent") and
                     "assignment=true]" in m), None)
    receipts = tool_receipts(request, historical=True)
    names = [r.get("name") for r in receipts]
    if incoming:
        if "agents.resolve" in names:
            return finish(request, "Проверено.", historical=True)
        identity = re.search(r'message_id="([^"]+)"', incoming)[1]
        return call("agents.resolve", request_id=identity, outcome="completed", text="Проверено.")
    second = any(prompts(mode, case=case)[1] in m for m in messages)
    replies = [m for m in messages if m.startswith("[Message from another agent") and 'reported_outcome="completed"' in m]
    if mode == "team" and not second:
        spawned = [r["data"]["message_id"] for r in receipts if r.get("name") == "agents.spawn"]
        if len(spawned) < 2:
            return call("agents.spawn", title=f"Проверка {len(spawned)+1}",
                        initial_message="Подтверди получение.", assignment=True)
        if len(replies) < 2:
            return call("agents.wait", requests=spawned, until="completion", mode="all")
    current = tool_receipts(request) if second else receipts
    if any(r.get("name") == "core.write" for r in current):
        result = finish(request, "Сохранено.", historical=True)
        if not second and replies:
            result["results"].append(dict(criterion="Проверка", assessment="satisfied",
                                          evidence=[re.search(r'message_id="([^"]+)"', m)[1] for m in replies]))
        return result
    if second and not any(r.get("name") == "core.read" for r in current):
        return call("core.read", target="index.html")
    return call("core.write", target="index.html", content=document(2 if second else 1))


class Script(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_POST(self):
        request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if self.server.mode == "plain":
            content = document(1) if len(request["messages"]) == 1 else "```html\n" + document(2) + "\n```"
        else:
            content = json.dumps(decision(request, self.server.mode, self.server.case))
        body = json.dumps({"choices": [{"message": {"role": "assistant", "content": content},
                                        "finish_reason": "stop"}]}).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("modes", nargs="+", choices=MODES)
    parser.add_argument("--case", choices=["cluster-v1", *VISUAL_TASKS], default="cluster-v1")
    args = parser.parse_args()
    root = args.directory.resolve()
    root.mkdir(parents=True, exist_ok=True)
    with ThreadingHTTPServer(("127.0.0.1", 0), Script) as server:
        server.case = args.case
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            for mode in args.modes:
                server.mode = mode
                complete = run_mode(root, mode, 15, 70, port=server.server_port, case=args.case)
                assert complete, mode
                run = root / mode
                assert not json.loads((run / "budget.json").read_text())["exhausted"]
                assert not json.loads((run / "page-errors.json").read_text())
                for turn in (1, 2):
                    folder = run / f"turn-{turn}"
                    result = json.loads((folder / "result.json").read_text())
                    assert result["status"].lower() == "completed" and not result.get("error"), result
                    assert (folder / "index.html").read_bytes().decode().replace("\r\n", "\n") == document(turn).replace("\r\n", "\n")
                    assert hashlib.sha256((folder / "index.html").read_bytes()).hexdigest() == result["sha256"]
                if mode == "team":
                    assert len(json.loads((run / "participants.json").read_text())["observed"]) == 2
                    assert len(list(run.glob("participant-*/run.mp4"))) == 2
        finally:
            server.shutdown()


if __name__ == "__main__":
    main()
