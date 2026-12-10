"""Current read requirements remain visible through edits and frozen repair."""

import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import CLI, REPO, Scenario
from conversation_transport import runtime_metadata


def call(name, /, **arguments):
    return {"message": "Perform the checked file step.", "action": "execute", "reason": "Perform the checked step.",
            "tool_calls": [{"name": name, "arguments": arguments}]}


DONE = {"message": "Finished.", "finish_from_request": True}


def read_progress(request):
    contexts = [runtime_metadata(message["content"])
                for message in request["messages"]
                if (message.get("content") or "").startswith("# RUNTIME_CONTEXT\n")]
    assert len(contexts) == 1, "The request needs one explicit, frozen read-acceptance projection"
    return contexts[0]["readAcceptance"]


def run_case(root, ending):
    responses = [
        call("core.write", target="app.txt", content="original"),
        call("core.write", target="other.txt", content="other"),
        call("core.read", target="app.txt"),
        call("core.read", target="app.txt"),
        call("core.read", target="other.txt"),
        call("core.patch", targets=[{'target': 'app.txt', 'edits': [{'old': 'original', 'new': 'updated'}]}]),
    ]
    if ending != "early":
        # The repaired finish refreshes live files after the frozen model wait.
        responses += [{"invalid_protocol": "Repair must preserve the frozen read assessment."}, DONE,
                      call("core.read", target="app.txt"),
                      call("core.read", target="other.txt")]
    responses.append(DONE)
    first_done = len(responses) - 1
    if ending != "repair":
        responses.extend([call("core.read", target="app.txt"), DONE])
    first_run_requests = len(responses)

    with Scenario(root) as scenario:
        requests = scenario.requests
        scenario.responses.extend(responses)

        def edit_during_wait():
            index = len(requests) - 1
            if index == 6 and ending != "early":
                (scenario.workspace / "other.txt").write_text("external edit during format repair")
            if index == first_done and ending == "late_edit":
                (scenario.workspace / "app.txt").write_text("external edit during final model wait")

        scenario.before_response = edit_during_wait

        def run(*extra, iterations="12", code=0):
            return scenario.json("run", "--message", "Update and read both final files.",
                *([] if ending == "late_edit" else ["--expect-files", "app.txt,other.txt"]),
                "--min-reads", "2", "--auto-confirm", "on",
                "--max-iterations", iterations, "--max-tool-steps", "12", *extra, timeout=45, code=code)

        final = run("--min-writes", "3")
        assert final["reason"] == "model_finish", final
        assert final["completeFileReads"] == 2 and final["acceptance"] == "passed", final
        assert len(requests) == first_run_requests, "Only the existing kernel continues after unmet criteria"
        if ending != "repair":
            feedback = json.loads(requests[first_done + 1]["messages"][-1]["content"])
            assert feedback["code"] == "workspace_acceptance_unmet" and "1/2" in feedback["reason"], feedback
            assert not any(message["role"] == "assistant" and "Finished." in message.get("content", "")
                           for message in requests[first_done + 1]["messages"]), "Rejected done entered accepted history"
            streams = root / "state/storage-v2/conversation-streams"
            assert any("completion_requirements_unmet" in path.read_text() for path in streams.rglob("*.jsonl")), \
                "Completion rejection was not saved"
        expected = [0, 0, 0, 1, 1, 2, 1] + ([1, 0, 1, 2] if ending != "early" else []) + ([1, 2] if ending != "repair" else [])
        assert len(requests) == len(expected)
        for request, count in zip(requests, expected):
            # Repair adds its notice after the same frozen request; all fresh
            # decisions see one required read-state block before chronological history.
            position = 1
            assert request["messages"][position]["content"].startswith("# RUNTIME_CONTEXT\n"), request["messages"][-2:]
            progress = read_progress(request)
            assert progress["currentCompleteFileReads"] == count, progress
            assert progress["minimumCompleteFileReads"] == 2, progress
            assert progress["remainingCompleteFileReads"] == 2 - count, progress
        if ending != "late_edit":
            assert read_progress(requests[0])["expectedFilesWithoutCurrentRead"] == ["app.txt", "other.txt"]
            assert read_progress(requests[6])["expectedFilesWithoutCurrentRead"] == ["app.txt"]
        if ending != "early":
            assert requests[7]["messages"][:-1] == requests[6]["messages"], "Format repair recomputed frozen authority"
            feedback = json.loads(requests[8]["messages"][-1]["content"])
            assert feedback["code"] == "workspace_acceptance_unmet" and "0/2" in feedback["reason"], feedback
            assert read_progress(requests[9])["expectedFilesWithoutCurrentRead"] == (["other.txt"] if ending == "repair" else [])
            assert read_progress(requests[10])["expectedFilesWithoutCurrentRead"] == []
        if ending == "repair":
            # Accepted reads in the previous run remain history, not proof that
            # this new run performed the required final reads.
            scenario.responses.extend([DONE, DONE])
            again = run("--session", final["SessionId"], iterations="2", code=5)
            assert read_progress(requests[-1])["currentCompleteFileReads"] == 0
            assert again["completeFileReads"] == 0
            assert len(requests) == first_run_requests + 2
            assert again["reason"] == "iteration_limit"
        assert "rna://" not in json.dumps(requests), "Runtime identity leaked to the model"
        print("PASS read-acceptance context:", ending)


def run_completion_case(root, ending):
    with Scenario(root) as scenario:
        if ending == "repair":
            scenario.responses.extend([DONE, {"invalid": "Preserve completion feedback during repair."},
                call("core.write", target="required.txt", content="Delivered"), DONE])
        else:
            if ending == "needs_input":
                scenario.responses.append(call("core.ask", questions=[{"header": "Obstacle", "prompt": "What should I create?",
                    "selection": "single", "allowFreeText": True, "options": [{"label": "required.txt", "description": "Create the required file"}, {"label": "Stop", "description": "Leave the task incomplete"}]}]))
            else:
                scenario.responses.append({**DONE, "assessment": "not_satisfied" if ending == "blocked" else "satisfied"})
        expected = {"repair": (0, "model_finish"), "plain": (0, "model_finish"),
                    "blocked": (5, "model_finish"), "needs_input": (3, "awaiting_user")}[ending]
        result = scenario.json("run", "--message", "Create the required file, or name the concrete obstacle.",
            "--auto-confirm", "on", "--max-iterations", "4", "--max-tool-steps", "2",
            *([] if ending == "plain" else ["--expect-files", "required.txt", "--min-writes", "1"]), code=expected[0])
        assert result["reason"] == expected[1], result
        saved = scenario.json("inspect", "--session", result["SessionId"])["acceptance"]
        assert saved["State"].lower() == result["acceptance"], saved
        assert saved["VerifiedFileChanges"] == result["verifiedFileChanges"], saved
        if ending == "repair":
            assert result["acceptance"] == "passed" and result["IterationsUsed"] == 3 and result["ToolStepsUsed"] == 1, result
            request, repaired = scenario.requests[1:3]
            assert repaired["messages"][:-1] == request["messages"][:-1], "Format repair changed frozen task history"
            context = runtime_metadata(request["messages"][1]["content"])
            feedback = json.loads(request["messages"][-1]["content"])
            repair = json.loads(repaired["messages"][-1]["content"])
            assert feedback["type"] == "decision_rejected" and repair["type"] == "format_repair"
            assert repair["finish_requirement"]["reason"] == feedback["reason"]
            assert "rejected_response" not in repair["finish_requirement"]
            assert "Preserve completion feedback" in repair["rejected_response"]["content"]
            assert feedback["code"] == "workspace_acceptance_unmet"
            assert "Missing required files" in feedback["reason"] and "0/1" in feedback["reason"]
            assert "readAcceptance" not in context and "webAcceptance" not in context
        else:
            assert len(scenario.requests) == 1, "Unfinished outcomes or a task without criteria started extra model work"
        print("PASS explicit completion criteria:", ending)


def run_declared_read(root):
    with Scenario(root) as scenario:
        (scenario.workspace / "a.txt").write_text("before")
        read = call("core.read", target="a.txt")
        scenario.responses.extend([
            dict(read, after_change="read"),
            call("core.write", target="a.txt", content="after"),
            DONE,
            {"action": "finish", "reason": "Check.", "outcome": "completed", "message": "Missing the read.",
             "results": [{"criterion": "Read", "evidence": [], "assessment": "partially_satisfied"}]},
            read, DONE,
        ])
        waiting = scenario.json("run", "--message", "Replace before with after in a.txt and reread the file.",
                                "--response-mode", "json_schema", "--auto-confirm", "off", code=3)
        result = scenario.json("approve", "--session", waiting["SessionId"], "--pending", waiting["pendingId"],
                               "--response-mode", "json_schema")
        assert result["acceptance"] == "passed" and result["afterChange"] == "Read", result
        requests = scenario.requests
        assert '"after_change"' in json.dumps(requests[0]["response_format"]["json_schema"])
        assert read_progress(requests[2])["pendingChangedFileReads"] == ["a.txt"]
        earlier = json.loads(requests[3]["messages"][-1]["content"])
        merged = json.loads(requests[4]["messages"][-1]["content"])
        assert earlier["code"] == "workspace_acceptance_unmet"
        assert merged["code"] == "contradictory_outcome"
        assert merged["finish_requirement"]["reason"] == earlier["reason"]
        assert "Missing the read." in merged["rejected_response"]["content"]
        assert requests[4]["messages"][:-1] == requests[3]["messages"][:-1]
        assert "Finished." not in json.dumps(requests[4]["messages"])
        assert read_progress(requests[5])["readAfterLastChange"] == ["a.txt"]
        print("PASS declared read survives confirmation, restart and combined finish repair")


def main():
    if not CLI.is_file():
        raise SystemExit("Build src/RNAssistant.Cli/RNAssistant.Cli.csproj first.")
    with TemporaryDirectory(prefix="rna-read-acceptance-") as folder:
        run_declared_read(Path(folder) / "declared")
        for ending in ("early", "repair", "late_edit"):
            run_case(Path(folder) / ending, ending)
        for ending in ("repair", "plain", "blocked", "needs_input"):
            run_completion_case(Path(folder) / ("completion-" + ending), ending)


if __name__ == "__main__":
    main()
