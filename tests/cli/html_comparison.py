"""Two-turn MockDemo comparison. Only --live contacts the configured local Ollama."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import time

from conversation_v8_model_compare import model_digest
from pilot_relay import MODEL, TASK_SECONDS, model_limits, relay, save

ROOT = Path(__file__).resolve().parents[2]
DRIVER = ROOT / "tests/web/html-comparison.js"
MODES = ("plain", "solo", "team")
VISUAL_TASKS_FILE = Path(__file__).with_name("visual_tasks.json")
VISUAL_TASKS = json.loads(VISUAL_TASKS_FILE.read_text(encoding="utf-8"))
TASK = (
    """Сделай для совещания наглядную интерактивную схему «Баланс куста» в одном автономном HTML. Три скважины подают продукцию на общую установку. Покажи потоки, состояние каждой скважины и суточный итог по кусту. Данные в формате «нефть, т/сут / вода, м³/сут»:
101 — 60 / 30, 102 — 40 / 70, 103 — 20 / 50.
Вначале все работают. Сделай три кнопки с подписями «101», «102», «103» для остановки и повторного запуска. «Сброс» возвращает исходное состояние. После каждого действия обновляй схему и итог одной строкой в формате «Нефть 120 т/сут · Вода 150 м³/сут». Хочу видеть всё на одном экране без подключения к сети.""",
    """Доработай эту же схему. Установка теперь принимает максимум 90 м³ воды в сутки. При превышении одновременно сократи нефть и воду каждой работающей скважины пропорционально, умножив на 90 / суммарную воду. Показывай в итоговой строке фактические объёмы с точностью до десятых. Добавь кнопку «Лимит», чтобы сравнить с прежним режимом. При открытии и сбросе лимит включён. Сохрани все прежние кнопки. Подскажи на странице, какую одну скважину выгоднее остановить для максимума нефти при лимите, и покажи выигрыш относительно работы всех трёх."""
)
PLAIN = "Верни целиком один HTML-документ от <!doctype html> до </html>. Можно обернуть его одним блоком кода html. Просмотрщик сам откроет текст в браузере. Всё необходимое включи в документ."
AGENT = ("Сохрани автономный index.html в корне проекта. Достаточно проверить логику по коду. "
         "Открытие в браузере и проверку кнопок выполнит стенд отдельно. "
         "Если доступны помощники, реши, стоит ли поручить одному независимую проверку расчётов. "
         "Кратко сообщи результат по-русски.")


def prompts(mode, directed=False, case="cluster-v1"):
    if case != "cluster-v1":
        if directed:
            raise ValueError("Directed review is defined for cluster-v1 only")
        delivery = (PLAIN if mode == "plain" else
                    "Сохрани целый автономный документ в index.html в корне проекта. "
                    "Можешь использовать доступные возможности и проверять результат. Кратко сообщи, что удалось проверить.")
        spec = VISUAL_TASKS[case]
        if "promptSha256" in spec:
            source = (ROOT / spec["source"]).read_text(encoding="utf-8")
            tasks = re.findall(r"^```text\n(.*?)\n```$", source, re.MULTILINE | re.DOTALL)
            if [hashlib.sha256(task.encode()).hexdigest() for task in tasks] != spec["promptSha256"]:
                raise ValueError("The two public tasks differ from the frozen benchmark")
        else:
            tasks = spec["tasks"]
        return [task + "\n\n" + delivery for task in tasks]
    if directed:
        delivery = ("Запиши готовый index.html в корень проекта. Проверку кнопок в браузере проведёт стенд. "
                    "Дай краткий ответ по-русски.")
        return [TASK[0] + "\n\n" + delivery + " Первую версию сделай самостоятельно.",
                TASK[1] + "\n\n" + delivery +
                " Сразу поручи двум разным помощникам независимую проверку. Первый пусть посчитает оптимум "
                "и выигрыш по исходным данным. Второй пусть предложит граничные проверки кнопок и сброса. "
                "Передай каждому нужные условия. Им достаточно ответить тебе без изменения файлов. "
                "Сам реализуй страницу, дождись обоих ответов и учти их перед завершением."]
    return [text + "\n\n" + (PLAIN if mode == "plain" else AGENT) for text in TASK]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def fingerprint(files):
    hashes = {str(path.relative_to(ROOT)): digest(path) for path in sorted(files)}
    return hashlib.sha256(json.dumps(hashes).encode()).hexdigest()


class Admission:
    """The shared relay calls this under its reservation lock for every participant."""

    def __init__(self, run, mode, limit, tasks):
        self.run, self.mode, self.limit = run, mode, limit
        self.tasks = tasks
        self.output = model_limits()[1]
        self.turn = 0
        self.count = 0
        self.deadline = 0
        self.refusals = []

    def reject(self, reason):
        self.refusals.append(reason)
        raise ValueError(reason)

    def __call__(self, request):
        phase = self.run / "phase"
        try:
            turn = int(phase.read_text())
        except FileNotFoundError:
            turn = 0
        if turn not in (1, 2) or turn < self.turn or turn > self.turn + 1:
            self.reject("No active comparison turn")
        if turn != self.turn:
            self.turn, self.count = turn, 0
            self.deadline = time.monotonic() + TASK_SECONDS
        if time.monotonic() >= self.deadline or self.count >= self.limit:
            self.reject("Comparison turn budget exhausted")
        profile = {key: value for key, value in request.items() if key not in ("messages", "response_format")}
        expected = dict(model=MODEL, max_tokens=self.output, temperature=0, top_p=1, reasoning_effort="none",
                        stream=True, stream_options={"include_usage": True})
        if profile != expected:
            self.reject("Unexpected model settings")
        messages = request.get("messages", [])
        if self.mode == "plain":
            first, second = self.tasks
            expected_messages = [dict(role="user", content=first)]
            if turn == 2:
                previous = (self.run / "profile/plain/1/assistant.txt").read_bytes().decode("utf-8")
                expected_messages.extend([dict(role="assistant", content=previous), dict(role="user", content=second)])
            if "response_format" in request or messages != expected_messages:
                self.reject("Plain text history or capabilities changed")
        else:
            if request.get("response_format") != {"type": "json_object"}:
                self.reject("Expected the agent protocol")
            instructions = "\n".join(m["content"] for m in messages if m["role"] in ("developer", "system"))
            if self.mode == "solo" and "agents.spawn" in instructions:
                self.reject("Delegation exposed in solo")
            if self.count == 0:
                if messages[-1] != dict(role="user", content=self.tasks[turn - 1]):
                    self.reject("Unexpected root task")
                if self.mode == "team" and "agents.spawn" not in instructions:
                    self.reject("Delegation missing in team")
        self.count += 1
        return dict(turn=turn, number=self.count)


def run_mode(root, mode, limit, total, manual=False, port=11434, series=None, directed=False, case="cluster-v1"):
    run = (series or root) / mode
    run.mkdir()
    tasks = prompts(mode, directed, case)
    save(run / "prompts.json", tasks)
    cap = 1 if mode == "plain" else limit
    reserved = len(list(root.glob("request-*")))
    save(run / "budget-start.json", dict(seriesLimit=total, reserved=reserved, available=max(0, total - reserved),
                                         perTurn=cap))
    guard = Admission(run, mode, cap, tasks)
    context, output = model_limits()
    with relay(root, run, cap * 2, port, total=total, admit=guard) as server:
        env = dict(os.environ, RNA_MODEL=MODEL, RNA_BASE_URL=f"http://127.0.0.1:{server.server_port}/v1",
                   RNA_CONTEXT_TOKENS=str(context), RNA_MAX_OUTPUT_TOKENS=str(output), RNA_TURN_SECONDS=str(TASK_SECONDS),
                   RNA_COMPARISON_LEDGER=str(root), RNA_COMPARISON_LIMIT=str(total))
        for key in ("RNA_API_KEY", "RNA_HISTORY_SECRET"):
            env.pop(key, None)
        try:
            subprocess.run(["node", DRIVER, run, "manual" if manual else "automated"], cwd=ROOT, env=env, check=True)
        finally:
            with server.lock:
                guard.turn = 3
            save(run / "budget.json", dict(requests=[slot.name for slot in server.slots],
                                           refusals=guard.refusals, exhausted=server.exhausted))
    return not server.exhausted and json.loads((run / "capture-result.json").read_text())["complete"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("modes", nargs="+", choices=MODES)
    parser.add_argument("--live", action="store_true", required=True)
    parser.add_argument("--manual", action="store_true")
    parser.add_argument("--directed", action="store_true", help="Separate technical run requiring two helpers in turn two")
    parser.add_argument("--series", help="Fresh named series sharing the directory's request budget")
    parser.add_argument("--case", choices=["cluster-v1", *VISUAL_TASKS], default="cluster-v1")
    parser.add_argument("--per-turn", type=int, help="Optional shared cap for one agent turn (defaults to the series budget)")
    parser.add_argument("--max-requests", type=int, required=True)
    args = parser.parse_args()
    if args.per_turn is None:
        args.per_turn = args.max_requests
    if args.directed and (args.modes != ["team"] or args.case != "cluster-v1"):
        parser.error("--directed requires team alone in its own cluster-v1 series")
    if min(args.per_turn, args.max_requests) < 1:
        parser.error("Positive request limits required")
    root = args.directory.resolve()
    root.mkdir(parents=True, exist_ok=True)
    if args.series and (Path(args.series).name != args.series or args.series in (".", "..") or
                        args.series.startswith("request-")):
        parser.error("Expected one series directory name")
    series = root / args.series if args.series else root
    series.mkdir(exist_ok=True)
    binary = ROOT / "demo/RNAssistant.MockDemo/bin/Debug/net8.0/RNAssistant.MockDemo.dll"
    web = [path for path in (ROOT / "web").rglob("*") if path.is_file()]
    endpoint = "http://127.0.0.1:11434"
    context, output = model_limits()
    profile = dict(case=args.case, model=MODEL, endpoint=endpoint, digest=model_digest(endpoint, MODEL),
                   binary=digest(binary), runtime=fingerprint(binary.parent.glob("*.dll")), web=fingerprint(web),
                   driver=fingerprint([DRIVER, DRIVER.with_name("mock-live-chat.js"), DRIVER.with_name("mock-recording.js"),
                                       DRIVER.with_name("chromium-renderer.js"), Path(__file__).resolve(),
                                       Path(__file__).resolve().with_name("pilot_relay.py")]),
                   extraTokenCap=None, extraCostCap=None, context=context, maxOutputTokens=output, temperature=0, topP=1, reasoning="none",
                   manual=args.manual, total=args.max_requests, agentPerTurn=args.per_turn, plainPerTurn=1,
                   participants=dict(plain=1, solo=1, team=4), secondsPerTurn=TASK_SECONDS,
                   directed=args.directed,
                   prompts={mode: prompts(mode, args.directed, args.case) for mode in (["team"] if args.directed else MODES)})
    manifest = series / "manifest.json"
    if manifest.exists() and json.loads(manifest.read_text()) != profile:
        parser.error("Series profile changed. Use a new series and account for previous spending.")
    if not manifest.exists():
        save(manifest, profile)
    incomplete = []
    for mode in args.modes:
        if model_digest(endpoint, MODEL) != profile["digest"]:
            parser.error("Model changed during series")
        if len(list(root.glob("request-*"))) >= args.max_requests:
            parser.error("Series request limit reached")
        if not run_mode(root, mode, args.per_turn, args.max_requests, args.manual, series=series,
                        directed=args.directed, case=args.case):
            incomplete.append(mode)
    if incomplete:
        raise SystemExit("Incomplete runs (evidence retained): " + ", ".join(incomplete))


if __name__ == "__main__":
    main()
