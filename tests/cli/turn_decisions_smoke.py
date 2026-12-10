"""Terminal decisions and rejected no-call continuation through production CLI HTTP.

This checks request delivery and repair, not real-model quality or Office delivery.
"""
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_transport import message_body, tool_pairs
from read_acceptance_context_smoke import DONE, call


def run_case(root, response_mode):
    narrative = {"message": "I will read the next file.", "action": "continue", "tool_calls": []}
    question = call("core.ask", questions=[{"header": "File", "prompt": "Which file should I read next?",
        "selection": "single", "allowFreeText": True, "options": [{"label": "second.txt", "description": "Read second.txt."}, {"label": "first.txt", "description": "Read first.txt again"}]}])
    responses = [call("core.read", target="first.txt"), narrative,
                 question, call("core.read", target="second.txt"), DONE]
    with Scenario(root) as scenario:
        workspace = scenario.workspace
        for name in ("first.txt", "second.txt"):
            (workspace / name).write_text(name, encoding="utf-8")
        scenario.responses.extend(responses)
        requests = scenario.requests
        question_result = scenario.json("run", "--message", "Read first.txt, then ask me which file to read next.",
            "--instruction-role", "system", "--response-mode", response_mode, "--context-tokens", "32768",
            "--max-iterations", "8", "--max-tool-steps", "4", code=3)
        assert question_result["reason"] == "awaiting_user" and question_result["action"] == "awaiting_user", question_result
        assert len(requests) == 3, "The question must stop model generation"
        pending = question_result["userInput"]
        questions = pending["QuestionSet"]
        answers = root / "answers.json"
        answers.write_text(json.dumps({"runId": pending["RunId"], "questionSetId": questions["questionSetId"],
            "answers": [{"questionId": questions["questions"][0]["id"],
                "optionIds": [questions["questions"][0]["options"][0]["id"]], "freeText": "Read second.txt."}]}))
        final = scenario.json("answer", "--session", question_result["SessionId"], "--answers-file", str(answers))
        assert final["reason"] == "model_finish" and final["ToolCounts"]["ReadOk"] == 1, final
        assert len(requests) == len(responses)
        for request in requests:
            assert not any((message.get("content") or "").startswith("RUNTIME_FEEDBACK:")
                           for message in request["messages"]), "Obsolete feedback must not be injected"
            if response_mode == "json_schema":
                schema = request["response_format"]["json_schema"]
                assert schema["name"] == "rnassistant_conversation_response_v8", schema["name"]
                assert {branch["properties"]["action"]["const"] for branch in schema["schema"]["properties"]["response"]["anyOf"]} == {"execute", "reflection", "finish"}
        original = requests[1]["messages"]
        repaired = requests[2]["messages"]
        assert repaired[:-1] == original
        repair = message_body(repaired[-1])
        assert repair["type"] == "format_repair" and repair["dispatched"] is False
        rejected = json.loads(repair["rejected_response"]["content"])
        assert rejected.get("response", rejected) == narrative
        assert [call["name"] for call, _ in tool_pairs(requests[3])] == ["core.read", "core.ask"]
        followup = json.dumps(requests[3]["messages"])
        assert "Which file should I read next?" in followup and "Read second.txt." in followup, followup
        assert "I will read the next file." not in followup, "Rejected continue cannot enter accepted history"
        for name in ("first.txt", "second.txt"):
            assert (workspace / name).read_text(encoding="utf-8") == name
        print(f"PASS turn decisions: {response_mode}")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="rna-turn-decisions-") as temporary:
        for response_mode in ("json_schema", "json_object"):
            run_case(Path(temporary) / response_mode, response_mode)
