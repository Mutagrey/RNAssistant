"""Published skills through the production CLI/compiler; scripted contract evidence."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_transport import tool_pairs
from read_acceptance_context_smoke import call, DONE, read_progress


def install(state, skill_id, host, body, enabled=True):
    folder = state / "skills" / host.lower() / skill_id
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / "SKILL.md"
    path.write_text(f"---\nid: {skill_id}\nhost: {host}\nname: {skill_id}\n"
                    f"description: Fixture {skill_id}\nversion: 1.0.0\n"
                    f"enabled: {str(enabled).lower()}\n---\n\n{body}", encoding="utf-8")
    return path


def run_case(root):
    with Scenario(root) as scenario:
        workspace, state = scenario.workspace, root / "state"
        (workspace / "common.example").write_text("ORIGINAL_FILE_BYTES")
        (workspace / "SKILL.md").write_text("WORKSPACE_FILE_IS_NOT_INSTALLED_INSTRUCTIONS")
        draft = install(state, "common.example", "Common", "PUBLISHED_CORE_MARKER")
        refs = draft.parent / "references"
        refs.mkdir()
        reference = refs / "details.md"
        reference.write_text("PUBLISHED_REFERENCE_MARKER")
        install(state, "workspace.extra", "Workspace", "WORKSPACE_HOST_BODY")
        install(state, "excel.hidden", "Excel", "OFFICE_ONLY_BODY")
        install(state, "common.disabled", "Common", "DISABLED_BODY", enabled=False)
        install(state, "skills.workspace.files", "Common", "SHADOWED_BUILTIN_BODY")
        requests = scenario.requests
        responses = [
            call("core.find", type="skill"),
            call("core.read", type="skill", target="skills.workspace.files"),
            call("core.read", type="skill", target="common.example"),
            # A skill with the same semantic name does not authorize a file edit.
            call("core.write", target="common.example", content="UNSAFE_REPLACEMENT"),
            call("core.read", type="skill", target="common.example", referencePath="references/details.md"),
            call("core.read", type="skill", target="workspace.extra"),
            call("core.write", target="app.txt", content="first"),
            call("core.read", target="app.txt"),
            call("core.patch", targets=[{'target': 'app.txt', 'edits': [{'old': 'first', 'new': 'fixed'}]}]),
            call("core.read", target="app.txt"),
            DONE,
            # Separate-process continuation reads the same committed publication,
            # despite removal of the authoring package after its first capture.
            call("core.read", type="skill", target="common.example"),
            call("core.read", type="skill", target="common.example", referencePath="references/details.md"),
            DONE,
        ]

        def change_draft():
            if len(requests) == 1:
                draft.write_text(draft.read_text().replace("PUBLISHED_CORE_MARKER", "UNPUBLISHED_CORE_DRIFT"))
                reference.write_text("UNPUBLISHED_REFERENCE_DRIFT")

        scenario.before_response = change_draft
        scenario.responses.extend(responses)

        def run(*extra, iterations="16", code=0):
            return scenario.json("run", "--message", "Use installed instructions to create, repair and read app.txt.",
                "--auto-confirm", "on", "--context-tokens", "32768", "--max-iterations", iterations,
                "--max-tool-steps", "16", "--min-reads", "1", *extra, code=code, timeout=60)

        def text_at(index):
            return "\n".join(message.get("content") or "" for message in requests[index]["messages"])

        final = run("--expect-files", "app.txt", "--min-writes", "2")
        assert final["reason"] == "model_finish" and final["completeFileReads"] == 1, final
        assert len(requests) == 11, len(requests)
        assert (workspace / "app.txt").read_text() == "fixed"
        assert (workspace / "common.example").read_text() == "ORIGINAL_FILE_BYTES"
        initial = text_at(0)
        for target in ("skills.workspace.files", "common.example", "workspace.extra"):
            assert target in initial, target
        for hidden in ("PUBLISHED_CORE_MARKER", "WORKSPACE_HOST_BODY", "OFFICE_ONLY_BODY", "DISABLED_BODY",
                       "SHADOWED_BUILTIN_BODY", "WORKSPACE_FILE_IS_NOT_INSTALLED_INSTRUCTIONS", "excel.hidden", "common.disabled"):
            assert hidden not in initial, hidden
        assert "PUBLISHED_CORE_MARKER" not in text_at(1), "Discovery must remain metadata-only"
        assert "PUBLISHED_CORE_MARKER" in text_at(3)
        assert "references/details.md" in text_at(3), "Reference metadata was lost in projection"
        assert "source_observation_required" in text_at(4), "Skill read granted file write authority"
        assert "PUBLISHED_REFERENCE_MARKER" in text_at(5)
        for index, request in enumerate(requests):
            assert read_progress(request)["currentCompleteFileReads"] == (1 if index in (8, 10) else 0), index
        accepted, receipt = tool_pairs(requests[3])[-1]
        assert accepted == {"name": "core.read", "arguments": {"type": "skill", "target": "common.example"}}
        assert receipt["status"] == "ok"
        draft.unlink()
        reference.unlink()
        again = run("--session", final["SessionId"], iterations="3", code=5)
        assert again["completeFileReads"] == 0 and again["acceptance"] == "failed", again
        assert len(requests) == len(responses)
        for index, marker in ((12, "PUBLISHED_CORE_MARKER"), (13, "PUBLISHED_REFERENCE_MARKER")):
            _, result = tool_pairs(requests[index])[-1]
            assert result["status"] == "ok" and marker in result["data"]["text"]
        assert read_progress(requests[-1])["currentCompleteFileReads"] == 0
        assert "rna://" not in json.dumps(requests), "Runtime references leaked into model context"
        assert "UNPUBLISHED_CORE_DRIFT" not in json.dumps(requests)
        assert "UNPUBLISHED_REFERENCE_DRIFT" not in json.dumps(requests)
        for read_only in (False, True):
            skill_id = "skills.workspace.files" if read_only else "skills.workspace.web.verify.repair"
            scenario.responses.extend([call("core.tools.search", query=skill_id),
                                       call("core.skills.load", id=skill_id), DONE])
            run(*(["--mutation-policy", "deny"] if read_only else []), iterations="3", code=5)
            # Discovery retains unavailable metadata. Admission owns capability refusal.
            context = requests[-1]["messages"][1]["content"]
            for skill in ("skills.workspace.files", "skills.workspace.web.verify.repair"):
                assert f"`{skill}` (skill)" in context
            assert f"`{skill_id}` (skill) — Unavailable." in requests[-3]["messages"][1]["content"]
            _, search = tool_pairs(requests[-2])[-1]
            entry = next(item for item in search["data"]["items"] if item["id"] == skill_id)
            assert "Required tool unavailable" in entry["unavailableReason"]
            _, refusal = tool_pairs(requests[-1])[-1]
            assert refusal["status"] == "error" and refusal["data"]["code"] == "skill_unavailable"
            assert "Required tool unavailable" in refusal["message"]
            assert not any(message["content"].startswith("SELECTED_SKILL") for message in requests[-1]["messages"])
        print("PASS CLI skills: shared publication, metadata/body separation, host/enabled/shadow filtering, "
              "exact reference reads, v8 pair, no file authority/count, repair, process continuation and capability filtering")


if __name__ == "__main__":
    with TemporaryDirectory(prefix="rna-skills-") as directory:
        run_case(Path(directory))
