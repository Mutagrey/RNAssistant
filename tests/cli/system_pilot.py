"""Opt-in synthetic system pilot. Reuse the same evidence root for all repeats."""
import argparse
import contextlib
import http.client
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import threading
import time
from collections import Counter
from http.server import BaseHTTPRequestHandler

from conversation_v8_model_compare import (
    CaptureServer, TASKS, model_digest, response_envelope, run_case, sha256,
)
from conversation_transport import message_body, tool_receipts

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CLI = ROOT / "src/RNAssistant.Cli/bin/Debug/net8.0/RNAssistant.Cli.dll"
HARNESS = HERE.parent / "RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll"
DEMO = ROOT / "demo/RNAssistant.MockDemo/bin/Debug/net8.0/RNAssistant.MockDemo.dll"
ORIGIN = "http://127.0.0.1:11434"
MODEL = "deepseek-v4.1-flash:cloud"
LIMITS = {"protocol": 6, "copy": 5, "extract": 5, "excel": 18, "vba": 12, "html": 14, "agents": 20}
EXTRA = ("mixed", "solo", "team4", "patch", "demo")
TOTAL = 100


def save(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def reserve(root, run):
    # Atomic across concurrent agents, invocations and restarts, including a crash
    # before a response arrives. A spent slot is never returned to the pool.
    for index in range(1, TOTAL + 1):
        slot = root / ("request-%03d" % index)
        try:
            slot.mkdir()
        except FileExistsError:
            continue
        save(slot / "owner.json", {"run": run.name})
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
        if json.loads(body).get("model") != MODEL:
            self.send_error(403, "Unexpected model")
            return
        with self.server.lock:
            slot = None
            if len(self.server.slots) < self.server.limit:
                slot = reserve(self.server.root, self.server.run)
            if slot:
                self.server.slots.append(slot)
            else:
                self.server.exhausted = True
        if not slot:
            self.send_error(403, "Pilot request budget exhausted")
            return
        (slot / "request.json").write_bytes(body)
        start = time.monotonic()
        status = None
        error = None
        upstream = http.client.HTTPConnection("127.0.0.1", self.server.port_upstream, timeout=150)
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
def relay(root, run, limit, port=11434):
    with CaptureServer(("127.0.0.1", 0), Relay) as server:
        server.root, server.run, server.limit = root, run, limit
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


def measure(slot):
    transport = json.loads((slot / "transport.json").read_text())
    payload = slot / "response.body"
    response, usage = response_envelope(payload.read_bytes()) if payload.exists() else (None, None)
    if not isinstance(response, dict):
        response = {}
    decision = response.get("response", response)
    if not isinstance(decision, dict):
        decision = {}
    calls = [call for call in decision.get("tool_calls") or [] if isinstance(call, dict)]
    request = json.loads((slot / "request.json").read_text())
    messages = request.get("messages") or [{}]
    last = message_body(messages[-1])
    trigger = last.get("type")
    first = str(messages[0].get("content", ""))
    if first.startswith("# Chat title"):
        trigger = "title"
    elif first.startswith("Suggest one useful next message"):
        trigger = "followup"
    repair = last if trigger == "format_repair" else {}
    return dict(transport, slot=slot.name, trigger=trigger, action=decision.get("action"), usage=usage,
                repair_code=repair.get("code"),
                native_repair=bool((repair.get("rejected_response") or {}).get("native_tool_calls_observed")),
                stream=request.get("stream", False), tools=[call.get("name") for call in calls],
                signatures=[sha256(json.dumps(call, sort_keys=True).encode()) for call in calls])


def report(root):
    """Read local captures only. A reserved slot counts even if its process crashed."""
    slots = sorted(root.glob("request-*"))
    rows = []
    for path in sorted(root.glob("*/result.json")):
        result = json.loads(path.read_text())
        steps = [measure(root / step["slot"]) for step in result["steps"]]
        triggers = Counter(step["trigger"] for step in steps)
        rows.append(dict(run=path.parent.name, accepted=result["accepted"], exhausted=result["budget_exhausted"],
                         requests=len(steps), repairs=triggers["format_repair"],
                         repair_codes=Counter(step["repair_code"] for step in steps if step["repair_code"]),
                         native_repairs=sum(step["native_repair"] for step in steps),
                         auxiliary=triggers["title"] + triggers["followup"],
                         proposed_tools=sum(len(step["tools"]) for step in steps),
                         repeated_proposals=result["repeated_calls"], prompt_tokens=result["prompt_tokens"],
                         completion_tokens=result["completion_tokens"], seconds=result["seconds"]))
    print(json.dumps(dict(reserved=len(slots), remaining=max(0, TOTAL - len(slots)),
                          unreported=len(slots) - sum(row["requests"] for row in rows), runs=rows), indent=2))


class Playback(BaseHTTPRequestHandler):
    """Feed a serial fixture its recorded decisions. The current runtime executes them."""
    def log_message(self, *_):
        pass

    def do_POST(self):
        body = self.rfile.read(int(self.headers["Content-Length"]))
        with self.server.lock:
            index = len(self.server.slots)
            if self.server.diverged or self.path != "/v1/chat/completions" or index >= len(self.server.recorded):
                self.server.diverged = True
                self.send_error(409, "Unexpected replay request")
                return
            source = self.server.recorded[index]
            expected = json.loads((source / "request.json").read_bytes())
            actual = json.loads(body)
            if (expected.get("model") != actual.get("model") or
                    expected.get("stream", False) != actual.get("stream", False) or
                    (expected.get("response_format") or {}).get("type") !=
                    (actual.get("response_format") or {}).get("type")):
                self.server.diverged = True
                self.send_error(409, "Replay transport changed")
                return
            # A recorded correction may repeat an operation already admitted by
            # the current runtime. Stop before supplying an obsolete decision.
            previous = message_body(expected["messages"][-1]).get("type")
            current = message_body(actual["messages"][-1]).get("type")
            if previous != current and "format_repair" in (previous, current):
                self.server.diverged = True
                save(self.server.run / "divergence.json", dict(slot=source.name, expected=previous,
                                                              actual=current, request=actual))
                self.send_error(409, "Replay format repair changed")
                return
            slot = self.server.run / source.name
            slot.mkdir()
            (slot / "request.json").write_bytes(body)
            self.server.slots.append(slot)
        payload = (source / "response.body").read_bytes()
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream" if payload.lstrip().startswith(b"data:") else "application/json")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)


def replay(root, name):
    if not re.fullmatch(r"[a-z]+-[0-9]+", name):
        raise ValueError("Use a recorded run name from --report")
    original = json.loads((root / name / "result.json").read_text())
    case = original["case"]
    if case not in ("excel", "vba", "mixed", "patch", "html", "demo", "copy", "extract"):
        raise ValueError("Playback requires a serial application scenario")
    recorded = []
    for step in original["steps"]:
        if not re.fullmatch(r"request-[0-9]{3}", step["slot"]) or step["status"] != 200 or step["error"]:
            raise ValueError("Playback needs complete HTTP responses")
        slot = root / step["slot"]
        if json.loads((slot / "owner.json").read_text())["run"] != name:
            raise ValueError("Capture belongs to another run")
        recorded.append(slot)
    if not recorded:
        raise ValueError("No recorded decisions")
    run = root / "replays" / (name + "-" + str(time.time_ns()))
    run.mkdir(parents=True)
    with CaptureServer(("127.0.0.1", 0), Playback) as server:
        server.run, server.recorded, server.slots = run, recorded, []
        server.lock, server.diverged = threading.Lock(), False
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            passed = execute(case, run, "http://127.0.0.1:%d" % server.server_port, slots=server.slots)
        finally:
            server.shutdown()
    complete = not server.diverged and len(server.slots) == len(recorded)
    result = dict(source=name, consumed=len(server.slots), recorded=len(recorded), complete=complete,
                  original_accepted=original["accepted"], accepted=passed and complete)
    save(run / "result.json", result)
    print(run, result)
    return 0 if result["accepted"] else 1


def invoke(command, run, env, name="output", timeout=420):
    with (run / (name + ".log")).open("w") as out:
        result = subprocess.run(["dotnet", *command], cwd=ROOT, env=env, stdout=out,
                                stderr=subprocess.STDOUT, timeout=timeout)
    return result.returncode == 0


def completed(run):
    events = [json.loads(line) for line in (run / "output.log").read_text().splitlines() if line.startswith("{")]
    if not events or events[-1].get("type") != "run.completed":
        return False
    end = events[-1]["data"]
    return end.get("lifecycle") == "Completed" and end.get("modelOutcome") == "completed" and end.get("acceptance") == "passed"


def verification(run, name):
    prefix = "verification.completed: "
    rows = [json.loads(line[len(prefix):]) for line in (run / (name + ".log")).read_text().splitlines()
            if line.startswith(prefix)]
    if len(rows) != 1:
        raise ValueError("Missing unique independent verification: " + name)
    return rows[0]


def counter_sequence(slots, changed):
    # Only actual terminal receipts count. Seeing an automatic after-state does
    # not satisfy this specific task's explicit request for another core.read.
    seen, reread = set(), set()
    edited = verified_before = verified_after = False
    for slot in slots:
        request = json.loads((slot / "request.json").read_text())
        for receipt in tool_receipts(request, historical=True):
            ref = receipt.get("evidence")
            if not ref or ref in seen:
                continue
            seen.add(ref)
            name, status = receipt.get("name"), receipt.get("status")
            data = receipt.get("data") or {}
            if name == "web.verify" and status == "error" and not edited:
                verified_before |= any("ReferenceError: increment" in error for error in data.get("errors", []))
            if status != "ok":
                continue
            if name in ("core.patch", "core.write"):
                edited, verified_after = True, False
            elif edited and name == "core.read":
                target = data.get("target")
                if target in changed and data.get("complete") and data.get("text") == changed[target]:
                    reread.add(target)
            elif edited and name == "web.verify" and changed and changed.keys() <= reread:
                verified_after = True
    return dict(verified_before=verified_before, reread_changed=bool(changed) and changed.keys() <= reread,
                verified_after_read=verified_after)


def execute(case, run, url, model=MODEL, slots=()):
    env = dict(os.environ, RNA_STATE_ROOT=str(run / "state"), RNA_BASE_URL=url + "/v1",
               RNA_MODEL=model, RNA_RESPONSE_MODE="json_object", RNA_CONTEXT_TOKENS="32768",
               RNA_INSTRUCTION_ROLE="developer", RNA_REASONING_MODE="reasoning_effort")
    for key in ("RNA_API_KEY", "RNA_HISTORY_SECRET", "RNA_REQUIRE_REPORT_SKILL", "RNA_REQUIRE_TASK_LIST"):
        env.pop(key, None)
    if case == "protocol":
        return invoke([CLI, "diagnostics", "--base-url", url + "/v1", "--model", model,
                       "--cases", "A3,A4,C1,C4,C5", "--output", run / "diagnostics"], run, env)
    if case == "demo":
        with (run / "output.log").open("w") as out:
            return subprocess.run(["node", HERE.parent / "web/mock-live-chat.js", run / "demo"],
                                  cwd=ROOT, env=env, stdout=out, stderr=subprocess.STDOUT, timeout=100).returncode == 0
    if case in ("copy", "extract"):
        result = run_case("v8", CLI, case, TASKS[case], run, url, model, "json_object", env)
        return result["task_accepted"] and result["model_outcome"] == "completed" and not result["invalid_evidence_ids"]
    if case in ("excel", "vba", "mixed"):
        flag = {"excel": "excel-report", "vba": "vba", "mixed": "resource"}[case]
        return invoke([HARNESS, "--" + flag + "-workflow-live", run / "office"], run, env)
    if case in ("agents", "solo", "team4"):
        # The final click runs tests/web/chromium-renderer.js. Check its Node
        # dependency before spending any model requests on the report.
        probe = subprocess.run(["node", "-e", "require('playwright')"], cwd=HERE.parent / "web",
                               env=env, capture_output=True, text=True, timeout=15)
        if probe.returncode:
            raise RuntimeError("Chromium report requires Playwright. Check NODE_PATH. " + probe.stderr[:400])
        count = {"solo": 1, "agents": 2, "team4": 4}[case]
        delivered = invoke([HARNESS, "--team-workflow-live", run / "team", str(count)], run, env)
        checks = run / "checks.json"
        save(checks, {"entryPath": "index.html", "steps": [
            {"id": "show", "operation": "Click", "selector": "#show"},
            {"id": "totals", "operation": "TextEquals", "selector": "#result",
             "expected": "North=150 South=100 West=110"}]})
        rendered = invoke([CLI, "verify", "--workspace", run / "team/project", "--entry", "index.html",
                           "--web-checks", checks], run, env, "render")
        clicked = invoke([HARNESS, "--chromium-report", run / "team/project/index.html"], run, env, "browser")
        return delivered and rendered and clicked
    profile = ["--base-url", url + "/v1", "--model", model, "--response-mode", "json_object",
               "--instruction-role", "developer", "--tool-result-role", "user", "--thinking", "off",
               "--reasoning-mode", "reasoning_effort", "--context-tokens", "32768",
               "--auto-confirm", "on", "--max-iterations", "16", "--jsonl"]
    workspace = run / "workspace"
    if case == "patch":
        workspace.mkdir()
        source = workspace / "report.txt"
        source.write_bytes(b"One\nOld report\nThree\n")
        ok = invoke([CLI, "run", "--workspace", workspace, "--message",
                     "В report.txt замени только Old report на Sales report. Сохрани остальной текст.",
                     "--expect-files", "report.txt", "--min-writes", "1", *profile], run, env)
        return ok and completed(run) and source.read_bytes() == b"One\nSales report\nThree\n"
    original = HERE / "fixtures/counter-repair"
    shutil.copytree(original, workspace)
    checks = ["--workspace", workspace, "--web-checks", HERE / "counter_checks.json"]
    verify = [CLI, "verify", "--entry", "index.html", *checks]
    if invoke(verify, run, env, "before"):
        raise ValueError("Broken counter unexpectedly passed the independent checks")
    before = verification(run, "before")
    if before["status"] != "failed" or not any("ReferenceError: increment" in error for error in before["errors"]):
        raise ValueError("The initial failure did not reproduce the counter defect")
    ok = invoke([CLI, "run", *checks, "--task-file", HERE / "counter_repair_task.md",
                 "--expect-files", "index.html,styles.css,app.js", "--min-writes", "1", *profile], run, env)
    verified = invoke(verify, run, env, "after")
    after = verification(run, "after")
    changed = {p.name: (workspace / p.name).read_text(encoding="utf-8") for p in original.iterdir()
               if p.is_file() and (workspace / p.name).read_bytes() != p.read_bytes()}
    checks = counter_sequence(slots, changed)
    expected = json.loads((HERE / "counter_checks.json").read_text())["steps"]
    checks.update(completed=ok and completed(run), browser=verified and after["status"] == "passed" and
                  [(item["id"], item["status"]) for item in after["checks"]] == [(step["id"], "Passed") for step in expected])
    save(run / "checks-result.json", checks)
    return all(checks.values())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("cases", nargs="*", metavar="CASE", help=", ".join(tuple(LIMITS) + EXTRA))
    offline = parser.add_mutually_exclusive_group()
    offline.add_argument("--report", action="store_true", help="Summarize retained runs offline")
    offline.add_argument("--replay", metavar="RUN", help="Replay captured serial decisions locally on fresh fixtures")
    parser.add_argument("--limit", type=int, choices=range(1, TOTAL + 1), metavar="1..100")
    args = parser.parse_args()
    root = args.root.resolve()
    if args.report or args.replay:
        if args.cases or not root.is_dir():
            parser.error("Offline modes take an existing pilot root and no new cases")
        if args.replay:
            return replay(root, args.replay)
        report(root)
        return 0
    if not args.cases or any(case not in LIMITS and case not in EXTRA for case in args.cases):
        parser.error("Select one or more cases from --help")
    root.mkdir(parents=True, exist_ok=True, mode=0o700)
    digest = model_digest(ORIGIN, MODEL)
    pin = root / "model.json"
    profile = {"model": MODEL, "digest": digest}
    if not pin.exists():
        with pin.open("x") as out:
            json.dump(profile, out)
    if json.loads(pin.read_text()) != profile:
        raise ValueError("Pilot model digest changed")
    success = True
    for case in args.cases:
        if len(list(root.glob("request-*"))) >= TOTAL:
            print("SKIPPED", case, "pilot budget exhausted", flush=True)
            return 1
        run = root / (case + "-" + str(time.time_ns()))
        run.mkdir()
        limit = args.limit or LIMITS.get(case, 20)
        binaries = [DEMO] if case == "demo" else [CLI, HARNESS]
        metadata = dict(profile, case=case, limit=limit, response_mode="json_object", context=32768,
                        revision=subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
                        binaries={p.name: sha256(p.read_bytes()) for p in binaries})
        save(run / "profile.json", metadata)
        started = time.monotonic()
        print("START", case, run, flush=True)
        error = None
        with relay(root, run, limit) as server:
            try:
                passed = execute(case, run, "http://127.0.0.1:%d" % server.server_port, slots=server.slots)
            except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as exc:
                error, passed = str(exc), False
        steps = [measure(slot) for slot in server.slots]
        signatures = [item for step in steps for item in step["signatures"]]
        accepted = passed and bool(steps) and not server.exhausted
        result = dict(case=case, accepted=accepted, budget_exhausted=server.exhausted, error=error,
                      seconds=round(time.monotonic() - started, 3), requests=len(steps),
                      repeated_calls=len(signatures) - len(set(signatures)), steps=steps)
        for key in ("prompt_tokens", "completion_tokens"):
            values = [step["usage"][key] for step in steps if key in (step["usage"] or {})]
            result[key] = sum(values) if len(values) == len(steps) else None
        save(run / "result.json", result)
        print("PASS" if accepted else "CHECK", case, len(steps), "requests", error or "", flush=True)
        success &= accepted
    return 0 if success else 1


if __name__ == "__main__":
    raise SystemExit(main())
