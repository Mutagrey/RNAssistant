# Universal Browser: матрица проверок

<a id="browser-recovery"></a>

## Повтор после отказа открытия или управления вкладкой

В Workspace MockDemo со сценарной моделью и автоподтверждением на 17.12.86-dev
два вызова вернули `repeated_tool_failure` после устранения причины первоначального
отказа. В первом случае `core.find` уже выдал точный источник, во втором
`browser.activate` уже показал вкладку и подтвердил доступность ввода.

| Проверка на 17.12.87-dev | Результат в Chromium |
| --- | --- |
| Открытие известного по имени источника без выдачи в текущем запуске | `browser_discovery_required`. После поиска одноимённого файла повтор заблокирован. После поиска Browser тот же вызов открыл страницу, кнопка получила 1 клик. |
| Изменение кнопки «Пауза» на «Повтор» в рабочем HTML и переключение на соседнюю вкладку | У скрытой страницы отклонены reload и close. Повторный осмотр скрытой страницы сохранил блокировку. После активации в старом документе видна «Пауза», после reload в той же вкладке видна «Повтор». Её обработчик получил 1 клик, close закрыл вкладку. |
| Пользователь взял управление и затем явно вернул его агенту | При ручном управлении получено 0 кликов. После возврата старый осмотр отклонён. Свежий осмотр разрешил reload и один клик по «Паузе». |

На Windows/WebView2 предстоит подтвердить видимость нативной поверхности при
переключении вкладок, получение ввода обновлённой страницей и ручной возврат
управления. [Сценарии discovery, visibility и resume](../../tests/web/mock-browser-dashboard.test.js)

<a id="dynamic-dashboard"></a>

## Клик на динамическом дашборде — 2026-12-11

В изолированном Workspace MockDemo с автоподтверждением чат и Browser работают
через штатный bridge. Обработчики самой страницы считают клики для каждой цели
и для перекрытия. На исходной версии между осмотром и нажатием обновлялся
счётчик, `browser.click` возвращал `browser_document_changed`, обработчик получил 0.
[Страница](../../tests/browser/dynamic-dashboard.html) · [Сценарий](../../tests/web/mock-browser-dashboard.test.js)

| Сценарий | Что получила страница в Chromium |
| --- | --- |
| Соседний счётчик изменился после осмотра | «Пауза» получила ровно 1 клик |
| Появился одноимённый клон или кнопку перекрыли до подготовки | 0 у кнопки, клона и перекрытия |
| Наведение открыло перекрытие перед нажатием | 0 кликов, после движения указателя результат `Unknown`, следующая попытка заблокирована |
| Пользователь выбрал «Взять управление» | `browser_user_control`, 0 кликов |
| Две кнопки «Заново» | `browser_target_ambiguous`, оба счётчика 0. После чтения «Восток» восточный счётчик 1, западный 0 |
| Короткий `browser.press_key` с `ArrowRight` | Страница получила доверенные `keydown` в 697,2 мс и `keyup` в 698,6 мс. Интервал 1,4 мс, 0 кликов |

Живая локальная `gemma4:12b`, режим `json_object`, одна попытка, 9 запросов.
Агент увидел «Пауза» при `Tick 0`. Обработчик записал `Clicks 1/0/0/0 at tick 1367`.
Итоговый ответ сохранился после перезагрузки чата. Сценарный ответчик отдельно
синхронизирует обратные случаи. Запуск из корня после сборки MockDemo —
`node tests/web/mock-browser-dashboard.test.js`.

В Windows/WebView2 проверить те же счётчики, реальное наведение и hit-test при
масштабировании, отзыв ввода через HWND и закрытие страницы между вводом и
подтверждением. Для предложенного удержания отдельно измерить нормальное
отпускание, отмену и передачу управления по событиям страницы.
[Контракт ввода](03_CONTRACTS.md#agent-input-limits).

## Видимый ввод — 2026-11-25

Harness проверяет `ObservedAfterInput`, продолжение по свежему наблюдению, запрет повтора `Unknown`, доставку PNG в запрос Workspace и публикацию завершённого скачивания после закрытия вкладки без дополнительного чтения. Chromium проверяет production JS, включая focus, исключение защищённых вариантов, отказ изменившемуся полю импорта, маски и canvas.

Harness `local browser: Workspace upload pins the message attachment` проверяет передачу оригинальных байтов вложения Workspace и отказ до ввода при удалении исходного сообщения или подстановке одноимённого файла.

В `external browser: retained research sources and model context` страница из двух наблюдений при 128 посторонних ресурсах требовала трёх полных чтений индекса беседы, суммарно 393 записи. Теперь выполняется один запрос диапазона и четыре адресных чтения метаданных представлений. Проверены точные ревизии, изоляция беседы и отказ устаревшему курсору.

`browser-native-layout.test.js` проверяет обе команды передачи управления с точной
сессией и ревизией, переход фокуса в Shell и доступность меню при 420 px и 125%.

Проверка в Windows/WebView2 открыта. Открыть [страницу проверки](../../tests/browser/browser-input-probe.html)
как локальный проект и связать её с чатом.

1. Попросить агента нажать Enter. Сверить одно нажатие по счётчику. Физические
   click/wheel/key при управлении агентом должны оставить счётчики страницы прежними.
2. Во время drag выбрать «Взять управление». Проверить статус кнопки «отпущена»,
   ручной ввод, переход фокуса в чат и запрет повтора при `Unknown`.
3. На странице с подтверждённым эффектом проверить возврат агенту через меню и
   новое чтение. Проверить закрытие вкладки во время ввода и повторить при DPI 100/125/150%.
4. Проверить диалог и импорт по видимым статусам. Запустить скачивание, закрыть
   вкладку после завершения загрузки и найти файл среди наблюдений беседы через
   `core.find` без повторного осмотра страницы.

## Discussion refinement evidence — 2026-11-14

- `local browser:` — 13/13; exact source scope, foreign/stale Bind, Back/restore и
  media guards остаются в силе.
- MockDemo `--browser-html-export-test`: новый чат создаётся в исходном Excel document
  при выбранном другом Word document; выбор сохраняется, Bind нового чата открывает
  тот же HTML member. Export/screenshot проверки проходят.
- `browser-discussion.test.js`: Workspace/document create/reopen, две вкладки с разными
  чатами, реальное создание через дерево без rebind, явная смена только одной связи,
  filtered/collapsed reveal, narrow/125%, duplicate-click и late-close cleanup;
  позднее открытие другой вкладки не перехватывает выбранный чат.
- `local-browser.test.js`: unbound без баннера, явный picker, stale menu, hide/show/restore.
- `shared-navigation-tree.test.js` и `browser-screenshot.test.js`: общие навигационные
  компоненты и exact PNG download сохраняют поведение после смены affordance.
- [Wide](../ui/review/browser-discussion-wide.png) /
  [Narrow 125%](../ui/review/browser-discussion-narrow.png) — локальное визуальное ревью.
  Shell native response в Chromium — fixture, не Windows WebView2 qualification.

## A7 correction evidence — 2026-11-14

- Harness `local browser:` — 13/13, включая unbound screenshot, stale session/generation,
  reset во время capture и немедленный отзыв чтения.
- MockDemo `--browser-html-export-test` — actual controller + data-plane: exact PNG/hash,
  отказ чужому Close, stale viewport read, cleanup, privacy refusal; автономный export
  текущего member по-прежнему проходит. PNG fixture не доказывает native capture.
- `tests/web/browser-screenshot.test.js` — real Chromium download с проверкой bytes,
  visible Layout acknowledgement, unbound page, Source disabled, privacy error,
  narrow/125% и late-close lease cleanup без позднего download.
- `browser-offline-export.test.js`, `local-browser.test.js` и `resource-download.test.js`
  (7/7) проходят после подключения команды; file:// JS/bindings сохранены.
- [Wide menu](../ui/review/browser-screenshot-wide.png),
  [Narrow / 125%](../ui/review/browser-screenshot-narrow.png) просмотрены локально.
  Native viewport в Shell fixture синтетический. Windows capture/IME/DPI/privacy,
  compilation/isolation/lifetime и пользовательское UI acceptance остаются открытыми.

A1–A7 имеют correction evidence выше исторической таблицы аудита ниже; таблица
фиксирует обнаруженные тогда дефекты, а не текущий незакрытый implementation scope.

## A6 correction evidence — 2026-11-14

Local Browser 12/12; focused final handoff case passes with actual project/plugin
resolvers and chat owners: agent foreign navigation rejected, manual handoff unbound,
foreign/stale Bind rejected, exact Bind accepted, Back and layout restore do not
restore old agent authority. `local-browser` verifies the explicit chat menu,
late choices after a generation change, persisted unbound state, hide/show/close and
420px/125%. `browser-saved-views` and `browser-start-surface` pass with NavigateUser.
[Wide](../ui/review/browser-binding-wide.png) and [narrow](../ui/review/browser-binding-narrow.png)
are source-only host fixtures for Shell review; they do not qualify native Windows.

## A4 correction evidence — 2026-11-13

`plugin versions:` 3/3. The real service test opens the inactive saved preview,
checks CanDelete, starts an exact saved-entry command, verifies VersionInUse without
revoking it, completes the command, deletes, then verifies immediate SDK/content
revocation and Removed resolution. CAS/receipt/restart regressions remain passing.

## A1/A2/A5 correction evidence — 2026-11-13

Local Browser 11/11 includes native history reconciliation: push/replace/Back/Forward,
forward truncation, no generation reset before native acknowledgement and failed visit.
Exact content verifies query/hash and shared descriptor update. Actual-controller
`--browser-html-export-test` exports `second.html` after the production location update.
`browser-interactive.test.js` exercises real CDP history entries with retained field
value/query; existing semantic input/bindings/actual file:// checks still pass.
`browser-start-surface.test.js` checks native/agent events without a Shell command,
recents dedup/privacy, rejected/reload visits and narrow layout. Native C# execution
and Windows compilation are still open; Chromium protocol evidence is not WebView2 qualification.

## A3 correction evidence — 2026-11-13

`visual selection:` 2/2; `local browser: annotations pin saved entry` 1/1;
`html-visual-selection-draft.test.js` PASS. Реальные plugin v1/v3 с равными bytes
получают разные annotation source IDs; working/saved Workspace также разделены.
A3 из аудита ниже исправлен; прочие пункты остаются открытыми.

## Проверка пакета 00–08 — 2026-11-13

Baseline: `main` `3da1992c` + текущая незакоммиченная annotation correction
`16.25.2-dev`. Это проверка текущего результата, не повтор реализации от `e9bb52c1`.
Положительные проверки ниже **не закрывают** найденные расхождения требований.

Harness: одна host-neutral сборка, остальные фильтры с `--no-build`:

| Фильтры | Passed |
| --- | ---: |
| `local browser:` / `external browser:` (оставшиеся local admission guards) | 9 / 9 |
| `browser target:` / `source comparison:` / `plugin versions:` | 1 / 3 / 3 |
| `HTML checkpoints:` / `HTML project versions:` / `HTML project import:` | 3 / 1 / 4 |
| `shared HTML: saved history` / `visual selection:` | 1 / 2 |
| `llm transport:` / `bridge: retired page network` | 1 / 1 |
| **Итого** | **38** |

13 web-наборов проходят: `browser-local-network`, `browser-interactive`,
`browser-offline-export`, `local-browser`, `browser-start-surface`, `plugin-browser`,
`browser-saved-views`, `browser-source-diff`, `html-editor-views`, `html-annotations`,
`chat-inspector`, `workspace-inspector`, `dock-layout-pruning`.
Запуск: `NODE_PATH=/tmp/rna-window-check/node_modules`,
`BROWSER_EXECUTABLE=/Applications/Google Chrome.app/Contents/MacOS/Google Chrome`,
`node tests/web/<name>.test.js`. Native UI fixtures не исполняют WebView2 C#.
Network/script/file:// cases действительно исполняют HTML в Chromium.
Сгенерированные этой проверкой review PNG не заменяют принятое визуальное evidence.

### Найденные дефекты и незакрытые требования

| ID / приоритет | Факт и влияние | Evidence / следующая проверка |
| --- | --- | --- |
| A1 / P1, 01 §6.3 / 02 §7 | [LocalBrowserPage](../../src/RNAssistant.Office/WebView/LocalBrowserPage.cs) открывает только `Content.EntryPath`, теряя query/hash из `State.Url`. [Runtime](../../src/RNAssistant.Application/LocalBrowserPageRuntime.cs) добавляет каждый изменившийся native URL как новый visit; replace/pop не различаются. Back/Forward увеличивают generation, а [renderer](../../src/RNAssistant.Office/WebView/LocalBrowserRenderer.cs) пересоздаёт страницу: same-document DOM/form state теряется. | Подтверждено по коду; Windows не запускался. Нужны entry `?mode=x#section`, push/replace/back/forward с сохранением поля/scroll, отказ внешней навигации без изменения history и failed navigation rollback. |
| A2 / P1, 05 export | Native `SourceChanged` меняет `State.Url` и `Target.RelativePath`, но оставляет прежний `DisplayLocator`. [OpenBrowserContent / PrepareBrowserHtmlExport](../../src/RNAssistant.Office/Controller/AssistantController.BrowserContent.cs) заново выбирают member по нему, поэтому экспорт после локальной ссылки использует старую страницу. | Actual-controller Mock probe: два HTML в одном импортированном проекте; применено ровно descriptor-изменение native handler (`RelativePath=second.html`). Результат: `native current member=second.html; prepared export entry=index.html`. Сам native click этим probe не проверен. |
| A3 / P1, 03 §10 | [HtmlVisualSourcePage.Identity](../../src/RNAssistant.Core/Models/HtmlVisualSelection.cs) и [capture](../../src/RNAssistant.Application/BrowserContentSession.cs) не включают saved catalog entry. Разные v1/v3 одинакового content имеют один source identity; версия не отделяет history/reveal аннотации. | Реальный PluginApplicationService: Save v1 → изменить/Save v2 → вернуть bytes/Save v3. `distinct catalog entries=True; same page identity=True`. Существующая Workspace проверка ожидает общую identity working/saved; она не доказывает exact saved-entry isolation и должна быть скорректирована. |
| A4 / P2, 04 §9 | [VersionInUse](../../src/RNAssistant.Application/PluginApplicationService.Versions.cs) учитывает любой открытый plugin instance, включая read-only preview. Пользователь не может удалить просматриваемую неактивную версию. | Реальный service probe: `CanDelete=True` до preview, `False/VersionInUse` во время, `True` после закрытия. Нужны Delete + removed invalidation viewer и отдельная сохранённая защита exact command/pending write. |
| A5 / P2, 06 recents | [app-browser](../../web/js/app-browser.js) записывает посещения после Shell Open/Navigate/Back/Forward; native state events и agent Navigate обходят эти вызовы. Их принятые страницы отсутствуют в recents. | Проверка wiring. Нужен единый accepted-visit event от runtime, dedup без reload/read/scroll и без raw query payloads; текущий fixture проверяет только Shell commands. |
| A6 / P2, 01 §7 / 05 §7 | Ручной переход связанной вкладки в другой разрешённый local scope отсутствует: `Navigate` сохраняет owner, resolver отказывает foreign workspace. Общий «Обсудить» не создаёт явный новый binding для обычного Workspace. | Это незавершённая функция, не основание ослабить существующий guard. Нужны typed user handoff, отзыв старого agent binding, отдельное явное подключение нового чата и stale/draft checks. |
| A7 / P2, 05 §7 | В [общих действиях](../../web/js/app-browser-actions.js) и PreviewSurface нет пользовательской команды screenshot; agent media API не заменяет этот UI пункт. | Wiring review; добавить consumer существующего capture/media owner и проверить exact page/privacy/viewport/lifetime. |

Backend probes использовали временные console entry points вне репозитория:
`dotnet run --project /tmp/rna-plan-audit-probe/Probe.csproj` (A3/A4, текущая
Harness assembly) и `/tmp/rna-plan-export-probe/Probe.csproj` (A2, ранее собранный
actual-controller Mock `16.25.2-dev`; соответствующий current source перепроверен).
Выводы сохранены в `/tmp/rna-plan-audit-probe.log` и
`/tmp/rna-plan-export-probe.log`; позитивные suite summaries —
`/tmp/rna-plan-audit-harness.json`, `/tmp/rna-plan-audit-web.json`.
Продуктовый код этим аудитом не исправлялся. Последующий срез должен закрепить
исправления минимальными regression cases в существующих suites.

Открыто отдельно: Windows native compilation; network/worker isolation на WebView2;
physical input/IME/DPI/takeover; multi-page/history; SDK/lease cleanup;
1 → несколько preview → last-close process/controller/profile counts;
визуальное принятие. Ранее отмеченный stale `html-workspace-export` fixture
с ожиданием удалённого refresh tool этим прогоном не исправлен и не перепроверялся.

## Universal annotation correction — 2026-11-13

`visual selection:` passes document and raw HTML intake, plugin and ordinary Workspace
input through model read/history, content/member identity (saved-entry separation is
still open in A3 above), changed source and
foreign-owner refusal. `local browser:` passes 9/9, including closed annotation capture.
`html-visual-selection-draft.test.js` covers all four providers with the common command;
`html-annotations.test.js` covers toggle exit, exact recipient, persistent draft overlay,
chat-draft deletion, stale generation, late draft cleanup and the overlay at 420px/125%.
Mock compiles the actual controller/bridge.
Native WinForms/WebView2 compilation and real Windows interactions remain open.

## 07 Inspector / final local UI — 2026-11-13

Passed: chat-inspector (two Office targets, late arsenal, exact draft preview, pinned
run/step, closed scope, hidden reads, 420px/125%); workspace-inspector (Workspace/plugin,
Browser focus, retained cross-chat read, closed owner); diagnostics-navigation
(request comparison/types, exact source, lazy bodies, move/restore, cancellation,
empty/error, keyboard/themes); model-context bounded unit suite; dock-layout-pruning
(valid order/groups, obsolete local descriptors, failed migration preserves input).
Existing legacy fixtures failed before the change on retired composer/tree/toolbar
selectors and were ported to current owners. No Windows qualification is inferred.

## F2c5 find evidence — 2026-11-13

Real Chromium: shared semantic capture, private-value exclusion, next/previous/wrap,
bounded results, DOM-change highlight invalidation and trusted Ctrl+F signal pass.
Common Browser fixture checks query/next, stale response, navigation cleanup and
420px/125% bounds. Mock compilation passes; native Windows focus/shortcut/placement
and WebView2 compilation remain open.

## F2c4 native annotation evidence — 2026-11-13

Passed: real Chromium isolated-world selection, privacy exclusions, trusted manual
input, watch/reveal/scroll, stale generation refusal and cleanup; common Browser UI
exact-chat draft/comment, source switch, late-result disposal and 420px/125% layout.
Harness visual-selection cases cover exact published document source and plugin
intake/read/patch; Mock compiles shared contracts/controller. Native WebView2 C#
compilation, OS hit testing and overlay placement still require Windows evidence.

## F2c3 input admission evidence — 2026-11-13

Passed: exact media/retained provenance and foreign-run/omitted-image refusal; real
standalone plugin-source Workspace model wire (vision/nonvision, one-shot media,
CSS viewport description, accepted evidence and no later-run grant); delivered-read
semantic action runtime; existing Office artifact media hydration. Real Chromium
runs named field/button/key input, CSS-point click and layout-stale refusal using the
shipped isolated script, plus bindings and actual file:// export. Native OS input,
WebView2 focus traversal, DPI and physical interruption still require Windows evidence.

## F2c2 autonomous export evidence — 2026-11-13

Passed: real-controller Mock `--browser-html-export-test` (exact source/data,
unchanged publication and stale refusal); Harness `html export:` and typed Browser
HTML export bridge; HTML export/source unit fixtures; browser-offline-export real
Chromium menu → download → file:// JS/field/button/binding read with zero HTTP,
lease cleanup and late-close cancellation. Existing Workspace version/action test
passes with the explicit source-ZIP label. Windows save-dialog/native evidence remains
open; these tests do not qualify Office/WebView2.

## F2c1 interactive checks — 2026-11-13

`browser-interactive.test.js` exercises the actual assembler, RN.resources native
client and isolated semantic JS in Chromium: trusted fill/click, local data, lease
close, change subscription, stale target/private refusal. It also writes exported
HTML and opens it via file://: interactive controls read captured data with no HTTP.
`browser-native-layout.test.js` checks content-only bounds, preview/source, modal
occlusion, manual controls, 420px/125%, close; the fixture does not draw a fake native
page. Local Browser Harness covers serialized renderer attach/close in addition to
existing exact owner/content/open/media tests. Mock compilation includes controller
binding changes but excludes native WinForms/WebView2 files.

Windows still must compile and exercise native C# delivery, worker interception,
physical takeover, key/button release on cancellation, plugin commands/data/vendors,
DOM/media privacy, multi-page navigation, SDK leases and process/profile drain.
Host-neutral tests are not evidence that these Windows gates passed. The legacy
html-workspace-export fixture passes snapshot/export cases, then fails its stale
expectation of the removed refresh tool; tracked separately in BACKLOG.

## F2c content and network baseline — 2026-11-13

Harness exact local members checks declared paths, traversal/foreign rejection,
retained working CAS bytes after source edit, cancellation and plugin instance drain.
Mock compiles the real document adapter. browser-local-network uses production header
constants in Chromium 157: trusted click/fill and local fetch work; external fetch,
dedicated/shared/service/blob workers, WebSocket and WebRTC probes deliver no HTTP/UDP
requests to the external loopback test listeners. This is not WebView2 qualification.

## F2b Agent open — 2026-11-13

Local Browser tests cover exact visible attachment, wrong/invisible acknowledgements,
operation reuse, closed receipts, cancellation/Unknown, reset and real Workspace
core.find → browser.open with Plan/foreign-run/undelivered-source refusal. The Dock
fixture checks actual attachment bounds, duplicate requests, preference sanitization
and close-before-response cleanup. Action admission rejects external URLs and private
synthetic HTTPS transport addresses as model locators; the existing canonical binary
data-plane test verifies scoped in-process delivery. Mock compiles. These are not
native input, WebRTC/worker isolation or Office qualification.

## F4c Transfer / completion — 2026-11-13

HTML checkpoints verifies offline binary ZIP/copy, independent target and no chat,
origin metadata, cancelled/removed transfer, saved suggestions and tombstones.
Plugin lifecycle verifies offline manifest-only saved completion despite broken live
source. Existing download ownership tests add Workspace-only ownership and revocation
with conversation access disabled. Existing 4 import cases preserve raw UTF-8,
preflight and unknown-write behavior. Workspace UI exercises exact saved target for
export/copy/close at 420 px/125%; raw HTML UI regression passes. Mock compile passes.
These checks do not establish native rendering/network/input or Windows file sharing.

## F4b Provider cutover — 2026-11-13

Chromium: html-editor-views (dirty buffers, exact writes, scoped notices, hidden reads,
stale/closed views, 420 px/125%), html-project-import (pending/unknown/refused/stale
copy, raw HTML action), browser-source-diff (common plugin/Workspace request, binary
refusal, close cancellation), browser-saved-views and plugin-browser. Package Worker
checks remain in plugins.test.js; its old executable Shell UI assumptions are removed.
Harness: source comparison 3, paged saved HTML 1 (52 explicit checkpoints, automatic
revision excluded, stale cursor), paged plugin restore 1; Mock 0 errors. Native
renderer, trusted input, airspace and Windows/Office qualification remain open.

## F4a StartSurface — 2026-11-13

`browser-start-surface`, `dock-workspace`, `dock-layout-pruning`, `shell-navigation`
and `settings-dock` pass. Coverage includes bounded primary DOM with 1000 available
chats, same shared Home, no source/iframe on Home, late query rejection, accepted-only
recents, exact 200 cap, scope privacy, no query/native sessions in preferences, clear,
storage failure, singleton move, split/maximize and narrow focus/restore. Current
metadata paging Harness passes; Mock compiles. Legacy discovery-head fixture requests
a retired Markdown tool before exercising discovery (BACKLOG). Native execution and
Windows qualification remain separate.

## F3b Plugin consumers — 2026-11-13

`plugin versions:` — 3 cases, включая manual User без чата, direct locator/scope refusal,
content drift при сохранённом mtime, broken manifest/history, CAS read при отсутствующем
source root и Removed locator. `plugins: results and prepared authority stay scoped`
проверяет real session/run, обязательный Save, confirmation, peer/source drift и отказ
чужому run. Paged history/guarded restore и exact source comparison используют saved entries.
`browser-saved-views.test.js` заменяет устаревшие iframe assertions общим Browser:
Save ≠ Activate, active delete disabled, trash не выбирает строку, Unknown не auto-retry,
original operation ID, failed Check и видимый Save 420 px/125%.
`dock-layout-pruning.test.js`: schema 1→2, удаление старых plugin/external descriptors,
сохранение соседних групп/порядка/active group, original preference при corruption.
Это host-neutral evidence; actual native renderer/input/annotations и Office не проверены.


## F3b core catalog — 2026-11-13

`plugin versions:` — 2/2: legacy cutoff, исключение never-active candidate, Save без
activation, latest-available dedup, stale cursor/source, Delete и monotonous ordinal,
old receipt Removed, новый checkpoint тех же bytes, exact active/pending protection,
restart, disable-before-dispatch, отдельные entries одного release. Fault wrapper
имитирует lost response после authority commit и конфликт до commit; повтор исходной
operation не исполняет dispatch снова и не создаёт новую версию. Published/history
regressions — ещё 2/2. UI/tools пока не переключены; это backend evidence.


## F3a capture prerequisite — 2026-11-13

`HTML project` — 4/4: exact import/member definition, stale/config/control-path guards,
binary CAS, pinned definition vs concurrent Set, held-source drift, injected capture
failure/cleanup, aggregate byte budget. Plugin immutable publication, actor guards,
vendor admission и existing exact-file snapshots — ещё 4 focused cases (4/4).
Sharing semantics/reparse/editor races остаются отдельным Windows evidence; тест на
macOS допускает OS refusal либо обнаруженный in-place drift, не доказывает Windows.


## F2a common capability / media — 2026-11-13

`local browser:` — 5/5. Новый standalone plugin-source fixture проходит настоящий
Workspace run → Browser provider → CAS → terminal commit → LlmClient → loopback HTTP:
точные PNG bytes во втором запросе, отсутствие в первом и после restart. Non-vision
возвращает explicit error/loaded=false. Проверены stale viewport/privacy refusal и
retained media после закрытия native fixture и пересоздания provider.
`external browser:` — 9/9, включая независимый Workspace action при смене Office.
`workspace: Office target` — 1/1; borrowed Browser reads отклоняются до capture.
Это simulated native source; WebView2 capture/redaction/trusted input и B02 открыты.


## F1a local source-only evidence — 2026-11-13

`local browser:` 3/3; `browser target:` 1/1; `external browser: typed bridge` 1/1
(историческое имя теста, новый browserCommand). MockDemo build 0 errors.
[local-browser](../../tests/web/local-browser.test.js) проверяет production view:
exact owner без activeChat fallback, attach, no iframe, stale completion,
external locator refusal, session retention, close, bounds при 1280/420 и 125%.
Старый external-browser UI fixture удалён. Iframe-specific retained-form assertions
старого saved-views fixture исторические и будут заменены при F3/F4 route cutover.
B02/native input/Office qualification не закрыты этими host-neutral проверками.


## F0 contracts / resolver — 2026-11-13

`local browser: addresses and exact scope`: traversal/encoding/network rejection,
formatter round-trip, exact Removed vs same-bytes entry, foreign/ambiguous owner,
bounded generation-aware suggestions, metadata query без нового candidate.
Девять `external browser:` regression cases проходят после переноса DTO в Application.
`browser-saved-views.test.js` проходит: retained input, exact reads, late rejection,
wide/420 px/125%, 30 px address/mode height. Native WinForms не собирался;
version bump не нужен промежуточному F0, пользовательский local delivery ещё в F1.

## Local Browser: ранний deny/proxy removal — 2026-11-13

- Harness `local browser: network access is denied`: external/loopback/private
  addresses отклонены; старый settings JSON не возвращает capability.
- Harness `bridge: retired page network is denied`: семь прежних network/developer
  operations получают отказ до dispatch.
- `node tests/web/html-workspace-echarts.test.js`: 7/7; local vendors/resources и
  standalone export сохранены, assembled preview не содержит proxy.
- `tests/web/local-browser-settings.test.js`: production Settings, empty Developer,
  LLM controls, 1280×900 и 420×900/125%; screenshots просмотрены.
- Native Shell link-launch removal и WebView guards проверены статически. B02:
  all-source requests, WebRTC, workers/service workers и native execution требуют
  отдельного Windows evidence. Это не полная network/Office qualification.

Исторические signed/external cases ниже относятся к удалённому scope.


<a id="signed-access"></a>
## Подписанная конфигурация — 2026-11-12

Scope: уточнённый Developer UI, переносимый deployment-config.bin, manual-any только
для пользователя, exact policy-version gate, certificate-free RSA и Mac/Windows key
utilities. Прежний PFX-прототип удалён. Более ранние agent-only P6d–g проверки ниже —
история; текущий access contract находится в [контрактах](03_CONTRACTS.md#signed-access).

- `external browser:` — 11 checks pass. Реальная криптография: password-only unlock,
  key-on-save, portable import, изменённый payload/key, чужой issuer, missing/oversized
  config, atomic invalid-save preservation, directory/session guards, default deny,
  manual-any не разрешает agent access, старые/future PolicyVersion и unknown format
  отвергаются при **валидной RSA-подписи**. Harness controller — stub, не native proof.
- `tests/web/deployment-config.test.js`: actual production Settings с synthetic Bridge,
  маленький normal indicator, скрытые поля/путь, manual/key/folder commands, generic
  settings dirty isolation, detached Dock cleanup и late unlock; wide/narrow/125%.
  Текущий повтор после build-time default не запустился: локально нет пакета Playwright;
  syntax check JS проходит, default path проверен host-neutral Harness.
- Mac C# utility: build pass; temporary issuer через interactive PTY, no-echo password,
  generation/read-back, private mode 0600, отказ неявной замене и explicit rotation
  с сохранением encrypted backup. Test secrets удалены, реальный issuer не создан.
- После фото первого запуска Windows utility генерация RSA 3072 на .NET Framework
  переведена на CNG; прежняя запись `RSA.Create().KeySize = 3072` не гарантировала
  смены размера ключа. Повторное фото показало прежнюю общую ошибку подписи. Закрытые
  RSA параметры теперь сериализуются явным DTO, а утилита помечает этап самопроверки
  в видимой ошибке. BIN/header/AES/HMAC и подпись конфигурации не менялись; точная
  причина Windows отказа и повторная проверка открыты.
- Windows GUI sharing того же IssuerFiles/crypto проверен по коду/project includes.
  Для него добавлен отдельный `build-deployment-keys.cmd`. Реальная .NET 4.8 GUI
  compilation/execution, Office/WebView2 routing и events Open.
  VSTO/Office validation на macOS не запускалась.
- Фото Windows показало ошибки сборки Office (`IsRedirect`, два неверных типа для
  ContextInspector) и MockDemo (пропущенные partial bridge files). Исходники и
  project includes исправлены; MockDemo и 11 Browser Harness cases проходят на macOS. Повторная сборка
  Office/GUI на Windows остаётся открытой. Public trust в текущем дереве отсутствует:
  без разовой генерации issuer внешние grants и Developer unlock закрыты.

Ревью Windows (evidence — только фотографии экрана):
1. Создать issuer любой [утилитой](03_CONTRACTS.md#issuer-setup), пересобрать приложение,
   включить native pilot через пользовательскую переменную RNA_BROWSER_PILOT=1 и новый
   процесс Office/app. Без конфига внешние страницы закрыты, local probe работает.
2. Developer: пароль → masks/manual flag/key path → подписать → открыть каталог.
   У получателя только deployment-config.bin: индикатор Applied, скрытых полей нет.
3. Manual-any позволяет toolbar navigation/redirect/resources вне списка, но model
   read/actions/Resume на такой странице запрещены. После agent action сеть снова
   ограничена rules; проверить redirects/CDN/frames и поздние события после unknown.
4. Повысить RequiredPolicyVersion в тестовой сборке: прежний правильно подписанный
   конфиг даёт Rejected/default deny; новый работает. Неверный файл/issuer тоже
   отклоняется без блокировки приложения. Проверить UI hide/close во время unlock/save.
5. Windows utility: создание без консоли, неверная папка/разные пароли, explicit
   replacement с backup, narrow/DPI и повторная подпись новым ключом после rebuild.

Подпись не отзывается онлайн; откат самой программы и старый конфиг той же policy
version вне гарантий. WebSocket/WebRTC/DNS firewall не заявлен. P6h — следующий срез.

<a id="p6g"></a>
## P6g research observations — 2026-11-11

- `external browser:` — 10/10 в отдельной копии `c75218b2` + P6g и перед commit
  в общей копии после storage change `4da2af9a`. Реальные tool results A/B доставляются
  одним model request после live head advance; archived bodies переживают compaction.
  Semantic snapshotTarget читает те же CAS bytes после close, новый authority/provider
  восстанавливает target из существующего store. Discovery по source metadata, foreign
  chat и missing payload проверены; live recapture/fallback не происходит.
- Action fixture: historical read последнего снимка не даёт preparation; fresh read
  продолжает exact journal/dispatch/terminal путь, включая bound Workspace.
- `external-browser-read.test.js` — bounded title, исследовательский paragraph >160
  символов, 2000/text node, partial marker и прежние privacy/time/node bounds.
  Existing sites/action Chrome fixtures проходят: async effects, stale/href/manual
  guards, cursor и unknown/no replay сохранены.
- **Open Windows:** compilation, actual native URL/time binding и same-document
  address change во время capture, WebView2 read/action delivery. Реальный Office
  lifecycle не квалифицирован host-neutral/Chrome проверками; evidence только фото.

Сценарий: открыть разрешённую A → core.read → navigate B → core.read → сравнить facts
с источниками → закрыть Browser → прочитать snapshotTarget A. Историческое чтение
не открывает сайт и не разрешает следующий click. Image snapshot delivery — ещё P6h.

<a id="p6f"></a>
## P6f external actions — 2026-11-11

- `external browser:` — 9/9 в общей рабочей копии: existing authority/confirmation/
  CAS/policy/terminal fixtures; URL и linkName взаимоисключающи, semantic link сохраняет
  same-owner navigation binding и не требует href от модели.
- `external-browser-sites.test.js` — Chrome isolated world: внешние fill/async click,
  takeover во время ожидания, timeout/unknown без replay, link href до/после preparation,
  ambiguous/JS/download/incomplete targets, private values/href не выходят в observation;
  переход target=_blank в одной вкладке. Сетевая политика остаётся native owner.
- Existing `external-browser-action.test.js` и `external-browser-read.test.js` проходят:
  local probe/cursor, hit-test/identity/manual guards, privacy и bounds сохранены.
- **Open Windows:** compile и native site admission до/после подтверждения, revoke
  во время dispatch/read-back, link cursor/переход/redirect, form/navigation side effects,
  delayed completion и Manual/Resume/close. Только фото, без запросов логов/дампов.

Сценарий: открыть Browser из чата → разрешить тестовый сайт → core.read → fill → новый
core.read → in-page click с expectedText → новый core.read → navigate по linkName →
core.read новой страницы. Screenshot/image delivery и retained multi-page research
не объявляются проверенными этим сценарием; это P6g/P6h.

<a id="p6e"></a>
## P6e external navigation — 2026-11-11

- `external browser:` — 9/9 в изолированной копии `de343788` + P6e; общая рабочая
  копия имела чужие незавершённые Workspace constructor changes. Owner/session,
  fresh delivered read, confirmation, before-dispatch journal и new generation
  проверяются existing runtime fixture. Новый navigation case: same-ID redirects,
  overlap/late completion, deny/revoke/takeover, late redirect после unknown,
  IDN/punycode, fragment/source change и failed load. Последний case повторён после
  final IDN/late redirect assertions — 1/1; прочие tests не менялись.
- `tests/web/external-browser-navigation.test.js` — настоящий Chrome isolated world:
  navigation/read, fragment + next read, no-op, used/stale observation, bad URI,
  main-world isolation и trusted-input block. `external-browser-action.test.js` —
  прежний local fill/click/cursor/control coverage проходит.
- **Open Windows:** compile; user confirmation then revoke/takeover; delayed/overlapping
  NavigationStarting/Completed; разрешённый/запрещённый redirect; loading timeout и
  поздний redirect; fragment; close/new owner во время loading; subsequent core.read.
  Только фото экрана. Chrome и host-neutral fixtures не квалифицируют native delivery.

Ручной сценарий: включить existing Browser pilot → открыть страницу из чата →
разрешить нужный сайт в Settings → агент читает probe, выполняет navigate и читает
новую страницу. При ручном вводе продолжение только явное; неизвестный эффект не
повторять, mutations требуют закрыть/открыть Browser. External fill/click — следующий срез.

<a id="p4a"></a>
## P4a source comparison baseline — 2026-11-11

- Harness filter `source comparison:` — 3/3: immutable HTML same-project/doc pair,
  unavailable preview data, plugin published-only/dirty-source isolation, bounded
  selected payload, binary/large/empty files, unchanged selection/source.
- `tests/web/browser-source-diff.test.js` — production Chrome: paging/exact pair,
  inert diff, bounds/empty file, preserved iframe input, stale hide/close, comparison
  after preview failure, narrow/125%/keyboard. Existing `browser-saved-views.test.js`
  проходит: 2 reads на 5 выборов, input retained, late cleanup, restore и source limits.
- Визуально просмотрены [1280](../ui/review/browser-source-comparison-diff1280.png),
  [400/125% dark](../ui/review/browser-source-comparison-diff400-125.png),
  [plugin preview error](../ui/review/browser-source-comparison-plugin1280.png);
  [тот же saved view до выбора diff](../ui/review/browser-source-comparison-before1280.png).
  Это synthetic host-neutral evidence. Windows bridge delivery и пользовательское
  визуальное принятие открыты. Дальнейшая доработка diff отложена; эти прогоны не
  повторять для независимых P6-изменений.

Для ревью: saved HTML или Plugin → Версии → открыть версию → «Сравнение» → выбрать
вторую версию/файл → «Страница» (ввод сохранён). Никакого apply/restore от сравнения.

Дата: 2026-11-11. Owner: владелец изменяемого среза; Windows — Office/WebView owner.
В P0 был только статический просмотр fixtures. В P1 три browser fixtures выполнены
на baseline и final; результаты ниже. Наличие теста не означает qualification.
Выбор проверок — по
[Harness guide](../../tests/RNAssistant.Harness/README.md).

<a id="p6d"></a>
## P6d: ручное управление / сайты агента — In Review, 2026-11-11

- `external browser:` — 8 Harness checks: existing admission/read/action/Workspace
  plus exact origin/mask boundaries, IDN, IPv6, scheme/port, default deny, invalid
  Save without loss of existing grants and typed settings round-trip.
- `agent pause: authority` — existing authority/race check extended with user
  takeover, peer resume refusal, newer pause vs late release and preserved Stop.
- `external-browser-action.test.js` — actual isolated control installed before the
  first read; synthetic events cannot impersonate input, main world has no binding,
  trusted input blocks actions even after a fresh read, stale epoch resume refuses,
  explicit resume invalidates old observation; existing effect/unknown/cursor checks pass.
- `external-browser-read.test.js` — semantic/privacy/bounds unchanged.
- `browser-native-layout.test.js` — production Shell loading replace, address focus,
  rightmost overflow, automatic typed handoff, hide/move/restore/close/late replies
  and narrow/125%; native renderer is synthetic.

Визуально просмотрены [Browser wide](../ui/review/browser-control-wide.png),
[narrow/125%](../ui/review/browser-control-narrow.png), [настройки wide](../ui/review/browser-sites-wide.png),
[narrow/125%](../ui/review/browser-sites-narrow.png). Новых эффектов на внешних сайтах
нет: fill/click всё ещё packaged probe only. Не выдавать Chrome или Harness за WebView2 qualification.

Windows-ревью (Open):
1. Во время read → fill/click нажать/ввести текст на probe: отдельного banner нет,
   новое действие не выполняется, bound Office/Workspace Run достигает pause без LLM polling.
2. Уйти из Browser в Shell/чат: UI отправляет typed resume; старый prepared action не replay,
   новая операция возможна только после нового read. Проверить ввод во время animation/resume,
   hide/move/navigation и отдельный Stop: поздний release не снимает более новую паузу.
3. Открыть внешний сайт вручную при пустом списке: страница доступна пользователю,
   model read отказывает. Добавить exact rule/маску, прочитать; отозвать — следующий
   read запрещён. Проверить redirect на запрещённый host и revoke во время capture.
4. Close/rebind/crash очищают native listeners; уже paused Run не стартует сам.
   In-flight effect получает read-back/Unknown; unknown guard не сбрасывается resume.

Native event ordering/Office locks/COM/threading и ввод внутри iframe остаются Open.

<a id="p6c"></a>
## P6c: визуализация действий — In Review, 2026-11-11

Existing `external browser:` — 7 Harness checks проходят на текущем tree после
интеграции соседних commits. P6c добавляет assertions: presentation следует после
terminal publication, потеря канала отображает Unknown. Повторные широкие suites
не запускались; Office/VSTO/WinForms этим Harness не компилируются.

Два Chrome fixtures проходят. `external-browser-read` сохраняет privacy/bounds;
`external-browser-action` проверяет actual embedded script и общий view: движение
к actual target, click/result, отсутствие преждевременного успеха, idle fade/removal,
manual input во время анимации, late terminal, hidden/resize cleanup, focus/pointer
и отсутствие декорации в semantic read. Reduced motion не добавляет motion/wait.

`BROWSER_ACTION_REVIEW=docs/ui/review/browser-action` сохраняет screenshots при запуске
`tests/web/external-browser-action.test.js` с обычными `NODE_PATH`/`BROWSER_EXECUTABLE`.
[Baseline без декорации](../ui/review/browser-action-baseline.png),
[1280/100%](../ui/review/browser-action-wide.png),
[420 physical px / 125%, 336 CSS px](../ui/review/browser-action-narrow.png) просмотрены.
Это native page content в Chrome, не screenshot настоящего Office/WebView2 HWND.

Ревью на Windows с `RNA_BROWSER_PILOT=1`:
1. Открыть локальную Browser page из чата; дать read → fill → fresh read → click
   с expected text (как в P6b), подтвердить по policy. Указатель движется к цели,
   pulse только у click, «Проверено» — после принятого результата.
2. После действия подождать 3 s: курсор/метка исчезают. Повторное действие показывает их заново.
3. Во время движения начать ручной ввод; декорация исчезает, stale action не выполняется.
4. Hide/restore, resize/zoom и close/reopen: нет устаревшей декорации или replay.
Native HWND/DPI/visibility/CDP timing и визуальное принятие пользователем остаются Open.
Только фото экрана при необходимости; logs/files не запрашиваются.

<a id="p6b"></a>
## P6b: local fill/click/verify — 2026-11-11

Семь checks `external browser:` проходят: четыре P5a/P6a и три P6b — accepted-call
observation admission, durable prepared до dispatch и terminal/unknown после него,
confirmation с отказом при смене owner, общий handler в bound Workspace. Недоставленное
и устаревшее чтение не допускают action; смена Office document не получает эффект.
Проверено в temporary snapshot `478edb71` + Browser files: параллельный storage
рефакторинг в shared tree на момент запуска имел несовместимые API. Его код не менялся
для этой проверки; результат не объявляет интеграцию всех незавершённых изменений.

`tests/web/external-browser-action.test.js` выполняет actual packaged probe и production
fixed script в Chrome isolated world: fill/read-back → fresh read → click/read-back,
no-change, одноразовая preparation, trusted input до/после prepare, программная смена
значения, replacement same-name element, ambiguity, disabled/overlay, unrelated DOM,
уже существующий verification text, mismatch → unknown без replay и запрет external
origin. `external-browser-read.test.js` также проходит после изменения capture identity;
поле value не появляется в observation. Новых UI controls/геометрии нет.

Windows compile/WebView2/controller/confirmation delivery, native queue timeout и
реальные user/close/navigation races остаются Open: Harness не компилирует WinForms,
Chrome не квалифицирует WebView2. При доступном Windows запуске с `RNA_BROWSER_PILOT=1`:
1. Из чата открыть External Browser на локальной проверочной странице.
2. Попросить прочитать её, заполнить «Ввод и Tab», прочитать заново и нажать
   «Нажатия: 0» с ожидаемым текстом «Нажатия: 1»; подтвердить действия по policy.
3. Повторить с ручным вводом между preparation и confirmation: ожидается отказ.
4. Проверить close/reopen при pending confirmation и bound Workspace.
Достаточны фото результатов/видимых ошибок; logs/files не запрашиваются.

<a id="p6a"></a>
## P6a: semantic read — 2026-11-11

На macOS проходят четыре Harness checks `external browser:`: прежние admission/bridge
и новые Gateway delivery/ownership guards. Actual ToolRuntime → Gateway проверяет
semantic discovery/read, один capture на чтение, отсутствие runtime handles в model
projection, existing CAS body и смену observed revision после изменения content.
Отдельно проходит `workspace: Office target stays pinned`: bound Workspace читает
свою страницу, смена документа отклоняется до capture. Host/controller остаётся fake.

Chrome `external-browser-read.test.js` выполняет production capture script через CDP
isolated world: role/name/state, private input/textarea/select/contenteditable/regions,
hidden/iframe/shadow/URL omissions, неподмена DOM APIs кодом страницы, fresh DOM,
ограничение большого документа и отсутствие действий. Existing `external-browser`
fixture проверяет chatId только при Open, прежние navigation/layout/narrow/cleanup.

Windows compile/WebView2/controller attachment ещё Open. При первом запуске P5a:
1) из чата открыть внешний Browser; 2) попросить прочитать страницу; 3) изменить её
и прочитать снова; 4) проверить другой чат и close/navigation во время capture.
Нужны фото видимого результата/ошибки, без передачи logs/files. Пока нет standalone
Workspace provider, general external actions, screenshots или P4 lifecycle; local P6b описан выше.
Нового visual layout нет; P5a visual acceptance и native evidence сохраняют свой gate.

<a id="p5a"></a>
## P5a: экспериментальный WinForms child — 2026-11-11

На macOS прошли два Harness checks `external browser:` (HTTP(S)/credentials/bounds,
disabled host/token/typed dispatch) и `tests/web/external-browser.test.js` в Chrome.
Browser fixture использует production Shell/toolbar/Dockview и synthetic native:
chooser → split/move/restore, address/Enter, focus command, menu/drag/hide, 420 px/125%,
fresh close/reopen, stale native state, late layout и late open cleanup. Существующий
`browser-lifetime.test.js` прошёл: пять restore удерживают один iframe и его input.
Это не запуск WebView2, не Windows compilation и не Office qualification.

Пилот по умолчанию выключен. На будущей Windows-машине после обычной сборки задайте
`RNA_BROWSER_PILOT=1` в окружении **нового процесса** RNAssistant/Office (например,
`$env:RNA_BROWSER_PILOT='1'` в PowerShell и запуск из неё). Уже работающий процесс
новое окружение не получает. В Shell: «+» → «Внешний браузер · эксперимент».

1. На локальной P5a-странице ввести текст и нажать счётчик; hide/split/move/restore
   должны удержать ввод. Close/reopen должен открыть чистую контрольную страницу.
2. Открыть menu над страницей, сменить размер, Tab/Shift+Tab/Enter и IME; перенести
   окно между DPI 100/125/150/200%. Скрытый HWND не должен принимать ввод.
3. В адресе проверить HTTP(S), назад/вперёд/reload; popup/download в этом пилоте
   должны дать явный отказ. Раскрыть «Диагностика встраивания · P5a» для фотографии.
4. Закрыть вкладку/исходный документ, повторить открытие; проверить фактическое
   освобождение control/process/profile. ProcessFailed не должен повторять навигацию.

На экране есть Runtime, parent HWND, native bounds/scale/DPI, owned control count и
focus. Office build/version, IME, реальные native clicks/overlays, memory/process/profile
cleanup и multi-page 1/4/6 остаются Open; последний сценарий требует расширения P5a.
Только фотографии экрана, без запроса logs/files/dumps. Визуальное принятие — Open.

## Матрица по этапам

| Область | Existing coverage / начальная точка | Что добавить при реализации | Gate |
|---|---|---|---|
| Saved HTML/plugin views | [browser-saved-views](../../tests/web/browser-saved-views.test.js): retained input/mode, 32K source, exact owner, late leases, restore guard, narrow/zoom | Общий read-only address, единственный mode switch, unavailable actions | P1 |
| Browser portal lifetime | [browser-lifetime](../../tests/web/browser-lifetime.test.js): одинаковый iframe, пять Dock restores, сохранённый input/load count | Только новые случаи при изменении placement; тест не доказывает native HWND | P1/P2 |
| Automatic lifetime, решение 2026-11-11 | Saved/portal/editor/import fixtures: hide/move/restore, close/reopen, late cleanup и dirty guards | Готовый iframe удалён; reopen читает source один раз, ввод сброшен; нет Run cancellation, поздний body не заменяет новую view. Без session list/API | P2c host-neutral passed; Windows Open |
| Live HTML/plugin Browser | [browser-views](https://github.com/Mutagrey/RNAssistant/blob/e9bb52c1e4761c7b10cce1613b70ee572fb92750/tests/web/browser-views.test.js): scoped annotation, frame lifetime и actions | Hide/move/restore сохраняют renderer; close освобождает его, reopen загружает заново; dirty source guard | P1/P2c/P3 |
| Source/editor | [html-editor-views](../../tests/web/html-editor-views.test.js), [html-workspace-source](../../tests/web/html-workspace-source.test.js), [html-workspace-write](../../tests/web/html-workspace-write.test.js) | Session ownership, dirty buffers при закрытии, stale source и поздний write ack | P2 |
| Typed application contracts | `browser target:` + existing HTML/resource checks; saved/editor browser fixtures | Exact kind/scope, head drift, ambiguous/missing selected source, read-only capabilities, rejected response/lease cleanup | P2b host-neutral passed; sessions/Windows Open |
| Project import/backing | `HTML project import:` (3 checks), typed artifact bridge, [html-project-import](../../tests/web/html-project-import.test.js) | Exact source/head drift, safe paths/bounds, unsupported refs before write, fault/read-back/no-replay, reopen, late UI and unchanged source | P2a host-neutral passed; Windows/visual Open |
| Plugin isolation | [plugins](../../tests/web/plugins.test.js), [plugin-view-selection](https://github.com/Mutagrey/RNAssistant/blob/e9bb52c1e4761c7b10cce1613b70ee572fb92750/tests/web/plugin-view-selection.test.js), saved-release fixture; Harness plugin tests | Wrong frame/origin/session, release vs candidate, revoke during action, чужие grants | P3 + Windows |
| HTML versions/authority | Existing `shared HTML:` Harness family, publication/resource tests | Branch/active pointer, view vs restore, exact compare pair; plugin restore не меняет source | P4 |
| Annotation capture | [html-annotations](../../tests/web/html-annotations.test.js), [html-visual-selection-draft](../../tests/web/html-visual-selection-draft.test.js); Harness `visual selection: workspace intake and common resource read` | Events replay, view close/restart retention, ambiguous reanchor, verified resolution, CAS reachability | P4 |
| Native renderer | [Windows spike](02_ARCHITECTURE_ADR.md#native-spike); existing plugin hidden controller не является доказательством | Child/composition, Office HWND/DPI/IME/focus, popup/download/profile, crash/dispose, counters/memory | P5: Open |
| Agent workflow | Existing ToolRuntime/Resource Gateway/v8 evidence checks; verifier — источник local page checks | Open → read → fill → click → verify на локальной fixture, без вызова live model | P6 |
| Stale/concurrency | Existing exact binding/admission/unknown effect patterns | New document, changed/ambiguous element, iframe, timeout before/after dispatch, human priority, private/shared sessions | P6 |
| Privacy/context | Existing bounded VisualSelection и compiler/CAS tests | Password/token/private field masking, screenshot refusal, redacted diagnostics, bounded pagination и отсутствие двойного DOM в request | P6 |
| Final qualification | Existing Dock/performance and Office manual workflows | Cross-chat/multi-agent stress, document close/reopen, supported Office apps, repeated memory/cleanup cycles | P7: Open |

<a id="p1-checks"></a>
## Минимальные команды P1

После начала реализации — baseline до правки и один повтор после. Browser suites
выполняются **последовательно**; они сами запускают local fixture server.
Использовать существующий Playwright/browser setup, не добавлять npm/bundler в продукт.
При необходимости `BROWSER_EXECUTABLE` задаёт установленный Chromium.

```bash
node tests/web/browser-saved-views.test.js
node tests/web/browser-views.test.js
node tests/web/browser-lifetime.test.js
```

В saved-view fixture проверить expected load/read count, сохранение input, mode/file/page,
bounded source, поздний transfer cleanup, exact chat/document/URI и plugin restore.
Дополнить только assertions нового общего UI. Не заводить тест, повторяющий устройство
descriptor, вместо проверки пользовательского поведения. C#/VSTO tests для P1 не нужны.
При изменении только docs эти команды не выполнять.

## Результаты P3b — 2026-11-11

Existing `browser-saved-views.test.js` воспроизвёл на baseline `8d337666`: у вкладки
текущего release после новой публикации restore оставался disabled. После исправления
проверены fresh head на каждом открытии меню, отказ при смене head до click без retry,
успешное явное восстановление с новым guard, loading/error без действия и late response
старого меню. Pinned iframe и existing lifecycle/late instance cleanup сохраняются.
Это Chrome с synthetic bridge; runtime restore guard не изменялся. C#/Office build
не запускался. Меню укладывается в 1280/100% и 420/125%, overflow отсутствует.

Для ревью: 1) открыть текущую сохранённую версию; 2) опубликовать другую; 3) вернуться
в прежнюю вкладку и открыть действия — restore доступен; 4) восстановить явно либо
проверить отказ после ещё одной публикации. Ошибка чтения head показана в существующей
строке меню: [1280 px](../ui/review/browser-p3b-restore-1280.png),
[420 px / 125%](../ui/review/browser-p3b-restore-420.png).
Visual acceptance и Windows/WebView2 evidence остаются Open.

## Результаты P3a — 2026-11-11

`plugin-source-failure.test.js` на прежнем production-коде воспроизвёл один
`openPlugin` после failed initial check вместо нуля. После исправления прошли
initial error без iframe/подмены release, отсутствие retry для неизменных исходников,
watch recovery, retained previous frame при failed refresh, manual retry и явное
открытие active release. При 1280/100% и 420/125% overflow отсутствует.
`plugin-view-selection.test.js` прошёл retained frames, rail, move/restore,
scoped annotation и late close. Использован existing mock, без native/Office/build.

Общий `browser-views` до production-правки остановился на focus assertion
`Workbench.contains(document.activeElement)` до нового сценария; pass не заявлен,
причина не установлена. [Открытый риск](../stabilization/RISK_REGISTER.md#browser-annotation-pointer-routing--open-2026-11-05).
Для ревью: 1) открыть enabled plugin с ошибкой исходников; 2) проверить сообщение
без опубликованной страницы; 3) исправить исходники / нажать Reload; 4) явно открыть
active release. [1280 px](../ui/review/browser-p3a-error-1280.png),
[420 px / 125%](../ui/review/browser-p3a-error-420.png) — synthetic failure, existing
error component. Visual acceptance и Windows/WebView2 evidence остаются Open.

## Результаты P2c — 2026-11-11

Production baseline `a7254360`; код приложения не менялся. Последовательно прошли:
`browser-saved-views`, `html-editor-views`, `browser-lifetime`, `html-project-import`.
Использованы локальный Chrome и существующий synthetic bridge, без сборок/Harness/Office.

- Saved HTML: после close iframe и portal surface отсутствуют; повторное открытие
  создаёт новый iframe, возвращает исходный ввод и делает ровно одно body read.
  Смена активного чата не меняет chat/document/URI открываемого source.
- Закрытие во время body read отменяет reader signal. Даже если транспорт вернул
  body позднее, отправляется `closeArtifactTransfer`, новая view того же source
  сохраняет свой ввод; прежняя view не возвращается. Late export cleanup уже покрыт.
- Live editor: dirty close отклонён; clean close удаляет editor/iframe, reopen
  создаёт новые и читает source один раз. Несохранённый буфер другого editor сохранён.
- Portal: пять Dock restores — один iframe load и сохранённый ввод. Existing checks
  сохраняют hide/switch, narrow/zoom, exact scope и read-only guards.
- Browser close не отправляет Run cancellation. Existing import fixture подтверждает
  late Created после close, отсутствие повторного import и автоматического запуска чата.

Добавлены только недостающие assertions в два existing fixtures. В новой проверке
другого dirty editor сначала исправлен locator: скрытый `onlyWhenVisible` editor
нужно активировать перед чтением DOM. Это ошибка проверки, не дефект приложения.
Проверены Web cleanup/команды освобождения и DOM lifetime, без heap/native handle
профилирования и реального Office Run. Windows/WebView2, pointer routing и прежнее
визуальное принятие остаются Open; новый UI не вводился. Версия не повышается:
изменены только tests/docs.

## Результаты P2b — 2026-11-11

Baseline `f918a56f`; saved Browser и HTML editor fixtures прошли до изменения.
После него прошли `browser-saved-views`, `html-editor-views`, `html-project-import`.
Saved checks добавляют foreign document/URI до body download с lease cleanup;
source-only не создаёт iframe и скрывает неподдержанные действия. Editor проверяет
read-only preview/annotation denial и отказ чужому document response без замены source.
[Замеры](../ui/review/browser-p2b.json), [source-only](../ui/review/browser-p2b-source-only.png),
[read-only live](../ui/review/browser-p2b-live-readonly.png).

Пять host-neutral checks: `browser target:`, `html editor: exact source` и три
`HTML project import:`. Изолированная net8 сборка — `f918a56f` + только P2b;
параллельный window Compile конфликт в основном checkout исключён. Нет Office/VSTO.
`html import: inert preview and exact provenance` проходит новые descriptor/source-only
assertions, затем падает на старом счётчике `before body hydration`: expected 2, got 3.
Тот же сбой воспроизведён с исходными reader/fixture из `f918a56f`; тест не засчитан
как pass. [Отдельный риск](../stabilization/RISK_REGISTER.md#browser-p2b--2026-11-11).
Pointer routing над iframe, пользовательское визуальное принятие и Windows/controller
delivery открыты. Preview source-only screenshot — capability fixture, не новый режим
настройки пользователя; размеры общих controls не менялись.

Ревью: saved HTML → source/preview → reload; затем live HTML → source и обратно;
проверить сохранённый ввод и открыть тот же снимок после смены активного чата.

## Результаты P2a — 2026-11-10

Harness перед commit: изолированный `c3a9427e` + только P2a,
без параллельных незавершённых storage-изменений.
Прошли пять focused host-neutral checks: три `HTML project import:`,
`bridge: typed artifact viewer`, `workspace files: paths and historical view`.
Проверяются реальные CAS/source reads, 15 preflight refusals, read-back drift и fault
после dispatch. Net8 Harness собран с C# 7.3; это не Office/controller qualification.
Browser: `html-project-import.test.js` и `browser-saved-views.test.js` прошли в local
Chromium; import clicks идут над Source. Pointer routing над iframe остаётся Open.

Отдельный `artifact transfer: project roundtrip and independence` падает на утверждении
`imported project can be continued through normal tools` и в чистом archive `c3a9427e`.
Он не засчитывается как pass; [риск](../stabilization/RISK_REGISTER.md#html-project-import--in-review-2026-11-10).

Ревью: открыть сохранённый HTML → меню сохранения → создать проект → вернуться
к снимку и открыть уже созданный проект. Проверить отказ на SDK/data-bound пакете.
[Широкий вид](../ui/review/browser-project-import-wide.png),
[420 px / 125%, неподтверждённый результат](../ui/review/browser-project-import-narrow.png).

## Результаты P1 — 2026-11-04

Chrome 157.0.8103.38 / macOS, production Shell + synthetic bridge. Baseline `c6659ed2`:
все три команды прошли; final тоже прошли. Дополнен только saved-view fixture:
read-only input/Enter, один switch/iframe, отсутствие unsupported actions, ready
source/preview на 420 px / 125%, очистка controls после failed reload.

Два HTML reads и два plugin opens при пяти выборах сохранены; исходник 32 000 chars;
Browser iframe остаётся с одной загрузкой после пяти layout restores. Reference
inline mechanism в той же fixture по-прежнему загружается шесть раз. Это контроль
lifetime, не заявление об общем ускорении. [Полные замеры](../ui/review/browser-p1.json).
Ready source/preview и wide/narrow screenshots просмотрены локально. Пользовательское
визуальное принятие и Windows/Office/WebView2 evidence открыты; builds не запускались.

## Визуальное ревью P1

Запуск: существующий `python3 -B prototypes/serve_ui.py --port 0`, затем адрес
`preview/web/?scenario=ready`, выведенный сервером. Saved HTML test data берутся из
существующего fixture; на настоящих данных — сохранённый проект из каталога материалов.
Процедура после реализации:

1. Открыть saved HTML через Материалы; проверить точный read-only адрес, title/version,
   reload, menu и отсутствие web navigation/Diff.
2. Ввести текст в preview; выбрать «Исходник», файл и следующую страницу; вернуться
   в preview и убедиться, что текст сохранён.
3. Move/split/hide/reopen и restore layout; проверить mode/input, затем close и late load cleanup.
4. На 420 CSS px / 125% zoom пройти toolbar клавишами Tab/Enter; проверить geometry,
   отсутствие горизонтального overflow и скрытого focus owner.
5. Открыть live HTML и plugin view; проверить их прежние reload/actions/annotations.

Для сравнения components использовать одинаковые viewport/state/theme с принятым
Dockview reference. Измерять geometry/load/read counts; не объявлять ускорение по
одному screenshot или automation wall time. В отчёте отделять локальный browser
результат от пользовательского принятия и Windows/Office evidence.

<a id="toolbar-review"></a>
## Визуальное ревью toolbar и Chat View

Production fixture: `python3 -B prototypes/serve_ui.py --port 0`, путь `/preview/web/`.
Saved HTML fixture/evidence готовит `tests/web/browser-saved-views.test.js`;
для снимков задать `BROWSER_SCREENSHOT` (префикс пути). Preview использует mock bridge.

1. Материалы → saved HTML → фокус адреса → вне поля; проверить расширение без сдвига
   страницы. Иконка у адреса показывает версию/CAS; постоянной подписи нет. ▶ / `</>`
   сохраняют выбранный файл/страницу и ввод.
2. Нажать «Обсудить» дважды: один существующий Chat View рядом, прежний draft и input
   страницы сохранены. На narrow используются вкладки одной группы.
3. В live plugin явно открыть source chat, выбрать другой чат/страницу, добавить
   аннотацию: она остаётся в draft первоначального получателя. Отправка остаётся ручной.
4. Открыть clock и `⋯`, закрыть через Escape, вернуть вкладку/раскладку; проверить
   light/dark, 420 px и 125%, narrow tools под ⋯. Upload plugin и restore сохраняют
   прежние domain guards; HTML export скачивает файлы выбранного снимка.
5. В живом HTML изменить текущую публикацию из другого агента: активная view обновится,
   скрытая — при возврате. Reload перечитывает current; dirty buffer сохраняется.

Saved fixture использует keyboard activation для layout save/restore: быстрые mouse
clicks в overlay над iframe воспроизводят известный pointer-routing gap. Успех fixture
не закрывает этот mouse/Windows evidence.
`BROWSER_POINTER_PROBE=1` включает именно эти mouse clicks без задержек/повторов.

Saved history regression (2026-11-10): проект без captured head, публикация после
открытия вкладки, поздний ответ закрытого меню, stale cursor → первая страница,
другой активный чат при прежнем exact target, retained iframe/input. Новые клики
истории проверяются над source view. Host-neutral Harness filters:
`shared HTML: saved history` и `bridge: typed artifact viewer`; первая проверка
использует 52 реальные CAS публикации и foreign document. Windows delivery отдельно.

Coverage: browser-saved-views (reuse/group placement/draft), browser-views (live annotations),
browser-lifetime (iframe retention), plugin-view-selection (адресат, independent views,
возврат из менеджера, late close), html-editor-views (buffers/modes/guards).
[Общие geometry и frozen Demo](../ui/review/browser-toolbar.json).

## Windows evidence

Минимум Windows x64 + Office x64 + VS 2022; фиксировать версии Office и WebView2
Runtime на экране. Spike сначала проверяет embedding в реальном task pane, P7 —
поддерживаемые host-приложения. Только фотографии экрана: screen diagnostics содержит
scenario ID, вариант renderer, итог, counts и причину отказа. Не просить logs/files/dumps.
Недоступное evidence оставлять Open по конкретному сценарию; P1–P4 от него не блокируются.

## Проверка текущего docs-only шага

Проверить `git diff --check`, внутренние относительные ссылки/anchors новых документов
и добавленных canonical sections, а также побайтовое совпадение `00_SOURCE_SPEC.md`
с приложением пользователя. Source-code ссылки относятся к baseline из аудита.
Результат записать в [06_PROGRESS](06_PROGRESS.md). Builds/harness/Office validation
и release/version операции в эту задачу не входят.

## F3c Workspace checkpoint evidence — 2026-11-13

Harness `HTML checkpoints:` covers manual no-chat Save, latest-only dedup, same-mtime
drift, restart/offline CAS reads, exact owner, tombstones, original-operation receipts,
monotonic ordinals and all-member dependencies. `HTML project versions:` retains the
CaptureSet/definition fault coverage; `workspace Plan:` protects the existing kind's
ownership rules. All pass. `workspace-html-versions.test.js` covers definition recovery,
expected fingerprint, shared Save, no plugin Apply, focus and 420 px/125%; common
`browser-saved-views.test.js` regression passes. Windows sharing/B02 remain open.

## F3d Document checkpoint evidence — 2026-11-13

`HTML checkpoints:` 3/3: Workspace regression plus document migration with lost cutoff
ack, publication after cutoff/restart, old exact refs/dates, current deletion refusal,
tombstones/old receipts, and new automatic revisions excluded from checkpoints.
`HTML project import:` 4/4 includes exact raw UTF-8/BOM/newlines and typed dependency/
encoding refusal. `browser target:` 1/1; `plugin versions:` 3/3;
`shared HTML: publication` 2/2. Mock build has 0 errors.
`document-html-checkpoints.test.js` checks exact dirty-editor owner, publication before
checkpoint and refusal after failed file Save. `html-project-import.test.js` retains
pending/unknown/stale/close/narrow behavior and now asserts source-only (no iframe).
These checks do not qualify native execution or Windows Office delivery.
