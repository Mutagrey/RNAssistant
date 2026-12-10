"""Scripted public patch errors survive model delivery, presentation and restart."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory

from cli_scenario import Scenario
from conversation_transport import tool_receipts
from read_acceptance_context_smoke import call, DONE


def main():
    with TemporaryDirectory(prefix="rna-patch-diagnostics-") as folder, Scenario(Path(folder)) as scenario:
        target = scenario.workspace / "b.txt"
        original = "head\nrepeat\nmiddle\nrepeat\nend"
        target.write_text(original)
        edit = {"old": "repeat", "new": "updated"}
        fixed = dict(edit, anchors_before=["middle"])
        scenario.responses.extend([
            call("core.read", target=target.name),
            call("core.patch", targets=[{"target": target.name, "edits": [edit]}]),
            call("core.patch", targets=[{"target": target.name, "edits": [fixed]}]),
            DONE,
        ])
        pending = scenario.json("run", "--message", "Report the ambiguous edit, then apply the corrected patch.",
                                "--max-iterations", "7", "--max-tool-steps", "10", code=3)
        requests = scenario.requests
        assert pending["pendingTool"] == "core.patch", pending
        failure = tool_receipts(requests[2])[-1]
        assert failure["name"] == "core.patch" and failure["status"] == "error", failure
        batch = failure["data"]
        assert batch["phase"] == "preparation" and not batch["writeStarted"] and not batch["partial"], batch
        assert [t["status"] for t in batch["targets"]] == ["Rejected"], batch
        diagnostic = batch["targets"][0]["diagnostic"]
        assert diagnostic["edit"] == 1 and diagnostic["code"] == "ambiguous_context" and diagnostic["nextAction"] == "refine_context", diagnostic
        assert [c["line"] for c in diagnostic["candidates"]] == [2, 4], diagnostic
        assert target.read_text() == original
        resumed = scenario.cli("approve", "--session", pending["SessionId"], "--pending", pending["pendingId"],
                               "--no-interactive")
        for text in ["Edit 1: ambiguous_context", "Next: refine_context", "Candidate line 2: repeat",
                     "Candidate line 4: repeat", "Rejected: b.txt; write started: False"]:
            assert text in resumed.stdout, (text, resumed.stdout)
        presentation = scenario.json("inspect", "--session", pending["SessionId"])["Presentation"]
        patch_rows = [f for f in presentation["Files"] if f["ToolId"] == "core.patch"]
        assert len(patch_rows) == 2, patch_rows
        assert patch_rows[0]["Targets"][0]["diagnostic"] == diagnostic, patch_rows
        assert target.read_text() == "head\nrepeat\nmiddle\nupdated\nend"
        assert "rna://" not in json.dumps(requests), "runtime identities leaked to the model"
        print("PASS patch diagnostics: actual model request, preflight target statuses, CLI text and restart presentation")


if __name__ == "__main__":
    main()
