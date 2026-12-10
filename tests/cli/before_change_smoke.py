"""Exercise original-page checks through the Workspace composer, real Chromium and a scripted model."""
import json
import os
from pathlib import Path
import tempfile

from cli_scenario import Scenario
from conversation_transport import message_body, runtime_metadata, tool_receipts
from read_acceptance_context_smoke import call, DONE
from system_pilot import workspace_chat


def original(request):
    context = next(m["content"] for m in request["messages"] if m["content"].startswith("# RUNTIME_CONTEXT"))
    return runtime_metadata(context)["beforeChange"][0]


def run(root, case):
    with Scenario(root) as model:
        files = {"index.html": '<script src="app.js"></script>', "app.js": 'throw Error("original defect")',
                 "other.html": "<title>Other</title>"}
        if case == "interactive":
            fixture = Path(__file__).parent / "fixtures/counter-repair"
            files = {path.name: path.read_text() for path in fixture.iterdir() if path.is_file()}
        for name, text in files.items():
            (model.workspace / name).write_text(text)
        load = call("core.skills.load", id="skills.workspace.web.verify.repair")
        read = call("core.read", target="app.js")
        edit = call("core.write", target="app.js", content='document.title = "Fixed"')
        verify = call("web.verify", entryPath="index.html")
        if case == "diagnosis":
            model.responses.extend([dict(load, after_change="read_then_verify"),
                                    read, call("web.verify", entryPath="other.html", before_change="index.html"), edit, verify, edit, read, verify, DONE])
        elif case == "interactive":
            page = "Browser page: workspace"
            click = call("browser.click", target=page, name="Плюс", expect={"kind": "text", "value": "1"})
            invalid_wait = call("browser.click", target=page, name="Плюс",
                                expect={"kind": "text", "value": "1", "timeoutMs": 5000})
            edit = call("core.patch", targets=[{"target": "app.js", "edits": [{"old": "count += increment", "new": "count += 1"}]}])
            model.responses.extend([dict(load, before_change="index.html"), read,
                                    call("html.project.register", entryPath="index.html", members=sorted(files)),
                                    call("core.find", type="browser", query="index.html"),
                                    call("browser.open", target="Browser source: workspace · working · index.html"),
                                    click, edit, click, call("browser.reload", target=page), invalid_wait, click,
                                    call("browser.close", target=page), DONE])
        else:
            partial = dict(DONE, assessment="partially_satisfied", message="The original page check was missed.")
            model.responses.extend([load, read, edit, dict(verify, before_change="index.html"), DONE, partial, partial])

        env = dict(os.environ, RNA_BASE_URL=model.env["RNA_BASE_URL"] + "/v1", RNA_MODEL="scripted",
                   RNA_RESPONSE_MODE="json_object", RNA_INSTRUCTION_ROLE="developer", RNA_CONTEXT_TOKENS="32768")
        env.pop("RNA_API_KEY", None)
        task = "Check the original page in the browser first. Fix app.js and check the page again."
        if case == "interactive":
            task = "Try the plus button in Browser, repair the counter, reload the same tab, verify the click and close the tab."
        if case == "diagnosis":
            task += " Reread the saved file before the final check."
        ok = workspace_chat(root, env, task, files, expected_outcome="partial" if case == "late" else "completed",
                            expect_browser_closed=case == "interactive")
        assert ok, ((root / "output.log").read_text()[-600:], model.errors)
        end = json.loads((root / "demo/outcome.json").read_text())["acceptance"]
        requests = model.requests
        if case == "late":
            assert original(requests[4])["state"] == "missed"
            feedback = json.loads(requests[5]["messages"][-1]["content"])
            assert feedback["code"] == "workspace_acceptance_unmet" and "first edit" in feedback["reason"]
            assert end["State"] == "Failed" and end["BeforeChangeIssue"]
        else:
            assert end["State"] == "Passed" and end["VerifiedFileChanges"] == 1
            assert end["BeforeChange"][0]["EditCallId"]
            check = original(requests[-1])
            assert check["state"] == "historical" and check["evidence"]
            if case == "diagnosis":
                # Replay the misplaced field seen in a live json_object response.
                # The accepted history must contain the canonical decision without a repair turn.
                decisions = [message_body(m) for m in requests[3]["messages"] if m["role"] == "assistant"]
                assert decisions[-1]["before_change"] == "index.html"
                assert decisions[-1]["tool_calls"][0]["arguments"] == {"entryPath": "other.html"}
                assert original(requests[3])["state"] == "pending"
                refusal = tool_receipts(requests[4], historical=True)[-1]
                assert refusal["status"] == "error" and "Before editing" in refusal["message"], refusal
                assert original(requests[5])["state"] == "observed" and check["result"] == "page_error"
                assert end["VerifiedWebSnapshot"] and end["PendingChangedFileReads"] == []
            else:
                context = next(m["content"] for m in requests[0]["messages"] if m["content"].startswith("# RUNTIME_CONTEXT"))
                assert "`browser.open` — {target} — Exact Browser source" in context and "### browser.open\n" not in context
                assert "timeoutMs?:integer[0..2000]" in context
                assert len(requests) == 13, "Only the deliberately invalid timeout requires a correction"
                correction = message_body(requests[10]["messages"][-1])
                assert correction["code"] == "invalid_arguments" and correction["dispatched"] is False
                assert "$.expect.timeoutMs" in correction["error"] and "2000" in correction["error"]
                opened = tool_receipts(requests[5], historical=True)[-1]
                assert opened["data"]["entryPath"] == "index.html" and check["evidence"] == opened["evidence"]
                actions = [(r["name"], r["status"], (r.get("data") or {}).get("code"))
                           for r in tool_receipts(requests[-1], historical=True)
                           if r.get("name") in ("browser.click", "browser.reload", "browser.close")]
                assert actions == [("browser.click", "error", "postcondition_not_met"),
                                   ("browser.click", "error", "repeated_tool_failure"),
                                   ("browser.reload", "ok", "browser_navigation_verified"),
                                   ("browser.click", "ok", "browser_verified"),
                                   ("browser.close", "ok", "browser_page_closed")], actions
        print("PASS Workspace original page", case)


def confirmation_drift(root):
    # Separate production processes exercise resume. The stylesheet changes
    # while the model's proposed script edit is awaiting user confirmation.
    with Scenario(root) as model:
        model.env.pop("RNA_BROWSER_EXECUTABLE")
        model.env["RNA_CONTEXT_TOKENS"] = "65536"
        (model.workspace / "index.html").write_text('<link rel="stylesheet" href="style.css"><script src="app.js"></script>')
        script = model.workspace / "app.js"
        script.write_text('document.title = "Original"')
        style = model.workspace / "style.css"
        style.write_text("body { color: black }")
        verify = call("web.verify", entryPath="index.html")
        edit = call("core.patch", targets=[{"target": "app.js", "edits": [{"old": "Original", "new": "Fixed"}]}])
        model.responses.extend([dict(call("core.skills.load", id="skills.workspace.web.verify.repair"), before_change="index.html"),
                                call("core.read", target="app.js"), verify, edit, verify, edit, DONE])
        waiting = model.json("run", "--message", "Check the original page in the browser, then change its title to Fixed.",
                             "--response-mode", "json_schema", "--auto-confirm", "off", code=3, timeout=60)
        assert '"before_change"' in json.dumps(model.requests[0]["response_format"]["json_schema"])

        def approve(pending, code):
            return model.json("approve", "--session", pending["SessionId"], "--pending", pending["pendingId"],
                              "--response-mode", "json_schema", code=code, timeout=60)

        assert waiting["pendingTool"] == "web.verify"
        edit_pending = approve(waiting, 3)
        assert edit_pending["pendingTool"] == "core.patch"
        style.write_text("body { color: blue }")
        again = approve(edit_pending, 3)
        assert "Original" in script.read_text() and again["pendingTool"] == "web.verify"
        assert original(model.requests[4])["state"] == "pending"
        confirmed = approve(again, 3)
        assert confirmed["pendingTool"] == "core.patch"
        result = approve(confirmed, 0)
        assert result["acceptance"] == "passed" and result["verifiedFileChanges"] == 1
        assert original(model.requests[-1])["evidence"] == original(model.requests[5])["evidence"]
        assert original(model.requests[-1])["evidence"] != original(model.requests[3])["evidence"]
        print("PASS changed dependency during confirmation and restart")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="rna-before-change-") as directory:
        for name in ("diagnosis", "interactive", "late"):
            run(Path(directory) / name, name)
        confirmation_drift(Path(directory) / "confirmation")
