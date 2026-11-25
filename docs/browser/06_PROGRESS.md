# Universal Browser: статус

## Осмотр, ввод и файлы — In Review, 2026-11-25

В 17.11.0-dev ввод агента использует барьер дочернего окна WebView2. Глобальные
хуки клавиатуры и мыши удалены. Chromium проверил меню передачи управления,
фокус и узкую панель при 125%, исключение защищённых вариантов из осмотра и
повторную проверку поля импорта.

Harness проверил выбор точки, доставку PNG после невыполненного условия и чтение
байтов скачивания без живой вкладки. Нативный захват, барьер ввода, отмена жеста,
диалоги и файлы требуют проверки WebView2. [Матрица](05_TEST_MATRIX.md#видимый-ввод--2026-11-25)

## Аннотация, дерево и отзывчивость — In Review, 2026-11-20

На неподвижной подсветке Chromium измерил 8 лишних уведомлений о viewport за
8 кадров до правки и 0 после. В plugin Browser при обычном открытии количество
запросов состояния версий снизилось с 1 до 0. Дерево запрашивает список файлов
при раскрытии, меню версий проверяет пакет по запросу.

Проверки Chromium покрывают явную привязку плагина, выбор из «Исходника», запись
аннотации в адресный черновик и направленные запросы открытия папки. При 420 px и
125% подсказки, меню и дерево передают ограниченные области вырезов. Реальные
Windows/WebView2, Проводник и время холодного/повторного старта остаются открытыми.

## Single-row header and overlay restore — In Review, 2026-11-18

Browser no longer creates a second provider row at compact width. The location shrinks
to a 64 px floor while modes, versions and the one page menu remain in the header;
annotate/discussion move into that menu at 600 px and search at 480 px. The version menu
opens immediately with a loading row instead of waiting for `getBrowserVersionState`.
The content slot likewise keeps «Открытие страницы…» visible until `Ready` instead of a
blank area while WebView2 builds and navigates the exact page.

The native viewport now hides only for overlays intersecting its exact bounds. ActionMenu
publishes one shared open/close event and Browser forces a final `Layout` after close;
mutation tracking is restricted to real overlay nodes. Chromium reviewed a synthetic
420 px Browser surface (one 52 px header, no second row), and a runtime-mocked native page
ended on `Layout visible=true` after the page menu closed. Syntax checks pass. The focused
`prompt-review` suite passes 13/13, including the ActionMenu-dependent settings flow. The
focused Playwright assertions were updated but could not run because Playwright is not installed
locally. Windows/WebView2 native airspace, menu-close rendering and 125% visual acceptance
remain open.

## Repeated reset ownership — 2026-11-16

`17.3.3-dev` fixes a tab-generation ownership race. `live` source delivery and saved
version notifications are keyed by Browser tab ID; after repeated clear/initialize a
new view can register before the old view is disposed. Disposal now removes a map
entry only when the disposing view still owns the exact callback. The old generation
can close its own session without unregistering the live source or version updates of
its replacement. `bridge-bootstrap.test.js` recreates one tab twice and verifies both
source application and version refresh on the second view. Windows/WebView2 evidence
remains open.

## Browser controls and automatic handoff — 2026-11-16

Preview toolbar now swaps Reload for Stop only while the page is starting, hides all
lower actions while the address suggestions are open, keeps the overflow trigger last,
moves Comparison into that menu, removes exact-address copy controls and applies the
shared accent selected state. The separate manual-control banner is removed; leaving
Browser for the Shell/chat sends the existing exact `ResumeAgent` command while the
agent waits during user input. Annotation has a repeat-click exit, persistent exact
page markers, draft deletion and hover-only menu details. Focused Chromium fixtures
were updated; Playwright is absent locally, so native Windows/WebView2 and visual
evidence remain open.

## Discussion button and independent bindings — 2026-11-14

`16.27.1-dev`: основная кнопка открывает связанный чат или создаёт новый для источника,
связывает вкладку и раскрывает/выделяет чат в дереве. Надпись unbound удалена; выбор
другого чата перенесён в «Действия страницы». Две вкладки имеют независимые связи;
создание/выбор чата в дереве их не меняет. Реализованы guards double-click/late response
и повтор Bind уже созданного чата при известном результате создания. Запоздалый
ответ другой вкладки не перехватывает более новое выбранное обсуждение.
Office creation сохраняет source document authority; активный чужой документ и
черновики не используются. Local Browser 13/13, actual-controller discussion/export/
screenshot, Chromium multi-tab/tree/create/rebind/reveal/late-close и общие tree checks
проходят. Остаток пакета — Windows compilation/qualification и пользовательское UI
acceptance. Следующая UI-фаза, push/release не запускаются автоматически.

## A1–A7: локальные исправления завершены — 2026-11-14

`16.27.0-dev`: A7 добавляет «Скачать снимок страницы» в общее меню Browser.
Работает для exact visible preview, включая страницу без чата; привязку агенту
не выдаёт. Native capture/privacy → typed bridge → существующий data-plane → PNG.
Нет base64 в bridge, нового хранилища или фиктивного Workspace. Смена generation,
reset/close и приватные области отклоняют захват/чтение; поздний ответ закрывает lease.
На narrow перед захватом сворачивается панель и подтверждается видимый Layout.

Проверки: local Browser 13/13; actual-controller PNG/hash/foreign close/stale read;
Chromium screenshot/download/late close + offline file:// bindings/export + binding
regressions; binary reader 7/7. Wide/narrow menu просмотрены локально.
Все семь замечаний аудита реализации исправлены отдельными срезами. План целиком
**не квалифицирован**: открыты Windows WebView2 compilation/input/history/isolation/
lifetime и пользовательское принятие UI. Push, tag и release не выполнялись.

## Explicit Browser context handoff — 2026-11-14

`16.26.0-dev`, A6: trusted Shell navigation can open another connected Workspace or
plugin in the same tab. Agent Navigate remains scoped. Handoff revokes the live chat
binding; source access metadata remains separate, so Back/layout restore cannot
silently revive an old agent. Native discovery/actions/annotations enforce ChatBound.
«Обсудить» explicitly selects an existing source-project chat or creates one through
the existing project owner, then Bind verifies source scope, chat and generation.
Pending annotations stay with their captured source; late choices are discarded.
Manual pause/resume from an old chat is never transferred to the new binding.
Checks: local Browser 12/12; real two-Workspace foreign/stale/Back/restore checks;
local-browser menu/late reply/420px, saved views and StartSurface regressions pass.
Wide/narrow UI reviewed locally; user acceptance and Windows native evidence open.
Remaining implementation item: A7 user screenshot.

## Saved viewer deletion corrected — 2026-11-13

`16.25.4-dev`, A4: an open read-only plugin viewer no longer blocks Delete of its
inactive saved entry. Exact running commands and saved preparations still block it.
After the tombstone, the selected viewer SDK is immediately revoked; existing
version notifications show Removed, and retained history/CAS remains intact.
Plugin versions 3/3 includes preview-open Delete, running-command refusal without
revocation, successful Delete after completion and closed-content invalidation.
Next: A6 explicit scope handoff/rebind and A7 screenshot. Windows/UI evidence open.

## Navigation, export and recents corrected — 2026-11-13

`16.25.3-dev`, A1/A2/A5: native entry preserves query/hash; current member updates
URL, display locator and export entry together. Runtime reconciles a bounded native
entry snapshot (including replace/pop), and same-controller Back/Forward dispatch
exact native entry IDs instead of recreating the page. IDs remain runtime-only.
Late placement/control delivery cannot overwrite a newer native generation.
Confirmed runtime visits feed recents once, including links and agent navigation;
reload/failed/rejected visits do not add entries, query/fragment stay out of preferences.
Checks: local Browser 11/11, actual-controller two-page export, Chromium history
entry traversal with retained input, bindings/file:// and StartSurface/native recents.
Windows native compilation/history/focus evidence remains open. Remaining: A4, A6, A7.

## Saved-entry annotation identity исправлена — 2026-11-13

`16.25.2-dev`, A3: завершён общий annotation intake для raw/document/Workspace/plugin
HTML. Runtime сохраняет `SavedVersionId` вместе с exact source/member/content;
identity working, saved v1 и saved v3 различается даже при одинаковых bytes.
Draft/history/reveal используют существующую attachment projection без нового store.
Проверены два visual-selection сценария (включая intake/history), новый v1→v2→v3
regression и common draft Node fixture. Windows qualification и UI acceptance открыты.
Следом: A1/A2/A5 navigation/export/recents, A4 Delete, A6 handoff, A7 screenshot.

## Проверка пакета 00–08 — 2026-11-13

**План не закрыт: остались дефекты реализации, а не только Windows evidence.**
Проверен текущий `main` (`3da1992c`) с незакоммиченной universal annotation
correction (`16.25.2-dev`); исходный `e9bb52c1` использован только как база требований.
Этот статус уточняет прежние заявления о завершении local implementation ниже.
В этом проходе изменена документация; перечисленные дефекты ещё не исправлены.

| Пакет | Состояние по текущему коду |
| --- | --- |
| 00 / 01: координация и контракты | Последовательные срезы интегрированы; native history, saved-entry identity аннотаций и ручная смена scope расходятся с обязательным контрактом. |
| 02: host / network | Внутренние HTML/JS/resources подключены, сетевые Chromium probes проходят. Query/hash и native history требуют исправления; Windows compilation/isolation/lifetime evidence открыт. |
| 03: agent tools / annotations | Semantic input, media admission и общий annotation intake подключены. Разные saved entries одинакового content смешиваются в identity аннотаций; native input/IME/DPI ещё не квалифицирован. |
| 04: версии | Save/Activate/Delete/checkpoint/CAS checks проходят. Read-only viewer ошибочно блокирует удаление неактивной plugin version. |
| 05: общий Browser | Общие source/preview/find/versions/export подключены. После внутренней ссылки экспорт выбирает прежний member; нет ручного scope handoff и пользовательской команды screenshot. UI acceptance открыт. |
| 06: StartSurface / recents | Общий chooser/Home/search/restore проверен. Native link/SPA и agent Navigate не записываются в recents через общий runtime event. |
| 07: экраны / Inspector | В проверенном local scope реализовано; selected-context и layout regressions проходят. Визуальное принятие и Windows integration остаются открытыми. |
| 08: LLM без User-Agent | Закрыт в локальной реализации; проверка реальных HTTP-запросов проходит. |

Приоритет исправлений (owners остаются прежними):

1. **P1 / 02 + 05:** сохранить query/hash при native open и согласовать
   push/replace/popstate/Back/Forward без пересоздания same-document страницы.
   Обновлять текущий descriptor вместе с URL: иначе `second.html` экспортируется
   как `index.html`. Затем подавать подтверждённые посещения в recents (06).
2. **P1 / 03 + 04:** включить exact saved catalog entry в provenance аннотаций;
   одинаковые bytes у v1/v3 не разрешают reveal/reuse между версиями.
3. **P2 / 04 + 05:** разрешить Delete неактивной версии при read-only viewer,
   сохранив блокировку exact pending write/command и invalidation открытого просмотра.
4. **P2 / 01 + 02 + 05:** завершить явный ручной scope handoff с отзывом старого
   agent binding; добавить screenshot в общий UI через существующий media owner.
5. После локальных исправлений — визуальное принятие и Windows x64/Office x64/
   VS 2022/WebView2 compilation + qualification. Недоступное Windows evidence
   не блокирует пункты 1–4 и не требует выключать поддерживаемый внутренний HTML.

Проверки: 38/38 Harness, 13/13 web-наборов; три отдельные backend probes
подтвердили viewer deletion, annotation identity и неверный export entry.
Native navigation/history выводы основаны на текущем C# и ещё не воспроизведены
на Windows. Подробности, ссылки на owners и пробелы покрытия —
[Test Matrix](05_TEST_MATRIX.md#проверка-пакета-0008--2026-11-13).
Push/tag/release и Office/VSTO validation не выполнялись.

## Universal annotation correction — 2026-11-13

`16.25.2-dev`. The previous claim that implementation was complete understated a functional gap:
raw HTML and generic Workspace HTML were excluded by provider-specific staging.
All local HTML sources now use one `stageBrowserVisualSelection` command. The native
page supplies the exact source, member path, content revision and bound chat;
Shell cannot substitute a document, plugin or workspace source. Ordinary HTML needs
no project conversion. Working and saved Workspace pages use retained file evidence.
Existing ChatDrafts/attachments/CAS remain the owners; no annotation store is added.
Page identity survives history projection and prevents revealing on another member
or changed bundle. Retained-source checks in history read metadata, not source bodies.
Old document/plugin staging operations and DTOs are removed.

Passed: `visual selection:` 2/2 (including raw HTML, ordinary/saved Workspace HTML,
plugin, accepted input/model resource read, history and foreign-owner refusal),
`local browser:` 9/9, common draft Node test, Chromium annotations/420px/125%, and
actual-controller Mock compilation. Native Windows compilation/qualification and
user UI acceptance remain open. A chat must be bound explicitly; selecting another
chat never silently moves pending annotations. External network remains denied.

## Final local integration — 2026-11-13

Package 00–08 implementation is integrated with main through `e1f6b2f9`, including
native Journal spawn/control/assignment/group/deletion updates. Product version:
`16.25.1-dev`. Documentation conflicts preserve both work streams; code merged
without manual conflict resolution. Local Browser Harness on the combined latest
code: 9/9; actual-controller Mock compilation passed after the initial main merge.
UI/request/native-script, bindings and actual file:// evidence are listed below.

Semantic element input is primary; fresh-image coordinates are optional. Internal
member/resource/SDK transport remains supported. Single-page autonomous HTML embeds
binding snapshots; live Office/plugin SDK needs the app. The raw/generic Workspace annotation gap present at this integration point
is corrected in the universal annotation section above.

Open: Windows x64/Office x64/VS 2022 native compilation and WebView2 qualification
(network/worker isolation, trusted input/IME/DPI, manual takeover, media privacy,
overlays, profile/process cleanup), plus user UI acceptance. Source-only is a runtime
unavailability state, not the completed product behavior. No Windows/VSTO build,
push, tag or release was performed. No unrelated uncommitted changes were included.

## 07 scoped Inspector and route reduction — 2026-11-13

`16.25.1-dev`: Inspector and request preview resolve the selected exact conversation;
historical run/step is an explicit pin. Removed global active-chat/context/draft reads
and the duplicate detailed Inspector timeline. Existing Journal/request owners keep
bounded readers, evidence and advanced diagnostics. Browser focus does not change the
conversation scope. Narrow zoom uses the existing visible-only Inspector renderer.

Passed: two-Office context/arsenal/usage/preview and late/closed-owner cases;
Workspace/plugin and retained cross-chat request; actual request navigation/comparison,
lazy bodies, cancellation and empty/error; model-context unit suite; selective layout
restore. No Office/VSTO build. Continue current-main integration; UI acceptance and
Windows native compilation/qualification remain open. No push/release.

## F2c5 page find — 2026-11-13

`16.25.0-dev`: common menu/Ctrl+F opens bounded native page find with next/previous
and element highlighting over existing semantic capture. No second search index or
model API. Exact page/request and hidden-view cleanup are covered by Chromium UI and
native-script fixtures; Mock compile passes. Native Windows evidence remains open.
02–06 local implementation now proceeds to 07 selected Inspector/screens, then main
integration. UI acceptance, Windows compilation/qualification and release are not
claimed; no push/release.

## F2c4 native annotations — 2026-11-13

`16.24.1-dev`: shared element inspector/annotations now use the native Browser's
isolated world and existing exact-source draft owners. Removed old iframe/injected
inspector and editor annotation path. Pending comments survive navigation without
acquiring a new selection; late prepared results are discarded. Document annotations
can refer to the exact retained published source independently of the current editor.
Focused Chromium, two Harness visual-selection cases and Mock compile pass. UI remains
In Review; native Windows compilation/qualification remains open. Next: page find,
07 selected Inspector/screens and main integration. No push/release.

## F2c3 element input and viewport fallback — 2026-11-13

`16.24.0-dev`: element names remain the primary action target. Added the optional
fresh-image coordinate fallback required by 03, with same-run/request provenance,
CSS geometry and native hit-test checks. Historical/omitted/foreign images cannot
authorize it. Fixed Workspace accepted responses losing delivered read evidence;
added keyboard focus/selection read-back and the observed viewport scroll region.
Internal plugin package queries retain exact-member authority. Focused provider,
model-wire, semantic-action and Chromium checks pass. Windows qualification and
native selection/highlight remain open; then 07 and main integration. No push/release.

## F2c2 autonomous HTML export — 2026-11-13

`16.23.1-dev`: common Browser and editor export the exact selected page with embedded
binding snapshots through existing bounded readers/assembler. The old active-workspace
export/checkpoint bridge and editor-only source loader are removed. Export does not
change the publication or create a saved version. The menu distinguishes autonomous
HTML from editable source ZIP. Actual file:// execution, bindings and zero HTTP pass,
as do controller/bridge/resource checks. Live Office/plugin tools still require the
app; arbitrary multi-page source ZIP is not promised to run as one file:// page.
Remaining: coordinate/selection adapters, Windows native qualification, 07 and main
integration. No release/push.

## F2c1 Native delivery — 2026-11-13

Continued from `4fd0ba79`; native delivery now replaces the unconditional execution
refusal. One lazy isolated environment serves visible pages and plugin command
controllers; exact origins/members and Connection-Allowlist/CSP remain mandatory.
Document HTML reuses the product assembler and local vendors, RN.resources uses
scoped native leases plus the existing data plane, and plugin SDK uses its existing
instance/command owners. Old iframe resource-control delivery is removed.

The native adapter supplies isolated semantic observation, trusted CDP input with
bounded read-back, held-state cleanup, physical takeover/run pause and conservative
viewport capture. Unknown input blocks further actions until manual reopen. Internal
links/new tabs retain the owner; resource member addresses use `/files/{path}`.
Preview is the default. Source/diff/menus/hidden views exclude the native viewport;
only native readiness promotes interactive capabilities.

Checks: local Browser Harness 9; target checks; Mock real-controller compile;
Chromium binding open/read/close/subscribe, trusted click/fill, stale/private refusals
and actual file:// snapshot execution with zero HTTP; Dock placement/mode/modal/
narrow-zoom/close fixture. Screenshots show Shell layout only, with a blank native
slot. No VSTO/Office build or Windows qualification was run on this Mac.

Remaining F2c: expose exact autonomous HTML export in common Browser actions;
complete coordinate/selection adapters and their delivered-image admission. Native
C# delivery, worker routing, OS hooks, input release, captures and final profile
cleanup require Windows/WebView2 evidence. Then continue 07 and integrate main;
no push/release. The package is not declared complete.

## F2c Interactive Browser — in progress, 2026-11-13

User correction supersedes the permanent source-only interpretation: internal HTML,
JavaScript, resource bindings and plugin SDK must execute. B02 is Windows evidence
for the implementation, not a substitute for implementing it. Continue from `b5c7fb69`
(F2b plus committed main), finish native content/render/input and internal bindings,
then offline export through file://, then 07. No push/release.

The first internal slice binds exact document/CAS, Workspace CaptureSet and plugin
Check/instance members for native serving. It preserves source writes, saved-entry
identity and original domain owners; no broad filesystem mapping or implicit Save.
Host-neutral exact-member/cancellation/plugin cleanup and real-controller Mock compile
pass. Network policy uses response Connection-Allowlist plus CSP and native routes;
interactive Chrome/network probes are separate from WebView2/Windows qualification.

Required next checks include RN.resources binary/tabular bindings, bundled/local
vendors and plugin data/commands. Existing autonomous HTML export embeds data snapshots;
project ZIP export currently carries source/data files and is not itself a guarantee
of direct file:// execution. Preserve both sources and a runnable offline result.

## F2b Agent open — 2026-11-13

`16.22.0-dev`, continued from `add50212`. Local source discovery and `browser.open`
now use the actual standalone Workspace/document scope, same-run discovery evidence,
managed mutation receipts and visible Dock acknowledgement. Duplicate calls reuse
one operation; closed receipts do not resurrect pages. Unknown requires manual close.
Source-only availability is explicit and never claims a live semantic page.

Navigation uses local locators/observed links; in-process synthetic HTTPS data routes
are retained with their existing owner/lease checks. BrowserPageAutomation and unused
host JS/CSS embeds are removed. Bounded input contracts replace the old HTTP schema;
the remaining JS fixtures test historical semantic/privacy logic only.

Checks: local Browser 7, delivered-read/action admission 1, canonical binary data plane
1, actual Dock open/duplicate/close-before-reply UI; Mock compile. Native input/media,
physical takeover, coordinate dispatch and execution isolation remain B02-blocked;
Windows/Office delivery and UI acceptance are open. Next: 07, from this state.

## F4c Snapshot transfer and completion — 2026-11-13

`16.21.0-dev`, continued from `422a9d27`. Saved Workspace HTML can be exported to ZIP
or copied to a new managed project, including binary members and an offline source
root. Only declared CAS members are streamed, with cancellation/256-MiB capture
budget; the temporary ZIP has a 257-MiB bound and is removed when its lease closes.
The existing data plane has an explicit Workspace download owner, without a fake
chat. Common download/actions reuse the same UI and stale-result rules.

HtmlProjectImportService retains one publication path: hidden project, existing
file mutation/read-back, then visible registration. Copies preserve exact bytes and
source provenance in workspace config. Partial/unknown writes are not replayed or
deleted. No overwrite/restore of the original source is offered.

Completion uses bounded saved metadata pages (up to 8 families × 8 entries, final
12/default or 20/max), including offline plugin/Workspace versions. Document entries
use checkpoint metadata, not aggregates. Existing workspace registry has a metadata
projection without chat-header enumeration. Completion neither Check/captures current
files nor initializes/migrates a version catalog; first explicit domain use still
owns legacy migration. Removed entries are excluded; selection re-resolves.

Checks: Workspace/document checkpoints 3, plugin lifecycle/completion 3, downloads 4,
import 4 and local Browser 5; Workspace transfer UI and raw-import regression, Mock
build. B02/native/Windows evidence and UI acceptance remain open. Remaining: local
agent open/ack/input admission and 07; no push/release.

## F4b Common provider routes — 2026-11-13

`16.20.0-dev`, continued from `831756c0`. Material HTML/raw HTML, the live document
editor and plugin rail now open the same Browser. The editor owns dirty buffers and
writes only; preview delegates to Browser. Source-only execution remains B02-blocked.
Common page actions expose exact export, raw/project copy and return to the editor.
Pending/unknown copy is not repeated, stale completion never changes placement.

SourceComparison takes a typed Browser target and exact saved IDs for document,
Workspace and plugin providers. Metadata paging, lazy selected member reads, byte
bounds, binary refusal, cancellation and immutable source semantics are retained.
Old HTML views, iframe appearance transport and provider-specific history/comparison
bridge operations/DTOs are removed. Current document notices defer hidden reads;
deleted saved entries invalidate their exact ID, not all entries with the same bytes.

Checks: HTML editor, import, common saved versions and source diff pass in Chromium;
exact comparison 3/3, paged plugin history 1/1, paged document checkpoints 1/1, independent
package Worker and Mock build pass. Old Shell iframe fixtures are retired/replaced;
they do not qualify native execution. UI remains In Review. Workspace snapshot
export/copy, saved completion, agent local open/ack and 07 continue next. No push/release.

## F4a StartSurface and UI preferences — 2026-11-13

`16.19.0-dev`, continued from `06a98d26`. One presentational StartSurface is shared by
choose-N and Browser Home. Existing registry discovery metadata controls 4–5 primary
entries; Open chat focuses the navigation owner. Contextual technical screens remain
searchable. Dock owns 200 scoped/deduplicated recent records with bounded titles and
known kinds. Accepted visits only; query/fragment/native sessions are excluded from
recents and persisted Browser routes. Invalid entries are pruned independently;
storage failure preserves in-memory use and explains the limitation. Selecting a
recent always invokes runtime navigation/resolution again. Home creates no renderer.

Shell Panels / top group-maximize and direct split buttons are removed. Existing
group overflow and one Layout menu own these commands; native window menu no longer
calls deleted DOM handlers. Current document suggestions now read at most 100 current
metadata roots, without a full chat/aggregate/history read. Existing domain catalogs
remain the only source; no second index or browser history stack.

Checks: browser-start-surface (including stale search, 200 cap, storage failure,
privacy and narrow bounds), Dock placement/restore, selective layout pruning,
Shell/Demo metrics and Settings lifecycle pass. Bounded metadata-page Harness 1/1;
Mock build 0 errors. The older current-head discovery fixture fails before discovery
because it requests the retired Markdown save tool; recorded in BACKLOG, not counted
as evidence. Visual review screenshots are in UI docs; user acceptance remains open.
Remaining: provider actions/routes, saved-version completion and local tool open/ack
contracts, then 07. B02/Windows stays open. No push/release.

## F3d Document HTML checkpoints — 2026-11-13

`16.18.0-dev`, continued from `7149ad64`. DocumentArtifactStore.HtmlVersions stores
checkpoint metadata over existing immutable aggregates. A durable migration cutoff
imports every formerly visible revision with original refs/order/time, resumes after
a lost receipt, and excludes later automatic revisions. Existing mutation preparation
and import initialize the marker before new publications; file durability is unchanged.
The current exact head is protected from deletion; removed entries retain evidence.

DocumentHtmlVersionService uses metadata-only addressed owners; the common Browser
and saved-HTML adapter share ArtifactVersions. The old HTML default-picker branch
was removed. `getSavedHtmlHistory` remains a technical-history source for explicit
comparison, not the checkpoint inventory. Dirty editor buffers save through their
existing owner before a checkpoint is captured; failed file saves stop the checkpoint.

Exact raw HTML has a real ArtifactCatalog → HtmlProjectImportService branch: bounded
UTF-8 round-trip, exact origin/hash, one declared index.html; no neighbor enumeration,
download or source overwrite. Unsupported encoding/dependencies produce typed refusals.
The common raw-resource action and Workspace snapshot copy/export/compare are F4 adapters.
Checks: HTML checkpoints 3, import 4, exact Browser target 1, plugin catalog regression 3,
shared HTML publication regressions 2; Mock build 0 errors. Document dirty-buffer UI
and existing import lifecycle/source-only fixtures pass. Narrow screenshot reviewed.
UI acceptance, B02/native execution and Windows/Office qualification remain open.
Next: unified provider navigation/actions, StartSurface/recents and local tool gates,
then 07. No push/release.

## F3c Workspace checkpoints — 2026-11-13

`16.17.0-dev`, continued from `8c5f3dae` in an isolated worktree while main has
independent Journal work. WorkspaceHtmlVersionService coordinates definition pin →
sorted CaptureSet handles → workspace publication lease. DocumentArtifactStore owns
HtmlProjectVersion records, file dependencies and the same saved-entry catalog.
User Save has no fake chat; Run provenance requires the actual active workspace run.
One commit publishes manifest/entry/catalog/receipt. History reads only exact CAS.

Common Browser now exposes Save/list/delete and a guarded «Состав проекта» form.
Direct project resolution is independent of suggestion-page bounds. Offline roots
keep saved history; removed entries never resolve to the latest content. Definition
mutation remains in WorkspaceStore, outside general file-tool control-path access.
Checks: Workspace checkpoint lifecycle, coherent definition/capture and existing
workspace Plan ownership; Workspace UI recovery/narrow dialog and plugin picker
regression. Screenshots reviewed at 420 px/125%. UI acceptance, Windows sharing,
B02 native execution remain open. Document HTML migration/checkpoints, exact raw
HTML import and saved-project compare/export adapters continue next; source files
are never silently restored from a checkpoint.

## F3b Plugin cutover — 2026-11-13

`16.16.0-dev`: Application, Bootstrap, agent tools и Browser используют один saved-entry
catalog. Check не сохраняет; Save не активирует; Apply закрепляет saved entry и
active revision своего session/run. Явный semantic выбор — ordinal/unique label;
`plugins.versions` отдаёт bounded metadata без runtime IDs. Чужой Save и source edits
не меняют prepared Apply; старый candidate protocol и process approval после restart
не восстанавливаются. Pending/live execution блокирует удаление exact entry.

Plugin sources/saved entries открываются через общий Browser; plugin iframe/view,
release view, toolbar/template/CSS и старые Apply/PublishedRelease writers удалены.
Direct locator не зависит от страницы suggestions. CAS snapshot читается даже при
недоступной source directory; broken manifest оставляет history и disabled Save.
UI сохраняет исходный operation ID при Unknown, не повторяет запись автоматически.

Необходимая часть 06: existing Dock owner нормализует layout schema 1→2, удаляя
неподдерживаемые descriptors по одному. Соседние вкладки/группы/порядок сохраняются;
неудачное преобразование не перезаписывает preference. Срез продолжен с нового
HEAD `59c101f9` (независимый Journal/Feed commit); его изменения не включались повторно.

Checks: `plugin versions:` 3 cases; prepared tools, bounded history, source comparison,
commands/cancel и bootstrap — всего 8 focused cases; Mock build — 0 errors.
`browser-saved-views` проверяет Save/Delete, distinct entries одного payload, Unknown
reconcile, failed Check и 420 px/125%; `local-browser` и Dock pruning — pass.
UI In Review; native B02 и Windows/Office evidence открыты. Legacy plugin UI fixtures
переносятся на общий Browser в следующем adapter срезе; native annotations не квалифицированы.
Далее F3c: document/Workspace HTML checkpoints + raw HTML CreateProject; затем общие
provider adapters, StartSurface/recents и оставшиеся native tool gates, после этого 07.


## F3b core — saved-entry catalog, 2026-11-13

PluginStore получил explicit Save/Activate/Delete/List на прежней ResourceAuthority.
SavedVersionCatalog — общий внутренний metadata algorithm владельцев, без новой базы
или копии файлов: constant-size head, отдельные immutable entries и operation receipts.
Ordinal монотонен; tombstone entry не удаляет release/CAS. Same-operation reconcile
возвращает исходный receipt с текущим Removed; новый Save сравнивает только latest
available. Catalog и active entry/release публикуются атомарно. ActiveRevision отдельно
от catalog revision: чужой Save не отзывает подготовленную активацию; disable/hide
отзывают. SavedVersionException.MayHavePublished отличает Unknown от no-effect.

Migration закрепляет cutoff registration chain, сохраняет published releases в
стабильном временном порядке и возобновляется по receipts; never-active кандидаты
не становятся версиями. Backend lifecycle + lost-receipt tests — 2/2, прежние
publication/history — 2/2. Это промежуточный commit без product bump: Application,
UI и plugins.save/apply переключаются следующим срезом. Старый Apply допускается
только до появления каталога данного plugin; после этого требует saved entry.


## F3a — member-set capture prerequisite, 2026-11-13

WorkspaceStore теперь владеет explicit HTML definition, expected fingerprint и
pinned config lease. Import записывает известный состав; Browser source использует
его. Старый HtmlEntryPath без состава читается; Save требует ProjectDefinitionRequired.
WorkspaceFileService CaptureSet удерживает sorted scopes/все read handles до commit,
использует общий CaptureOpened и existing CAS; 512 members/256 MiB, без всего проекта
в RAM. Plugin Check переключён с последовательных повторных чтений на этот путь.

Проверки: HTML project 4/4, plugin immutable/actors/vendor по 1/1, file snapshots 1/1.
Fault/cancellation/definition lock, binary CAS, stale config и content drift проверены.
Windows sharing/editor/reparse evidence открыт. Это промежуточный invariant commit
без product bump; дальше F3b catalog + Save/Activate/Delete, без смены исходной базы.


## F2a — common capability и media delivery, 2026-11-13

`16.15.1-dev`: Workspace/plugin-source получает Browser отдельно от Office target;
`core.find/read/search type=browser` используют тот же Gateway/authority. Старый
borrowed Office Browser route закрыт. Terminal и one-shot media message публикуются
одним ConversationRunCommit; следующий реальный LLM request содержит PNG из CAS.
После запроса/restart hydration исключается, immutable observation остаётся.
Non-vision/budget/preparation failure даёт error/loaded=false; final wire guard
не отправляет запрос, если обязательные image parts исчезли при сериализации.
Semantic snapshotTarget теперь сохраняется общей model projection.

Qualified native capture seam проверяет exact page, viewport/control, privacy,
PNG/pixel/byte bounds до публикации. Проверки используют fixture pixels: **это не
native capture qualification**. B02 по-прежнему блокирует production renderer,
media и input. browser.open, local navigation/action расширения и trusted input
остаются F2b после version adapters; никакого неявного открытия окна нет.

Проверки: local browser 5/5 (включая реальные запросы vision/non-vision, restart,
privacy/stale/retained provenance), existing browser guards 9/9, pinned Office 1/1.
Далее F3 durable version catalog/CaptureSet, затем provider route/UI cutover.


## F1a — local source-only Browser, 2026-11-13

`16.15.0-dev`: один `LocalBrowserPageRuntime` владеет 16 вкладками, 64 visits на
вкладку и bounded Open receipts. Open/Attach различаются; повтор и поздний Open
после Close не создают другую страницу. Back повторяет exact resolution; удалённая
entry не заменяется другой с теми же bytes. Home не создаёт renderer/environment.
Typed `browserCommand` заменяет external pilot command; `RNA_BROWSER_PILOT` удалён.
Общий Browser source view использует PreviewSurface, Dockview и существующий text
viewer: 32K страницы, guarded revisions, local completion с generations.

B02 принудительно закрывает исполнение, live reads/actions/media и новые аннотации.
Старый native singleton и Shell plugin-frame transport удалены; hidden plugin
commands имеют ту же обязательную admission и отдельную lazy local environment,
без Shell/Edge profile. Авторский inline HTML в чате вынесен отдельно: completed
fenced HTML показывается статически без scripts, а Play создаёт transient
`InlineHtml` page в native Browser. Только эта page исполняет authored scripts,
имеет fixed CSP/network denial, read-only address и 30-секундный bounded lifetime;
close/deadline закрывает controller. B02 для обычных Browser actions/media по-прежнему
закрыт; это **не квалифицированный native renderer/input/network**. Provider
source/versions routes ещё объединяются в F3/F4; старые iframe-specific web fixtures
заменяются вместе с их consumers. Отдельный P1 остаётся в static message preview:
авторская ссылка после пользовательского клика может перейти во внешний URL; scripts
и automatic subresources при этом запрещены. Play-page navigation policy этим
статическим iframe не управляет.

Проверки: Harness local browser 3/3, exact target 1/1, typed bridge 1/1;
MockDemo host-neutral build — 0 errors. Production Chrome: exact owner/attach,
late completion, external locator refusal, hide/show, close, narrow/125%; snapshots
в UI Migration Plan. Native Office/VSTO не запускались. Далее F2 common capabilities
и исправление media materialization, затем F3 versions/member-set.


## Единый локальный Browser — реализация пакета, 2026-11-13

Scope пользователя заменяет external P5/P6 roadmap ниже: один local page runtime,
local navigation, общий Browser UI/tools, явные saved checkpoints и StartSurface.
Ниже сохранена история прежнего внешнего Browser, не разрешение его дальнейшего развития.
Работа последовательная на `main`, исходный HEAD `e9bb52c1`; существующий незавершённый
preview/automation patch включён в scope по подтверждению пользователя.

| Этап | Фактический результат / следующий шаг |
|---|---|
| 08 / `702f3d28` | `16.14.4-dev`: LLM без User-Agent; 12 loopback requests, Harness 1/1 |
| 04 V1 | Actor/run-scoped candidates, package reuse, source guard до dispatch; три focused Harness cases (authority, preview/grants, published history) |
| F0 | `4a63288a` extraction + host-neutral page/owner/target/version/capability contracts, typed local resolve/suggestions и kind-specific UI validation. Address/scope fixture + 9 gateway/action regressions + saved-views Chrome проходят; native singleton/renderer ещё переключается в F1 |
| Ранний 02 | `16.14.6-dev`: HTML proxy/bridge/origins и deployment controls/issuer path удалены; external launch/URL denied. 9 regression + 2 denial Harness, Settings Chrome wide/narrow/125% и HTML assembly 7/7 проходят. F0/F1 local delivery и B02 остаются открыты |
| F1–F4 | Local delivery + adapters, tools/media, Save/Activate/Delete, navigation/Dock; каждый срез продолжает текущий HEAD |
| F5 / 07 | Cleanup/canonical docs, затем отдельное сокращение экранов/Inspector |

Windows/WebView2 network enforcement (B02), native input и Office delivery открыты.
Активный local preview не может заявлять strict isolation без runtime qualification;
при неподдерживаемой границе требуется source-only с причиной. UI ещё не принят визуально.

## Подписанная конфигурация — In Review, 2026-11-12

`16.13.0-dev`: generic deployment-config.bin; Developer password unlock, key path,
sites/manual-any, save/folder/lock. Старые версии политики не применяются даже с
корректной подписью; агент не получает manual-any authority. PFX/PowerShell path удалён.
Разовые Mac C# и Windows GUI utilities используют общую генерацию encrypted .bin;
public trust embedded после генерации, private key gitignored. Реальный пароль владелец задаёт локально.
11 Harness + production Settings fixture проходят; Mac utility generation/rotation
проверены с temporary issuer. Windows GUI/Office/WebView2 compile/delivery Open.
[Контракт/настройка](03_CONTRACTS.md#signed-access), [evidence](05_TEST_MATRIX.md#signed-access).
Windows utility теперь собирается отдельным `build-deployment-keys.cmd`. Public trust
пока отсутствует, поэтому сборка предупреждает о закрытом Developer/external Browser;
после генерации ключей нужен reload проекта и rebuild. Путь private .bin становится
default редактора из build metadata. Ошибки Office из фото исправлены в исходниках;
повторная Windows compilation остаётся открытой.
Первый запуск Windows key utility показал общий отказ самопроверки до записи файлов.
Генерация .NET Framework переведена на CNG RSA 3072, этап ошибки теперь виден в GUI;
повторное фото всё ещё показывает прежний общий отказ. Сериализация закрытых RSA
параметров теперь явная; BIN сохранён. Точная причина на Windows и повторная проверка
новой GUI сборки остаются открытыми.
Далее P6h image delivery; diff/P4b отложены. P6g отправлен в origin: `d1e7b4a2`.


Дата: 2026-11-11. Scope: P0–P3 baseline, P4a source diff baseline, P5a native pilot,
P6a/P6b read/local actions, P6c visualization, P6d user control/access, P6e navigation,
P6f external actions и P6g retained research observations.

## P6g: исследование нескольких страниц — In Review

`16.12.0-dev`: source URL/title/time и immutable snapshotTarget через existing
ResourceAuthority/CAS/context. Facts A/B остаются доступны после navigation,
compaction и close/restart; historical read не даёт live action authority.
Text node расширен до 2000 символов при прежнем total budget; полного DOM/image
capture нет. 10 Harness + 3 Chrome fixtures проходят; [evidence](05_TEST_MATRIX.md#p6g).
Windows native compilation/delivery Open. P6f закоммичен `c75218b2`.
Далее P6h safe screenshots/image delivery; дальнейший diff/P4b остаются отложенными.

## P6f: external actions и link navigation — In Review

`browser.fill/click` работают на разрешённых страницах с bounded verification;
`browser.navigate` принимает url либо observed linkName. Exact href остаётся runtime-only,
проверяется повторно, затем используются existing site/redirect/load guards. Cursor и
manual takeover сохранены. 9 Harness + 3 Chrome fixtures проходят; [evidence](05_TEST_MATRIX.md#p6f).
Windows compilation/delivery Open. Предыдущие срезы закоммичены отдельно:
P4a `95b40bc5`, P6e `38959ae6`; P6f product `16.11.0-dev`, не release.

По вопросу пользователя сверены [model results и image snapshots](03_CONTRACTS.md#model-results):
сейчас есть bounded semantic view и отдельные dev web.verify PNG/trace; external image
delivery модели нет. Старое mutable Browser observation может выпасть из context.
P6g выше добавляет retained research results/источники; P6h safe screenshots ещё Planned.

## P6e: agent navigation — In Review

В existing странице добавлен `browser.navigate` с delivered read, initial/redirect/final
site access и новым runtime document binding после загрузки. Trusted input останавливает
agent dispatch; timeout/unknown не replay и не освобождают поздние redirect. 9 Harness
cases в отдельной копии `de343788` + P6e и 2 Chrome fixtures проходят; [evidence](05_TEST_MATRIX.md#p6e).
Windows compilation/delivery Open. Bounded external fill/click и semantic links
добавлены последующим P6f выше; ограничения полного research API сохраняются.

## P4a: baseline завершён; дальнейшая доработка отложена

Режим «Сравнение» читает выбранную immutable пару HTML/plugin versions через existing
owners; bounded text, файл/статус, без preview data и изменений публикации. 3 Harness
cases и 2 production Chrome fixtures проходят; wide/narrow/125% просмотрены.
[Evidence](05_TEST_MATRIX.md#p4a). Visual acceptance/Windows delivery открыты.
По уточнению пользователя diff и P4b не в приоритете; продолжение — P6e navigation.
Owner: Web Browser/PreviewSurface; Application/Core — sessions/contracts/evidence;
Office/WebView — experimental P5a native adapter. P1, P2a и P2b реализованы, **In Review**.

## P6d: ручное управление и сайты агента — In Review, 2026-11-11

Ручной ввод блокирует mutations страницы и запрашивает паузу exact bound Run через
existing Inbox; другой агент не может её снять. Текущая редакция 2026-11-16 отправляет
typed resume при явном уходе из Browser и инвалидирует старые observations/preparations;
неизвестный эффект и Stop сохраняют свои guards.
Отдельный список сайтов принимает exact HTTP(S) origins и `*.domain`; default deny
для external model reads, свободная ручная навигация, отдельные HTML network grants.

8 Browser Harness checks, existing pause authority/race check и три Chrome fixtures
проверяют срез; wide/narrow/125% UI просмотрен. Native event/Office/Windows delivery,
iframe input и визуальное принятие остаются открытыми. External actions всё ещё local
probe only. Product `16.7.0-dev`, фиксируется по запросу пользователя. [Контракт](03_CONTRACTS.md#p6d-user-control),
[запуск/ревью](05_TEST_MATRIX.md#p6d). Нового store/scheduler/registry нет.

## P6c: видимые действия агента — In Review, 2026-11-11

Реализован запрошенный анимированный указатель: движение к actual target, outline,
click pulse, статус по runtime terminal и исчезновение через 2,5 s без действий.
Ручной ввод/мышь, scroll/resize, native hide/navigation убирают декорацию сразу.
Один общий view в closed shadow root native page, existing product tokens;
model API, отдельный store, системная мышь и способ DOM fill/click не меняются.

7 Harness checks и два Chrome fixtures проходят. Просмотрены actual page content
wide и narrow/125% screenshots; visual acceptance и Windows/WebView2 delivery открыты.
[Scope](04_MIGRATION_PLAN.md#p6c-action-visualization), [контракт](03_CONTRACTS.md#p6c-action-visualization),
[запуск/4 действия ревью](05_TEST_MATRIX.md#p6c). Product `16.6.4-dev`, commit `67a45b29`.

## P6b: local actions — In Review, 2026-11-11

Готов первый local workflow read → fill → read → click → verify: два semantic tools,
exact delivered observation, одноразовая native preparation, повторные element/user
checks и read-back. Existing ToolRuntime/policy и mutation journal сохраняют эффект;
unknown не повторяется и блокирует дальнейшие mutations страницы до manual reopen.
Office/bound Workspace используют один handler, UI и второй session store не добавлены.

Семь focused Harness checks проходят на изолированной копии baseline `478edb71` с
Browser-срезом: рабочий tree одновременно меняется в storage/UI. Два Chrome fixtures
проверяют production isolated-world script. Windows compile/WebView2/controller
qualification остаётся Open; P6 не объявлен поддержкой произвольных сайтов.
[Контракт](03_CONTRACTS.md#p6b-local-actions), [evidence](05_TEST_MATRIX.md#p6b).
Product `16.6.0-dev`; P6b закоммичен `fa9e0176`.

## P6a: semantic read — In Review, 2026-11-11

Реализован read-only consumer одной страницы P5a: `core.find/read` через existing
Gateway, с chat ownership, exact document guard и navigation generation. Native
capture — isolated world, bounded semantic data без текстовых значений controls и
private regions; sourceComplete=false. Existing CAS/authority сохраняют evidence;
новых session stores/API управления сессиями нет. Bound Workspace использует
`type=office`; standalone Workspace без Office binding пока не подключён.
Пять адресных Harness checks и два Chrome fixtures проходят. Capture/controller
delivery и compilation на Windows остаются Open. [Контракт](03_CONTRACTS.md#p6a-semantic-read),
[evidence](05_TEST_MATRIX.md#p6a). Product `16.5.0-dev`; код и локальные проверки завершены.

## P5a: WinForms в Dockview — In Review, 2026-11-11

По выбору пользователя начинаем с целевого Dockview, без предварительного отдельного
окна. Под `RNA_BROWSER_PILOT=1` готова одна ручная внешняя вкладка с общим toolbar,
HTTP(S), назад/вперёд/reload, временным InPrivate-профилем и экранной диагностикой.
Page/policy отделены от native placement; fallback-окно появится только при выявленном
блокере. Agent tools, persistent profiles и второй session store не вводятся.

Два host-neutral Harness checks и новый browser fixture проходят; existing Browser
lifetime также проходит. Wide/narrow Shell screenshots просмотрены с synthetic native.
Windows compilation, фактические HWND/DPI/focus/IME/overlays/process cleanup и
визуальное принятие открыты. P5 целиком не закрыт. Следующий шаг P5a — native evidence
при первом доступном Windows-запуске; P3/P4 продолжаются независимо.
[Запуск и точные границы проверки](05_TEST_MATRIX.md#p5a).

## P3b: актуальность восстановления release — In Review, 2026-11-11

P3a закоммичен `8d337666` (`16.3.2-dev`). В следующем срезе исправлен stale restore
сохранённой plugin-вкладки: current head читается при открытии меню, guard больше
не хранится в Dock route. Поздний ответ/ошибка каталога не разрешают действие;
конфликт после чтения не повторяется автоматически. Instance и iframe сохранены.
Existing `browser-saved-views` red → green, включая 1280/100% и 420/125%; новых API
или stores нет. [Evidence/ревью](05_TEST_MATRIX.md#результаты-p3b--2026-11-11).
Закоммичен `13a4a5b8` (`16.3.3-dev`); прежние релевантные browser passes переиспользованы,
pre-commit version check прошёл. Visual acceptance и Windows/WebView2 evidence открыты.

## P3a: ошибка исходников без подмены release — In Review, 2026-11-11

Первое открытие plugin workbench после failed source check больше не подставляет
active release. Ошибка остаётся видимой без iframe; прежний рабочий preview при
failed refresh сохраняется. Watcher, manual retry и явная команда active release
проверены. Исправлена существующая ветка PluginView; новых services/DTO/UI нет.
Focused red → green и независимые plugin views прошли; общий browser fixture
остановился на прежней focus assertion до нового сценария. [Evidence/ревью](05_TEST_MATRIX.md#результаты-p3a--2026-11-11).
Остаток P3, визуальное принятие и Windows/WebView2 evidence открыты.

## P2c: автоматический lifetime — проверен host-neutral, 2026-11-11

Пользователь утвердил автоматическое управление: switch/hide/move/split сохраняют
страницу и ввод; close вкладки освобождает renderer/leases; reopen загружает target
заново. Отдельные список sessions/команда завершения и лимит закрытых живых страниц
не нужны. Run, сохранённые данные и dirty source guards остаются у прежних owners.
Начатый незавершённый код detached sessions удалён; P2b закоммичен `36a44073`.
План/контракты и canonical UI docs приведены к [решению](02_ARCHITECTURE_ADR.md#lifetime-authority-и-восстановление).
P2c проверил existing lifecycle: четыре browser fixtures прошли, production-правки
не понадобились. В existing saved/editor fixtures добавлены close/reopen готовой
страницы и поздний body после повторного открытия. Новый iframe, одно source read,
сброс preview-ввода, dirty guards и отсутствие Run cancellation подтверждены.
[Evidence и границы](05_TEST_MATRIX.md#результаты-p2c--2026-11-11). Изменены tests/docs,
без нового runtime/UI и bump версии. Windows/Office и прежнее визуальное принятие открыты.

## P2b: цели и возможности HTML — In Review, 2026-11-11

Общий Application resolver проверяет exact source/scope/kind по metadata существующих
owners. Typed descriptor приходит в прежних preview/page/workspace responses, без
отдельного запроса, store или дополнительной гидрации. Saved snapshot остаётся
неизменяемым, raw HTML — inert source; доступное live чтение сохраняется при запрете записи.
UI проверяет адресата до применения и использует подтверждённые capabilities;
неподдержанный preview не создаёт iframe, поздний/чужой ответ не заменяет источник.

Пять focused host-neutral checks и три browser fixtures прошли. Старый raw import
fixture падает также без P2b, вынесен в риск. [Evidence и ревью](05_TEST_MATRIX.md#результаты-p2b--2026-11-11).
Визуальное принятие и Windows/controller delivery открыты. Model semantic bindings,
plugin grants, managed source preview и runtime session lifetime этим срезом не заявлены.

## P2a: самостоятельный проект из снимка — In Review, 2026-11-10

«Сохранение проекта» → «Создать проект из снимка» копирует exact сохранённые
HTML/CSS/JS в managed workspace. Application import использует существующие
WorkspaceStore/WorkspaceFileService; исходники — файлы, история/evidence — CAS.
Каталог открывает проект после read-back всех файлов. Исходный artifact не меняется.
Пределы: 100 файлов / 16 МиБ UTF-8; data bindings, распознаваемые SDK/vendor/external
references отклоняются до записи. `Created` доказывает копирование исходников,
не исполнение страницы; сборка/preview самостоятельного проекта ещё впереди.

Typed результаты Created/Rejected/Unknown различают подтверждённую копию, отказ
до записи и возможный эффект. Unknown сохраняет папку для явной проверки без replay.
Поздний ответ не меняет активную вкладку; повторное открытие использует созданный
workspace. Автоматического чата/Run нет. Новый revision store или adapter не введён.

Пять focused host-neutral checks и два browser fixtures прошли; старый transfer
roundtrip падает также на чистом `c3a9427e` и записан отдельным риском. Office/VSTO
не запускались. [Scope и остаток](04_MIGRATION_PLAN.md#p2a-импорт-самостоятельного-проекта--in-review-2026-11-10),
[проверки и скриншоты ревью](05_TEST_MATRIX.md#результаты-p2a--2026-11-10).
Визуальное принятие пользователем, pointer routing и Windows delivery остаются Open.

## Продолжение: проверки P1 и граница P2a — 2026-11-10

`browser-views` исправлен под текущий responsive toolbar: «Обсудить» открывается
через «Инструменты страницы», когда кнопка скрыта. Полный live HTML/plugin сценарий
прошёл на локальном Chrome 157.0.8103.51: annotations, exact recipient, retained iframe,
restore/move, narrow/zoom и late cleanup. Это исправление теста, не pointer routing.

`BROWSER_POINTER_PROBE=1` теперь проверяет доставку pointerdown/up/click и печатает
parent/iframe recipients. Повтор поймал все три события в «Сохранённый HTML A» вместо
«Сохранить раскладку», без таймаута на следующем действии. Обычный saved fixture прошёл
(2 exact HTML reads, retained input, source ≤32K, 420 px/125%). Изолированные простые страницы
без RNAssistant не воспроизвели сбой; точная причина и Windows evidence остаются Open.
Ненадёжные CSS/таймерные обходы в production не добавлены.

На этом этапе подготовлен конкретный [P2a](04_MIGRATION_PLAN.md#p2a-импорт-самостоятельного-проекта--in-review-2026-11-10):
самостоятельный workspace из exact снимка, managed source files под existing workspace
owner, CAS для версий/evidence. Последующая реализация import описана выше.

## История сохранённого HTML — исправлена host-neutral, 2026-11-10

Typed getSavedHtmlHistory разрешает current document publication из exact target;
существующие DocumentArtifactStore и ArtifactLibraryProjectionService возвращают
метаданные порциями по 50. Нет чтения HTML bodies, нового store или смены chat selection.
Clock доступен без captured head и перечитывает список при каждом открытии. Поздние
ответы старого меню не применяются; retry stale cursor начинает с первой страницы.
Открытый снимок, iframe, файл исходника и ввод сохраняются.

Прошли CAS history fixture (52 публикации другого чата, foreign document, paging,
stale cursor), typed artifact bridge и browser-saved-views (свежая версия, no captured
head, late menu response, другой активный чат, сохранённый iframe/input, 420 px/125%).
C# проверен в isolated checkout d0ab9d09 + этот fix; в основном checkout параллельные
agent/storage edits. Windows delivery и визуальное принятие пользователем открыты.
[Меню истории](../ui/review/browser-history.png): v3 — текущая публикация, v1 — открытый снимок.

Pointer-routing остаётся Open: быстрые клики по menuitem попадают в sandboxed iframe
даже с нативным modal dialog. `BROWSER_POINTER_PROBE=1` сохраняет воспроизведение;
обычный saved fixture использует keyboard layout actions, новые history actions —
мышь над source view. Ненадёжные CSS/top-layer эксперименты удалены.

## Строка браузера и обновление HTML — In Review, 2026-11-10

Реализовано уточнение пользователя: слева назад/вперёд/reload/аннотация, затем адрес
и provider actions. Фокус раскрывает адрес на всю строку и показывает инструменты;
blur/Escape сворачивает. До 600 px правая группа открывается через ⋯. Постоянная
подпись снимка и отдельная title/path row удалены. Название/версия/хранение открываются
у адреса через общий ActionMenu. CAS/files — место хранения; export не объявляется
созданием независимого workspace. Публикация plugin сохраняет прежние проверки.

Исправлен Web bug живого HTML: reload вызывал только reloadPreview локальной копии,
а resourceChanged уведомлял только привязанные данные. Теперь reload читает metadata
через existing getHtmlWorkspace/RefreshSelected, document notice обновляет чистую view,
hidden view читает при activate. Новое событие во время read требует свежего результата.
Dirty buffer сохраняется; смена исходника блокирует stale write. C#/bridge не менялись.

Проверены saved Browser, live HTML editor и plugin selection в локальном Chromium.
Новые HTML checks покрывают manual reload, другой agent/chat, hidden activation,
событие во время read, чужой scope, повторную generation и dirty buffer. Saved fixture
проверяет ширину адреса, неизменную геометрию iframe, focus/menu/narrow/125%, retained
input/modes и late cleanup. Два HTML читаются дважды, два release открываются дважды;
source page 32K, overflow 0. Ранее пройденный lifetime повторно не запускался.

[Строка](../ui/review/browser-address-wide.png),
[фокус адреса](../ui/review/browser-address-focused.png),
[420 px / 125%](../ui/review/browser-address-narrow.png),
[сведения](../ui/review/browser-address-info.png),
[live HTML](../ui/review/browser-address-live.png), [замеры](../ui/review/browser-address.json).

Открыто: saved exact view перечитывает выбранный снимок, его lifetime не превращён в
follow-latest. Независимый managed workspace, CAS → workspace/plugin, Diff и native URL
остаются следующими domain-срезами. Свежая saved history реализована адресным чтением
метаданных в срезе выше; выбранный exact snapshot автоматически не заменяется.
Pointer routing поверх iframe по-прежнему Open: saved layout restore проверяется
клавиатурой, быстрый mouse click воспроизводит старый риск. Windows/Office и визуальное
принятие пользователем открыты. Build/commit/push не выполнялись.

## Продолжение P1: toolbar и обсуждение — In Review, 2026-11-05

Пользователь одобрил концепцию и выбрал **отдельный Chat View рядом в Dockview**.
Общий PreviewSurface получил compact icons: play/code, selection/clock/layers/chat;
редкие plugin actions перенесены в общий ActionMenu. Публикация использует прежний guarded handler; после уточнения — upload icon. HTML source modes сохраняют aria/title/pressed и прежние guards.
История HTML/plugin также перенесена в ActionMenu: собственные details/popover и CSS
удалены; проверены pagination, Escape/focus и меню при 420 px / 125% без обрезания.

«Обсудить» повторно открывает exact существующий Chat View рядом; narrow использует
одну группу. Draft/composer не клонируются, iframe не перезагружается. Plugin view
закрепляет workspace/session по явному выбору исходного чата, ошибки и annotation
drafts адресуются ему. Исправлен preserveChatOwner: переход из менеджера к Browser
больше не возвращает старый чат через отложенную загрузку project catalog.

Пройдены Chromium проверки: browser-saved-views, browser-lifetime,
plugin-view-selection, html-editor-views. browser-views остаётся нестабильным. Проверены reuse/draft retention, две загрузки
двух saved HTML/releases, 32K source pages, одна iframe load за пять restores,
аннотация после выбора другого чата, late cleanup, narrow/125% и keyboard.
Baseline и повторные live HTML annotation проверки периодически завершаются timeout;
последняя попытка красная. Зафиксировано попадание pointer events в iframe под
кнопкой сохранения без вызова stage; устойчивого исправления нет.
[Открытый риск](../stabilization/RISK_REGISTER.md#browser-annotation-pointer-routing--open-2026-11-05).

[Компоновка с чатом](../ui/review/browser-toolbar-wide.png),
[420 px / 125%](../ui/review/browser-toolbar-narrow.png),
[сверка controls с frozen Demo](../ui/review/browser-toolbar.json).
Концепция Approved; production visual acceptance **Open**. CAS/project ownership,
управляемые и файловые workspace, настоящий Diff, browser sessions и external native
URL не реализованы этим presentation-срезом. Runtime/bridge/storage не менялись;
Windows/Office/WebView2 qualification остаётся отдельной. Commit/push/build не выполнялись.

## Вход и документы

| Документ | Назначение |
|---|---|
| [00_SOURCE_SPEC](00_SOURCE_SPEC.md) | Точная копия задания пользователя, historical target input |
| [01_AUDIT](01_AUDIT.md) | Реальные routes/owners, reuse/remove и открытые gaps |
| [02_ARCHITECTURE_ADR](02_ARCHITECTURE_ADR.md) | Proposed решения, native alternatives и Windows spike |
| [03_CONTRACTS](03_CONTRACTS.md) | Proposed semantic API/runtime bindings и P1 presentation interface |
| [04_MIGRATION_PLAN](04_MIGRATION_PLAN.md) | Очередь P0–P7, конкретный P1, проверки/removal/rollback |
| [05_TEST_MATRIX](05_TEST_MATRIX.md) | Existing coverage, минимальные новые сценарии, Windows gates |

Исходное приложение: `RNAssistant_Universal_Browser_Agent_Spec(1).md`, сохранено
2026-11-04 без изменения байтов. SHA-256:
`0776c4c3d8f5a02c596b1a5b1d83554e8aa6f9a443b191ba7b27f86250f373d6`.
Аудит закреплён за `b9173e0a7c060e7c60fceb2e2a4ce39996f4b5db` (`main`).
Прежний предварительный обзор был на `ee43b98a`; источник задания ссылается на ещё
более ранний `2c8de087`. Эти hashes не заменяют фактический baseline аудита.

## Исходный P0/P1: выполнено и статус решений

- Сохранён исходник и подготовлены шесть документов по фактическому коду.
- Согласовано пользователем: сначала документы + план; затем продолжение P1.
  Страницы — вкладки общего Dockview, без собственных вложенных tabs.
- Учтены existing Browser/PreviewSurface, exact saved views, HTML lineage, plugin
  publication/grants и annotation intake. Повторная миграция удалённых viewers не нужна.
- Зафиксированы отличия от задания: runtime-only IDs, core reads, SessionEvent вместо
  отдельного AgentEventLog, разные semantics HTML restore и plugin active-release restore.
- P1 реализован от `c6659ed2`: PreviewSurface владеет read-only address и modes,
  BrowserObjectView — lifecycle связи, HtmlArtifactView — содержимым/mode/file/page.
  Локальный mode toolbar и его CSS удалены; повторной модели/iframe нет.
- Other providers, exact links/versions/export, limits и data authority сохранены.
  Остальные архитектурные решения Proposed; native renderer не выбран без Windows evidence.

P0 documentation подготовлен; P1 browser implementation проверен локально.
На момент исходного P1 срезы P2–P7 ещё не начаты; текущий статус — в начале документа.
Native/Office qualification не закрыта.
Глобальные приоритеты стабилизации и очередь других UI-срезов не меняются.

## Исходный P0/P1: проверки и ограничения

P0: source integrity, diff и 88 внутренних ссылок/anchors проверены без ошибок,
builds/tests не запускались. P1: JS syntax/diff и три browser fixtures на baseline
и после изменения прошли: `browser-saved-views`, `browser-views`, `browser-lifetime`.
Среда: Chrome 157.0.8103.38 на macOS, synthetic bridge, без моделей/Office.

Сохранены два чтения двух HTML и два открытия двух plugin releases при пяти выборах,
32 000 source chars/page, retained input и одна загрузка Browser iframe после пяти
layout restores. Expanded saved fixture проверяет readonly/Enter, единственные controls,
ready narrow/zoom и очистку старого descriptor при failed reload. Live HTML/plugin
annotations проходят. [Замеры до/после](../ui/review/browser-p1.json).

Локально просмотрены ready source/preview screenshots. [Wide source](../ui/review/browser-p1-source-wide.png),
[420 px / 125%](../ui/review/browser-p1-source-narrow.png): overflow 0, address 30 CSS px,
mode button 28 CSS px, font 12 px. Frozen Demo report/source измерен при тех же
viewport/zoom: button 24 px, font 12 px. Сохранён существующий production view-switch,
новых size overrides нет; визуальное принятие этой компоновки остаётся открытым.
Builds, harness и VSTO/Office validation не выполнялись; Windows evidence отдельно.

Открыты UB-1–UB-5 из [аудита](01_AUDIT.md): native embedding; semantic bindings;
session/annotation lifecycle и screenshot privacy; code/data revision distinction;
raw HTML/plugin authority. Windows evidence только по фотографиям, без запроса файлов.
Новые adapters/dual paths не введены; MIGRATION_MAP не изменяется преждевременно.
Параллельные изменения agent runtime/UI не входят в P0/P1 и не изменялись в их рамках;
исторический аудит сохраняет свой baseline. Commit/push не выполнялись.

## Ровно следующий шаг

На визуальном ревью [P6c](05_TEST_MATRIX.md#p6c), [P6d](05_TEST_MATRIX.md#p6d) и
[P4a baseline](05_TEST_MATRIX.md#p4a); P6e navigation реализован, [Windows evidence открыт](05_TEST_MATRIX.md#p6e).
P6f/P6g реализованы: A → B → сравнение retained фактов с источниками, отдельно от live
action authority. Следующий срез P6h — screenshots/privacy/image delivery.
Select/scroll/key/wait и model open/focus/close
остаются отдельными сценариями, не завершённым универсальным API.
Полнота iframe/shadow DOM, pagination и другие внешние действия остаются отдельным scope.
Отдельный P3c с общим descriptor без consumer не нужен; доработка diff и persistent
annotations отложены пользователем. [Принятая очередь](04_MIGRATION_PLAN.md#порядок-оставшейся-работы--2026-11-11).
Native Windows evidence P5a, визуальное принятие внутренних views и известный
focus/pointer gap остаются отдельными открытыми задачами, а не поводом повторять
все проверки при каждом срезе. Instance/grant/publication owners сохраняются.
