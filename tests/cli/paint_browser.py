"""Run the separate brush task in a recorded MockDemo chat, sharing the live request ledger."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess

from html_comparison import MODES, ROOT, digest
from pilot_relay import MODEL, model_limits, relay, save

TASK = ("Открой готовый редактор index.html в Browser. Нарисуй в нём мышью ночную буровую над водой: "
        "силуэт вышки, её огни и отражение. Исправь один из штрихов кнопкой отмены. "
        "Сохрани рисунок штатной кнопкой PNG. Мне важно увидеть работу кистью в редакторе. "
        "Оставь код редактора в исходном виде. Сообщи, что реально удалось нарисовать и сохранить.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Same directory and request slots as the authoring runs")
    parser.add_argument("turn", type=Path, help="Captured editor turn containing index.html and result.json")
    parser.add_argument("--series", required=True)
    parser.add_argument("--max-requests", type=int, required=True)
    parser.add_argument("--live", action="store_true", required=True)
    args = parser.parse_args()
    root, turn = args.directory.resolve(), args.turn.resolve()
    if Path(args.series).name != args.series or args.series in ("", ".", "..") or args.series.startswith("request-"):
        parser.error("Expected a fresh series name")
    manifest = json.loads((turn.parent.parent / "manifest.json").read_text())
    revision = json.loads((turn / "result.json").read_text())
    source = turn / "index.html"
    if (manifest["case"] != "paint-editor" or turn.parent.name not in MODES or
            turn.parent.parent.parent != root or digest(source) != revision.get("sha256")):
        parser.error("Expected an exact editor revision from this ledger")
    reserved = len(list(root.glob("request-*")))
    if args.max_requests <= reserved:
        parser.error("Shared request budget exhausted")
    run = root / args.series
    run.mkdir()
    fixture = run / "fixture"
    (fixture / "workspace").mkdir(parents=True)
    shutil.copyfile(source, fixture / "workspace/index.html")
    save(fixture / "task.json", dict(task=TASK, files=["index.html"]))
    save(run / "source.json", dict(sha256=revision["sha256"], fromCase=manifest["case"], sourceMode=turn.parent.name,
                                   version=revision["turn"], total=args.max_requests, reservedBefore=reserved))
    profile = run / "profile"
    context, output = model_limits()
    with relay(root, run, args.max_requests, total=args.max_requests) as server:
        env = dict(os.environ, RNA_RECORD_VIDEO="1", RNA_MODEL=MODEL,
                   RNA_BASE_URL=f"http://127.0.0.1:{server.server_port}/v1", RNA_CONTEXT_TOKENS=str(context),
                   RNA_MAX_OUTPUT_TOKENS=str(output))
        for key in ("RNA_API_KEY", "RNA_HISTORY_SECRET"):
            env.pop(key, None)
        code = None
        try:
            code = subprocess.run(["node", "tests/web/mock-live-chat.js", profile, fixture], cwd=ROOT, env=env).returncode
        finally:
            editor = profile / "workspace/index.html"
            same = editor.is_file() and digest(editor) == revision["sha256"]
            save(run / "budget.json", dict(requests=[s.name for s in server.slots], exhausted=server.exhausted,
                                           exit=code, sourceUnchanged=same))
    if not same or code != 0:
        raise SystemExit("Incomplete brush attempt. Original evidence retained.")


if __name__ == "__main__":
    main()
