"""Exercise identical report delivery with 1, 2 and 4 chats, entirely offline."""
import argparse
import csv
import json
from pathlib import Path
import re
import threading
import time
from http.server import BaseHTTPRequestHandler

from conversation_transport import finish, message_body, tool_receipts
from system_pilot import CaptureServer, execute, save


def call(name, **arguments):
    return {"action": "execute", "reason": "Complete the next report step.",
            "tool_calls": [{"name": name, "arguments": arguments}]}


def decide(request, groups):
    receipts = tool_receipts(request, historical=True)
    messages = [m["content"] for m in request["messages"] if m["role"] == "user"]
    incoming = next((m for m in messages if m.startswith("[Message from another agent") and
                     "assignment=true]" in m), None)
    names = [r.get("name") for r in receipts]
    if incoming or not groups:
        if "core.read" not in names:
            return call("core.read", target="sales.csv")
        rows = csv.DictReader(next(r["data"]["text"] for r in receipts if r.get("name") == "core.read").splitlines())
        totals = {}
        for row in rows:
            region = row["Region"]
            if not incoming or region in incoming:
                totals[region] = totals.get(region, 0) + int(row["Revenue"])
        if incoming:
            if "agents.resolve" in names:
                return finish(request, "Sent totals.", historical=True)
            identity = re.search(r'message_id="([^"]+)"', incoming)[1]
            return call("agents.resolve", request_id=identity, outcome="completed", text=json.dumps(totals))
    else:
        spawned = [r["data"]["message_id"] for r in receipts if r.get("name") == "agents.spawn"]
        if len(spawned) < len(groups):
            group = groups[len(spawned)]
            return call("agents.spawn", title=group, initial_message="Sum sales.csv for " + group, assignment=True)
        replies = [m for m in messages if m.startswith("[Message from another agent") and 'reported_outcome="completed"' in m]
        if len(replies) < len(groups):
            return call("agents.wait", requests=spawned, until="completion", mode="all")
        totals = {}
        for reply in replies:
            totals.update(json.loads(reply.split("\n", 1)[1]))
    if "core.write" in names:
        result = finish(request, "Report saved.", historical=True)
        if groups:
            assert all("finish_evidence=message_id" in reply for reply in replies)
            result["results"].append(dict(criterion="Receive all assigned calculations", assessment="satisfied",
                                          evidence=[re.search(r'message_id="([^"]+)"', reply)[1] for reply in replies]))
        else:
            # Repeat the redundant version citation from the live browser run.
            blocks = [message_body(m) for m in request["messages"]]
            assert not any(b.get("type") == "decision_rejected" for b in blocks)
            evidence = result["results"][0]["evidence"]
            observation = next(b for b in blocks if b.get("type") == "resource_observation"
                               and b.get("originEvidence") in evidence)
            evidence.append(observation["ref"])
        return result
    source = next((r["data"]["text"] for r in receipts if r.get("name") == "core.read" and
                   r["data"].get("target") == "index.html"), None)
    if source is None:
        return call("core.read", target="index.html")
    summary = " ".join(f"{name}={value}" for name, value in sorted(totals.items()))
    return call("core.write", target="index.html", content=source.replace("North=0 South=0 West=0", summary))


class Script(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_POST(self):
        try:
            request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            with self.server.lock:
                self.server.count += 1
                index = self.server.count
            if index > 40:
                raise ValueError("Unexpected loop")
            # One malformed first response exercises repair before any dispatch.
            content = "{" if index == 1 else json.dumps(decide(request, self.server.groups))
            body = json.dumps({"choices": [{"message": {"role": "assistant", "content": content},
                                           "finish_reason": "stop"}]}).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
        except Exception as error:
            self.server.errors.append(str(error))
            self.send_error(400)


def saved_write_citation(run):
    session, = json.loads((run / "sessions.json").read_text())
    messages = session["Messages"]
    writes = [m["EvidenceReference"]["Alias"] for m in messages
              if m.get("ToolName") == "core.write" and m.get("EvidenceReference")]
    claims = messages[-1]["RunViewState"]["ModelResults"]
    return len(writes) == 1 and len(claims) == 1 and claims[0]["Evidence"] == writes


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    for case, groups in (("solo", []), ("agents", ["North South West"]), ("team4", ["North", "South", "West"])):
        run = args.output.resolve() / case
        run.mkdir(parents=True)
        with CaptureServer(("127.0.0.1", 0), Script) as server:
            server.lock, server.groups, server.count, server.errors = threading.Lock(), groups, 0, []
            threading.Thread(target=server.serve_forever, daemon=True).start()
            start = time.monotonic()
            try:
                passed = execute(case, run, "http://127.0.0.1:%d" % server.server_port, model="scripted-team")
            finally:
                server.shutdown()
            if passed and case == "solo" and not saved_write_citation(run):
                server.errors.append("The reopened finish must cite the write exactly once.")
                passed = False
            result = dict(scripted=True, participants=len(groups) + 1, requests=server.count,
                          seconds=round(time.monotonic() - start, 3), errors=server.errors, passed=passed)
            save(run / "result.json", result)
            print(result, flush=True)
            if not passed or server.errors:
                raise SystemExit(1)


if __name__ == "__main__":
    main()
