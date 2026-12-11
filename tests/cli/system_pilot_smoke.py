"""Check the cloud cap with concurrent callers, a failed request and a restart."""
import json
import tempfile
import threading
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, urlopen

from system_pilot import CaptureServer, MODEL, relay


class Provider(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_POST(self):
        self.server.requests.append(self.rfile.read(int(self.headers["Content-Length"])))
        self.send_error(500)


def send(port):
    request = Request("http://127.0.0.1:%d/v1/chat/completions" % port,
                      json.dumps({"model": MODEL}).encode())
    try:
        with urlopen(request, timeout=10) as response:
            return response.status
    except HTTPError as exc:
        return exc.code


def main():
    with tempfile.TemporaryDirectory() as tmp, CaptureServer(("127.0.0.1", 0), Provider) as provider:
        root = Path(tmp)
        total = 5
        for index in (1, 2):
            (root / ("request-%03d" % index)).mkdir()
        provider.requests = []
        threading.Thread(target=provider.serve_forever, daemon=True).start()
        try:
            with relay(root, root, 2, provider.server_port, total=total) as first, ThreadPoolExecutor(6) as pool:
                assert sorted(pool.map(send, [first.server_port] * 6)) == [403] * 4 + [500] * 2
            with relay(root, root, 10, provider.server_port, total=total) as second:
                assert send(second.server_port) == 500
                assert send(second.server_port) == 403
            assert len(provider.requests) == 3
        finally:
            provider.shutdown()
    print("PASS concurrent, failed and restarted requests respect the cap")


if __name__ == "__main__":
    main()
