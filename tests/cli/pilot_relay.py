"""Count each upstream request before dispatch, including failed and concurrent calls."""
import contextlib
import http.client
import json
import os
import threading
import time
from http.server import BaseHTTPRequestHandler

from conversation_v8_model_compare import CaptureServer

MODEL = "deepseek-v4.1-flash:cloud"
TOTAL = 100
TASK_REQUESTS = 64
TASK_SECONDS = 3600


def model_limits():
    context = int(os.environ.get("RNA_CONTEXT_TOKENS") or 262144)
    output = int(os.environ.get("RNA_MAX_OUTPUT_TOKENS") or min(32768, context // 8))
    return context, output


def save(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def reserve(root, run, total):
    # Atomic across concurrent agents, invocations and restarts, including a crash
    # before a response arrives. A spent slot is never returned to the pool.
    for index in range(1, total + 1):
        slot = root / ("request-%03d" % index)
        try:
            slot.mkdir()
        except FileExistsError:
            continue
        save(slot / "owner.json", {"run": run.name, "series": run.parent.name})
        return slot
    return None


class Relay(BaseHTTPRequestHandler):
    """Forward only this profile to the local Ollama, preserving SSE delivery."""
    def log_message(self, *_):
        pass

    def do_POST(self):
        if self.path != "/v1/chat/completions":
            self.send_error(404)
            return
        body = self.rfile.read(int(self.headers.get("Content-Length", "0")))
        request = json.loads(body)
        if request.get("model") != MODEL:
            self.send_error(403, "Unexpected model")
            return
        with self.server.lock:
            admission = None
            if self.server.admit:
                try:
                    admission = self.server.admit(request)
                except ValueError as error:
                    self.server.exhausted = True
                    self.send_error(403, str(error))
                    return
            slot = None
            if len(self.server.slots) < self.server.limit:
                slot = reserve(self.server.root, self.server.run, self.server.total)
            if slot:
                self.server.slots.append(slot)
                if admission is not None:
                    save(slot / "admission.json", admission)
            else:
                self.server.exhausted = True
        if not slot:
            self.send_error(403, "Pilot request budget exhausted")
            return
        (slot / "request.json").write_bytes(body)
        start = time.monotonic()
        status = None
        error = None
        upstream = http.client.HTTPConnection("127.0.0.1", self.server.port_upstream, timeout=1800)
        try:
            upstream.request("POST", self.path, body, {"Content-Type": "application/json"})
            with upstream.getresponse() as response, (slot / "response.body").open("wb") as out:
                status = response.status
                self.send_response(status)
                self.send_header("Content-Type", response.getheader("Content-Type", "application/json"))
                self.end_headers()
                while True:
                    data = response.read1(65536)
                    if not data:
                        break
                    out.write(data)
                    self.wfile.write(data)
        except (OSError, http.client.HTTPException) as exc:
            error = str(exc)
            if status is None:
                self.send_error(502, "Local model transport failed")
        finally:
            upstream.close()
            save(slot / "transport.json", {"status": status, "error": error,
                                           "seconds": round(time.monotonic() - start, 3)})


@contextlib.contextmanager
def relay(root, run, limit, port=11434, *, total=TOTAL, admit=None):
    with CaptureServer(("127.0.0.1", 0), Relay) as server:
        server.root, server.run, server.limit = root, run, limit
        server.total, server.admit = total, admit
        server.port_upstream = port
        server.lock = threading.Lock()
        server.slots, server.exhausted = [], False
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            yield server
        finally:
            server.shutdown()
            thread.join()
