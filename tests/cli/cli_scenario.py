"""Run the production CLI against an isolated state directory and scripted local HTTP endpoint."""
import json
import os
import subprocess
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from conversation_transport import conversation_content, reply_to_title

REPO = Path(__file__).resolve().parents[2]
CLI = REPO / "src/RNAssistant.Cli/bin/Debug/net8.0/RNAssistant.Cli.dll"


class Scenario:
    def __init__(self, root):
        self.workspace = root / "workspace"
        self.workspace.mkdir(parents=True)
        self.responses, self.requests, self.errors = [], [], []
        self.before_response = lambda: None
        owner = self

        class Handler(BaseHTTPRequestHandler):
            def do_POST(self):
                try:
                    assert self.path == "/v1/chat/completions"
                    request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                    if reply_to_title(self, request):
                        return
                    owner.requests.append(request)
                    owner.before_response()
                    assert owner.responses, "Unexpected request after pause/terminal result"
                    content = conversation_content(request, owner.responses.pop(0))
                    body = json.dumps({"choices": [{"message": {"role": "assistant", "content": content}}]}).encode()
                    self.send_response(200)
                    self.send_header("Content-Type", "application/json")
                    self.send_header("Content-Length", str(len(body)))
                    self.end_headers()
                    self.wfile.write(body)
                except Exception as error:
                    owner.errors.append(str(error))
                    self.send_error(500)

            def log_message(self, *_args):
                pass

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.env = {key: value for key, value in os.environ.items() if not key.startswith("RNA_")}
        self.env.update(RNA_STATE_ROOT=str(root / "state"), RNA_MODEL="scripted", RNA_API_KEY="test",
                        RNA_BASE_URL=f"http://127.0.0.1:{self.server.server_port}", RNA_BROWSER_EXECUTABLE="/missing/browser")

    def command(self, *args):
        return ["dotnet", str(CLI), args[0], "--workspace", str(self.workspace), *args[1:]]

    def cli(self, *args, code=0, input="", timeout=20):
        result = subprocess.run(self.command(*args), env=self.env, cwd=REPO, input=input,
                                text=True, capture_output=True, timeout=timeout)
        assert result.returncode == code, (result.returncode, result.stdout, result.stderr, self.errors)
        return result

    def json(self, *args, **kwargs):
        result = self.cli(*args, "--jsonl", **kwargs)
        return json.loads(result.stdout.splitlines()[-1])["data"]

    def __enter__(self):
        return self

    def __exit__(self, exc_type, exc, traceback):
        self.close()
        if exc_type is None:
            assert not self.responses and not self.errors, (self.responses, self.errors)

    def close(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join()
