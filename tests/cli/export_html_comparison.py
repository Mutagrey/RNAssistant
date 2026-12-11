"""Export local, synchronized recordings and immutable results without the test profiles."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import secrets
import shutil
import subprocess

from html_comparison import MODES, ROOT, VISUAL_TASKS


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
        row = dict(status=result["status"], start=result["started"], end=result["ended"], outcome=result.get("outcome"))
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


def blind_view(output, runs, data):
    order_file = runs["plain"].parent / "blind-order.json"
    if not order_file.exists():
        order = secrets.SystemRandom().sample(["plain", "solo", "team"], 3)
        with order_file.open("x", encoding="utf-8") as handle:
            json.dump(order, handle)
    order = read(order_file)
    if sorted(order) != ["plain", "solo", "team"]:
        raise ValueError("Invalid blind order")
    available, recordings = {}, {}
    for letter, key in zip("ABC", order):
        destination = output / "blind" / letter
        destination.mkdir(parents=True)
        available[letter] = []
        recordings[letter] = []
        data["runs"][key]["letter"] = letter
        for version in (1, 2):
            source = output / key / f"v{version}.html"
            available[letter].append(source.exists())
            if source.exists():
                shutil.copyfile(source, destination / source.name)
            review = runs[key] / f"turn-{version}" / "review"
            recorded = (review / "play.mp4").is_file()
            recordings[letter].append(recorded)
            if recorded:
                observation = read(review / "observations.json")
                if not source.exists() or observation["sha256"] != hashlib.sha256(source.read_bytes()).hexdigest():
                    raise ValueError("Gameplay was recorded from a different revision")
                shutil.copyfile(review / "play.mp4", destination / f"play-v{version}.mp4")
                shutil.copyfile(review / "observations.json", destination / f"observations-v{version}.json")
                if data["case"] == "field-year" and (review / "public-route.json").exists():
                    shutil.copyfile(review / "public-route.json", destination / f"route-v{version}.json")
                if data["case"] == "paint-editor":
                    for state in ("drawing", "hidden", "restored"):
                        image = review / (state + "-export.png")
                        if image.exists():
                            shutil.copyfile(image, destination / f"{state}-v{version}.png")
    template = (ROOT / "tests/web/visual-blind.html").read_text(encoding="utf-8")
    payload = dict(title=data["visual"]["title"], versions=data["visual"]["versions"], available=available,
                   recordings=recordings, case=data["case"])
    questions = VISUAL_TASKS[data["case"]]["questions"]
    with (output / "score.csv").open("w", encoding="utf-8-sig", newline="") as handle:
        sheet = csv.writer(handle)
        sheet.writerow(["Зритель", "Версия", "Вариант", "Действие", "Баллы от 0 до 2", "Секунд", "Ошибок", "Наблюдение"])
        for version in (1, 2):
            for letter in "ABC":
                sheet.writerows([["", version, letter, question, "", "", "", ""] for question in questions])
    (output / "index.html").write_text(template.replace("/* TRIAL */ null", json.dumps(payload, ensure_ascii=False)),
                                      encoding="utf-8")


def gameplay_comparison(output, font):
    """Two short real-time excerpts aligned to the observed start and replay clicks."""
    command = ["ffmpeg", "-nostdin", "-loglevel", "error"]
    filters = []
    chapters = [("start", "Старт"), ("up-replay", "После нажатия «Повтор»")]
    for chapter, (action, title) in enumerate(chapters):
        for column, letter in enumerate("ABC"):
            folder = output / "blind" / letter
            path = folder / "observations-v2.json"
            if not path.exists():
                return
            event = next((e for e in read(path)["actions"] if e["action"] == action), None)
            if event is None:
                return
            command.extend(["-ss", str(event["ms"] / 1000), "-t", "7", "-i", str(folder / "play-v2.mp4")])
            index = chapter * 3 + column
            filters.append(f"[{index}:v]scale=768:480,fps=25,pad=iw:ih+38:0:38:color=0x142027,"
                           f"drawtext=fontfile='{font}':text='{letter}  ·  {title}':fontsize=22:fontcolor=white:x=12:y=5[v{index}]")
        first = chapter * 3
        filters.append(f"[v{first}][v{first+1}][v{first+2}]hstack=inputs=3[chapter{chapter}]")
    filters.append("[chapter0][chapter1]concat=n=2:v=1:a=0[final]")
    subprocess.run(command + ["-filter_complex", ";".join(filters), "-map", "[final]", "-an", "-c:v", "libx264",
                              "-crf", "19", "-preset", "veryfast", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                              str(output / "gameplay-comparison.mp4")], check=True)


def field_comparison(output, font):
    command = ["ffmpeg", "-nostdin", "-loglevel", "error"]
    filters, segments = [], []
    for index, letter in enumerate("ABC"):
        directory = output / "blind" / letter
        log = directory / "observations-v2.json"
        if not log.exists():
            return
        review = read(log)
        frames = {frame["name"]: frame["ms"] / 1000 for frame in review["frames"]}
        states = {"july", "summer", "applied", "returned"}
        if (review.get("observationError") or not states.issubset(frames) or
                any(item.split(":", 1)[0] in states for item in review["missing"])):
            return
        start, end = max(0, frames["july"] - 0.50), frames["returned"] + 0.38
        clip = directory / "play-v2.mp4"
        command.extend(["-ss", str(start), "-t", str(end - start), "-i", str(clip)])
        label = f"{letter}   ·   Июль, летний лимит и перенос водоизоляции"
        filters.append(f"[{index}:v]setpts=2.5*(PTS-STARTPTS),pad=iw:ih+44:0:44:color=0x172433,"
                       f"drawtext=fontfile='{font}':text='{label}':fontsize=22:fontcolor=white:x=16:y=9[v{index}]")
        segments.append(dict(letter=letter, source=clip.relative_to(output).as_posix(),
                             start=start, end=end, playbackSpeed=0.4))
    filters.append("[v0][v1][v2]concat=n=3:v=1:a=0[all]")
    subprocess.run(command + ["-filter_complex", ";".join(filters), "-map", "[all]", "-an", "-c:v", "libx264",
                              "-preset", "veryfast", "-crf", "21", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                              str(output / "field-review.mp4")], check=True)
    (output / "field-review.json").write_text(json.dumps(segments, indent=2), encoding="utf-8")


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
    parser.add_argument("--artist", type=Path, help="Add the separate recorded RNAssistant attempt in an existing editor")
    for key in ("plain", "solo", "team", "directed"):
        parser.add_argument("--" + key, type=Path, required=key != "directed")
    args = parser.parse_args()
    labels = dict(plain="Обычный чат", solo="Один агент", team="Свободная команда", directed="Проверка с помощниками")
    runs = {key: getattr(args, key).resolve() for key in labels if getattr(args, key)}
    profiles = [read(run.parent / "manifest.json") for run in runs.values()]
    for key in ("case", "model", "digest", "runtime", "web", "context", "maxOutputTokens", "temperature", "topP", "manual"):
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
    case = profiles[0]["case"]
    if case in VISUAL_TASKS:
        data["case"] = case
        data["visual"] = {key: VISUAL_TASKS[case][key] for key in ("title", "versions", "hint")}
        blind_view(args.output, runs, data)
    if args.artist:
        source = read(args.artist / "source.json")
        if (case != "paint-editor" or source["fromCase"] != case or
                source["sourceMode"] not in MODES or source["version"] not in (1, 2)):
            raise ValueError("The browser drawing requires a captured editor")
        editor = args.output / source["sourceMode"] / f"v{source['version']}.html"
        if not editor.is_file() or hashlib.sha256(editor.read_bytes()).hexdigest() != source["sha256"]:
            raise ValueError("Different source editor used in the drawing attempt")
        budget = read(args.artist / "budget.json")
        outcome = read(args.artist / "profile/outcome.json")
        data["artist"] = dict(requests=len(budget["requests"]), reason=outcome.get("reason"), outcome=outcome.get("outcome"),
                              sourceSha256=source["sha256"], sourceUnchanged=budget["sourceUnchanged"])
        shutil.copyfile(args.artist / "profile/run.mp4", args.output / "artist.mp4")
        (args.output / "artist.json").write_text(json.dumps(data["artist"], ensure_ascii=False, indent=2), encoding="utf-8")
    if args.video_font:
        font = args.video_font.resolve(strict=True)
        if case == "geo-game":
            gameplay_comparison(args.output, font)
        elif case == "field-year":
            field_comparison(args.output, font)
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
    page = "recordings.html" if "visual" in data else "index.html"
    (args.output / page).write_text(template.replace("/* RUN_DATA */ null", payload), encoding="utf-8")


if __name__ == "__main__":
    main()
