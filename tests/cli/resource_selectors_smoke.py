"""Workspace selector schemas and exact admission through the production CLI."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_transport import message_body, schema_branches, tool_pairs, tool_schemas
from read_acceptance_context_smoke import DONE, call, read_progress
from skills_runtime_smoke import install


def run_case(root):
    with Scenario(root) as scenario:
        workspace, state = scenario.workspace, root / "state"
        (workspace / "nested").mkdir(parents=True)
        (workspace / "notes.txt").write_text("ROOT_FILE_BYTES")
        (workspace / "nested" / "other.txt").write_text("NESTED_FILE_BYTES")
        draft = install(state, "common.example", "Common", "SKILL_CORE_BYTES")
        (draft.parent / "references").mkdir()
        (draft.parent / "references" / "details.md").write_text("SKILL_REFERENCE_BYTES")
        requests = scenario.requests
        responses = [
            call("core.read", type="file", target="notes.txt", referencePath="notes.txt"),
            call("core.find", type=None, directory=None, query=None),
            call("core.find", type="skill", directory="nested"),
            call("core.find", type="skill", query=None),
            call("core.read", type="skill", target="common.example", referencePath=None),
            call("core.read", type="skill", target="common.example", referencePath="references/details.md"),
            call("core.find", directory="/"),
            call("core.read", type=None, target="notes.txt"),
            call("core.find", directory="."),
            call("core.find", directory="nested"),
            call("core.read", target="nested/other.txt"),
            DONE,
        ]

        scenario.responses.extend(responses)
        final = scenario.json("run", "--mode", "plan",
            "--message", "Discover files and skills and read both files and the published reference.",
            "--instruction-role", "system", "--response-mode", "json_schema",
            "--context-tokens", "32768", "--max-iterations", "16", "--max-tool-steps", "16",
            "--min-reads", "2", timeout=45)
        assert final["acceptance"] == "passed" and final["completeFileReads"] == 2, final
        assert len(requests) == len(responses)
        schema = requests[0]["response_format"]["json_schema"]["schema"]
        tools = tool_schemas(requests[0])
        for name, expected in (
                ("core.find", {"file": {"type", "directory", "query", "recursive", "includeGlobs", "excludeGlobs"},
                               "skill": {"type", "query"}, "plan": {"type", "query"}}),
                ("core.read", {"file": {"type", "target", "startLine", "lineCount"},
                               "skill": {"type", "target", "referencePath"},
                               "plan": {"type", "target", "representation", "version"}})):
            shapes = {}
            for branch in tools[name]:
                fields = branch["properties"]
                assert branch["additionalProperties"] is False and set(branch["required"]) == set(fields)
                selector, = schema_branches(schema, fields["type"])
                kinds = selector["enum"]
                assert kinds == (["file", None] if kinds[0] == "file" else [kinds[0]])
                shapes.setdefault(kinds[0], []).append(set(fields))
            assert {"attachment", "chat"} <= shapes.keys()
            for kind, keys in expected.items():
                assert keys in shapes[kind], (name, kind, shapes[kind])

        for invalid, repaired in ((0, 1), (2, 3)):
            assert requests[repaired]["messages"][:-1] == requests[invalid]["messages"]
            repair = message_body(requests[repaired]["messages"][-1])
            assert repair["type"] == "format_repair" and repair["dispatched"] is False
            assert repair["code"] == "invalid_arguments"
            rejected = json.loads(repair["rejected_response"]["content"])["response"]
            assert rejected == responses[invalid]
            assert read_progress(requests[repaired])["currentCompleteFileReads"] == 0
        for after_failure in (7, 9):
            _, failure = tool_pairs(requests[after_failure])[-1]
            assert failure["status"] == "error" and failure["data"]["code"] == "path_outside_mount"
            assert "omit directory" in failure["message"]
        for index, content in ((5, "SKILL_CORE_BYTES"), (6, "SKILL_REFERENCE_BYTES"),
                               (8, "ROOT_FILE_BYTES"), (11, "NESTED_FILE_BYTES")):
            _, receipt = tool_pairs(requests[index])[-1]
            assert receipt["status"] == "ok" and receipt["data"]["text"] == content
        assert read_progress(requests[6])["currentCompleteFileReads"] == 0
        assert read_progress(requests[-1])["currentCompleteFileReads"] == 2
        assert "rna://" not in json.dumps(requests)
        assert (workspace / "notes.txt").read_text() == "ROOT_FILE_BYTES"
        print("PASS resource selectors: closed file/skill/plan schemas, rejected cross-selectors, nullable defaults, "
              "unsafe roots rejected, relative discovery, exact file/skill reads and isolated evidence")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="rna-selectors-") as folder:
        run_case(Path(folder))
