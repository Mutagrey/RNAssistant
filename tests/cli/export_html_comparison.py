"""Export local, synchronized recordings and immutable results without the test profiles."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

from html_comparison import ROOT


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def video(source, destination, label):
    destination.mkdir(parents=True, exist_ok=True)
    target = destination / "run.mp4"
    shutil.copyfile(source / "run.mp4", target)
    duration = float(subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "format=duration",
                                               "-of", "csv=p=0", target], text=True))
    return dict(label=label, start=read(source / "capture/start.json")["epochMs"], duration=duration)


def export(run, target, label):
    item = video(run, target, label)
    item["turns"] = []
    item["requests"] = len(read(run / "budget.json")["requests"])
    item["exhausted"] = read(run / "budget.json")["exhausted"]
    item["settings"] = read(run / "settings-used.json")
    for turn in (1, 2):
        folder = run / f"turn-{turn}"
        if not (folder / "result.json").exists():
            break
        result = read(folder / "result.json")
        row = dict(status=result["status"], start=result["started"], outcome=result.get("outcome"))
        if "sha256" in result:
            data = (folder / "index.html").read_bytes()
            if hashlib.sha256(data).hexdigest() != result["sha256"]:
                raise ValueError("Revision changed in " + str(folder))
            row["sha256"] = result["sha256"]
            (target / f"v{turn}.html").write_bytes(data)
            if (folder / "checks.json").exists():
                checks = read(folder / "checks.json")
                if checks["sha256"] != row["sha256"]:
                    raise ValueError("Stale checks in " + str(folder))
                row["passed"] = sum(c["ok"] and c["decimals"] for c in checks["checks"])
                row["expected"] = 11 if turn == 1 else 21
                row["fits"] = checks["fits"]
                row["issues"] = bool(checks["errors"] or checks["blocked"] or not checks.get("complete"))
                shutil.copyfile(folder / "checks.json", target / f"checks-{turn}.json")
        if (folder / "result.png").exists():
            shutil.copyfile(folder / "result.png", target / f"v{turn}.png")
        item["turns"].append(row)
    shutil.copyfile(run / "prompts.json", target / "prompts.json")
    item["peers"] = []
    for index, peer in enumerate(sorted(run.glob("participant-*")), 1):
        recording = video(peer, target / peer.name, f"Помощник {index}")
        snapshots = sorted(peer.glob("turn-*.json"))
        if snapshots:
            recording["status"] = read(snapshots[-1])["status"]
        item["peers"].append(recording)
    return item


def mosaic(output, filename, sources, font):
    """Align three unmodified timelines. Black precedes discovery, last frame holds after completion."""
    command = ["ffmpeg", "-nostdin", "-loglevel", "error"]
    filters = []
    duration = max(offset + item["duration"] for _, item, offset in sources)
    for index, (directory, item, offset) in enumerate(sources):
        command.extend(["-i", str(directory / "run.mp4")])
        width, height, bar = (1920, 1080, 72) if index == 0 else (960, 540, 36)
        label = item["label"]
        filters.append(
            f"[{index}:v]trim=start={max(0, -offset)},setpts=PTS-STARTPTS,scale={width}:{height},"
            f"tpad=start_duration={max(0, offset)}:stop_mode=clone:stop_duration={duration},"
            f"pad=iw:ih+{bar}:0:{bar}:color=0x172433,"
            f"drawtext=fontfile='{font}':text='{label}':fontcolor=white:fontsize={int(bar * .58)}:x=18:y=({bar}-text_h)/2[v{index}]")
    filters.append("[v1][v2]vstack[right];[v0][right]hstack[all]")
    subprocess.run(command + ["-filter_complex", ";".join(filters), "-map", "[all]", "-t", str(duration),
                              "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p",
                              "-movflags", "+faststart", str(output / filename)], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--video-font", type=Path, help="Also render synchronized MP4s with this Cyrillic font")
    for key in ("plain", "solo", "team", "directed"):
        parser.add_argument("--" + key, type=Path, required=key != "directed")
    args = parser.parse_args()
    labels = dict(plain="Обычный чат", solo="Один агент", team="Свободная команда", directed="Проверка с помощниками")
    runs = {key: getattr(args, key).resolve() for key in labels if getattr(args, key)}
    profiles = [read(run.parent / "manifest.json") for run in runs.values()]
    for key in ("model", "digest", "runtime", "web", "context", "maxOutputTokens", "temperature", "topP", "manual"):
        if any(profile[key] != profiles[0][key] for profile in profiles):
            raise ValueError("Different comparison settings for " + key)
    for key, profile in zip(runs, profiles):
        if bool(profile.get("directed")) != (key == "directed"):
            raise ValueError("Separate the explicitly delegated run")
        if key != "directed" and (profile["prompts"] != profiles[0]["prompts"] or
                                  profile["agentPerTurn"] != profiles[0]["agentPerTurn"]):
            raise ValueError("Different prompts or turn limits")
    args.output.mkdir(parents=True)
    data = dict(model=profiles[0]["model"], context=profiles[0]["context"], output=profiles[0]["maxOutputTokens"],
                manual=profiles[0]["manual"], runs={})
    for key, run in runs.items():
        data["runs"][key] = export(run, args.output / key, labels[key])
    if args.video_font:
        font = args.video_font.resolve(strict=True)
        comparison = []
        for key in ("team", "plain", "solo"):
            item = data["runs"][key]
            offset = (item["start"] - item["turns"][0]["start"]) / 1000 + 2
            comparison.append((args.output / key, item, offset))
        mosaic(args.output, "comparison.mp4", comparison, font)
        team = data["runs"].get("directed")
        if team and len(team["peers"]) == 2:
            directory = args.output / "directed"
            sources = [(directory, team, 0)]
            for index, peer in enumerate(team["peers"], 1):
                sources.append((directory / f"participant-{index}", peer, (peer["start"] - team["start"]) / 1000))
            mosaic(args.output, "agents.mp4", sources, font)
    template = (ROOT / "tests/web/html-comparison-viewer.html").read_text(encoding="utf-8")
    payload = json.dumps(data, ensure_ascii=False).replace("<", "\\u003c")
    (args.output / "index.html").write_text(template.replace("/* RUN_DATA */ null", payload), encoding="utf-8")


if __name__ == "__main__":
    main()
