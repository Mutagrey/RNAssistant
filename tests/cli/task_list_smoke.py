"""Task List admission, revisions and restart through the production CLI."""
import json
import re
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_journal import resource_attempts
from conversation_transport import runtime_metadata, tool_pairs
from read_acceptance_context_smoke import DONE, call


TOOL = "task.list.set"
LOAD = call("core.tools.read", id=TOOL)


def task(request):
    context, = [runtime_metadata(message["content"]) for message in request["messages"]
                if message["content"].startswith("# RUNTIME_CONTEXT\n")]
    return context.get("active_task_list")


def attempts(root, session):
    scope = {"kind": "conversation", "id": session}
    transitions = {}
    for kind, data in resource_attempts(root):
        attempt = data["Attempt"]
        if attempt["Operation"] != TOOL or attempt["ScopeId"] != scope:
            continue
        transitions.setdefault(attempt["AttemptId"], []).append(attempt["State"])
        if attempt["State"] == "Resolved":
            assert kind == "resource.authority"
            assert attempt["LinkedAuthorityCommitId"] == data["Authority"]["commitId"]
    return transitions


def run_case(root, mode):
    with Scenario(root) as scenario:
        notes = scenario.workspace / "notes.txt"
        notes.write_text("KEEP_ORIGINAL")
        requests = scenario.requests

        def run(*extra, code=0, iterations="12"):
            result = scenario.json("run", "--mode", mode, "--instruction-role", "system",
                "--message", "Maintain the task list and preserve notes.txt.",
                "--context-tokens", "32768", "--max-iterations", iterations, "--max-tool-steps", "12",
                *extra, code=code, timeout=45)
            assert not scenario.responses and not scenario.errors, (scenario.responses, scenario.errors)
            return result

        def inspect(session):
            return scenario.json("inspect", "--session", session)["taskList"]

        assert TOOL in scenario.json("env", "--mode", mode)["capabilities"]
        scenario.responses.extend([LOAD,
            call(TOOL, action="save", goal="Review source", steps=[
                {"text": "Read source", "status": "in_progress", "note": "Need exact text"},
                {"text": "Explain result"}]),
            call("core.read", target="notes.txt"),
            call(TOOL, action="save", goal="Review source", steps=[
                {"text": "Explain result"}, {"text": "Read source"}], reason="Read before explaining"),
            call(TOOL, action="update_statuses", updates=[{"index": 32, "status": "completed"}]),
            call(TOOL, action="update_statuses", updates=[{"index": 2, "status": "completed", "note": "KEEP_ORIGINAL observed"}]),
            call(TOOL, action="close", outcome="blocked", reason="Await a new requirement"),
            DONE])
        first = run("--min-reads", "1")
        session = first["SessionId"]
        assert first["verifiedFileChanges"] == 0
        blocked = inspect(session)
        assert blocked == task(requests[-1])
        assert blocked["status"] == "blocked" and blocked["blocker"] == "Await a new requirement"
        assert blocked["statusSource"] == "agent_assessment"
        assert blocked["steps"][0]["status"] == "pending"
        assert blocked["steps"][1]["note"] == "KEEP_ORIGINAL observed"
        reordered = task(requests[4])
        assert reordered["steps"][1]["status"] == "in_progress"
        assert reordered["steps"][1]["note"] == "Need exact text"
        assert task(requests[5]) == reordered
        _, refused = tool_pairs(requests[5])[-1]
        assert refused["status"] == "error" and refused["data"]["code"] == "task_list_status_updates_invalid"
        assert refused["data"]["currentTaskList"] == reordered

        # The same close becomes valid after a save in a separate chat.
        close = call(TOOL, action="close", outcome="completed")
        save = call(TOOL, action="save", goal="Record review", steps=[{"text": "Reviewed", "status": "completed"}])
        scenario.responses.extend([LOAD, close, save, close, DONE])
        repaired = run()
        assert repaired["ToolCounts"]["WriteOk"] == 2 and repaired["ToolCounts"]["WriteError"] == 1
        changes = [result for accepted, result in tool_pairs(requests[-1]) if accepted["name"] == TOOL]
        assert [result["status"] for result in changes] == ["error", "ok", "ok"]
        assert changes[0]["data"]["code"] == "task_list_not_found"
        assert inspect(repaired["SessionId"]) is None and task(requests[-1]) is None
        assert inspect(session) == blocked

        count = len(requests)
        scenario.responses.extend([LOAD,
            call(TOOL, action="update_statuses", updates=[{"index": 1, "status": "pending", "note": "Report remaining work"}]),
            close, DONE])
        run("--session", session)
        assert task(requests[count]) == blocked
        assert inspect(session) is None and task(requests[-1]) is None
        saved = attempts(root, session)
        published = ["Prepared", "DispatchMayHaveOccurred", "Resolved"]
        refused_before_dispatch = ["Prepared", "AbandonedBeforeDispatch"]
        assert list(saved.values()) == [published, published, refused_before_dispatch] + [published] * 4, saved

        # Restart must not publish a second revision or replay a closed list.
        scenario.responses.append(DONE)
        run("--session", session)
        assert task(requests[-1]) is None and attempts(root, session) == saved

        if mode == "agent":
            scenario.responses.extend([LOAD, save, DONE])
            result = run("--min-writes", "1", code=5, iterations="3")
            assert result["ToolCounts"]["WriteOk"] == 1
            assert result["verifiedFileChanges"] == 0 and result["acceptance"] == "failed"

        assert not re.search(r"(?:tasks_|step_)[0-9a-f]{32}|rna://|artifactId", json.dumps(requests))
        assert notes.read_text() == "KEEP_ORIGINAL"
        print(f"PASS Task List {mode}: revisions, atomic refusal, retry, chat isolation and restart")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="rna-task-lists-") as temp:
        for mode in ("plan", "agent"):
            run_case(Path(temp) / mode, mode)
