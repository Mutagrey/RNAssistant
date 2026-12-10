"""Mode admission and typed questions across production CLI processes (scripted HTTP)."""
import copy
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_transport import finish, tool_pairs, tool_schemas
from read_acceptance_context_smoke import DONE, call
from skills_runtime_smoke import install


QUESTIONS = [
    {"header": "Format", "prompt": "Choose the format", "selection": "single", "allowFreeText": False,
     "options": [{"label": "Markdown", "description": "Readable text", "recommended": True},
                 {"label": "HTML", "description": "Browser document"}]},
    {"header": "Sections", "prompt": "Choose sections", "selection": "multiple",
     "options": [{"label": "Steps", "description": "Ordered work"},
                 {"label": "Risks", "description": "Open constraints"}]},
]


def run_case(root, mode):
    with Scenario(root) as scenario:
        workspace = scenario.workspace
        (workspace / "notes.txt").write_text("CURRENT_SOURCE")
        install(root / "state", "common.planning", "Common", "CUSTOM_SKILL_BODY")
        requests, responses = scenario.requests, scenario.responses
        capabilities = scenario.json("env", "--mode", mode)["capabilities"]
        assert {"core.find", "core.read", "core.ask", "core.write"}.issubset(capabilities)
        if mode == "plan":
            responses.append(call("core.write", target="forbidden.txt", content="bad"))
        if mode == "agent":
            responses.append(call("core.write", target="created-before-question.txt", content="ONLY_WRITE"))
        responses.extend([call("core.read", target="notes.txt"),
            call("core.ask", questions=QUESTIONS)])
        final = scenario.json("run", "--mode", mode, "--response-mode", "json_schema", "--instruction-role", "system",
            "--auto-confirm", "on" if mode == "agent" else "off",
            "--message", "Read notes.txt and ask for the format and sections before proceeding.",
            "--min-reads", "1", "--min-writes", "1" if mode == "agent" else "0",
            "--max-iterations", "8", "--max-tool-steps", "8", code=3)
        assert not responses and not scenario.errors, (responses, scenario.errors)
        assert not (workspace / "forbidden.txt").exists()
        ids = tool_schemas(requests[0])
        assert "core.ask" in ids and "core.write" in ids
        initial = json.dumps(requests[0])
        assert "common.planning" in initial
        assert "CUSTOM_SKILL_BODY" not in initial
        session_id = final["SessionId"]
        before = len(requests)
        result = scenario.cli("run", "--session", session_id, "--mode", "chat", "--message", "Try a retired mode", "--jsonl", code=2)
        assert len(requests) == before, result.stderr
        result = scenario.cli("run", "--mode", "typo", "--message", "Do not escalate", "--jsonl", code=2)
        assert len(requests) == before, result.stderr

        assert final["reason"] == "awaiting_user" and final["action"] == "awaiting_user", final
        assert final["acceptance"] == "pending", final
        pending = final["userInput"]
        restored = scenario.json("resume", "--session", session_id, code=3)
        assert restored["userInput"] == pending and len(requests) == before
        inspected = scenario.json("inspect", "--session", session_id)
        assert inspected["Mode"] == mode and inspected["userInput"] == pending
        questions = pending["QuestionSet"]
        answer = {"runId": pending["RunId"], "questionSetId": questions["questionSetId"], "answers": [
            {"questionId": question["id"], "optionIds": [option["id"] for option in question["options"][:1]],
             "freeText": "Include examples" if index == 1 else ""}
            for index, question in enumerate(questions["questions"])]}
        answer["answers"][1]["optionIds"].append(questions["questions"][1]["options"][1]["id"])
        invalid = []
        wrong_run = copy.deepcopy(answer); wrong_run["runId"] = "stale"; invalid.append(wrong_run)
        wrong_set = copy.deepcopy(answer); wrong_set["questionSetId"] = "stale"; invalid.append(wrong_set)
        wrong_id = copy.deepcopy(answer); wrong_id["answers"][0]["optionIds"] = ["unknown"]; invalid.append(wrong_id)
        many = copy.deepcopy(answer); many["answers"][0]["optionIds"].append(questions["questions"][0]["options"][1]["id"]); invalid.append(many)
        forbidden_text = copy.deepcopy(answer); forbidden_text["answers"][0]["freeText"] = "not allowed"; invalid.append(forbidden_text)
        missing = copy.deepcopy(answer); missing["answers"].pop(); invalid.append(missing)
        duplicate = copy.deepcopy(answer); duplicate["answers"][1] = duplicate["answers"][0]; invalid.append(duplicate)
        excessive = copy.deepcopy(answer); excessive["answers"][1]["freeText"] = "x" * 4001; invalid.append(excessive)
        empty = copy.deepcopy(answer); empty["answers"][0]["optionIds"] = []; invalid.append(empty)
        unknown_field = copy.deepcopy(answer); unknown_field["extra"] = True; invalid.append(unknown_field)
        path = root / "answers.json"
        for bad in invalid:
            path.write_text(json.dumps(bad))
            result = scenario.cli("answer", "--session", session_id, "--answers-file", str(path), "--jsonl", code=2)
            assert len(requests) == before, (result.stdout, result.stderr)
        assert scenario.json("inspect", "--session", session_id)["Revision"] == inspected["Revision"], "Rejected answers changed durable state"
        path.write_text(json.dumps(answer))
        responses.extend([call("core.read", target="notes.txt"), DONE])
        completed = scenario.json("answer", "--session", session_id, "--answers-file", str(path), "--request-id", "answer-once")
        assert completed["reason"] == "model_finish" and completed["acceptance"] == "passed", completed
        assert completed["verifiedFileChanges"] == (1 if mode == "agent" else 0), "Answer required repeating a prior verified write"
        assert completed["RunId"] != pending["RunId"] and completed["userInput"] is None
        continuation = requests[before]
        assert "Current mode: " + mode in continuation["messages"][0]["content"]
        content = json.dumps(continuation["messages"], ensure_ascii=False)
        assert "Ответы на вопросы:" in content and "Markdown" in content and "Include examples" in content
        for identity in [questions["questionSetId"], *[q["id"] for q in questions["questions"]],
                         *[o["id"] for q in questions["questions"] for o in q["options"]]]:
            assert identity not in content, "Runtime question identity leaked to model"
        questions_sent = [call for call, _ in tool_pairs(continuation) if call["name"] == "core.ask"]
        assert len(questions_sent) == 1 and questions_sent[0]["arguments"]["questions"] == QUESTIONS
        before = len(requests)
        revision = scenario.json("inspect", "--session", session_id)["Revision"]
        result = scenario.cli("answer", "--session", session_id, "--answers-file", str(path),
                              "--request-id", "answer-once", "--jsonl")
        repeated = json.loads(result.stdout.splitlines()[-1])
        assert repeated["type"] == "input.already_accepted"
        assert repeated["data"] == completed["inputReceipt"] and len(requests) == before
        assert scenario.json("inspect", "--session", session_id)["Revision"] == revision
        changed_answer = copy.deepcopy(answer)
        changed_answer["answers"][1]["freeText"] = "Different answer"
        path.write_text(json.dumps(changed_answer))
        result = scenario.cli("answer", "--session", session_id, "--answers-file", str(path), "--request-id", "answer-once", "--jsonl", code=2)
        assert "request_id_conflict" in result.stderr and len(requests) == before
        path.write_text(json.dumps(answer))
        scenario.cli("answer", "--session", session_id, "--answers-file", str(path), "--jsonl", code=2)
        assert len(requests) == before, "Answered question replayed"
        if mode == "agent":
            responses.append(finish({}, direct=True))
            new_task = scenario.json("run", "--session", session_id, "--message", "A separate task requires a new write.",
                "--min-writes", "1", "--max-iterations", "1", code=5)
            assert new_task["verifiedFileChanges"] == 0 and new_task["acceptance"] == "failed", "Unrelated task borrowed earlier writes"
        print(f"PASS {mode}: typed questions, restored state, 10 invalid answers rejected without writes, "
              "semantic answers/new turn, duplicate/conflicting receipts, inherited mode, acceptance, no ID leak/replay")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="rna-mode-questions-") as temporary:
        root = Path(temporary)
        for mode in ("plan", "agent"):
            run_case(root / mode, mode)
