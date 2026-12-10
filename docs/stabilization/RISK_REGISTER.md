# Stabilization risk register

<a id="finish-order"></a>

## Порядок действий и доказательства завершения — 2026-12-11

**Частично закрыто в 17.12.79-dev.** Для объявленного `before_change`
Workspace проверяет исходную страницу до записи, связывает наблюдение
с первой правкой и отклоняет полный успех при пропуске. Стенд учитывает
`web.verify` и осмотр рабочей страницы через `browser.open`. В исходном
случае критерий ссылался на E6 после записи. Теперь порядок подтверждает
журнал. Смысл каждой свободно сформулированной ссылки остаётся за моделью.

Открыты пропуск или лишнее объявление условия, передача требования другому
исполнителю и отдельное доказательство взаимодействия со страницей.
Загрузка страницы покрывает только осмотр. В 17.12.81-dev внешний сценарий
проверяет два клика, версию страницы и закрытие вкладки в Dockview до и
после восстановления. Общий критерий `before_change` по-прежнему допускает
осмотр. Отдельно открыта доставка закрытия в WebView2 на Windows.

В 17.12.83-dev устранён повтор из-за `schema_not_loaded` для `browser.open`.
При сокращении описаний обнаружены потеря смысла `target` и отказ без точной
границы `timeoutMs`. Исправлены оба случая. Краткие сигнатуры увеличивают
первый запрос и требуют проверки на коротких задачах. В 17.12.84-dev
проверены варианты записи и группы форматирования Excel. В 17.12.85-dev
закрыт повтор из-за вложенного нативного вызова с тем же именем. При разных
значениях по умолчанию или конфликте имён требуется исправление модели.
[Измерения](../audits/skills-tools-model-comparison.md#repeated-call).

В задаче пары обычный ответ пришёл и содержал правильную строку. После
отказа для его `message_id` координатор подтвердил получение ссылкой
на `agents.spawn`. Финал принят. Общему владельцу доставки и проверки
ссылок нужно различать отправку, получение, отчёт по поручению и эффект.
[Новые измерения и план](../audits/model-context-wire-2026-12-11.md#plan).

В 17.12.77-dev модель полностью пропустила исходную проверку в `counter`.
Такой пропуск при отсутствии объявления по-прежнему выявляет внешний
эталон. [Воспроизведение](../audits/skills-tools-model-comparison.md#workspace-read-choice).

**Частично закрыто.** В исходном локальном повторе Workspace принял
`completed` с утверждением о повторном чтении после правки. Ссылка вела на
чтение до правки. Независимая проверка это обнаружила. В обоих облачных
запусках финал был отклонён по другой причине.
[Парное воспроизведение](../audits/skills-tools-model-comparison.md#deepseek-followup).

`ConversationFinishEvidenceAdmission` проверяет принадлежность, доставку
и исход ссылок. `WorkspaceAcceptanceEvaluator` проверяет заданные условия
и актуальный снимок страницы. В исходной задаче требование повторного чтения
передавалось только текстом. Ошибка страницы может подтверждать факт
воспроизведения дефекта, хотя для подтверждения исправления требуется
успешная проверка изменённой страницы.

В 17.12.72-dev модель может объявить порядок в обычном решении Workspace.
В парном повторе с объявленным требованием runtime запросил пропущенное
чтение в №7 и принял №21. Модель всё ещё может пропустить требование при
интерпретации текста. Связь произвольной фразы с конкретной ссылкой остаётся
её ответственностью. Проверять на разных формулировках и составных задачах.
[Проверка через интерфейс](../audits/skills-tools-model-comparison.md#workspace-ui-order).

В 17.12.75-dev координатор может сослаться на полученный отчёт. Runtime
проверяет доставку и связь с поручением. Выбор подходящего доказательства
остаётся за моделью. Например, она может сослаться на отправку при описании
получения или на чтение HTML при оценке переносимости. В задаче команды
стенд независимо проверяет все ссылки на ответы и открывает копию отчёта.

<a id="peer-receipts"></a>

**Получение ответа проверяется частично в 17.12.80-dev.** Если модель пометила критерий
как выполненный и сослалась на отправку запроса с ожиданием ответа, общий
runtime требует также указать связанный ответ, когда тот уже доставлен
модели. Для формального поручения проверяется итоговый отчёт. Ссылки могут
стоять в разных критериях. При сжатии сохраняется последний связанный ответ
на каждый запрос активной задачи и каждый итоговый отчёт.

Остаётся риск, когда модель пропустила условие ожидания, выбрала постороннее
доказательство или сочла промежуточный обычный ответ достаточным. Из одной
отправки нельзя вывести обязанность ждать. Внешний эффект требует своей
проверки. [Повторы через MockDemo](../audits/skills-tools-model-comparison.md#peer-receipts).

В 17.12.76-dev runtime убирает дубли версий при однозначной связи с уже
названным в том же критерии результатом. На сохранённом сценарии это сняло
один запрос. Неоднозначная версия требует решения модели.
[Парный повтор](../audits/skills-tools-model-comparison.md#workspace-ui-citations).

В 17.12.77-dev обычная проверка загрузки и явное требование сначала перечитать
файл прошли парный тест. В промежуточной версии обе задачи получили
`read_then_verify`. Оба отчёта о выполнении выглядели успешными. Теперь стенд
сверяет ещё и отсутствие лишнего обязательного чтения. Точность на других
формулировках и задачах с несколькими файлами остаётся открытой.
[Разбор](../audits/skills-tools-model-comparison.md#workspace-read-choice).

## Лишние действия в живом Workspace — 2026-12-11

В `patch` и `reread` модель полностью прочитала короткий файл, попыталась
выполнить `core.replace`, получила требование поиска, выполнила `core.search`
и повторила замену. Проверить у владельца подготовки замены возможность
посчитать совпадения на уже подтверждённом полном тексте с теми же параметрами
и проверкой версии. Отдельно проверить неполное покрытие и неоднозначность.

В `counter` поиск доступной интерактивной страницы занял несколько решений.
В 17.12.74-dev пустая выдача Browser в Workspace объясняет условие
регистрации. Навык уточняет границы проверки загрузки. В живом повторе
координатор перешёл от пустой выдачи к регистрации и проверке кнопки.
Последующее сокращение обращений за схемами Browser описано выше.

В той же серии обнаружилось расхождение Chromium-стенда с приложением.
Теперь стенд применяет заголовки и MIME приложения к локальным файлам.
Чтение CSV через `fetch` проверено. Пробел по `browser.reload` и
`browser.close` закрыт в тестовом renderer в 17.12.81-dev.
[Смена поколения и закрытие](../audits/skills-tools-model-comparison.md#browser-reload).

В двух промежуточных запусках `counter` это помешало завершению. После
ошибки первого клика и исправления JS изолированный `web.verify` видел
новый снимок. Открытая вкладка продолжала показывать прежнюю ошибку.
Первая попытка закончилась `partial`, вторая исчерпала лимит 26 запросов.
При исправлении проверить привязку вкладки к снимку, смену поколения,
отзыв старых наблюдений и сохранение неопределённого эффекта первого клика.
[Серия с командами](../audits/skills-tools-model-comparison.md#workspace-ui-teams).

## CLI Task List и журнал — 2026-12-10

Закрыто 2026-12-10. `task_list_smoke.py` проверяет Plan и Agent через v8,
связь каждой публикации с попыткой в журнале ресурсов, отказ до выполнения,
повтор после исправления состояния, изоляцию чатов и перезапуск без повтора.
Harness `journal task list: unknown recovery` моделирует прерывание до выполнения
и потерю подтверждения после сохранения через настоящий журнал.

Восемь соседних сценариев переведены на v8 и проверены через локальный HTTP.
Общий запуск CLI и сценарный сервер находятся в `tests/cli/cli_scenario.py`.
Сравнение с историческим бинарником v7 отдельно проверяет ссылки старого формата.

## Бюджет строгого VBA-запроса — 2026-12-10

Исправлено в 17.12.45-dev на уровне общего каталога и схемы ответа.
В сценарии Excel с окном 32K и выходом 4096 при подключении полного
`skills.vba.code.editing` запас вырос с −2551 до +623 токенов по оценке
компилятора. На самом тесном шаге осталось 194 токена сверх резервов.
Длинная история, дополнительные инструкции или другой каталог могут исчерпать
этот запас.

Harness проверяет одну правку с чтением результата и доступность девяти
инструментов общения. При переполнении в обоих форматах чат сохраняет прежний
выбор и продолжает работу после открытия. Реальный Excel в Windows остаётся
отдельной проверкой.
[Замер](../audits/skills-tools-model-comparison.md#strict-vba-at-32k--2026-12-10).

## Неопределённые операции и ожидание — 2026-12-10

- Workspace. Старый intent перемещения с ошибочно закрытым Unknown блокирует
  оба пути. Нужна ручная сверка на копии. При внешней записи после последней
  проверки поиска результат может устареть. Владелец записи повторно проверяет цель.
- Office. Адресная проверка Excel покрывает очистку значений явного A1-диапазона
  на указанном листе. Форматирование, неявные цели и смена книги требуют отдельной
  проверки. Потеря терминала и закрытие WebView2 открыты в [runbook](WINDOWS_QUALIFICATION_RUNBOOK.md).
- Диагностика. Время вызовов доступно со следующим HTTP-запросом, отдельное время
  контрольного чтения зависит от владельца операции. Для пересмотра общего лимита
  шага нужны измерения повторов и периодов тишины на рабочем endpoint.
- Inspector. В Chromium тест `diagnostics-navigation.test.js` периодически ждёт
  клика по прогнозу токенов до таймаута. При отдельном повторе проходит. Проверить
  перекрытие панели при открытии прогноза с клавиатуры.
- Inspector. `model-context-layout.test.js` доходит до сценария карточки
  источника, затем обращается к отсутствующему `#messages`. Воспроизведено на
  исходных стилях и после правки отступов. Фикстуре нужен адрес ленты Chat View.

## Безопасность и поставка — 2026-12-10

- Каталог моделей использует отдельный анонимный клиент без пользовательских
  заголовков и cookies. В Native Portable добавлены YAML и лицензии. Поиск DLL
  ограничен, Tabular снова проходит проверку закреплённого набора. На Windows
  проверить чистую поставку обеих разрядностей, права каталога, другие надстройки,
  YAML и PDF. Обновить модуль запуска VBA и перезапустить процессы Office.
- История запрашивает отдельное подтверждение для HTTP(S) и поддерживаемых
  документов другого приложения. Передача оболочке подтверждает только отправку.
  Для своего приложения проверить на Windows макросы, Excel 4.0, ссылки,
  возврат настроек и отказ при смене документа. Совпадение пути допускает замену
  содержимого. Явно включённое автоподтверждение инструментов распространяется
  на VBA. Вопрос отдельного согласия на выполнение макросов остаётся открытым.
- Обязательна [локальная работа](../development-rules.md#локальность-зависимостей).
  В проверенных сценариях Chromium внешних запросов библиотек нет. Для WebView2
  остаются диагностика движка, дочерние процессы и обновление. Автоматическая
  отправка аварийных отчётов отключена в настройках создаваемой среды.
  Mermaid 12.4.1-local.1 ограничивает загрузку изображений и содержит DOMPurify
  3.5.1. У PDFium и Skia x86/x64 сверены хеши и импорты. Открыты динамическая
  загрузка, системные обращения на Windows и сверка исправлений безопасности.
  [Состав и ограничения](../dependencies.md)
- `SettingsService` сохраняет `CustomHeaders` в `settings.json` открытым текстом.
  Если заголовок содержит токен, ему нужна та же защита, что и ключу API.
- В `web/index.html` политика `script-src` разрешает встроенные скрипты, `blob:`
  и `data:`. Проверить, какие разрешения нужны странице с доступом к bridge.
- Локальный установщик VSTO по умолчанию добавляет сертификат в `CurrentUser`
  (Root и TrustedPublisher). После `-Unregister` доверие сохраняется.
- Desktop принимает по одному подключению к каналу активации. В
  `SingleInstanceManager` чтение до конца потока без лимита и таймаута позволяет
  одному клиенту заблокировать следующие запуски.

## Одновременные ожидания Workspace — 2026-12-10

Воспроизведён конфликт блокировки каталога встроенных навыков до первого
запроса модели. С 17.12.21-dev второй чат ждёт освобождения и проверяет
опубликованную версию. Второй отказ воспроизведён на `c0eda32d` в трёх из девяти
прогонов. CAS принимал появление объекта между проверками за повреждение.
С 17.12.30-dev каждый писатель проверяет содержимое опубликованного файла.
Все девять повторов завершились с исходными идентификаторами запусков и вызовов.
Проверены также конфликт ключей и сохранение повреждённых байтов.

## Остаточные проверки карты 2026-11-20

С 17.12.22-dev совпадающие ссылки с одной защитой проверяются один раз в пределах
записи. При постановке текстового вложения в очередь число чтений малых объектов
снизилось с четырёх до трёх на обоих адаптерах. Для разных оригиналов остаётся R07.

- **R07.** Повторный commit переиспользует привязки неизменённых материалов. Проверка хеша их метаданных по-прежнему требует чтения CAS. За три commit с 0 / 10 / 50 / 100 материалами Harness насчитал соответственно 3 / 42 / 162 / 312 чтений небольших объектов CAS, всего 357 / 23 730 / 111 645 / 221 505 байт. Счётчики включают служебные объекты чата. Новых запросов привязок к индексу было ноль во всех четырёх случаях. Дальнейшее ускорение должно сохранять обнаружение повреждения между двумя commit.
- **R12.** Office и Workspace используют индекс для диапазона, типов событий
  и видимости. В Harness для страницы из двух событий с фильтрами по типу
  и видимости потребовалось 5 чтений записей журнала при росте истории с 23
  до 32 событий в Office и с 25 до 35 в Workspace. При доставке между чатами
  проверка текущей версии может потребовать дополнительного чтения. Стоимость
  точного подсчёта зависит от индекса. Открыты поиск по содержимому, детальные
  доказательства, агрегаты чата и очень длинный запуск.
- **W01 / W03.** На Windows остаются проверка физического ввода, поведение при скрытых Browser-вкладках, отзывчивость при открытии большого PDF и происхождение потока для синхронного Browser read.
- **W01.** На фото плагина «Рисовалка» общий текст скрывал причину отказа `browser.click`. Chromium воспроизвёл ложный `Unknown` после открытия редактора при несовпадении ожидаемого текста. Текущий код позволяет заполнить поле по наблюдению после клика. Выбор «Карандаша» и заполнение редактора остаются непроверенными в WebView2.
- **W02 / W04.** WebView2 JS executor требует native замеров запуска, отмены и завершения. Power Query требует проверки позднего native return после timeout и закрытия документа.
- **W05.** Причина прежнего прерывания Excel остаётся открытой. При повторении достаточно фото первого отказа с версией, run/step и исходным кодом причины на экране. Отдельно остаётся реальное открытие защищённого захвата после перезапуска Windows-процесса под тем же пользователем.

По общей матрице Office / Workspace / plugin проверены отдельные сценарии. Совместная приёмка отмены, повторного открытия и запоздалого ответа для всех трёх путей остаётся открытой. Для W01 и W03 нужны читаемые на экране время операции и отклик интерфейса во время native работы.

## Незавершённый WebView2 resource-запрос при смене панели — open, 2026-11-20

С 17.12.14-dev панель, Browser и плагин завершают ожидающие запросы на STA
до освобождения контроллера. Harness проверил исключение при завершении и поздний
ответ. На Windows проверить смену панели во время чтения и повторение диалога
«Неверный дескриптор».

## Новый ввод при паузе непустой очереди — исправлено локально, 2026-12-10

С 17.12.12-dev журнал связывает явный ввод с конкретным запуском. Старые
сообщения остаются на паузе. Проверены два хода через оба адаптера.

<a id="plugin-runtime-shutdown-hang--open-2026-11-19"></a>
## Plugin Runtime shutdown hang — open 2026-11-19

2026-12-10. Приём команд и закрытие сериализованы. Отмена и завершение
запросов проверены на уровне управляемого кода. На Windows проверить закрытие
окна при активной команде и чтении ресурса, возврат управления и освобождение
владения после завершения. Причина исходного зависания остаётся открытой.

**P1 / open.** Owner: Plugin application lifetime, `ConversationWorkService` and the
native `PluginWebViewHost` drain. The host-neutral admitted-run case passes in 2.8
seconds, including an occupied lease, cancellation before admission, admitted-run
cancellation, exact run release and repeated `CloseAsync`. The complete `plugins:`
filter finishes in 32.6 seconds, so the reported greater-than-60-second wait is not a
host-neutral reproduction.

The unbounded boundary is now localized after run admission: `RunsDrained` hands off to
`PluginInstance.CloseAsync`, whose final `_gate.WaitAsync()` has no deadline, while
`PluginWebViewHost.Drained` additionally waits for command runs and transport cleanup.
The host-neutral command, prepared authority and data-lease cases pass. The remaining
candidate is native worker/command teardown where a cancellation post or resource
deferral may outlive window shutdown. No root cause is claimed until Windows x64 /
Office x64 / WebView2 evidence shows the exact wait. Closing UI must not cancel an
admitted run early, release the exact run/data lease early, or report success before
the owner reaches terminal cleanup. Only screen photographs are requested for native
evidence.

<a id="static-inline-html-link-navigation--open-2026-11-19"></a>
## Static inline HTML link navigation — Resolved host-neutral, 2026-11-19

**Resolved host-neutral.** Owner: `web/js/app-chat-visuals.js` and the static
message-preview fixtures. Completed chat HTML is rendered in an iframe with
`sandbox=""` and `script-src 'none'`; scripts, inline handlers, timers and automatic
subresource loads are blocked. The preview copy removes `href`/`xlink:href`, target,
download and meta refresh before browser parsing, and CSS removes pointer activation
from links and areas. The source bytes remain unchanged.

A Chromium CDP probe issued a real `Input.dispatchMouseEvent` click at an authored
network link and observed no outbound request. `chat-visuals.test.js` now covers the
same trusted click, keyboard activation and synthetic activation. Native Play remains
separate and its Windows/WebView2 qualification is still open. See
[PROGRESS](PROGRESS.md#static-chat-html-and-isolated-interactive-execution--in-review-2026-11-19).

## Recovered run diagnostics — fixed host-neutral, 2026-11-19

Owner: `TrajectoryRunProjection` and Web diagnostics navigation. A run recovered
after its live owner disappeared retained the interruption message, but the message
was stored as `MessageUpdated`; the run-causal projection ignored that operation.
The direct «Причина и детали» action also opened the Problems filter, which could be
empty even though the exact run and its saved result existed. Diagnostic message
updates and kernel-backed recovery answers now project as failed run rows, and direct
navigation opens the complete exact run. Run-store failures also preserve their
original technical cause in the recovery diagnostic instead of exposing only a
generic interruption. Focused Harness and run-journal checks pass.

The Windows event that released the run owner remains unproven from the screenshot;
process/add-in restart, abnormal termination and another ownership transition remain
possible. Windows x64 / Office x64 / WebView2 reproduction is still open. Recovery
must continue to avoid automatic replay or continuation, especially with an open or
unknown effect.

## Power Query syntax host — 2026-11-16

Evidence status: the Power Query patch is applied to current `main`; focused JS,
source capture, guards, native-journal receipts and existing `native tools:` checks pass
host-neutral. Earlier integration results for `8963150f2294750d6a286a519748e52063570473`
and the original `06664fc` patch remain historical. None qualifies native
Windows/Office/WebView2 behavior.

**P1 / open Windows evidence.** The official fixed parser and wrapper pass isolated
JS-context checks without Node globals; host-neutral source capture, guards and
result validation have separate tests. This does not qualify actual WebView2 hidden
controller/worker creation, local asset interception, pane reset/disposal, late
creation, native timeout or interaction with a busy Excel UI thread. The wait has
a deadline and one owner; physical close needs the UI dispatcher. No hard per-worker
V8 memory quota or process isolation from every other local page is claimed.
Malformed/partial/unavailable analysis stays `not_checked`. Existing Windows UI
evidence uses screen photographs only. Full semantic M analysis and source access
remain unsupported even when syntax passes.

## Power Query native qualification — 2026-11-16

**P1 / open native evidence.** OfficeHosts implements bound `Workbook.Queries`
source access and synchronous, exact SQL QueryTable refresh. Windows x64 / Office
x64 / VS 2022 must establish API availability, provider/Location identity, real
failure/overflow signals, partial load objects, native credentials/privacy prompts,
cell error masks and retained dispatcher/session lifetime after panel close. A
successful host-neutral fixture does not qualify these COM paths. Native UI may be
occupied by a synchronous refresh; a tool timeout is not cancellation. Evidence
from the user's machine is screen photographs only.

M compare/write/readback is guarded against RNAssistant concurrency, not atomic
against human edits in Excel. Dynamic M dependencies remain incomplete; name,
folding and computed-preview checks are not available. Crash/rebind without an
accepted exact late-completion observation leaves Unknown protected; no background
operation is automatically adopted or replayed. Only operations on the same bound
session share its owner. Exact session close releases ownership without releasing
the uncertain replay guard. These are explicit limits of the first slice.

## Native tool contract review — 2026-11-16

`17.3.6-dev`, host-neutral corrected; Windows qualification remains separate.

| Priority / disposition | Finding and boundary |
| --- | --- |
| P1 / fixed for qualified native families | Storage and Office observer used isolated mutation allowlists, rejecting registered macro/Excel/VBA/catalog calls. Typed admission now reaches existing owners with accepted-call/dispatch/outcome proof; terminal validation is retained. |
| P1 / fixed | A coarse Unknown head after a verified change or normal opaque return could block a subsequent valid operation. A fresh native aggregate preparation requires the exact current producer and, for opaque return, its retained completed terminal. Real unresolved effects, foreign/stale proof and version-pinned targets remain guarded. |
| P1 / fixed for one target | Patch aggregation differed from the exact owner effect; canonical proof now agrees with target/status/after-state and execution outcome. Lost ACK stays Unknown. Native multi-resource packages are rejected before writes pending full per-target receipt support. |
| P1 / fixed for self rename; addressed capability open | Current title change/no-op is proved by accepted arguments and metadata in the same terminal. Native other-chat rename is not exposed and stale requests fail before mutation until a target-commit receipt exists. |
| P1 / fixed | Semantic VBA backup restore selected an invalidated project as authority target. Version/operation/argument-bound prepared live component now supplies the exact target; existing source/backup/read-back guards remain. |
| P1 / fixed narrow inventory gap | Native resource-stream sibling files were not inventoried. Unexpected/nonempty lock data now blocks GC and internal backup. This does not qualify a complete mixed profile backup. |
| P2 / fixed | Completed Workspace view dropped a new run's session notice because of the old RunId filter. Chat-scoped refresh now precedes model-progress filtering; exact address and stale response fences remain. |

Evidence: [PROGRESS](PROGRESS.md#native-tool-contract-corrective-patch--2026-11-16).
Remaining in order: actual Windows/profile qualification; complete native
multi-owner/cross-chat proof and untested published mutation-family matrix; mixed
application backup/writer quiescence; full session hydration in Workspace/plugin
polls; bounded inbox/resource-head queries. Missing Workspace observer termination
is closed in `17.3.2-dev`.
Concrete owners and acceptance are in [BACKLOG](BACKLOG.md). Existing explicit import,
native `RestoreWorkingSet`, lazy resource commit history and identity-owner backup
are already implemented and must not be described as absent.

## Post-upgrade photo incident — 2026-11-16

Priority and disposition for the observed profile upgrade:

1. **P1, fixed host-neutral:** restored Browser sends before bridge initialization;
   success-only retry now restores pending active views and plugin catalog.
2. **P1, explicit migration implemented; Windows qualification open:** pre-cutover
   history/plugin registrations were outside storage-v2. Diagnostics now transfers
   supported chats into ordinary history and plugins with their saved versions and
   configuration. Exact source pins, atomic publication, receipts, native-only CAS
   closure and refusal on collision prevent partial or destructive restoration.
   Legacy execution facts are not resumed. Synthetic profiles retain their bytes;
   actual user files, identity associations and protection keys remain unverified.
3. **P1, fixed host-neutral:** mixed Office/Workspace catalogs lost WorkspaceId in
   ChatSessionService.ToSummary and failed while deriving group scopes. The projection
   now preserves exact scope; real-controller migration coverage includes the mixed
   ordinary catalog and its group scopes.
4. **P2, fixed host-neutral:** missing Office chat polls inbox every 1.2 seconds.
   Typed failure stops only that view; successful explicit same-ID retry can resume.
5. **P2, fixed host-neutral:** pre-mutation plugin catalog can hide a completed
   connection. Mutation refresh now runs after the preceding read.
6. **P2, fixed host-neutral:** cached running/pending Workspace chat no longer retains
   its 10-second observer after `project_chat_missing`; exact retry restores polling
   while transient errors do not stop it.

P1 qualification remains actual Windows migration/restore/retry with the old profile
and configured DPAPI protection; archive paths/status should be photographed on screen.
Do not ask this user for files/log exports, and do not erase profiles to make the
test pass. Mixed-generation application backup/restore is implemented host-neutral
as a verified separate-root operation in `17.3.0-dev`; old-writer, power-loss and
Windows/DPAPI/Office qualification gates remain.

## Storage-v2 review corrections — host-neutral fixed, qualification open, 2026-11-16

Owners: ChatSessionService / native journal input and finish readers, shared
run-registry coordination, resource composition, Browser source/version owners.
`17.1.1-dev` corrects the reproduced compile/startup/create-chat failures, foreign
Office scope misbinding, inherited fork finish rejection, protected Browser/Workspace/
plugin failures, unknown patch inspection dead end and Browser source/reset defects.
The focused native and actual-controller evidence is recorded in
[PROGRESS](PROGRESS.md#storage-v2-review-corrections--2026-11-16).

Remaining evidence, in priority order:

1. **P1:** Windows multi-window document switching/Save As and run-registry
   exclusion, including async tool/skill saves and cancellation of exact-lease wait.
   Host-neutral thread and child-process checks do not qualify COM/VSTO behavior.
2. **P1 when protection is enabled:** actual DPAPI key access across Browser reads,
   default Workspace project creation and saved plugin visual-selection intake.
   The native `storage-v2` protection-change root guard is fixed host-neutral in
   `17.3.1-dev`; actual DPAPI behavior on Windows remains qualification evidence.
3. **P1 if an earlier wrong binding occurred:** already misbound registry/history
   requires evidence-backed recovery. The patch prevents new cross-document
   bindings and does not guess the identity of existing immutable facts.
4. **P2, fixed host-neutral:** repeated clear/reset can recreate a Browser tab before
   its old generation disposes; conditional callback removal preserves selected-source
   presentation and version invalidation on the replacement. Chromium/WebView2 visual
   evidence, old-writer quiescence, power loss and mixed-generation Office handoff
   remain separate release gates.

Use synthetic data in a separate test profile. Windows evidence from the user is
screen photos only; do not request logs, files, dumps or diagnostic archives.

## Photo package F01–F12 — host-neutral closed, Windows evidence open, 2026-11-16

Owner: AgentKernel / finish admission, Workspace HTML definition, Browser/VBA
routing and shared diagnostics UI. F01–F03 and F10–F12 are implemented
host-neutral: honest invocation/effect separation for normal opaque returns, `html.project.register`
with ordinary-Workspace discovery/open, concrete Browser path/missing-source hints,
VBA `creation_target_invalid`/`unsupported_resource_operation`, and typed
protocol/runtime/tool/storage labels. F04–F09 use the existing journal: metadata-only
responses no longer expose a broken CAS loader, repaired calls keep exact ownership,
the later `tool.result.recorded` row no longer masks execution status, empty
reasoning cards are suppressed and the run footer includes known usage from unique
accepted/rejected attempts with an explicit incomplete marker.

Open evidence: Windows x64 + Office x64 + WebView2 photo checks for a normal macro
return with Unknown effects, a separate A1/A2 read claim, ordinary Workspace
`write → register → find → open`, raw/semantic attempt views and the usage footer.
The Demo1 definition and the first failed `core.write` arguments were not disclosed;
the implemented recovery covers the confirmed classes without guessing them. No
Windows/Office qualification is claimed.

## Browser package audit — implementation corrected, evidence open, 2026-11-14

Owner: Browser native/runtime + existing export/annotation/version services.
A3 исправлен в 16.25.2-dev; A1/A2/A5 — в 16.25.3-dev (локальная реализация и
регрессионные проверки). Windows native history/input/isolation evidence открыт.
A4 исправлен в 16.25.4-dev; команды/preparations защищены, viewer отзывается.
A6 исправлен в 16.26.0-dev; A7 screenshot UI — в 16.27.0-dev. Все A1–A7 закрыты
локальной реализацией/регрессиями. Остаток — Windows qualification и принятие UI.
[Evidence](../browser/05_TEST_MATRIX.md).

## Local Browser B02 — Open, 2026-11-13

Удалены page HTTP proxy, внешняя навигация и site grants. Это не доказывает запрет
WebRTC/STUN/TURN, worker/service-worker и всех Chromium transport channels.
Интерактивный local host уже подключён вместо старых HTML/plugin iframe consumers;
Chromium network probes проходят. Fail-closed source-only/unavailable относится к
неподдерживаемому runtime/API, а не ко всем внутренним страницам до получения фото.
Owner: Browser 02/native host; осталось проверить native compilation и isolation
на конкретном Windows WebView2 Runtime, включая workers, input и process/profile
cleanup. Без просьб о Windows logs/files; диагностика для фото. Host-neutral checks
не закрывают B02. Старый `CanNavigate` Harness compile gap ниже больше не
воспроизводится: текущие 9 Browser cases компилируются и проходят.

## Окно Excel после правки 2026-11-12

Фото показали отдельный taskbar preview, дублирующую native caption и потерю
Compact после открытия другой книги. Код восстановил owned-window показ, закрыл
старую сессию на × и ввёл exact active-workbook resolution при прежнем VBA
`Application.Hwnd`. Windows x64 + Excel/WebView2 проверка изменений ещё открыта:
owner/taskbar, загрузочный caption, перенос между двумя книгами, Compact/Companion,
cancel/flush при переходе и закрытие с активным run.
2026-11-13 caption исключён из стиля формы до первого HWND; browser fixture покрывает
controls и перенос при отсутствии native drag regions, но не Win32 frame/resize.

## Замечания от 06.11 — повторная проверка 2026-11-11

Исходная сборка: `16.1.0-alpha.1-12fddb7`; её ошибки не считаются автоматически
воспроизводимыми на текущем baseline. Owners: общий NavigationTree, AgentKernel /
ToolRuntime / context compiler, SkillAuthoringService и прежние resource owners.

| Замечание | Результат / оставшееся evidence |
| --- | --- |
| Группы исчезают, меню, два вида вложенности | Исправлен воспроизводимый сброс groups/generation на error DTO. Меню уже переведено на общий tree component в срезе 11.11. Named group и creator nesting — разные намеренные связи; обычное переключение чата membership не меняет. Визуальное принятие и WebView2 открыты. |
| Запрет нескольких tools | Разрешены последовательные независимые reads, skill loads, messages и managed mutations; каждый call сохраняет guards/confirmation. Tail переживает подтверждение, при Error/Unknown/Stop закрывается NotDispatched. Opaque/code/wait остаются singleton. |
| Повторные чтения/записи, потеря состояния | RefreshRequired снимает устаревший лимит чтения нужной mutable цели; owner прикладывает bounded current source без автоматического повтора записи. Compiler/retention доставляет его отдельно от Error. Это не закрывает все причины повторов модели. |
| История, JSONL/CAS, забывание | Использованы текущие append-only events/CAS/retention, без нового store и копирования аргументов batch tail. Общий storage cutover/P7 остаётся отдельным scope; полный пользовательский сценарий забывания не воспроизведён. |
| `json_schema`: HTTP 500 | Provider/model и точная причина неизвестны. Локальная schema/parser/transport проверка проходит; 500 не доказывает ошибку параметров клиента. Нужен повтор на текущей сборке; доступное Windows evidence — только фото экрана. |
| `core.patch`: resource owner doesn't support | Добавлен patch body пользовательского skill через существующий authoring owner; metadata/references и package guards сохраняются. Built-ins по-прежнему read-only. |
| Skill: resource target is no longer available | Не воспроизведён; `core.skills.load` выбирает инструкции, `core.read` читает исходник — это разные операции. Устаревшие runtime URI не должны предлагаться модели. При повторе нужен видимый target/error на фото текущей сборки. |
| VBA: регистр и имена | Canonicalizer/read-back и built-in VBA guidance уже учитывают VBE casing, case-insensitive symbols и ограничения имён. Переписывание регистра не добавлено. Fake-host checks не заменяют проверку реального VBE/COM. |

Источники текущего поведения: [batch и recovery](../conversation-protocol.md),
[текстовые изменения](../text-mutations.md), [skills](../skills.md),
[группы](../ui/UI_SCREEN_MAP.md#группы-в-дереве-чатов--in-review-2026-11-05).

## Native window qualification — 2026-11-11

Window slice In Review. Host-neutral policy/bridge и synthetic browser проверены;
C++/CLI/WinForms/WebView2 child HWND delivery на Windows не запускались. До заявления
о qualification нужны реальные drag/resize/system commands, DPI/monitor restore,
unowned taskbar/z-order, busy STA, собственные modal/DevTools, non-activating capsule
и capture protection. Без hooks anchor проверяется конкретным HWND/thread/PID;
после обнаруженного уничтожения он больше не привязывается. Уничтожение и мгновенное
повторное использование того же HWND между ticks остаётся отдельным native gap;
провайдер exact document target от UI anchor не зависит.

Owner: OfficeHosts Windows / Web Shell. Проверка и rollback —
[Migration Plan](../ui/UI_MIGRATION_PLAN.md#native-window--in-review-2026-11-11).
Старые fixtures `dock-workspace.test.js` (`#chatInput`) и `bridge-bootstrap.test.js`
(`RNAssistantChatGroups` отсутствует в VM) требуют отдельного обновления. Второй сбой
воспроизведён на f918a56f. Новая проверка окна использует текущие scoped Chat Views.

## Storage optimization qualification — 2026-11-10

Owner: Core persistence/context. Isolated append/query/repair, single-resource
linkage and all-stream CAS closure/backup have host-neutral evidence. Production
Office/Workspace/plugin now use the storage-v2 conversation/resource composition;
one ChatStore remains read-only for legacy CAS inventory. Multi-target P3/P4 work,
old-process quiescence and release qualification remain open. Application-v3 backup
covers both generations and local owners, but Windows provider/filesystem, DPAPI,
power loss, cold external-project backup and Office delivery remain separate.

Three existing failures reproduce on clean `d0ab9d09`: oversized source continuity
expects the retired developer role; archived media presentation's hydration flag
assertion fails; public Office routing creates HTML without an explicit workspace.
Owners: protocol/context fixtures and HTML tools. These are separate from the
retained-body change; see [evidence](../audits/storage-context-optimization.md).

P3b also reproduces `context composition: selected skill exact materialization`
failure with the pre-change `35c5bc11` skill snapshot: the fixture expects result
role `tool`, while the v8 compiler returns `user`. Candidate and baseline fail at
the same assertion. Owner: context composition fixture/protocol; keep this separate
from typed skill snapshot copying. Selection, dependency and exact-dispatch cases pass.

## Browser P2b — 2026-11-11

Owner: Application BrowserTargetResolver / HTML-resource readers. P2b descriptors
не являются authority или session lease; operations сохраняют собственные guards.
Sessions, plugin grants и managed source preview ещё не реализованы. Windows controller
delivery, пользовательское визуальное принятие и известный iframe pointer routing Open.

Соседний `html import: inert preview and exact provenance` падает на счётчике
`truncated, oversized and unretained sources fail before body hydration`: expected 2,
got 3. Повтор с исходными ArtifactViewerService и fixture из `f918a56f` даёт тот же
сбой; новые descriptor assertions до него проходят. Owner: uploaded HTML intake/fixture.
Не засчитывать весь тест как pass; исправлять admission/read accounting отдельно.
[Проверки P2b](../browser/05_TEST_MATRIX.md#результаты-p2b--2026-11-11).

## HTML project import — In Review, 2026-11-10

Owner: Application HtmlProjectImportService / Workspace files; UI HtmlArtifactView.
Exact source, preflight, file read-back, hidden partial writes and no replay проверены
host-neutral. При Unknown папка сохраняется для ручной проверки; автоматического
recovery/cleanup нет, повтор без проверки каталога может создать вторую копию.
Created подтверждает исходники, не исполнение страницы: сборка/preview и перенос
SDK/data/vendor-зависимостей впереди. Windows/controller delivery и пользовательское
визуальное принятие открыты; известный Browser pointer-routing риск остаётся отдельным.

Соседний `artifact transfer: project roundtrip and independence` падает на
`imported project can be continued through normal tools` также в чистом `c3a9427e`:
fixture вызывает `html.source.write` без explicit workspace. Owner: HTML tools/transfer
fixture. Это не pass и не регрессия P2a; требует отдельного исправления по текущему
tool contract. [Evidence P2a](../browser/05_TEST_MATRIX.md#результаты-p2a--2026-11-10).

## Standalone codec runner — 2026-11-05

Closed host-neutral — 2026-11-11. Owner: Core ModelProtocol tests. Исправлены вызов
`FormatRepairContent` и ожидания optional message / singleton normalization.
Codec/export и независимый JSON Schema validator проходят. Kernel, no-replay и
доставка по-прежнему проверяются в Harness; Windows/Office evidence остаётся отдельным.

## Группы чатов — 2026-11-05

Owner: ConversationGroupService/ChatStore.Groups, UI common NavigationTree.
Локально проверены same-scope CAS, restart/GC и races add/delete. Production Office
controller не входит в Harness (stub); Windows/WebView2 delivery и визуальное принятие
открыты. Списки model bounded (50), UI membership menu — 30; authority catalog читает
metadata всех групп области, не истории. Масштаб тысяч групп не квалифицирован;
при росте сначала измерить capture/read/render, без фонового LLM summarizer.
Группы одной области не дают междокументного доступа. Общий participant cap прежней
causal chain независим от membership; move/delete группы не освобождает места.
С 2026-11-10 bounded overview и адресный rename реализованы (4a.2), без гарантии
полной автоклассификации: несовместимый stream отдаёт metadata, фрагменты/сводки
исторические и могут быть неполными. Warm reads ограничены; cold SQLite rebuild
использует прежний replay всех events. Rename занятого чата отклоняется; для idle
использует обычную загрузку session и scalar metadata append под lease/CAS. Масштаб
очень больших историй/каталогов и native controller notifications отдельно не измерены.
Нельзя повторять неизвестный результат mutation; injected post-write fault проверен.

## Максимум участников и снятие квоты сообщений — 2026-11-05

Owner: Application/Conversations. Считаются root + unique targets прежней causal chain,
включая spawn/recruitment/рекурсию; это ещё не именованная Collaboration. Закрытие
вкладки не освобождает место; неизвестный резерв и удалённый участник сохраняют его.
Недоступный корень/старый неучтённый состав запрещают новые действия, без reset/replay.
При уменьшении настройки текущие участники сохраняются. Ограничение 0 отключает
новые agents actions, но не отменяет уже принятую работу.

По запросу пользователя удалена message quota. Iteration/tool budgets принадлежат
отдельному Run; ping-pong с новыми Run может продолжаться без общего лимита стоимости.
FIFO active-step slots реализованы; общий execution budget по решению пользователя
не вводится. Предел действует внутри процесса/app-data root, не между Office hosts,
не на helper calls/подготовку до kernel и не на память ожидающих Run. Длинный шаг
удерживает slot до безопасной границы; bounded latency не обещается. Restart очереди
Running не поддержан: interruption без автоматического replay. Эти границы остаются
явными. Наблюдение списка/состояния не вызывает модель. Windows/Office/controller и
реальные provider latency/token costs остаются отдельной проверкой.

Расширенная локальная проверка выявила пять прежних failures; все воспроизведены
на изолированном срезе `ed930a76` до изменения participant settings:
`bridge: typed settings`, `agent: prompt contains tools and skill catalog`,
`settings: built-in skill references resolve to catalogs` (retired html.data),
`html assets: catalog, pinned import and create-only publish`,
`resource cutover: immutable skill catalog publication` (старый common.* create ID).
Они не исправлялись в этом срезе; полного зелёного Harness не заявлено. Отдельная
ошибка свежего catalog capture при 8 peers исправлена `ed930a76`, с contention-test.

## User Run controls — host-neutral, 2026-11-04

Общая лента различает execution pause и queue pause; user cold cancel и exact resume
реализованы. Устаревшая ревизия, чужая область, занятый lease и failed append проверены;
UI не повторяет unknown receipt. Resume live pause доступен одной локальной цели;
межпроцессный release этим не добавлен. Отмена сохранённого Run не требует прежнего
live Office binding, потому что не выполняет model/tools/COM; продолжение по-прежнему
проверяет binding. 3 новых Harness checks + browser tests не заменяют проверку
production Controller/WebView2 на Windows; визуальное принятие остаётся открытым.

## Agent pause/resume — host-neutral, 2026-11-04

Owner: Application/Conversations + Core kernel. Пауза cooperative: длительный
model/tool/read-back не прерывается, ожидание agents.wait сохраняет свой deadline
(до 10 секунд). Requested не означает Paused; SLA остановки текущего инструмента
не обещан. Peer resume не доступен после restart/пользовательского Stop и не
управляет чужим процессом. UI labels/actions для отдельной паузы и cold cancel
реализованы следующим срезом; Windows Office/controller/WebView2, визуальное принятие
и live-model coordination остаются открыты.
Run/iteration budget/unknown guards и exact invocation/pause fencing проверяются
`agent pause:`; наблюдаемость не требует LLM. Срез не вводит scheduler/slots или
циклическое ожидание Run; эти ограничения остаются в плане этапов 3–4.

## Saved HTML history freshness — Resolved host-neutral, 2026-11-10

Saved HTML history читает текущий document head и метаданные через ArtifactCatalogService /
DocumentArtifactStore, без captured chat head/revision и смены выбранного снимка.
Меню есть и без captured head, перечитывается при каждом открытии; старые ответы
отброшены, stale cursor перезапускается с первой страницы. Host-neutral CAS fixture:
52 публикации другого чата, foreign document, 50-item pages, stale cursor и отсутствие
изменений selection/links. Typed bridge и browser-saved-views проходят. C# проверен
в isolated checkout d0ab9d09 + этот fix из-за незавершённых соседних agent/storage edits.
Owner: Artifact Library / saved HTML provider. Windows controller delivery остаётся открытым.

## Browser annotation pointer routing — Open, 2026-11-05

Дополнение 2026-11-11, P3a: общий `browser-views` до production-правки остановился
на `Workbench.contains(document.activeElement)` после Enter у Browser anchor,
до нового source-failure сценария. Причина focus failure не установлена; этот прогон
не засчитан как pass. Отдельные source-failure и plugin-view-selection прошли;
устойчивость общей focus/pointer проверки остаётся открытой.

`browser-views.test.js` нестабилен уже до toolbar-правок: timeout при выборе элемента
или сохранении HTML-аннотации. Диагностический повтор поймал pointerdown/up/click
в iframe HTML по координатам видимой кнопки «Готово»; parent handler и
stageHtmlVisualSelection не вызываются. Есть успешные повторы, но финальная попытка
осталась красной. Ожидание activation ack/paint не дало устойчивого результата;
пробный CSS compositing hint не помог и удалён. Это не исправление annotation runtime.
Owner Web Browser/VisualAnnotations: изолировать iframe hit-test/portal routing;
Windows/WebView2 pointer evidence остаётся открытым, только по фото. Остальные
независимые toolbar/versions/discussion проверки не блокируются этим baseline дефектом.
После сокращения Browser toolbar воспроизведён также быстрый mouse click по ActionMenu
над iframe: DOM hit-test указывает кнопку, parent click не приходит. Задержка меняет
результат, пробный pointer-events CSS не дал устойчивого исправления и удалён. Saved
fixture проверяет layout save/restore клавиатурой; это явно не mouse qualification.

2026-11-10: `BROWSER_POINTER_PROBE=1` у browser-saved-views включает воспроизводимый
быстрый click вместо keyboard layout actions. На локальном Chromium parent DOM
hit-test указывает menuitem, но pointerdown/up/click получает sandboxed iframe.
Даже нативный modal dialog не дал исправления; top-layer/compositing эксперименты
не оставлены в production. Движение указателя изменяет результат и не считается fix.
Есть [похожий upstream report](https://github.com/microsoft/playwright/issues/43642),
но точная причина в нашем runtime и Windows/WebView2 поведение не установлены.

Повтор 2026-11-10, Chrome 157.0.8103.51: probe теперь сразу проверяет и выводит
recipients всех трёх событий. У «Сохранить раскладку» parent events пусты,
pointerdown/up/click получил iframe «Сохранённый HTML A» (870, 2.5); скрытый B — нет.
Простые изолированные overlay/iframe страницы сбой не воспроизвели, поэтому причина
не объявлена дефектом Chromium. Production обход не добавлен. После адаптации
`browser-views` к responsive «Инструменты страницы» обычные live/saved fixtures проходят;
opt-in pointer probe красный. Это не физическая мышь и не Windows qualification.

Отдельный fixture gap: artifact-catalog-layout не устанавливает уже требуемый
RNAssistantHtmlWorkspaceSurface и падает до проверок истории; production saved-view
fixture проверяет этот путь с настоящими owners.

Отдельно исправлен возврат прежнего чата после открытия Browser из менеджера:
preserveChatOwner действует для всех owners; plugin-view-selection проверяет другого
активного собеседника, закреплённого получателя аннотаций и late close.

## Universal Browser — P0, 2026-11-04

Статический [аудит](../browser/01_AUDIT.md) и [план](../browser/04_MIGRATION_PLAN.md)
фиксируют gaps предлагаемого расширения, а не новые воспроизведённые сбои baseline.
Owners: Web/Application и Office/WebView. UB-1 — native Dock embedding/DPI/focus
не проверены; UB-2 — browser handles из исходного задания требуют runtime-only
binding вместо model-facing IDs; UB-3 — universal annotation/session lifecycle и
safe screenshot ещё отсутствуют; UB-4 — saved HTML code revision не фиксирует
dynamic-head данные до observation; UB-5 — raw HTML/plugin targets нельзя объединять
путём выдачи общей authority. Меры и gates — в ADR/contracts/test matrix пакета.
Windows evidence только по фото; его отсутствие не блокирует независимые P1–P4.
Docs-only P0 эти gates не закрывает и не меняет текущие permissions.

## Durable wait — host-neutral, Windows evidence открыт, 2026-11-04

2b.2 сохраняет Waiting в прежнем run journal и возобновляет exact call/Run после
явного Resume. Проверены отмена, stale cursor, binding mismatch, исходный deadline,
Office service crash/reload и Workspace graceful shutdown/reload через настоящие
store/HTTP paths. Найденная stale-session запись при queue resume устранена:
сначала Bind свежего session под lease, затем resume append. Повторных tool effects,
нового mailbox и автоматического запуска после restart нет.

Открыто: production Office controller/COM/WebView2, исходная document binding после
перезапуска Office, визуальная приёмка existing pause banner и live-model cooperation.
Exact document session не перепривязывается автоматически. Подтверждённая отмена
сохранённого Waiting без живого owner добавлена в 3a через agents.cancel; нынешний
user Stop в этом случае пока только сохраняет паузу Inbox. UI cold control остаётся
открытым. Это особенно важно при утрате Office binding.
Глобальные execution
slots, SCC diagnostics и ожидание Run/поручений — этапы 3–4. Текущий
wait ограничен 1–10 секундами. Host-neutral проверки не закрывают эти gates.

При проверке 3a один параллельный Harness-прогон `agent recovery:` завершился
`Directory not empty` в cleanup теста concurrent Workspace waits after restart.
Отдельный повтор всех трёх recovery checks прошёл. Причина не установлена: нельзя
объявлять это исправленным runtime-дефектом или доказанной причиной в конкуренции
Harness-процессов. Owner: Harness recovery fixture; следующий шаг — сохранить
исходную ошибку до cleanup и квалифицировать teardown. Это не блокирует независимую
адресную отмену; новые четыре cancel checks и остальные 45 регрессий прошли.

Соседний `tests/web/workspace-chat-v8.test.js` не доходит до renderer: fixture не
подключает RNAssistantConversationView (`app-messages.js:7`). Та же ошибка повторена
с `HEAD:web/js/app-workspace-chat.js` без изменения рабочего дерева. Это отдельный
дефект VM fixture; в этот runtime-срез его исправление не включено. Общий Inbox VM
и syntax checks затронутых JS проходят.

## Повтор тайм-аута agents.wait — исправлен host-neutral, 2026-11-04

Ошибка из аудита ниже закрыта срезом 2b.1: typed WaitTimedOut в terminal progress
отличает истёкший интервал ожидания от одинакового чтения. Четыре реальных wait через
Office service/fake adapter завершаются без ложного repeat rejection; ChatStore/JSON
сохраняют факт. Остальные guards и iteration/tool-step limits проверены отдельно.
23 agent communication + 1 kernel wait + 15 tool runtime checks проходят.
Сохраняемый suspension проверен отдельно в 2b.2 выше; Windows/Office и live-model
cooperation ещё открыты. Сами проверки 2b.1 их не квалифицируют. Контракт — [общение](../conversation-protocol.md#межагентное-общение--2026-11-03).

## Finish: коррекция и ограничение цикла — 2026-11-04

Реализован первый срез аудита ниже. Owners: Core AgentKernel / ModelProtocol /
Persistence; Application — workspace/plugin acceptance. Текущий контракт —
[conversation-response v8](../protocols/CONVERSATION_RESPONSE_V8.md).

- Вместо одной общей строки модель получает typed code/reason, индекс проблемного
  claim и E при наличии, ограниченные цитаты parsed finish/claim. Усечение явно
  помечено; provider raw сохраняет прежний диагностический owner. Цитаты не становятся
  accepted history или разрешением выполнять команды из их содержимого.
- Коррекция сохраняется через reflection, остановку/восстановление и confirmation
  в существующем KernelState. Новое tool terminal evidence/ввод снимает старую
  коррекцию; reflection и запрещённый dispatch не снимают её.
- Третий одинаковый code/reason/claim без новых фактов завершает run с
  `repeated_finish_no_progress`, сохраняя последнюю причину. Перефразировка ответа
  не сбрасывает счётчик; новый blocker начинает отдельную серию. Исправленный finish
  допускается обычными guards, unknown mutation не повторяется автоматически.
- Unknown feedback теперь прямо называет требование fresh complete whole live
  read; сама политика inspection не менялась. Недоступный/null target и объединение
  partial reads остаются следующей отдельной задачей. Чередование разных blockers
  ограничено прежним общим iteration budget, не новым счётчиком.

Проверки: минимальная сборка Harness успешна; `kernel: finish correction` 5/5,
`kernel: completion rejection` 3/3, `model refs:` 12/12. Последние включают реальные
scripted HTTP requests Workspace в json_object/json_schema: неверная ссылка →
reflection → исправленный finish без replay. Проверены сохранение после JSON
checkpoint/restart, сброс по вводу/результату, границы quoted UTF-8 и Unknown.

Соседние проверки не полностью зелёные: `kernel: external unknown` (ожидается Failed,
получено Completed) и пять `kernel replay:` — normal effect/own trace CAS, write error,
confirmation/stale cursor, cancelled confirmation, known effect/preparation failure.
Все шесть воспроизведены на сохранённой сборке до этого изменения: replay fixtures
имеют старый finish без outcome либо расходятся с текущей skill preparation/очередью.
Они не исправлялись в этом срезе; полный Harness не объявляется пройденным.

На момент этого среза были открыты repeated `agents.wait` (исправлен выше), разделение инфраструктурного и исправимого
model отказа, отдельный runtime verdict у исходной попытки и live статус ожидания.
UI/Office COM не менялись. Живая модель, Windows/Office и причина исходной фотографии
не квалифицированы. Для фото пригодны существующие Причина/feedback следующего
запроса, исходный ответ по кнопке и сообщение терминального завершения.

## Карта повторов и блокировок — аудит 2026-11-03

Уточнение 2026-11-14: ограничения полезных повторов чтений/макросов и классификация
Unknown остаются открытыми. Сохранение guards после удаления истории не закрывает
политику recovery; scope, owner и критерии следующего среза —
[в backlog](BACKLOG.md#политика-повторов-recovery-чтения-и-макросы--2026-11-14).

Scope: production conversation loop Office/Workspace/plugin, включая model transport,
v8 admission и tool recovery. Owners: Core ModelProtocol / AgentKernel / ToolRuntime;
Application — acceptance и Inbox; Web — отображение причин. Это исторический аудит
поведения до исправления 2026-11-04 и предложение следующих срезов, не новый контракт.
Статус первого среза приведён выше; старые матрицы ниже сохраняют исходный baseline.
Baseline: `8d947574`; параллельные незавершённые HTML-изменения не затрагивались.

Фото показывает вкладку **Приложение** и два `preparing_context` в 12:48:42.496Z и
12:48:49.624Z. Это начала model steps, не диагноз отказа. На фото нет исходного
ответа, кода отклонения, HTTP failure или настроек запроса. Нельзя установить,
какая из веток ниже сработала именно там. По коду runtime действительно способен
сам поддерживать цикл без прогресса; это воспроизведено отдельно.

### Карта управления

```mermaid
flowchart TD
  K[Новый шаг kernel] --> C[Подготовка контекста]
  C --> H[HTTP-запрос модели]
  H -->|timeout / network / 5xx| P{Остался provider budget?}
  P -->|да: максимум 2 повтора| H
  P -->|нет| X[Остановка с причиной]
  H --> V{Ответ соответствует v8?}
  V -->|нет / output limit| R{Остался repair budget?}
  R -->|да: frozen context + format_repair| H
  R -->|нет / одинаковый отказ / disabled reflection| X
  V -->|execute| T[Policy / binding / recovery / confirmation]
  T -->|ожидается approval| A[Пауза до ответа пользователя]
  A --> T
  T -->|terminal tool result / отказ dispatch| K
  V -->|reflection| L{Осталась глубина?}
  L -->|да / одна корректировка| K
  L -->|повтор после feedback| X
  V -->|finish| F{Inspection / evidence / acceptance}
  F -->|отказ: decision_rejected| K
  F -->|partial: одна перепроверка| K
  F -->|допущен| D[Завершение с отдельными outcome и health]
```

Новый входящий ввод может заменить ещё не принятый ответ и вернуть управление в K.
На всех ветках действуют Stop и общий лимит итераций. Не каждый следующий запрос
является повтором: после tool result или принятой reflection это штатный шаг.
Восстановление checkpoint не разрешает replay незавершённой операции.

### Матрица причин нового запроса

| Причина / диагностический Kind | Что вызвало | Что делает runtime; предел | Что исправлять / проверять |
|---|---|---|---|
| `ProviderRetry` | Timeout, Network, HTTP 5xx | Повторяет тот же запрос; всего +2 на логический шаг, паузы 1 и 2 с | Endpoint/сеть и фактический timeout. Tool не исполнялся |
| `FormatRepair` | Невалидный JSON, v8 envelope, calls/arguments, недопущенный tool; полный каталог ниже | Frozen context + точный отказ + ограниченная копия последнего ответа. Default **3 ответа всего**, настройка 1–20; два подряд побайтно одинаковых ответа с тем же типом ошибки останавливают раньше | Исправить конкретное поле/выбор tool; отдельно выделить собственные дефекты runtime |
| `FormatRepair`, `OUTPUT_LIMIT` | Провайдер обрезал ответ по выходным токенам | Одна корректировка в оставшемся format budget; второй обрезанный ответ завершает попытки. Лимит токенов сам не повышается | Меньший следующий вызов/ответ или осмысленная настройка max tokens |
| `CompletionRejected`: inspection | Неопределённый эффект ещё не осмотрен | Отклоняет **любой** finish, включая `unable_to_complete`; новый kernel step. Отдельного счётчика одинаковых отказов нет | Достижимый typed inspection и терминальный путь для невозможности проверки |
| `CompletionRejected`: evidence | Ссылки/оценки finish не соответствуют доставленным canonical results | Feedback и новый kernel step; отдельного anti-loop нет | Исправить ссылку/claim; повреждённое evidence не лечить генерацией модели |
| `CompletionRejected`: application | Workspace acceptance не выполнен либо plugin source изменён после последнего успешного `plugins.check` | Блокируется `completed`; честный incomplete пропускается этим guard. Далее всё равно действует общий inspection/evidence | Выполнить явные условия либо сообщить incomplete; инфраструктурный отказ отделить |
| `PartialFinishRecheck` | Допущенный partial после calls, ещё есть model/tool budget | Одна перепроверка на текущий `LoopAsync`; флаг сбрасывается при входящем вводе и новом resume/continue invocation | Это штатная дополнительная оценка. Не считать её бесконечным repair |
| Принятая `reflection`; `ReflectionLimit` | Модель размышляет без tool result | Default 2 подряд; следующая reflection отклоняется с одним feedback, ещё одна завершает run. Depth=0 — отказ без repair. Tool result/ввод сбрасывают глубину | Проверить фактическую настройку и последовательность, не повышать её для обхода ошибки |
| `InputReceived` | Человек/peer сообщил новое до принятия ответа/следующего call | Перепланирование; незапущенные calls — NotDispatched. Выполняющийся tool не replay. Расходуется обычная итерация | Отличать новое поручение от отказа ответа; смотреть источник ввода |
| Штатный шаг после tool result | Ok / Error / Unknown / NotDispatched | Результат передаётся модели; она сама выбирает следующее действие. Обычно `RequestCause` отсутствует | Читать реальный tool code, recovery и dispatch/effect, а не слово «повтор» |
| Повтор предложенного tool | Та же пара tool + нормализованные arguments после ошибки/unknown/одинаковых результатов | См. recovery ниже; это запрет исполнения, а не HTTP retry | Устранить именованный blocker; смена текста ответа сама ничего не исправляет |
| Повтор подготовки контекста | `RESOURCE_CATALOG_CHANGED` при Office preparation | Однократное обновление authority и повтор соответствующей фазы до HTTP; повторный сбой — Infrastructure | Это не отклонение ответа модели; проверить publication/authority |

Provider и format budgets **не перемножаются**: raw HTTP ceiling на шаг = format
limit + 2 (default 5). Новый kernel step получает новые бюджеты. Общий default —
**256 model iterations / 4096 tool steps**. Отдельного общего времени run в этом
цикле нет. `RequestTimeoutSeconds` default **1800 с**, фактический минимум transport
30 с. Три последовательных timeout могут занять около **90 минут + backoff**.
Это верхний сценарий по настройке, не измерение задержки на фото.

### Все коды parser, влияющие на repair

| Коды | Причина |
|---|---|
| `invalid_json` | Не один строгий JSON-объект; markdown/prose, syntax/duplicates/depth; неверная оболочка выбранного schema transport |
| `invalid_action`, `wrong_action_fields` | Неподдерживаемое действие или поля другого действия/лишние поля |
| `missing_reason`, `missing_message`, `empty_finish_message` | Нет нужного текста/не тот тип. Для execute/reflection отсутствие message допустимо |
| `empty_execute_calls`, `too_many_calls`, `invalid_tool_call` | Нет calls в content, >32 calls, неправильные name/arguments, IDs/function wrappers или строка вместо объекта. Native calls отдельно от content не исполняются |
| `missing_decision` | Reflection без непустого decision |
| `missing_finish_results`, `invalid_finish_results`, `invalid_assessment`, `duplicate_evidence` | Неправильный results/criterion/evidence/assessment |
| `invalid_outcome`, `contradictory_outcome` | Нет допустимого outcome или он противоречит assessments |
| `unknown_tool`, `schema_not_loaded` | Tool не callable. Нужно выбрать точный доступный tool либо сначала допустить schema/skill и дождаться следующего запроса |
| `invalid_arguments`, `invalid_batch` | Arguments нарушают схему; пакет не состоит только из независимых локальных reads либо только из разрешённых `agents.send`. Весь ответ отклоняется до исполнения |
| `invalid_tool_schema`, `invalid_context` | Ошибка runtime/schema/context. Неполный CallContext client останавливает до HTTP; обнаруженный parser дефект схемы сейчас попадает в обычный repair — модель не может починить frozen schema |
| `reflection_disabled` | Особый терминальный отказ **без** корректирующего запроса |

### Все коды отказа canonical finish evidence

| Код | Блокирующее условие |
|---|---|
| `unknown_evidence` | E не существует/не eligible в этом чате, T/R вместо E либо история ссылки больше не retained |
| `undelivered_evidence` | E существует, но не доставлена в текущем запросе |
| `nonterminal_evidence` | У принятого call отсутствует canonical terminal; это кандидат на инфраструктурный stop, не бесконечное исправление ссылки |
| `missing_finish_results` | Есть eligible работа, но нет claims |
| `missing_finish_evidence` | Есть eligible работа, но ни одной E в claims |
| `contradictory_assessment` | `satisfied` цитирует Error/Unknown/NotDispatched |

Повреждённый/несогласованный canonical snapshot, identity или CAS body бросает
ошибку и завершает run с `finish_evidence_unavailable`, без нового model repair.
Отклонённые finish не входят в accepted history. Следующий запрос получает reason
через `decision_rejected`; полная отклонённая semantic proposal не возвращается
таким же quoted payload, как при format repair. Подсказка evidence ограничена 16 E.

### Tool recovery и состояния, похожие на зависание

| Условие | Реальная граница |
|---|---|
| Предыдущий identical call — Unknown | `repeated_unknown_tool_call`: автоматический replay запрещён даже после inspection. Исключение — fresh explicit confirmation для opaque action; normal-return opaque имеет отдельную policy |
| Предыдущий call — Error | `repeated_tool_failure`, пока не выполнен typed recovery. `None` не разрешает повтор; `Replan` — новая стратегия/релевантное изменение или новая admission; `RefreshRequired` — нужное чтение/изменение; `ChangeRequired` — доказанное изменение exact dependency |
| `RetryLater` от owner | Только новый предложенный моделью call, до 3 попыток total; задержки 250/500 мс. Это не автоматический replay любого Error |
| Три одинаковых результата одного call | Четвёртый вызов допускается; модель получает `runtime_context.progress_advisory`. Жёсткие границы — iteration/tool-step budgets и domain guards. Три model responses подряд только с отклонёнными вызовами по-прежнему заканчивают run; изменённый ввод/новая информация сбрасывают счётчик |
| Exact tool/permission/binding/target guard | В частности `tool_not_exposed`, `tool_policy_changed`, `permission_denied`, `tool_mode_denied`, `tool_binding_unavailable`, preparation/confirmation errors; domain добавляет свои resource/HTML/VBA/Office codes. Отказ выдаётся как terminal tool result; следующий шаг не означает обход guard |
| Approval / question / закрытая исходная session | Ожидание человека или невозможность dispatch. Смена активного документа не даёт другого target; model retry не чинит закрытую session |
| Prompt budget, refusal/filter, HTTP 429/4xx, cancellation, повреждение store | Обычно terminal stop, а не provider retry. 429 не повторяется этим budget; response-format fallback отсутствует |
| Compaction / gate / HTTP без видимых tokens | Ожидание другой фазы; надпись не доказывает ни зависание модели, ни repair. Сверять phase/timing и cause в сохранённом запросе |

Каталог domain error codes открыт по каждому tool; перечислять все ошибки tools
как независимые retry-механизмы неверно. Они возвращаются через одни и те же
Error/Unknown/recovery ветки этой матрицы.

### Подтверждённые проблемы и воспроизведение

7 адресных existing Harness checks прошли **без сборки Harness**: 3 completion
rejection, 2 inspection, combined retry budgets и provider budget spans whole step.
Отдельный временный .NET probe использовал существующий Harness assembly с настоящим
AgentKernel/ProgressTracker, scripted model/tools и разрешающим fake finish store.
Собран только probe; HTTP/Office/VSTO не вызывались. Fake store намеренно изолирует
kernel guard; он не квалифицирует canonical evidence admission. Код проверенных
Core owners не менялся после сборки использованного assembly.

| Scripted сценарий | Фактический итог |
|---|---|
| Один и тот же `RejectCompletion` | 256 model requests, 0 tools → `iteration_limit` |
| Unknown с exact target → повтор честного `unable_to_complete` | 256 requests, 1 write, 0 вызовов finish admission → `iteration_limit`, health Unknown |
| Unknown без target → свежий whole read → честный отказ | 256 requests, 2 tools, 0 admission → `iteration_limit`. Null target не удовлетворяется никаким read |
| Unknown → два свежих смежных диапазона одной revision → отказ | На лимите 8: 8 requests, 3 tools, 0 admission → `iteration_limit`. Coverage не объединяется |
| Контроль: Unknown → свежий exact Whole read → честный отказ | 3 requests, 2 tools → `model_finish`; health остаётся Unknown |
| `agents.wait`, неизменный `TimedOut` и список peers | Timeout waits не входят в unchanged-result counter; повторы ограничены iteration/tool-step budgets, exact guards не сбрасываются |

Выводы по владельцам:

1. **Kernel:** completion rejection имеет только общий iteration limit. Повтор
   идентичного semantic отказа не попадает под защиту identical format response
   или repeated tool call. Это подтверждённый источник длинного цикла.
2. **Kernel inspection:** блокируется даже честное завершение без успеха. Требуется
   отдельное полное свежее mutable observation каждого exact target. Диапазоны не
   объединяются, null target неразрешим. Bounded reads крупных ресурсов могут не
   иметь способа выдать нужный Whole за один вызов (например snapshot read max 32000).
   Unknown replay guard при этом нужен и не должен сниматься ради завершения.
3. **Agent communication / progress:** действующее описание `agents.wait` разрешает
   ждать снова после timeout, но generic result fingerprint блокирует это при трёх
   одинаковых receipts. Наличие временного ожидания не выражено в progress contract.
   Проверен synthetic receipt с production policy, не реальное межоконное ожидание.
4. **ModelProtocol / admission:** `invalid_tool_schema` отправляется модели на repair,
   `nonterminal_evidence` — на новый semantic шаг. Собственную неисправность runtime
   следует отделить от исправимого model proposal; причинность на фото не установлена.
5. **Observability:** «Повторная попытка» — флаг замены live draft, без типа причины.
   `preparing_context` публикуется на каждом model step. Ноль ошибок во вкладке
   Приложение не означает отсутствие parser/admission/tool отказов.

### Finish: фактический feedback и потеря причины — уточнение 2026-11-03

Повторный срез по запросу пользователя, baseline `bf85ec27`. Проверены реальные
WorkspaceConversationService → compiler → ModelProtocolClient → HTTP → kernel →
canonical ChatStore/finish admission. Endpoint — локальный scripted HTTP server,
workspace — временные файлы. Использован существующий Harness assembly от 19:32;
пересобран только внешний probe. Это проверка проводки и состояния, не поведения
реальной модели и не Windows/Office qualification.

Порядок проверок finish: v8 shape/outcome → application acceptance (Workspace/plugin)
→ unknown inspection → canonical E admission → один partial recheck → проверка
нового Inbox input → durable acceptance. В Office дополнительных Workspace/plugin
postconditions нет. Наличие старой ошибки само по себе не запрещает finish: важно,
на какую E ссылается satisfied claim, и есть ли pending inspection.

После semantic отказа модель получает **новый запрос** с неизменённой accepted
history и `completionFeedback` внутри `# RUNTIME_CONTEXT / Environment`.
Поле сериализовано JSON-объектом на строке YAML metadata. Фактическое содержимое
на примере запроса после неправильной E999:

```json
{
  "type": "decision_rejected",
  "reason": "unknown_evidence: E999 is not an eligible terminal result of this chat. T/R are not evidence. Available: E1 (core.read: Ok). Correct the citation without repeating tools.",
  "reflections_remaining": 2,
  "instruction": "Use reflection only when useful and within the remaining allowance; otherwise execute or finish."
}
```

Это **не** format repair: ошибочный finish не входит ни в accepted history, ни в
отдельную quoted rejected proposal в следующем запросе. `RequestCause` хранит
диагностическую связь с исходной попыткой, но эта связь не доставляет её body модели.
Одинаковый generic instruction про reflection добавляется и при отказе завершения.

| Сквозной сценарий | Наблюдение в фактическом HTTP request |
|---|---|
| `core.read` → finish с E999 → исправленный finish с E1 | 3 запроса, 1 tool call, Completed. Следующий запрос содержит точный `unknown_evidence` и доступную E1; отклонённого текста finish в нём нет |
| То же, но между отказом и исправлением принята reflection | 4 запроса, 1 call, Completed. После reflection `completionFeedback.type` становится `runtime_context`, `reason` отсутствует. Отказ исчез **до** исправления ссылки и без нового tool evidence |
| Неудачный read E1 → успешный read E2 → satisfied claim цитирует E1 и E2 → finish только с E2 | 4 запроса, 2 calls, Completed. Feedback: `contradictory_assessment: A satisfied claim cites a failed, unknown or undispatched result.` В нём нет индекса claim, criterion и проблемной E1; самого rejected claim тоже нет |
| Успешный read → валидный partial → тот же честный partial | 3 запроса, 1 call, Completed. Первый partial намеренно не принимается; модель получает просьбу продолжить выполнимую работу либо повторить partial с объяснением препятствия |

Вывод: исправление E работает без повторного исполнения tools. Все четыре
исправленных/повторных допустимых finish приняты. Найдена проблема **контекста
коррекции**, а не доказательство произвольного отклонения любого валидного finish:

- В `AgentKernel` completion feedback очищается сразу после получения обычного
  parsed response, до исполнения действия и без доказательства устранения причины.
  Принятая reflection потому стирает даже ещё не исправленную citation error.
- `contradictory_assessment` не локализует claim/ссылку; отвергнутая proposal не
  передаётся. Модель должна заново восстановить, какое своё утверждение исправлять.
- Unknown feedback требует «read affected current state», но не сообщает список
  оставшихся проверок и точные условия `mutable + fresh + Complete + Whole + exact
  identity`. Частичные reads могут выглядеть для модели выполнением инструкции,
  хотя kernel снова выдаст тот же отказ. Даже `unable_to_complete` не освобождает
  от этого требования; прежний воспроизведённый тупик остаётся.
- В обзоре **исходного запроса** semantic отказ не имеет самостоятельного verdict:
  `ModelContextRequestProjection.Summary` может показать Parser=Accepted,
  Runtime=NotRecorded без reason. Причина находится у **следующего запроса** в
  RequestCause и в run summary. Если следующий запрос не отправлен, отдельной
  строки retry с причиной не будет. Это наблюдаемость, не принятие finish runtime.

Уточнённый первый срез: общий typed finish feedback с ограниченной quoted proposal,
конкретным claim/E/условием и явным действием для исправления; сохранять незакрытую
причину через reflection. Quoted proposal остаётся непринятым диагностическим
материалом. Вместе с этим ограничить повтор одного отказа без нового факта, сохранив
исходную причину в терминальном ответе. Затем решить достижимый inspection и честное
завершение при невозможности проверки, сохранив Unknown и запрет mutation replay.
Новый runtime-код в этом аудите не внесён; влияние этих пробелов на конкретную
живую модель остаётся открытым.

Точки: [сброс feedback](../../src/RNAssistant.Core/Agent/AgentKernel.cs),
[формирование feedback](../../src/RNAssistant.Core/ModelProtocol/ModelProtocolWire.Requests.cs),
[состав контекста](../../src/RNAssistant.Office/Services/ConversationPromptComposer.cs),
[YAML metadata](../../src/RNAssistant.Core/Services/RuntimeContextPrompt.cs),
[обзор запроса](../../src/RNAssistant.Office/Services/ModelContextRequestProjection.cs).

### Предлагаемый порядок исправлений

| Порядок / owner | Конкретный срез | Приёмка |
|---|---|---|
| 1 — Core AgentKernel / ModelProtocol | Конкретный typed finish feedback с bounded rejected proposal, сохранением причины через reflection; bounded semantic no-progress по неизменным отказу/предложению/фактам | Модель получает проблемный claim/E и способ исправления; reflection не теряет feedback; одинаковый finish без прогресса останавливается рано с исходной причиной; unknown mutation не replay |
| 2 — Core inspection + resource owners | Сделать inspection достижимым: typed target/coverage/currentness; объединять совместимые свежие диапазоны одной revision, если owner допускает такую проверку. Отдельный честный terminal path, когда проверка недоступна | Large/partial/null target, failed read, revision change и restore. Unverified остаётся Unknown и не превращается в success/permission |
| 3 — Application wait + Core progress | Typed progress semantics для ожидания; не имитировать новые данные timestamp/случайным полем receipt | Более трёх ожиданий с теми же peers допустимы по wait policy; Stop/input/run limits работают; реальный бесцельный read loop всё ещё ограничен |
| 4 — Core ModelProtocol/store | Runtime/configuration failure прекращает запрос; только исправимые model proposals получают repair | Invalid frozen schema/missing canonical terminal не создают лишних HTTP; неверный arguments/E получает точный feedback |
| 5 — общий Chat UI / Llm transport | Показать существующие cause, попытку/предел и время ожидания рядом с live статусом; отдельно определить timeout/idle policy | По фотографии различимы API retry, format repair, rejected finish, tool blocker и ожидание. UI-срез проходит обычное визуальное ревью |

Повышение retry/iteration limits не устраняет эти причины. Изменения runtime в этом
аудите не внесены; предложение не разрешает удалять safety guards. Следующий
Windows evidence: **Диагностика → Запуски → повторный запрос → причина/feedback →
«Ответ модели, вызвавший повтор»**, плюс видимый снимок timeout. Допустимы только
фотографии экрана; сбор/передача логов или файлов не требуется.

Основные точки кода:
[kernel](../../src/RNAssistant.Core/Agent/AgentKernel.cs),
[progress](../../src/RNAssistant.Core/Agent/AgentProgressTracker.cs),
[protocol client](../../src/RNAssistant.Core/ModelProtocol/ModelProtocolClient.cs),
[budgets](../../src/RNAssistant.Core/ModelProtocol/ModelProtocolRetryBudget.cs),
[parser](../../src/RNAssistant.Core/ModelProtocol/ConversationResponseParser.cs),
[JSON envelope](../../src/RNAssistant.Core/ModelProtocol/ConversationResponseJson.cs),
[finish evidence](../../src/RNAssistant.Core/Persistence/ConversationFinishEvidenceAdmission.cs),
[runtime](../../src/RNAssistant.Core/Tools/ToolRuntime.cs),
[wait catalog](../../src/RNAssistant.Core/Tools/AgentCommunicationToolCatalog.cs),
[wait handler](../../src/RNAssistant.Application/Conversations/AgentCommunicationToolHandler.cs),
[request UI](../../web/js/app-run-journal.js).

## Повторы, накопление peer input и потеря сессии — 2026-11-03

Фото сделаны после обновления; последнее содержит короткие ID и причину паузы
«Исходная сессия документа недоступна». Это не доказательство неизвестного эффекта
записи или сбоя API. Owners: Application Inbox / Office queue binding / Core
ModelProtocol / Web RunJournal.

Локально исправлены и проверены:
- Peer input без `agents.wait` мог оставаться до следующего run. Теперь граница
  после model request/tool call принимает его в тот же run; текущая запись завершается,
  последующие незапущенные reads получают NotDispatched. Finish race проверен.
- Суммарные 30 секунд wait порождали мгновенный BudgetExhausted при последующих
  ожиданиях. Отдельная квота удалена; каждый вызов сохраняет свой timeout, свежие
  peer statuses и Stop/cancellation. Взаимное ожидание возвращает управление моделям.
- Completed с историческим unknown больше не блокирует Inbox; эффекты продолжает
  проверять kernel. Explicit Stop, реальные Failed/Cancelled и restart pause сохраняются.
- Queue binding повторно проверял путь через CaptureExpectedRuntimeDocumentKey.
  После Save As старый путь мог не совпадать при прежней runtime identity. Consumer
  переключён на существующий exact-session guard; closed/reopened session не допускается.
- Причина нового запроса записывается в существующий request trace с source attempt:
  provider retry, format repair, rejected finish/partial/reflection или incoming input.
  RunJournal показывает feedback и exact исходный ответ через lazy reader; timeout
  виден в снимке настроек. Этот срез (`da8bf807`) не менял retry limits; отдельная
  защита одинаковых semantic finish отказов добавлена позже в `ed8c4941` (см. начало).

Проверки: 10 communication, 12 Inbox, 3 completion rejection, 4 provider/repair,
bound session lifetime, built-in skill dependencies, causal projection;
run-journal, stream-render-cost и Chromium diagnostics-navigation (wide/narrow,
lazy source, missing evidence, отмена/stale responses). Это host-neutral проверки.
Controller delivery не включён в Harness (bridge stub); реальная Windows/Office/
WebView2 квалификация открыта. Save As воспроизводит дефект сравнения, но не доказывает
причину конкретного фото. Старые durable паузы автоматически не снимаются.

Открыто: на фото Gomoku unknown-write сопровождается частичным read; такой read
может не удовлетворять требованию complete/whole exact-target inspection и вызвать
новый rejected finish. Конкретный ответ модели/ошибка API с фото не известны; теперь
они доступны на экране диагностики. Настроенный HTTP timeout по умолчанию 1800 секунд
за запрос не менялся; он также может объяснять долгое отсутствие ответа. Не заявлять,
что Windows задержка или все причины повторов устранены.

## Агенты: HTML target и выбранный workspace — 2026-11-03

Owner: Office HTML source service / universal mutation routing.
На фото `core.patch` повторно отклонён с `html_active_revision_invalid`; модель
предлагает `core.write`/`html.data.bind`. Локально воспроизведён сценарий, где агент
читает document-owned HTML другого чата по точному target без выбора workspace.
Patch отказывал, а `core.write` ошибочно создавал отдельный workspace и сообщал успех.
При другом выбранном workspace тот же маршрут мог адресовать одноимённый файл.

Checkpoint `8d947574` закрыл ложный успех guard-ом selection. Следующий
согласованный срез заменяет его явным workspace command: discovery виден агентам
документа без подключения; модель не переключает UI. Данные/assets требуют
workspace, создание файла — существующий явный root, history остаётся read-only.
Соседние файлы сохраняются при подтверждении; тот же member, ABA, concurrent create
и чужой документ не могут перезаписаться незаметно. Unknown не replay.

Повторный аудит после `b49018f2` выявил и закрыл:
- static `HtmlWorkspaceState` обращался к instance `_chatStore`; этот controller
  исключён из Harness. Метод стал instance, refresh выполняется до всех DTO;
- refresh зависел от присутствия чужого нового snapshot в локальном списке чата,
  а ошибка unknown оставалась после подтверждённого восстановления той же версии;
- потерянная selection могла неявно создать workspace вместо отказа до dispatch;
- origin lookup принимал exact member heads после чтения за вторую первую версию;
- JSON mutation теряла sourceTarget до присоединения operation-local artifacts,
  а recovery мог предлагать сокращённый target, непригодный для прямого `core.read`.

Shared HTML 8/8, tools 7/7, member guards 1/1, editor 4/4, actions 3/3 проходят.
Tool fixtures теперь используют публичный core.write и обязательный workspace;
проверены complete/partial/stale source, no-op, same-step receipts, read → write
через настоящий model-context compiler, JSON/table binding и readable recovery.
Web source/write/actions 25/25 и Chrome editor views проходят (dirty, stale,
close/restore, narrow/zoom). `public Office routing` остаётся прежним baseline gap
по размеру каталога (ожидал 10 при прежних 14); полный Harness не запускался.
Source review исправляет ошибку controller, но не заменяет Windows/Office сборку
и runtime qualification. Повторная проверка не заявляет их прохождение.
Точный active pointer Windows-чата на фото, поведение реальной модели после отказа
и Windows/Office qualification остаются открытыми; фото не доказывает причину
всех 334 597 потраченных токенов или цикла переписки агентов.

## Общение агентов: поздний ответ и невидимый прогресс — 2026-11-03

Owners: Application Inbox / Office bridge / Core communication skill / Web sender.
Фото показывают два видимых собеседника при трёх чатах, доставленный bubble без
активности и поздний ответ в paused Inbox. Локально подтверждены разные причины:

- List исключал текущий чат, а модель вычитала self ещё раз. Теперь три записи,
  явный `is_self` и стабильный короткий `agent_id`. Ошибка точного адреса не доказывает
  закрытие чата; конкретный ID с фото недостаточно точен для вывода об опечатке.
- Office bridge отправлял agent progress с префиксом `agents:`, тогда как общий UI
  принимает `inbox:`. Native queue/kernel/bridge check воспроизвёл потерю маршрута;
  после переключения Chromium видит reasoning/streaming только в чате получателя.
- Completed + известная failed attempt ошибочно ставили очередь на паузу. Общий
  EndRun допускает следующий ввод; исторический unknown также больше не блокирует
  Completed (см. дополнение выше). Failed/Cancelled/Stop/restart сохраняют паузу.
- Skill требовал finish после send. Теперь он продолжает независимую работу и при
  необходимости вызывает bounded `agents.wait`. Native test проверяет пробуждение
  и ответ в том же run, затем поздний следующий ход без Resume. Timeout/cancel/Stop,
  FIFO человека проверены отдельно; прежняя unknown-effect pause заменена выше.

Проходят 8 agent communication, 12 Inbox, Workspace queue, Core admission,
all-host built-in skill checks и Chromium agent communication. Это fake Office и
scripted models; причина всей Windows задержки и скорость реального endpoint не
доказаны. Нет Office/WebView2 qualification или принятия UI пользователем.

Отдельный Web lifecycle gap: при пробе удаления дополнительного Office view
`chatTreeActivity` разыменовывал `component.snapshot().activeRunViewState`, когда
snapshot уже null. Этот соседний дефект не исправлен в messaging-срезе; основной
Chromium сценарий оставляет дополнительный Office view открытым и проверяет cleanup
через workspace view. Общий narrow/CSS-zoom clipping также остаётся ниже.


## Аудит чатов: оставшиеся ограничения — 2026-11-03

Owner: Web Library/Dock lifecycle; Web navigation performance; Office qualification.

- Library deactivate defect закрыт адресно в текущем срезе: DockWorkspace переносит
  скрытый retained singleton в connected parking до capture/deactivate, а при
  показе возвращает прежний root. `shared-navigation-tree` и `editor-dock` проходят;
  async ACK и поля навыка доступны и при скрытом editor. Несколько независимых
  Library/VBA objects и Windows qualification остаются вне этого закрытия.
- Повторная постройка дерева на фоновые tokens устранена. Начальная постройка
  500 раскрытых строк остаётся синхронной (в нагрузочной пробе был long task около
  124 мс); изменение состава/статусов каталога тоже может потребовать rebuild.
  Проба двух потоков не является SLA для произвольного размера каталога.
- Native bridge worker/addressed-read paths просмотрены без изменения runtime.
  Стоимость реального storage/CAS, document switch и COM/WebView2 delivery требует
  Windows evidence. 15 JS и 8 Chromium chat checks не доказывают отсутствие всех
  native гонок и не закрывают существующее retained-overlay CSS-zoom clipping.

Closed locally: stale Materials callback/restore, потеря narrow overlay selection
event, лишние renders на tokens, повторные history reads и Previous/Latest race.
Подробности и проверка — [UI Migration Plan](../ui/UI_MIGRATION_PLAN.md#аудит-параллельных-чатов-и-производительности--in-review-2026-11-03).

## Общая UI-проверка: lifecycle материалов — 2026-11-03

Owner: Web materials/Dock lifecycle. При проверке регрессий диагностики
`shared-navigation-tree.test.js` прошёл проверки Tree/keyboard/disposal, но упал
на pageerror `deactivateHtmlWorkspaceInspector is not defined` при переключении
разделов. Причина — промежуточное состояние параллельного переноса HTML workspace:
функция была удалена до переключения `app-material-view.js` / `onVisible(false)`.
После удаления старого вызова в отдельной рабочей правке материалов общая проверка
повторно прошла полностью. Этот consumer не входит в коммит RunJournal. Адресные
`diagnostics-loading`, `chat-history-layout` и `diagnostics-navigation` проходят.

Проверка 2026-11-20. `material-object-views.test.js` теряет видимость дерева
каталога после открытия первой вкладки. Таймаут при выборе JSON воспроизводится
на чистом HEAD. Владелец проверки — Materials/Dockview.

## Tools и skills: восстановление по фото — 2026-11-03

Owners: Core capability admission/skill task state; Office/Workspace composition.
Воспроизведён сброс неизменённых direct tools при изменении общей schema каталога.
Исправлен v2 pins каждого полного descriptor/policy/binding; изменение одного tool
не отзывает остальные. v1 admissions явно reset, без скрытого восстановления по
истории результатов. Для skills убран второй source-read путь через
`core.tools.read`: подключение только `core.skills.load`, инспекция — `core.read`.

Сохранение выбранного skill между runs/cold reload и полное включение инструкций
проверены. На фото load помечен `Superseded by a new user message before dispatch`:
такой вызов не был выполнен и не доказывает потерю уже выбранного skill.
Точный Windows run/photo не воспроизведён; live-model поведение и Office/WebView2
остаются отдельным evidence. Изменённые tool/skill contracts требуют явного reload.

Адресный итог на `d7f26ec1` с изменениями: 27 passes, один открытый strict VBA
32K case. Чистый `d7f26ec1` тоже не проходит этот case (load refused); здесь load
допущен, но последующий запрос после schema inspection превышает message budget.
Автоматическое снятие выбора/обрезка инструкций не добавлялись. Этот budget gap
не закрыт исправлением сохранения; JSON-object VBA load/restart и tight-budget
refusal проходят. Windows/Office и живые модели не запускались.

Отдельный старый fixture `skills: CRUD preserves omitted fields` ожидает четыре
публичных authoring tools, хотя reference writes уже перенесены в общий resource
owner и публичных tools два. Он падает до чтения skill; эта проверка не закрыта и
не смешивается с исправлением восстановления. Актуальные source/reference reads,
подключение, публикация в текущем run и admission/restart покрыты адресно.

## Chat navigation: соседние UI gaps — 2026-11-03

Owner — Shell NavigationTree / HTML workspace migration. При проверке исправления
возврата вкладок обнаружены отдельные ограничения:

- В узкой навигации синхронная перерисовка Office-дерева отсоединяет root до
  `rna-navigation-select`; выбор клавиатурой работает, overlay может остаться открыт.
  Исправлено доставкой event через сохранённого parent; `chat-navigation-lifetime`
  проверяет закрытие overlay при 600 px / 125%. CSS-zoom обрезание ленты остаётся.
- В параллельных незавершённых HTML-изменениях `app-material-view.onVisible`
  вызывал удалённый `deactivateHtmlWorkspaceInspector`. В boot/restore возникал
  `ReferenceError`, который DockWorkspace перехватывает как ошибку раскладки и
  сбрасывает её. Подтверждено с прежней и исправленной Chat View selection;
  требовалось переключить оставшегося consumer в HTML-срезе и повторить restore.
  Повтор `independent-chat-views` получил этот ReferenceError и пустые inputs
  вместо трёх восстановленных drafts; удаление durable drafts этим не доказано.
  Исправлено удалением старого Materials callback в рабочем HTML diff; эта правка
  остаётся в HTML-срезе. `independent-chat-views` проходит restore с тремя drafts
  как в рабочем дереве, так и в изолированном chat diff.

## Agent communication: отдельные gaps — 2026-11-03

Owners: Tool Library inventory / Web Shell / Office qualification. Адресная
реализация межагентного обмена не закрывает эти отдельные проверки:

- `tools: R61 built-in contract inventory` использует старые `common.*`/`excel.add_*`
  ID. Помимо трёх `agents.*`, diff затрагивает прежние переименования и схемы
  неизменённых в этом срезе tools. Массовое обновление исторической таблицы не выполнено.
- `tests/web/model-settings.test.js` останавливается на старом singleton selector
  `#composerAddPicker > summary`, который отсутствует после независимых Chat Views.
  Новый лимит проверен адресно: default 20, изменение и сброс. Старый `chat-inbox`
  fixture исправлен в аудите чатов: polling проверяется через реальный per-view adapter.
- Chat View gap исправлен 2026-11-04 по замечанию пользователя. Baseline 640 px / 125%:
  область 573 px, `always` overlay 715.625 px; переход на `onlyWhenVisible` устраняет
  повторное масштабирование. Старые layouts применяют текущий renderer descriptor.
  `independent-chat-views` проверяет root/messages/composer bounds своей группы,
  scroll/drafts/parallel delivery и reopen/restore. Другие retained views и реальный
  Windows/WebView2 остаются отдельным evidence; локальных bubble overrides нет.
- Сквозной A → B → A проверен на scripted endpoint, а не живой модели. Controller
  integration и реальные Office document/host switch, закрытие документа и WebView2
  остаются Windows evidence; никаких Office/VSTO validation на этой машине не запускалось.

## Проверки parity чата: старые падения — 2026-11-03

Owners: Application Workspace steering / Core source patch / Web Inbox fixtures.
При срезе вложений/очереди воспроизведены те же три падения на чистом архиве
`a96a1500` без текущего diff:

- `workspace: steer uses active run owner`: tool scenario не достигает
  `tool executes before steer`; model-wait scenario проходит, причина tool gap открыта.
- `visual selection: workspace intake and common resource read`: проверка source
  patch ожидает `context_not_found`, получает `ambiguous_context` для `id="`.
- `tests/web/chat-inbox.test.js`: `other-window removal clears its echo`, 1 вместо 0.
  Закрыто аудитом fixtures: старый тест не создавал Chat View; pure receipts и
  новый `chat-inbox-observer` с реальными per-view polling/late history проходят.

Новые адресные native attachment/Queue и Chromium shared-draft/active-runs checks
проходят, но не закрывают первые две старые проверки. Полный S2: контекст/ручное сжатие,
pending-approval Steer, PDF/media read parity и secondary selected consumers остаются
открытыми. Windows/Office/WebView2 и реальные модели не квалифицированы.

## Live HTML/plugin и editor scope — 2026-11-03, In Review

Owner: Web HtmlWorkspaceView / PluginView / Library / VBA. Live HTML и plugin
используют независимые providers; exact source/chat привязан к аннотации и записи.
`html-editor-views` проверяет два буфера, source guard, close/restore и late reply.
HTML annotation fixture переведён на реальные scoped views/drafts: пройдены CAS
replacement/removal, pending recovery, immutable sent view и выбор соседнего элемента.
Убрано переключение `pointer-events` всего iframe при редакторе комментария:
compositor мог поглотить следующий клик после закрытия. Reveal видимой цели не
прокручивает страницу; badge у обрезанного края не накрывает правую кнопку.

Library/VBA размещены в Dockview, но пока по одному retained owner. Per-object editor
scope и cold-start mode/search/scroll/несохранённый код остаются gap. Реальные
Windows/Office/WebView2, модели и release qualification не проверены.

Соседний старый fixture `artifact-commit-projection` проходит UI projection checks,
но останавливается на статическом поиске прежнего порядка вызовов в
`AssistantController.ChatExecution.cs` (durable save → UI queue → helper → primary).
Этот C#-путь в UI-срезе не менялся; native assertion не объявляется пройденным.

## Фото: document lock timeout в диагностике — 2026-11-03

Owner: Core ChatStore / Office diagnostics. Фото показывает повторные отказы
`LoadDiagnosticsSession → LoadAddressedSession → ChatStore.LoadSession` и локального
держателя на несколько секунд. Старый лог сообщает thread/held, но не операцию;
по нему нельзя доказать deadlock, повреждение истории или конкретного writer.

Локально воспроизведён ненужный catalog/full-session read при просмотре диагностики.
Новый read-only scope берёт identity/authority/revision из существующей проверенной
проекции, без восстановления run, сообщений и execution CAS. Проверены отсутствие
изменений журнала/выбора, unsaved chat, недоступный execution CAS, workspace isolation,
read-lock timeout и typed bridge busy; 8 адресных проверок прошли. До правки новый
сценарий падал на лишнем catalog scan.

Открыто: полный raw event scan, холодная индексация и обычная загрузка чата всё ещё
могут долго удерживать document lock. Новый `ownerOperation` и `documentLockHeld`
позволяют различить их по фото; короткий timeout ограничивает ожидание, не саму
операцию. Busy не означает потерю чата, не даёт разрешения повторять mutation и
не возвращает успешный пустой журнал. Реальная Windows/Office/WebView2 задержка и
controller delivery остаются непроверенными; исходные данные не удаляются.

## VBA patch shown as changed, source reported absent — 2026-11-03

Owner: Office VBA mutation/read-back and resource authority; model guidance for
`core.patch`. On the supplied Windows photo, `core.patch` for `VBA module: Module1`
shows a `+33` diff after the user manually changed VBA, but the user reports that
the added code was absent in the module. The photo does not show the VBE project,
current module source or a fresh `core.read` after the patch, so the cause and live
state remain unverified. Code review shows patch diff is read from an exact retained
after-revision; a fresh semantic VBA read uses the bound live document. Guidance now
requires observed, unique procedure context instead of a generic `End Function`
anchor. This does not qualify or explain the reported missing live code. Compare a
fresh live read and the VBE project/module on screen when photographic evidence is
available; retain Windows/Office qualification open.

## Три фото: workspace transcript, Stop и preview — 2026-11-02

Owner: Application plugin/workspace projection, Web project adapter. Воспроизведено:
JSON-profile tool result (`user`, ProtocolMessage) показывался как неподдерживаемый
assistant ответ. Это разрывало run и порождало блоки без runtime state. Исправлено
общей скрытой DTO-проекцией; реальные unsupported assistant records не скрываются.
Stale cursor отклоняет Stop без dispatch; прежний UI оставлял тот же cursor.
Теперь один refresh/retry сохраняет exact run/view, unknown не повторяется.
Native и Chromium проверки пройдены, точная причина отказа Stop на Windows по фото
не установлена; реальная Office/WebView2 проверка остаётся открытой.

Фото 3: preview отклонён из-за отсутствующего `description` у поля `id` результата
команды `create-window` в пользовательском plugin.json. Это действующий manifest
contract; показан прежний preview, а не подтверждение новых исходников. Сам workspace
локально недоступен. Схема не ослаблена, файлы пользователя не изменялись.

## Artifact commit fixture: старое C# ordering expectation — 2026-11-02

Owner: Office conversation delivery / Harness fixture. При S2b.12 Web-часть
`tests/web/artifact-commit-projection.test.js` подключена к реальному source owner;
четыре сценария metadata/transcript/dirty HTML проходят. Затем static assertion
`production order is durable save -> UI queue -> helper transport -> primary transport`
падает и на изолированном `d61a9aff` с тем же обновлённым fixture, без S2b.12 Web diff.
У исходного fixture раньше не создавался selected source и ожидался старый cache key.
Нужно отдельно сверить нынешний controller/service delivery и заменить устаревшую
проверку только после подтверждения инварианта. Это не установленная потеря данных
и не qualification порядка эффектов; C#/runtime в S2b.12 не изменялись.

## JSON profile audit: baseline gaps — 2026-11-02

Owner: Harness / Core-Agent and settings fixtures. Проверены отдельные копии
`601283cf` и родителя `a0eea223`, без параллельных Browser/storage/loop-guard правок.
Ревью исправило потерю читаемости legacy batch, двойной JSON в completionFeedback,
ложную остановку на непоследовательных одинаковых отказах и расхождение prompt
с runtime rendering. Позже пользователь выбрал Markdown/YAML presentation; schema 69
согласует его с JSON-ответами/историей. Новые истории/repair/schema expectations обновлены без ослабления
runtime guards. Итог расширенной матрицы — 149 passed / 17 failed / 166 total.

Все оставшиеся падения ниже воспроизводятся на родителе. Это открытые baseline
gaps, а не доказательство корректности этих сценариев; требуется отдельный разбор
fixture и production поведения. Полный Harness и Windows qualification не закрыты.

```text
agent: Excel unknown continues through inspection
agent: inspects full skill without selection
agent: new skill and tool are readable in same run
agent: model projection hides runtime evidence
agent: characterization write ok preserves final status
agent: characterization completed after write error
agent: status-free response controls loop
agent: R61 routine Excel avoids schema discovery
agent: loads and runs arbitrary macro
agent: confirmation replays one final result
agent: confirmed tool failure continues
agent: bounds oversized tool result data
agent: keeps tool result within prompt budget
agent: tool result uses calibrated prompt budget
settings: prompt schema migrates automatically
settings: built-in guidance uses runtime IDs and result v1
protocol preflight: incompatible history stops preparation
```

Матрица: `history protocol:`, `agent:`, `protocol context:`, `model protocol:`,
`model refs:`, `model context:`, `v8 recovery:`, `conversation v8:`,
`tool result wire:`, `context continuity:`, `settings:`, `protocol preflight:`.
Только host-neutral fixtures и loopback HTTP; реальные модели и Office не запускались.

Следующее ревью source tools/prompts устранило veto старого VBA evidence при свежем
чтении, смешение ролей after-source/summary и старые service prefixes. Поиск остаётся
построчным: явные CR/LF patterns теперь получают объяснение и маршрут read/patch;
поддержка многострочного regex не заявлена. Реальное поведение модели, Office search/
patch/read-back и качество VBA требуют проверки пользователя на Windows. Новые
адресные проверки не закрывают перечисленные выше 17 baseline gaps и полный Harness.

## Saved Browser S3b.3b: границы проверки — 2026-11-02

Owner: Web Browser / HtmlWorkspace / Plugins. Независимые saved HTML/release views
проверены синтетически; live HTML editor/annotation и mutable plugin workbench ещё
singleton до S3b.3c. HTML-аннотация требует активной версии текущего чата; saved view
это право не расширяет. Dynamic-head данные фиксируются при открытии, не на дату
project revision. Raw HTML files пока инертный текст. Cold-start восстанавливает
target, но не mode/search/scroll. Library/VBA editors — S4; Office/WebView2 — открыто.

`html-workspace-export` проходит snapshot/lease checks, затем падает в прежнем
refresh fixture (ожидались два runTool, получено 0); это воспроизведено до среза.
В рабочем дереве с параллельными UI edits наблюдались pointer/geometry отказы
`browser-views` и `dock-workspace`. Повторный Dock check прошёл. `browser-views`
имеет успешный isolated run, но повторение снова упёрлось в положение live plugin
после restore: этот gate остаётся открытым. `browser-saved-views` и
`material-object-views` проходят на изолированном index. Source catalog и
resource-download тоже прошли. Общая Shell требует отдельного ревью после объединения
параллельных правок; одиночный успешный прогон не закрывает нестабильный маршрут.

Парный замер ограничен automation sample: сохраняются две страницы вместо одной;
heap не измерен, plugin selection стал медленнее. Границы preview 16 МиБ transfer,
32 МиБ encoded parts, 6 material/4 release views ограничивают retained data, но
не heap/CPU произвольного JS внутри sandbox. Нет заявления общего ускорения.


## HTML source validation читает постороннюю переменную — 2026-11-02

Owner: Web HtmlWorkspace source reader. В
[`validate`](../../web/js/app-html-workspace-source.js) список файлов читается через
`skills.skills.workspace.files` вместо переданного `workspace.files`.
`html-workspace-source` не получает content уже в первом lazy-read сценарии;
диагностическая проба того же fixture показывает `sourceError: skills is not defined`.
Файл и тест идентичны `205b6cf6`, перенос context/material metadata S2b.10 их не менял.
Исправлен локально отдельным source-reader diff: validation и export читают
`workspace.files`; cache query обновлён. `html-workspace-source` — 9/9, включая
bounds/cache/cancel/stale/late lease cleanup и export. Mutation/runtime/format
contracts не менялись. Это закрывает воспроизведённый read defect; реальная
Windows/Office/WebView2 qualification чтения/экспорта остаётся открытой.

## JSON-профиль: оставшееся evidence — 2026-11-02

Фотографии с добавленным `id`, пустым execute и отсутствующим nonfinal message
учтены в локальном контракте и repair fixtures. Причину поведения конкретного
endpoint по фото полностью установить нельзя. B2 с правильным marker/null ID
теперь отличает видимость content от внешнего ID; это не доказательство native
поддержки. Production больше не меняет JSON-ответ на native history.

Открыто: реальная траектория JSON-профиля на машине пользователя, применяемый
сервером Qwen-шаблон, работа full-schema API и native-cycle. Offline fixture
фиксирует bytes шаблона и явно объявленный local Jinja adapter; ни inference, ни
серверный шаблон этим не квалифицированы. Windows/Office/WebView2 не запускались.
Owner: Core ModelProtocol/diagnostics; native production отложен отдельно.


## Office host menu fixture — 2026-11-02

Owner: Web test fixtures. `office-host-chat-layout` подключает ChatState без
NavigationTree и падает в `renderOfficeHostLaunchRows` на `undefined.render`.
Одинаково воспроизведено на S2b.9 и исходном `app-chat-state.js` из `8a2ee0fd`;
ошибка возникает до проверок действий меню. В этой задаче fixture не исправлялся.
Full production preview `workspace-shared-draft` и Chromium `chat-input-delivery`
проходят; это не заменяет отдельную проверку Office host menu или Windows evidence.

## Browser S3b.3a: оставшиеся boundaries — 2026-11-02

Owner: Web Browser / HtmlWorkspace / Plugins. Общий renderer проверен локально,
но providers ещё singleton: один live HTML и один выбранный plugin. Exact saved
HTML/release scopes и несколько saved экземпляров реализованы S3b.3b. Live
annotation/editor scoping остаётся S3b.3c; cold restart presentation state — open gap. Старые широкие
plugin/annotation suites полностью не квалифицированы; адресный browser-views
проверяет обе аннотации, stale close, move/restore и узкие состояния.

При CSS zoom vendor retained overlay (`renderer:always`) измеряет размеры в scaled
pixels. Browser placeholders переведены на `onlyWhenVisible`, Dock получает CSS
размеры; Browser 125% проверен. Общий аудит retained overlays остальных тяжёлых
views — отдельное Shell evidence, не скрытое обещание полной zoom qualification.

## Web browser checks во время визуальной правки — 2026-11-02

Owner: Web UI validation. В текущем рабочем дереве три более широкие проверки
остаются красными: `chat-transcript-layout` не находит `chatComposer` в fixture,
`workspace-chat-layout` не получает прокручиваемую Office-ленту перед сменой
источника. `shell-navigation` в повторных запусках либо ждёт Demo `.dv-tab`, либо
видит preview без Shell CSS (`nav` 1220 px вместо 224). Причинность этих падений
не установлена. Адресные `conversation-view`,
`conversation-scroll-interaction`, `shared-navigation-tree`, `chat-tree-layout`
проходят; реальные Windows/Office сценарии остаются открытыми.

## Позднее уведомление deleteMessage — 2026-11-02

Owner: Web Chat delivery. Исправлено в S2b.4: `deleteMessage` получает captured
scope команды и проверяет его до применения active snapshot или notice ошибки.
`message-actions` вызывает реальный delivery handler: late failure после A→B→A
не подменяет notice, late success при выборе B обновляет только catalog; ошибка
текущей команды остаётся видимой. Это локальное synthetic evidence, не Windows
qualification и не закрытие остальных one-off UI delivery paths.

## Repair без отклонённого ответа и повторные чтения — 2026-11-02

Owner: Core ModelProtocol / AgentKernel. Четыре фото показывают reflection без
message, следующий execute без calls, FORMAT_REPAIR после успешного tool-result
и остановку на одинаковых чтениях SceneBuilder. Подтверждён пропуск rejected content
из retry: исправлен одним bounded diagnostic без добавления rejected assistant
history. Обязательность message сохранена; пустая строка для execute/reflection
разрешена и явно объяснена. Native history сохраняет reason; reflection сохраняет
decision. Provider-private reasoning остаётся transport metadata, а не model history.
Полная инструкция не дублируется в repair; его краткая форма адаптируется к
schema/object и доступности reflection, не меняя quoted rejected content.

Отдельное локальное воспроизведение подтвердило блок fresh inspection после
unknown-effect старым read counter; исправлен scoped reset успешных live reads,
включая replay и opaque effect без известной области. Не установлено, что именно
эта последовательность произошла в photographed run; без свежей модели/Windows
оценку качества и закрытие Office qualification не заявляем.

Соседние test gaps: `agent: characterization write ok preserves final status`
ожидает canonical call ID вместо E1; `agent: characterization completed after
write error` падает на индексе списка запросов. Обе ошибки воспроизведены на
исходных C# sources `19a271ed` в отдельном временном build output с теми же
зависимостями. Рабочие файлы при проверке не заменялись. Эти сценарии не менялись
как часть исправления repair; итоговая host-neutral матрица не считается полным Harness.

## Request view S3a: пределы измерений — 2026-11-02

Owner: Web diagnostics presentation / shared viewers. Ограничены строки оглавления
(50), active + 2 retained views; закрытие освобождает tree listeners, readers и leases.
Synthetic before/after и 20 циклов сохранены в [UI Migration Plan](../ui/UI_MIGRATION_PLAN.md#s3a-запрос-и-общие-controls-диагностики--production-2026-11-02).
Новый маршрут к полному исходнику включает меню и медленнее прежнего прямого tab;
общего ускорения не заявляем. JS heap после первого/двадцатого закрытия: ~8,09/8,38 MB;
эта короткая выборка не квалифицирует длительную память и WebView2/process RSS.
Поиск по всему списку/role filter и восстановление выбранного request после restart
не входят в срез (layout восстанавливает вид, пользователь выбирает запрос).

Plugin preview остаётся прежним adapter вне Dockview. Расширенный browser test
`workspace-inspector` не проходит целиком: переключатель панели перекрывается
project navigation splitter / conversation overlay (также при возврате после
смены ширины). Owner: Web Plugins/PreviewSurface + DockWorkspace, перенос preview
в отдельный view S3b. S3a исправляет обновление видимости после закрытия Inspector,
но не квалифицирует старое размещение preview. Exact workspace scope/leases
проверены в model-context; narrow request — в diagnostics-navigation. Полный
pointer route и сохранность iframe после него остаются открытыми, без обхода
неудачного UI-действия через программный open в тесте.

## Диагностика: оставшиеся границы — 2026-11-01

Owner: Office diagnostics services / Web diagnostics presentation.
Единый UI, typed summary/comparison, lazy bodies и отмена скрытых чтений проверены
синтетически; [результаты и измерения](../diagnostics.md). Ограниченная выдача
Inspector всё ещё требует полного validated event scan; браузерный замер его не
оценивает. Синхронный scan/сборка preview не прерываются внутри вызова;
отмена UI/bridge отсекает их доставку и отменяет поддерживаемые чтения тел. D3 provenance отдельных смысловых blocks, D4 пользовательский редактор
сценариев/endpoint matrix и preview следующего workspace-запроса остаются открыты.
Сравнение ограничено одним запуском, 8 MiB/8000 messages, 200 изменениями и 40
полями; неполнота обозначена. Новый UI не закрывает real endpoint и Windows /
Office / WebView2 qualification; допустимое Windows evidence — только фото.

## Отклонённый tool_calls: форма на Windows — 2026-10-30

Owner: Core ModelProtocol; Web run journal — отображение. Уточнение по фото
2026-11-02: адресная диагностика показала лишний `tool_calls[0].id`, а не строковый
вызов/arguments. Runtime отклонил нарушенную форму нового ответа. Копирование
runtime-декорации из истории — вероятная причина, но выбор модели фото не доказывает.
В `af66575e` единая фраза «historical id / never new id» разнесена по разделам;
запрет в object mode сохранился, а strict prose полагалось на закрытую schema.
Prompt 65 объединяет правило нового вызова для обоих форматов/repair, объясняет
исторические поля и отличает их от законного `arguments.id`.

Второе фото — четвёртый одинаковый `core.tools.read` описания `office.macro.run`,
отклонённый `repeated_tool_no_progress`; это не ошибка чтения VBA. Шесть synthetic
сочетаний response/history подтвердили сохранение macro schema после receipt/отказа. Runtime context
теперь прямо объясняет reuse и `schemaInRequest=true`. Влияние формулировок на
реальную модель и точный состав Windows-запроса остаются открытым evidence;
модели/Office не запускались, разрешены только фото.

Старое source-ожидание трёх аргументов `appendAgentRunViewState` обновлено
при переносе диагностики. `run-journal.test.js` проходит целиком по evidence того среза.

Соседний test gap: `settings: prompt schema migrates automatically` требует старую
фразу ``select `skills.task.tracking` `` с обратными кавычками; GeneralInstructions
ещё в HEAD до prompt 65 содержит ту же фразу без кавычек. Ожидание не связано с ID
или миграцией значений. Проверки архива исходных текстов и миграции до реального
service/model boundary проходят; старое текстовое ожидание не исправлялось здесь.

## Применение настроек агента на Windows — 2026-10-30

Owner: Office settings/controller, Web settings; evidence — экран Windows.
Пользователь сообщает, что часть настроек начинает действовать после перезапуска.
Локально сохранение → новый запуск на том же executor/service/chat использует
новые response/history/instruction settings, включая старую историю. Подтверждены
и исправлены потери несохранённых controls при уходе из раздела и при завершении
предыдущего сохранения. Отказ сохранения теперь виден в общем уведомлении.
Это не доказывает причину Windows-наблюдения: остаются фактическое сохранение и
состав следующего запроса в реальном Office. Исторический Inspector показывает
старый отправленный запрос и не должен изменяться вслед за настройками.

## Лишняя работа UI и оставшаяся стоимость чтений — 2026-10-30

Owner: Office chat presentation; Application inbox; Web UI.
Дополнительное фото 2026-11-02 показывает повторный damaged-sidecar и потерю причины
в «Chat session was not found». Подтверждён общий механизм: typed/domain projection
errors попадали в repair, а исчерпанный JsonException превращался в null; scoped
load затем повторял всё в global lookup. Теперь verified source не перестраивается
повторно в том же чтении/валидном bounded cache, domain errors не запускают repair,
а unrecoverable projection выдаёт отдельную ошибку с типом/полем. Точное содержимое
ошибочного Windows-чата и поведение после restart/cache eviction остаются открытыми.

В общем save убраны одинаковые MessageUpdated и одна полная копия массива;
NotifySaved больше не пишет выбор уже сохранённого чата, устраняя также возврат
старого выбора после переключения в другом pane. Остаются: полная materialization
stored session для reference allocation/diff; сериализация всех заявленных updates;
derived artifact rebuilds после commit; полные detached snapshots активного Office
run; reload в OfficeQueuePort.Changed после освобождения worker. Дальнейший срез —
передавать exact changed IDs и committed revision через существующих владельцев,
а не создавать второй store или отдавать изменяемую live session без lease.
Два tool-result commits разделяют durable effect и последующую model/media
preparation; объединять их без сохранения recovery boundary нельзя.

Проверки runtime-commits и пять kernel replay cases падают одинаково с этим diff
и без него: отсутствующий обязательный outcome / устаревшие confirmation fixtures.
Это отдельный protocol test gap; исправление storage его не маскирует.

Создание пустого чата 2026-11-02 отделено от загрузки предыдущей истории, глобального
recovery и полного каталога: typed catalogChanges обновляет существующий UI owner.
13 service checks, Web delivery/navigation и реальный host-neutral controller
подтвердили отсутствие чтения старой истории при обычном создании. Известный Save As
сохраняет перенос данных. Уже начатая навигация/каталог всё ещё задерживает создание;
барьер нельзя снять без защиты от позднего изменения document binding. Windows
latency и стоимость холодного открытия существующих чатов остаются открытыми.

Повторное фото 2026-11-02: startup recovery всё ещё ждёт индексацию всех 75 чатов;
один JSONL 501 MB занял 48,6 с. Прежний лог не сообщает, вызван ли rebuild обновлением
schema, отсутствием/повреждением sidecar или изменением источника; повторное
инвалидирование на Windows пока не доказано. Теперь причины и распределение байтов
commit/request/other видны в storage log. Убраны лишние JSON-копии/буферы и CAS size
scans из recovery/alias reads; 21,2 MiB synthetic profile дал 796 → 285 мс и
698,5 → 248,3 MiB allocations. Первая полная проверка остаётся линейной по всем
журналам и блокирует первый detail. Schema 8 не менялась, новый rebuild не требуется.
Дальнейшее отделение холодного глобального каталога от открытия одного чата должно
сохранить recovery, alias migration, cross-window freshness и явную полноту каталога;
просто убрать ожидание или проверки целостности нельзя. Windows timing остаётся gap.

Убраны полная загрузка активной истории при catalog poll, phase-only detail reload,
catalog на завершении очереди и eager tools/skills в bootstrap. Убрано построение
возвращаемого DTO для queue turn/queued confirmation, где consumer использует
только Task completion и затем отдельный финальный callback. Replay очереди
больше не читает CAS-текст повторно для каждого перехода одного ввода.
После дополнительного разбора переключения убраны повторная проверка всех JSONL
между каталогом и открытием и полный проход по trace для inbox replay. Общие
event locators принадлежат существующему Core SQLite-индексу; первичная проверка
всех JSONL и полная загрузка runtime-сессии остаются пропорциональны данным.
Inbox читает только input/commit facts, проверяя их исходные записи. Адресный `getChatInbox` всё ещё проходит
через session loader, а Workspace run snapshot включает полную session projection;
облегчение этих путей требует сохранения recovery/ownership и cross-window freshness.
Trajectories, context inspector и исходники библиотеки уже загружаются по запросу.
Сотни видимых сообщений сами по себе не объясняют задержку: размер запросов,
trace и результатов также влияет на стоимость. Локальный fixture из 300 сообщений
и 23 MiB дал 128 ms для прежнего filtered scan против 22 ms для нового inbox
(включая его projection), 47 ms для первого открытия после каталога и 5 ms для
повторной session load. Это host-neutral измерение, не время Windows UI. После
обновления schema 7 → 8 производный индекс перестраивается один раз по требованию;
журнал/CAS не меняются. Реальные блокировки, Office rebind и WebView2 render timing
остаются открытыми; экранная диагностика уже разделяет queue/bridge/render.

В текущем дереве расширенный `chat sessions:` дал 17 pass / 3 fail:
`closed bound document keeps navigation and HTML` ожидает accepted call
`html.source.write`, но получает 0; `saved run boundary preserves protocol` и
`interrupted mixed exchanges preserve completed context` отказывают с
`Accepted operation has no execution reference. Start a new chat.` Эти проверки
не вызывают новый catalog method; их protocol/fixture gaps не закрыты этой правкой.
Новый `catalog avoids active history` проходит со store, запрещающим full loads,
включая fresh header revision, transient/foreign selection, удаление и смену документа.
Windows delivery и фактическое ускорение по-прежнему не измерены.

## Холодная история и блокировки SQLite — 2026-10-30

Owner: Core ChatStore; Office ChatSessionService/controller — consumers.
Фото показывает `database is locked` при header materialization и catalog pass
около 77 с на 74 чатах. Подтверждены обход document lock каталогом/страницами,
неиспользуемый header cache, повторная проверка файлов защиты на строку SQLite и
сохранение startup exception в Lazy. Эти пути исправлены и проверены host-neutral.
Первичная полная проверка JSONL, полная materialization выбранного чата и первичный
inbox replay остаются пропорциональны истории. Синтетический профиль 6000 сообщений
создал 84,6 MiB JSONL даже при номинальных 30/50 MiB: fixture использует повторные
полные Save; это не размер или измерение истории пользователя. Реальные Windows
времена, параллельные Office-панели и orphan volume CAS остаются открытым evidence.

Соседнее расхождение проверки `model refs: rejected finish corrects citation without
replay`: `Program.WorkspaceTitleTests.cs` ожидает plain final без V8 envelope, тогда
как текущий wire contract сохраняет finish decision. Остальные 9 `model refs:`
проверок проходят. Owner: Core model history / Harness; согласовать это ожидание
отдельно, не менять transport в исправлении хранилища.

## Предупреждение unknown в composer — 2026-10-30

При целевом `chat-composer-layout.test.js` обнаружено прежнее расхождение:
`runNotice` для failed/unknown выбирает общую ошибку прежде unknown-effect
предупреждения; тест ожидает текст о неподтверждённом результате. Изменения
контекста и очереди этот путь не меняют. Owner: Web RunViewState presentation.
Следующий отдельный срез — согласовать приоритет failed/unknown предупреждений
и актуализировать тест; никакого разрешения replay из этого сообщения не следует.

## Recovery незавершённого чата с утраченным runtime body — 2026-10-30

Owner: Office ChatSessionService / Core runtime payload. Исправлено host-neutral:
`RuntimePayloadUnavailableException` отделяет недоступное exact pending/in-flight
body. Глобальный recovery оставляет этот чат без изменения журнала и продолжает
здоровые; адресное открытие по-прежнему явно отказывает. Сохранение исключения
controller `Lazy<bool>` также устранено. Воспроизведение с двумя чатами проверяет
удалённый и повреждённый CAS, доступность здорового чата, неизменность повреждённого
журнала и отсутствие выдуманного terminal/no-replay. Фото не доказывает потерю CAS
у пользователя; доставка ошибки и восстановление панели на Windows остаются открытыми.

## Последовательные patch: видимость предыдущего результата — 2026-10-29

На фото Scene3D исходные строки E12 совпадают с результатом E11: второй patch
отменяет две из трёх предыдущих правок. Фото не доказывает устаревший snapshot или
причину решения модели; точный отправленный контекст этой траектории не установлен.
Owner: Core ModelContextCompiler / Office ConversationModelSession.
Исправлен отдельный подтверждённый дефект: общий Unknown/Error пакета мог скрыть
after-source успешно завершённой цели. Теперь доставка и compaction сохраняют
только точные after-source подтверждённых целей, независимо от последующего сбоя.
Отсутствующее VBA observation не маскируется ошибкой поиска контекста.

Scripted regression воспроизводит последовательность с фото, проверяет актуальный
source в следующем запросе, отказ при stale/omitted observation и сохранение третьей
строки при отмене двух других. Schema поясняет original snapshot внутри вызова и
обновлённый source между вызовами; text verification не доказывает правильность
логики программы. Реальная Windows/Office траектория и решение конкретной модели
остаются открытыми. Plan/prompt/reference routes также требуют Windows UI evidence;
их shared source поведение проверено host-neutral и scripted CLI.

## Преждевременный finish/partial после VBA-анализа — 2026-10-29

Фото Windows показывает завершённый ответ модели (`Termination=Completed`): после
чтения модулей она выбрала `action=finish`, `outcome=partial`, хотя в `reason`
назвала следующий шаг — исправить найденные ошибки. Это валидный terminal v8;
текст намерения сам по себе не вызывает следующий tool. Owner: Core AgentKernel /
ModelProtocol. Первый admitted partial после tool calls теперь получает одну
ограниченную перепроверку в том же run, если остались model/tool бюджеты; модель
должна выполнить доступный шаг либо явно объяснить препятствие и подтвердить
partial. Повторный partial и исчерпанный бюджет остаются честным terminal.
Scripted host-neutral regression проверяет продолжение, отсутствие accepted
преждевременного final и сохранение повторного partial или ответа на последнем
бюджетном шаге. Реальная Windows/
Office/WebView2 траектория и качество конкретной модели остаются открытыми.

## Пакетный core.patch: границы квалификации — 2026-10-29

Owner: Core Tools / Application Workspace / Office Tools; Web — представление.
Подготовка всех целей, повторная проверка, остановка при первом отказе/unknown и
отдельные подтверждённые результаты проверяются host-neutral. Это не транзакция
между владельцами и не основание автоматически повторять или откатывать пакет.
Ложный HTML-конфликт после записи соседнего файла исправлен: patch фиксирует
существующий head каждого member, включая generation, и проверяет его непосредственно
перед записью вместе с source и текущим workspace. Два HTML-файла, отдельные retained
diff, полный отказ при изменении до confirmation и отказ следующей цели после
изменения/возврата прежнего текста проверены host-neutral. Подтверждённые результаты
при этом сохраняются, остаток не исполняется. Реальная Windows qualification открыта.

Workspace UTF-8 и authored-file patch используют потоковую обработку; authored-file
read-back и retained decoded view также не требуют полного тела в памяти.
Markdown/HTML aggregates и остальные authored-file mutations всё ещё материализуют
source. Подготовка/проверка patch требует нескольких проходов и временного диска;
это не квалификация произвольных размеров или всех artifact операций.

Windows x64 / Office x64 / WebView2: проверить реальное изменение регистра других
модулей VBE, full DeleteLines/InsertLines, сбой между ними с journal/read-back и
CodeOnly UserForms. Подтверждённая первая цель должна оставаться видимой после
отказа/unknown второй. На этой машине Office/VSTO validation не запускалась.
Контракт и ограничения: [Text mutations](../text-mutations.md).

## Устаревшее ожидание в Web completion guard — 2026-10-28

`node tests/web/completion-guard.test.js` падает до проверки группировки действий:
fixture ожидает `data-run-interaction` для `model_blocked`/`model_needs_input`,
а текущий renderer создаёт его только для `awaiting_user` с причиной
`awaiting_user`. Это пробел проверки, не evidence ошибки нового оформления.
Owner: Web ChatView tests; обновить fixture под действующий typed v8 outcome и
после этого повторить весь сценарий. Отдельный браузерный
`agent-activity-layout.test.js` проверил новое правило 1/2 действий и final.

## Устаревший fixture mixed recovery — 2026-10-27

Host-neutral `chat sessions: interrupted mixed exchanges preserve completed context`
и `chat sessions: saved run boundary preserves protocol` падают при подготовке
`store.Save(session)`, до вызова recovery: оба fixture вручную
создают accepted tool call без canonical `ExecutionReference`, который теперь
обязателен в `ChatStore.ModelReferences`. Это пробел проверки recovery, не evidence
регрессии общего guard. Owner: Harness fixture / Core session
events; обновить fixtures через нормальный accepted-call commit и повторить тесты
отдельным изменением. Windows evidence к этому выводу не относится.

## Разбор десяти фотографий: чат, протокол и достоверность — 2026-10-26

Owner: Application conversation delivery; совместно Core ModelProtocol/Storage и
Web ChatView. Срез исходников: `bde1ae8b014004edabf5988079e4cbd83e332575`, чистый
worktree до аудита. Это новый incident review после предыдущего V8-среза, а не
продолжение его закрытых этапов. Текущий приоритет — восстановить проверяемые
пользовательские сценарии. [Очередь работ и приёмка](BACKLOG.md#восстановление-рабочих-сценариев-чата--2026-10-26).

**Главный вывод:** общий kernel, compiler и физический ChatView уже существуют,
но lifecycle доставки, подтверждение ввода, восстановление владельца run,
model-facing schemas и представление результата объединены не до конца.
Успех протокольного обмена не означает выполнения пользовательской задачи.
Новая полная перепись kernel/store не обоснована этим аудитом; нужны вертикальные
срезы через существующих владельцев с удалением конкретного старого пути.

Evidence: [пять UI-проб](../audits/evidence/chat-incidents-2026-10-26/ui-report.json),
[две контролируемые HTTP-траектории](../audits/evidence/chat-incidents-2026-10-26/wire-report.json),
[фактически объявленные схемы](../audits/evidence/chat-incidents-2026-10-26/advertised-schemas.json),
[hash проверенных исходников](../audits/evidence/chat-incidents-2026-10-26/source-hashes.json).
UI-пробы используют production JS и синтетический preview bridge в Chrome/macOS.
HTTP-пробы используют имеющуюся CLI-сборку, чей hash записан, и loopback scripted
endpoint; свежая сборка HEAD не выполнялась. Проверенные пути исходников старше
этой сборки, но это не полная проверка её происхождения. Позднейшие изменения
SkillLoadToolHandler не упражнялись. Нет live-model или Windows/Office evidence.
Версия установленной на фото DLL/web и полный HTTP-ответ сервера неизвестны.
Пользователь может передавать с Windows только фото экрана. Логи, request/response,
диагностические выгрузки и файлы не запрашивать; новые сведения показывать на экране
для фотографии, а подробные payload исследовать на собственных воспроизведениях.

### Подтверждённые причины и открытые границы

I26-01 исправлен 2026-10-27: `InputApplied` публикуется после user message и applied
event, оба receipt проходят реальный bridge; terminal response повторяет receipt.
UI принимает только совпавший `DeliveryRecorded=true`, не сам факт transport success.
Проверены задержанный model response, duplicate submit, новые/фоновые drafts и
неподтверждённая доставка; fixtures browser получены из реального Application/bridge.
I26-10 (steer/queue) остаётся открытым. Windows/WebView2 по-прежнему требуют
отдельного экранного evidence.

I26-09 / submit исправлен 2026-10-27: bridge response заканчивается после input
delivery и первого kernel checkpoint, Application worker сохраняет run и leases.
Удержанный HTTP-ответ подтверждает ранний ответ, duplicate без нового запроса,
продолжение после потери bridge и отдельный explicit Stop. Shutdown дожидается
worker, включая отмену ожидания lease до admission. Chromium проверяет реальные
envelopes: model wait больше не держит submit timer; terminal приходит через polling.
Continuation после approval также исправлен 2026-10-27: `resolveProjectChat`
возвращается после сохранённого kernel resume checkpoint; общий Application owner
держит execution/leases. Held HTTP + real file write проверяют duplicate без replay,
bridge recreation, pre/post-admission cancel, Stop, shutdown и terminal API.
Offline denial не вызывает инструмент/модель. Chromium с native envelopes проверяет
исчезновение pending approval, завершённый bridge request и polling с сохранением draft.
Automatic receipt reconnect исправлен 2026-10-27: scoped `getProjectChat` читает
receipt существующего журнала; open/polling снимают pending submit timer без
повторного запроса модели. Protected draft хранит связь с отправленной версией,
ack/clear сохраняются вместе. Native bridge/Harness и Chromium проверяют reload,
новый одинаковый текст, edit/Office isolation, unknown/unapplied и потерянный reply
до/после progress. Открыты Windows DPAPI/WebView2 abrupt-close и pane shutdown.
Таймаут модели не менялся.

Соседнее отображение исправлено 2026-10-27: `workspace-chat-progress.test.js`
падал на `uncleanClaims` до submit-сценариев. При неполном `ModelResults` и
отсутствующем `ModelOutcome` `app-messages.js` подавлял отдельные оценки как уже
показанные в предупреждении, но `app-agent.js` добавлял их туда только при
глобальном partial/unable outcome. Итоговые оценки исчезали. Оба пути теперь
используют одно условие размещения; общий outcome из assessments не выводится.
`workspace-chat-progress.test.js` и `run-view-state.test.js` прошли локально.

I26-02 исправлен 2026-10-27: ProjectChat activation/polling использует неблокирующий
session lease, повторную загрузку exact run/cursor и существующую interruption recovery.
Held lease без IPC не меняет историю; после освобождения lease run становится
`interrupted`, ввод и fork доступны. Pending approval сохраняется, possible write
остаётся unknown без replay. Native Application/bridge regression был красным до
правки; Chromium проверяет реальные bridge envelopes. Plain CLI inspect не мутирует
run. Независимый lifetime submit и подтверждение на Windows этим не закрыты.

I26-04 исправлен после аудита: Workspace `PromptToolCatalog` переведён на существующий
`ForPrompt`; внутренний descriptor и runtime gate не менялись. Расширенный
`response_mode_smoke.py` воспроизвёл отказ `{target}` до правки и прошёл после неё:
стандартная проверка HTTP-каталога, 12 положительных/отрицательных selector cases,
реальные search/read calls, оба response modes и все result roles. Это не закрывает
ошибку `json_schema` пользовательского endpoint. Исходные пробы ниже сохранены как
evidence состояния до исправления.

| ID / приоритет | Наблюдение и механизм | Владелец / точка изменения |
|---|---|---|
| I26-01 / P0 | **Принятый ввод остаётся в composer.** После появления пользовательского сообщения в snapshot поле всё ещё содержит отправленный текст, Send заблокирован. `SubmitInputAsync` пишет durable input и публикует `InputAccepted`; `ReportWorkspaceProgress` пропускает только `ModelProgress`. `composer.accepted` вызывается после ответа `submitProjectChat`, который ждёт весь run. | Application input receipts → typed WebView bridge → `app-project-chats.js`/draft owner. Отдельный receipt о приёме, отдельный terminal result; не очищать более новый черновик. |
| I26-02 / P0 | **Сохранённый running без владельца навсегда блокирует чат.** При `modelProgressUnavailable=true` UI всё равно пишет «Агент работает…» и запрещает отправку. `ProjectChat` вызывает `GetSession/ReadState`, а восстановление abandoned run находится в `PrepareResume`, используемом CLI. `RequireIdleSession` также блокирует fork/edit/delete по сохранённому running. | Existing Workspace run control + session delivery. Недоступный IPC ещё не доказывает остановку: interruption можно фиксировать только после получения lease и перечитывания exact run/cursor. |
| I26-03 / P0 | **«Создан файл» может завершиться без записи.** В обоих response modes контролируемый ответ после единственного `resources_read` с `satisfied` и ссылкой на этот read принят: `Completed`, `Clean`, exit 0, `WriteOk=0`, `acceptance=notrequested`; `script.js` отсутствует. Finish admission проверяет terminal reference и противоречие failed/unknown, но successful read не доказывает создание. | Core finish/effect facts, existing Workspace acceptance и общий UI outcome. Это воспроизведённый разрыв между model claim и задачей, не доказанный обход file journal/read-back. |
| I26-04 / P1 | **Workspace объявляет противоречивые схемы в json_object.** `PromptToolCatalog` вставляет сырой `ArgumentSchemaJson`: закрытый object с пустыми properties и одновременно полными anyOf-ветвями. Стандартный валидатор отвергает `resources_search {target,query}` и `resources_read {target}`, хотя runtime read принимает. Внутренний validator специально рассматривает anyOf как полные альтернативы. Для внешнего представления уже есть `ToolSchemaSupport.ForPrompt`, используемый capability catalog, но этот consumer его обходит. | Workspace prompt composition + Core schema projection. Переключить consumer на существующую нормализацию; удалить raw-schema presentation path. Не ослаблять runtime validation. |
| I26-05 / P1 | **Непринятый текст выглядит как ответ и исчезает.** Production renderer показывает `Created script.js. Формируется…` из transient preview до admission; после rejection этот текст исчезает. Workspace extractor передаёт `message`, не результат выполнения. Во время repair предыдущий draft может оставаться до нового текста. | Protocol progress handoff + общий run renderer. Развести provisional/accepted/action-result визуально и по identity; accepted сообщения должны переживать handoff/reopen, rejected текст — оставаться только диагностикой попытки. |
| I26-06 / P1 | **Токены потеряны в групповой сводке.** `appendAgentRunFooter` всегда выводит число сообщений. Проба с доступными `100 input + 20 output` показывает только `1 сообщений`, хотя `messageUsageText` умеет показать 120 токенов. | Shared `app-agent.js` + typed usage projection. Считать уникальные model attempts, не число сообщений/tool siblings. |
| I26-07 / P1, host-neutral исправлен 2026-10-28 | **Progress и неизменный poll вызывали лишнюю работу UI.** Исходная проба: 30 событий progress с неизменными message/reasoning давали 30 render дерева и пересчётов transcript signature; каждый обычный poll также заменял дерево. Теперь progress обновляет live-узел, а неизменный snapshot сохраняет дерево. | Web project controller / shared renderer. Chromium: 30 progress events → 0 вызовов дерева и transcript renderer; 30 повторных render → 0 перестроений дерева у проекта и плагина. Реальный Windows/WebView2 выигрыш по времени не измерен. |
| I26-08 / P1, стоимость не измерена | **Workspace polling читает больше, чем показывает.** Каждые 1200 ms `getProjectChat` загружает session целиком, вызывает ReadState и лишь затем строит 80-message window. Cache-hit тоже проходит `Project(...).ToObject<ChatSession>()`, rebuild derived projections и hydration. Старые страницы уже переведены на scoped SQLite window; это не устраняет полную загрузку при polling. | PluginApplicationService/Workspace delivery + ChatStore projections. Нужны state/cursor + bounded page/delta через существующую projection; не новый store. |
| I26-09 / P1, условный сценарий | **Таймаут submit не совпадает с жизнью run.** Bridge idle timeout `SubmitProjectChat` — 300 s; model request default — 1800 s. Receipt, compaction и tool events отбрасываются progress bridge. Долгий nonstream/model/tool wait может дать uncertain bridge timeout при ещё занятом lease. Polling другого request ID не продлевает submit. | Typed bridge delivery/run control. Durable admission должен завершать submit; дальнейшее ожидание — наблюдение run. Существующая RequestId-идемпотентность сохраняется. Пятиминутная задержка в этом аудите не проигрывалась. |
| I26-10 / P1 | **Ввод во время run имеет разные возможности.** Office adapter реализует `IRunInputChannel`; WorkspacePorts — только `IModelProtocol/IRunStore`, coordinator вызывается без input channel. Поэтому очередь/уточнение в активном workspace не подключены к существующему kernel port, а Send блокируется. | Application active-run/input delivery + общий composer. Подключить существующий input journal/channel через владельца запуска; нельзя просто разблокировать Send и создать второго concurrent writer. |

Повтор 2026-10-27 на свежей CLI-сборке подтвердил I26-03 в обоих v8 response
modes: после одного `common.resources_read` scripted `finish` с `satisfied` даёт
`Completed/Clean`, exit 0 и `WriteOk=0`, хотя `script.js` отсутствует. Исправление
I26-04 проверено тем же прогоном: объявленные схемы read/search теперь валидны.
Question tool штатно завершает текущий run как `awaiting_user`; необходимость
вопроса проверяется инструкцией модели, не runtime admission. Причину конкретного
пользовательского запуска без фото экранной диагностики определить нельзя.
В следующем изменении v8 пустой `finish.message` отклоняется, обязательный
`outcome` модели проверяется на согласованность с `results`, а CLI больше не
возвращает exit 0 для `partial`/`unable_to_complete`. Это не закрывает I26-03:
`completed` + `satisfied` после успешного read не доказывает запрошенный write без
отдельных критериев задачи. Запрет вопросов внутри finish закреплён в общей
инструкции обоих response modes; анализ пунктуации не считается надёжной проверкой.

Точные code anchors для повторной проверки:

- `src/RNAssistant.Application/Workspace/WorkspaceConversationService.cs`:
  `SubmitInputAsync`, `PrepareResume`, `RequireIdleSession`, `PromptToolCatalog`,
  `ModelProgress`, `FileHandler.ExecuteAsync`.
- `src/RNAssistant.Core/Agent/ConversationRunCoordinator.cs`: optional `input`;
  `AgentRunContracts.cs`: `IRunInputChannel`;
  `src/RNAssistant.Office/Services/ConversationKernelAdapter.cs`: Office input port.
- `src/RNAssistant.Application/PluginApplicationService.cs`: `ProjectChat`,
  `SubmitProjectChatAsync`; `src/RNAssistant.Office/WebView/AssistantWebBridge.Plugins.cs`:
  `ReportWorkspaceProgress`.
- `src/RNAssistant.Core/Persistence/ConversationFinishEvidenceAdmission.cs`:
  `Evaluate`; `src/RNAssistant.Core/Tools/ToolSchemaSupport.cs`: `ForPrompt`,
  `ForStructuredOutput`, `ValidateValue`.
- `web/js/app-project-chats.js`: `statusText`, `updateControls`, `render`, `submit`;
  `web/js/app-workspace-chat.js`: `createRunObserver`, `renderMessages`;
  `web/js/app-agent.js`: `appendAgentRunFooter`;
  `web/js/app-navigation-tree.js`: `render`.
- `src/RNAssistant.Core/Storage/ChatStore.cs`: `ReadProjectedSession`;
  `ChatStore.SessionProjection.cs`: `Project`; `ChatStore.SqliteProjection.cs`:
  `ReadSqliteSession`, `ReadMessageWindowAtPath`.

### Что именно объясняют фотографии

1. **Чтение/patch, фото 1, 2, 6.** В фото 1 запрошен startLine=900 при 702 строках:
   отказ корректен и защищает от выдуманного диапазона. Это не доказательство
   дефекта самого patch. На фото 2 `unsupported property target` получено до
   исполнения search; без полного arguments нельзя различить лишнюю комбинацию
   scope+target, устаревшую схему установленной сборки и I26-04. Проверять полный
   цикл discovery → нужный excerpt → exact anchor → dispatch → read-back, включая
   CRLF/Unicode, repeated anchors, stale source и реальные VBA переменные.
2. **json_schema.** Исторический root-anyOf уже устранён: текущий builder создаёт
   закрытый object `{response: anyOf(...)}`. Проба подтверждает форму текущего
   запроса, но scripted endpoint не реализует provider schema admission. Для локального воспроизведения нужны
   status/body и schema выбранного каталога; на Windows показывать читаемую
   ошибку API и сервер/model для фотографии, не запрашивать перенос payload.
   Не объявлять strict исправленным на пользовательском endpoint и не скрывать
   malformed schema автоматическим fallback. I26-04 относится к json_object.
   Повторная фотография 2026-10-29: проверка роли `developer` прошла, а
   `Agent json_schema` и `Tool result · user` получили одинаковый HTTP 500
   `InternalServerError` примерно за 0,12–0,13 с. Второй запрос использует
   strict-схему ответа без доступных tools, поэтому дефект схемы аргументов
   конкретного tool это не объясняет. HTTP 500 не различает отключённую
   поддержку формата и сбой серверного компилятора на текущей схеме. Экранный
   контроль — повторить проверку с `json_object`; это проверит работу остальных
   контуров, но не квалифицирует `json_schema`.
3. **Ошибки выбора tools.** Есть подтверждённая неоднозначная внешняя схема,
   различающиеся Office/workspace selectors и незаквалифицированное качество
   реальной модели. Старый баг исчезнувших каталогов find уже исправлялся отдельно;
   он не объясняет автоматически каждый новый search failure.
4. **Токены.** В малой HTTP-пробе повторов целых message bodies нет, прочитанный
   source появляется один раз. Это не исключает перекрытия slices/skills/media в
   длинном диалоге. Initial object prompt: 40 724 текстовых символа; strict prompt:
   12 515 плюс отдельная schema. Это символы, не provider tokens и не сравнение цены.
   По умолчанию до 10 format responses на шаг; повторная отправка frozen context
   умножает общий расход, не доказывая дубликат внутри одного запроса. I26-06 скрывает
   полезный индикатор. Проверка actual HTTP == CAS из предыдущего аудита не доказывает
   семантическую оптимальность состава контекста.
5. **Разный внешний вид, фото 1–5, 9–10.** Общий DOM не устраняет отдельные
   `statusText`, pending submit, footer и controls. I26-01/02/05/06 объясняют
   наблюдаемую разницу лучше, чем новый CSS theme или повторное перемещение DOM.
6. **Тормоза.** I26-07 исправлен host-neutral, I26-08 статически подтверждён и
   остаётся открытым. Доля этих путей в задержке пользовательского ПК пока не измерена. Отдельно v8 требует message
   последним: при длинном tool argument модель может генерировать код, пока visible
   message ещё пуст. Нужны стадии local preparation / HTTP wait / generation /
   tool execution; «Формируется…» не различает эти состояния.
7. **Ввод и черновик, фото 1–4.** I26-01/02/09/10; нельзя лечить удалением draft,
   сбросом busy по таймеру или повторной отправкой с новым RequestId.
8. **«Создано», но файла нет, фото 7.** I26-03 и I26-05 — два разных механизма.
   На фото ещё видна повторная попытка, поэтому окончательный accepted finish
   не установлен. FileHandler содержит exact read-back; фактический missing effect
   после подтверждённого write требует локального воспроизведения с call journal и before/after;
   для пользовательского Windows-сценария доступно только экранное evidence.
9. **Исчезновение ответов и fork.** Исчезновение provisional воспроизведено;
   потеря accepted durable сообщения не доказана. Fork может блокироваться I26-02
   или ожиданием submit, но отдельная ошибка fork требует exact message/revision и
   bridge response. Текущий typed fork существует; переписывать его вслепую нельзя.
10. **Переходы между чатами.** Проверки selection serial/revision уже есть. Основные
    подтверждённые проблемы — стоимость snapshot и смешение saved running с живым
    процессом. Нужен переход loading → snapshot → live/terminal/recovery с одним
    ключом выбранной session; delayed ответ старого выбора не меняет новый чат.
11. **Почему прошлые зелёные проверки не закрыли проблему.** Scripted LLM выдаёт
    заранее корректные вызовы; preview вручную конструирует snapshots; unit tests
    проверяют владельцев раздельно. Они не проверяют lost receipt через реальный
    producer/bridge, качество выбора tools реальной моделью или цель «файл создан».
    Предыдущие отчёты прямо оставляли эти границы открытыми. Их нельзя превращать в
    общий статус «система работает» или чинить только ожидания fixtures.

### Повтор evidence без продуктовой сборки

`probe_wire.py` требует существующую CLI DLL и `jsonschema` (тот же dependency,
что у `tests/RNAssistant.ProtocolTests/requirements.txt`); работает только с
временным workspace и loopback HTTP. `probe_ui.cjs` требует имеющийся Playwright
и Chrome. Оба сохраняют результат в переданную отдельную папку и являются
диагностикой известного поведения, не новой зелёной release suite:

```sh
python3 -B docs/audits/evidence/chat-incidents-2026-10-26/probe_wire.py /tmp/rna-incident-wire-repeat
node docs/audits/evidence/chat-incidents-2026-10-26/probe_ui.cjs /tmp/rna-incident-ui-repeat
```

Для этой машины использовались существующие jsonschema/Playwright и
`BROWSER_EXECUTABLE=/Applications/Google Chrome.app/Contents/MacOS/Google Chrome`;
никакой установки зависимостей, product build, полного Harness, реального API
или Office validation не выполнялось. Исходные фотографии в repo не копировались.

## V8 architecture stabilization evidence — 2026-10-26

Core/Application: duplicate skill budget admission and append recovery paths removed;
unknown inspection no longer clears on unrelated reads. CLI catalogue construction
without session fixed. [Audit and remaining gaps](../audits/v8-architecture-drift-2026-10-26.md)
distinguish current tests from historical failures below. D07 physical relocation,
records migration, performance and real Windows/Office remain open. Exception fault
injection is not power-loss/COM qualification. Old progress without completion time
cannot silently satisfy the stricter inspection prerequisite.


Current triage is at the beginning of [PROGRESS](PROGRESS.md).
The dated incident notes distinguish observed symptoms, reproduced host-neutral
causes and remaining Windows/target-model evidence. The R-number table retains
the severity assigned when each risk was opened; a row marked fixed host-neutral,
retired or deferred is not an active P0/P1 implementation defect merely because
that original severity remains in the table. Release qualification is a separate
exact-build gate.

## Office next-request preview diverges from active preparation — 2026-10-26

Fixed for the known host-neutral preparation differences; owner: Office
PromptContextInspectorService / ModelContextPreview. Preview now uses
SkillTaskService.Compile for selected instructions and dependent tools, and the
same ModelRequestPreparation for strict-message projection, budget and estimate.
It also includes the tool-pack restoration notice. Raw preview reflects projected
messages, and selected instructions appear in a dedicated section. A
selected-skill/strict Harness fixture verifies arsenal, schema, instruction,
deduplicated prompt parameters and estimate; six context-inspector checks pass.

Saved-request diagnostics still use final LlmMessageBuilder output. Preview is
an estimate of a future request: no end-to-end paired active-request fixture yet
proves every history/role/authority case or changing host state. Real-model and
Windows/Office/WebView2 parity remain unverified; do not present this as exact
live-request qualification.

## Model result reference boundary — 2026-10-26

Owner: Core ModelProtocol/context projection/admission. Implemented per
[ADR-0018](../decisions/ADR-0018-typed-model-references.md): persisted `E` operation
references, scoped `R` resource/version labels, exact delivered/current-run terminal
gates and common Office/workspace projection within current chat format 8. Raw GUID
fallback is absent. Formats 6/7 remain read-only; intermediate 9/10 and old reference
shapes have no compatibility path and never trigger data deletion. Product version is unchanged. The duplicate
Inspector resource allocator is removed: message and saved-request observations share
one ChatStore registry, and resource rows group by canonical identity. Missing bindings
remain visible without aliases; they never become guessed execution/resource links.

[Live evidence](../audits/tool-profile-comparison.md#typed-short-reference-repeat--2026-10-26)
for the withdrawn revision 1 completes all 8 protocol runs but passes 5/8 task contracts.
It does not qualify uppercase revision 2. Open model-quality risks:
copy-via-create, incorrect resource search, raw-call ID imitation (3 repaired
proposals), resource citations in finish (4 corrected proposals). Short references
are not task acceptance, and no default tool-profile switch is justified. Native
Windows/Office/WebView2 delivery and formal release qualification remain open.

## Workspace directory discovery loses directories — 2026-10-26

Fixed host-neutral; owner: Core resource schema / Application WorkspaceResourceHandler.
The [paired profile pilot](../audits/tool-profile-comparison.md) reproduced empty
`resources_find(type=file)` results at a root containing visible directories.
The schema's recursive=false default is injected by ToolRuntime before dispatch;
WorkspaceResourceHandler treats presence of recursive as an explicit file-only
selector and bypasses ordinary directory browsing. This contradicts Resource Fabric's
default browsing contract, affects broad and compact profiles, and hides the route
into nested source files. Provider-only tests bypass default normalization and miss it.
The workspace find schema now removes that injected default; omitted/null selectors
browse directories, while explicit false/true/globs retain file-only semantics.
A new test through actual schema normalization and ToolRuntime fails before and
passes after the change, including hidden-path exclusions. Search depth remains
model-controlled; descriptions now limit absence to selected directory/depth/filters.
All six text-search checks and the workspace discovery/admission/restart test pass.
The cloud pilot is repeated separately after the change; baseline evidence is retained.
No data loss observed; no Office/COM execution path or production profile changed.

<a id="cli-core-net8-draft-store-build-blocker--2026-10-26"></a>

## CLI Core.Net8 draft-store build blocker — 2026-10-26

Fixed host-neutral; owner: Core project composition / local draft persistence.
`dotnet build src/RNAssistant.Cli/RNAssistant.Cli.csproj --no-restore` previously failed with
CS0103 at ProtectedChatDraftStore.cs:23: Core.Net8 includes this Windows DPAPI-default
type but explicitly excludes ProtectedSecretStore. The draft type was introduced
by `ae52ab50`; neither file nor its Net8 inclusion changed in the discovery cutover.
No Application/Runtime/CLI consumer of ProtectedChatDraftStore was found. Harness
includes its injected-codec path and cannot establish this separate assembly boundary.

For discovery boundary verification only, a temporary BeforeTargets=CoreCompile
target excluded Storage/ProtectedChatDraftStore.cs from RNAssistant.Core.Net8;
the separate Core/Runtime/CLI build then passed with zero warnings/errors. This is
diagnostic evidence only. The production Core.Net8 project now explicitly excludes
ProtectedChatDraftStore alongside ProtectedSecretStore. SettingsService was also
excluded at that time; later storage consumers reintroduced CS0246, fixed on
2026-11-16 through the shared `ISecretStore` port (Office DPAPI, Net8 environment).
The ordinary CLI build then passed with zero warnings/errors, without custom targets or
output overrides; CLI --help exits successfully. Framework inclusion, draft data,
DPAPI behavior and the injected-codec Harness path are unchanged. No plaintext
fallback or new persistence implementation was added. Windows qualification remains
separate; the Net8 build gap is closed.

## Direct admission overflow fixtures — 2026-10-26

Closed host-neutral; owner: Office model-context / Harness. Both former failures
also reproduced with baseline `524b3f2f` consumers. Measurements now confirm obsolete
fixture expectations after strict schema deduplication, not a new admission defect.
The original 600-value extension and 350-value carryover remain as positive cases.
Negative cases use valid 800-value non-ASCII schemas within the 24,000-character
descriptor limit; options plus reserves alone already exceed the input budget.

| Fixture | Projected messages | Options | Repair | Continuation | Admitted total / input limit |
| --- | ---: | ---: | ---: | ---: | ---: |
| Original extension, both tools admitted | 3267 | 8706 | 1707 | 1539 | 15219 / 18464 |
| Original carryover retained | 2941 | 3340 | 1707 | 1024 | 9012 / 10464 |
| Oversized carryover dropped, explicit notice retained | 2972 | 1098 | 1707 | 1024 | 6801 / 10464 |

These are local estimator values for the actual strict wire projection, not provider
usage. Oversized extension options/reserves alone use 24053 versus 18464; oversized
carryover uses 13684 versus 10464. Admission rejects the entire extension durably.
Its complete schema-read evidence also exceeds the small context, so request
construction refuses instead of truncating evidence. Explicitly enlarging the test
context permits inspection of the refusal (33903 / 127938) without admitting the
rejected tools; reopening likewise does not resurrect them. Carryover is seeded with
complete read evidence under a larger prior result budget, then tested at 12K.

All 11 `tool pack:` checks pass, including the two new positive cases. Tests use the
same strict projection sequence as ModelProtocolClient, including repair and
continuation reserves. Production budgeting, policies and schema limits are unchanged.
This closes these fixture gaps, not provider-token calibration or Office qualification.

## VBA skill strict-schema context budget — 2026-10-26

Fixed host-neutral: the previous 32K failure was an admission bug, not proof of an
oversized VBA skill. Owner: Office ConversationModelSession. Final admission and
candidate admission used the direct tool pack, while compilation/dispatch used the
snapshot arsenal including selected-skill tools. Strict schema projection refused
the mismatched surface, retaining inline schemas and counting separate schema costs.
Admission now uses the same snapshot tool selection as request dispatch. Positive
32K and genuinely oversized refusal fixtures pass; no skill/guard/reserve truncation.
[Corrected measurements](../audits/skills-tools-model-comparison.md#snapshot-budget-correction--2026-10-26).
The local real-model follow-up performs one verified source write without compaction,
but full task acceptance fails at the iteration limit due to repeated non-ID finish
evidence. That model/protocol adherence gap remains open; the guard is unchanged.
The [paired workspace pilot](../audits/tool-profile-comparison.md) reproduces it in
both local edit profiles. Local copy additionally chooses attachment discovery in
broad, or files.create instead of requested files.copy in compact. These observed
model/tool-guidance gaps block a justified default-profile reduction; they are not
unknown effects or evidence that either profile is generally safer. Local pairs
were not repeated after the directory fix. Owners: model protocol/tool guidance evaluation.
Windows/Office and broad task/model qualification remain separate open evidence.

## Text exploration performance and qualification — 2026-10-25

Open qualification/performance gap; owners: Core search / Application workspace / Office Gateway.
The common search matcher and workspace/VBA/HTML routing are checked host-neutral. A 505-source
in-memory fixture needs 2005 opens across six continuation calls because prior sources are
revalidated; this is not a disk or Office latency measurement. Workspace capture is bounded per
source, while live Office source capture may materialize whole modules. Large real project/VBE
latency, exact native session/reset behavior, Windows/WebView2 delivery and real-model A/B remain
unqualified. Continue with narrower scopes when work bounds are reached; no automatic index,
semantic-reference completeness, rehydrated continuation after restart or performance target
is claimed. Plan/evaluation protocol: [Tools](../proposals/tools-architecture-plan.md).

## Inspector terminal action status — 2026-10-25

Fixed host-neutral, 2026-10-25; original severity P2. Owner: Web chat Inspector
presentation. `renderActivity` applied terminal run handling to the step summary
but left the expanded action's original status. Chromium reproduced `Отменено`
on the step and `Выполняю` inside it for cancelled, failed and completed runs.
Both now use the same presentation state. The focused Inspector suite covers
terminal running/waiting actions, unchanged live statuses and unknown-effect
evidence; saved activity is not mutated. This was a presentation defect, not
evidence of tool execution after cancellation. Windows/WebView2 remains unqualified.

## Workspace file resource schema branches — 2026-10-24

Fixed host-neutral 2026-10-25; owner: Application `WorkspacePorts.ResourceVariant`.
The old file-read branch returned before procedure/tree/PDF alternatives. The
file schema now has disjoint whole, line, character, procedure, tree and PDF page
alternatives. Focused VBA, JSON-tree and workspace PDF Harness checks pass; the
VBA fixture also admits procedure, tree and PDF windows through the v8 strict
response schema. Windows/Office/WebView2 remains unqualified.

## CLI resource-selector smoke — 2026-10-25

Resolved 2026-12-10. `tests/cli/resource_selectors_smoke.py` now exercises
the v8 schema, rejected selectors, frozen repair and exact read receipts through
the production CLI against a scripted local endpoint.

## Conversation v8 / shared-chat incident audit — 2026-10-23

**Follow-up 2026-10-24:** the baseline findings below are historical. The current
working change fixes strict root/wire admission, configurable/proactive reflection
budget, accepted Office handoff/reasoning, typed output truncation recovery,
workspace accepted metadata and stable rendering, local-run preview and explicit
read-only/unsupported history. Shared typed terminal run notices and the composer
anchor were fixed independently in the shared-shell commits. The subsequent
shared-chat cutover removed `PluginChatMessageDto` and added common browser message
views and 80-record history pages for project/plugin. A read-only request on the
existing run IPC now exposes bounded live preview across local processes; a CLI
streaming/inspect smoke covers that path. Remaining: actual reported endpoint/model
evidence and Windows/Office/WebView2 qualification. Full Office/workspace delivery
and action parity is not claimed by these targeted repairs.
Local project/plugin runs forward model preview through the shared bridge;
cross-process runs expose it through the same read-only state polling.
Per-message workspace run outcomes and pre-response terminal diagnostics now
survive history paging and later runs; the earlier current-snapshot-only failure
presentation is no longer the working baseline.


Baseline: `7a627c44`; user reports Office reflection-limit stops, format failures,
immediate json_schema errors and disappearing messages, with similar workspace
symptoms. Owners and evidence below distinguish v8 regressions from older delivery
gaps. The user's endpoint/model and failing wire trace were not available; these
reproductions do not establish the frequency or exact cause of every reported error.

- **P1 — strict provider schema (v8 / Core ModelProtocol).**
  `ConversationResponseSchemaBuilder.Build` now returns root `anyOf` without an
  object root; `LlmClient.BuildRequestBody` sends it unchanged with `strict=true`.
  The v7 root was an object. This violates the documented
  [OpenAI Structured Outputs root restriction](https://developers.openai.com/api/docs/guides/structured-outputs#root-objects-must-not-be-anyof-and-must-be-an-object).
  Phase-1 root-union probes qualified only local Ollama, not this provider dialect.
  Configured json_object fallback can hide the incompatibility; it cannot prove
  strict-schema support. Next: explicit provider-compatible schema/wire design,
  preserving local three-action validation, and actual supported-endpoint evidence.
  Adding only `type=object` while retaining root `anyOf` does not resolve this gate.
- **P1 — accepted reflection disappears from live Office presentation (v8 / Office
  adapter + Web chat).** `ConversationKernelAdapter.Store.Report` emits reflection
  with phase `thinking` and no step activity. `normalizeProgressActivity` replaces
  its text with generic thinking and has no StepId. The next request resets live
  content/reasoning; `app-core.js` also labels it a retry because reflection did
  not retire the preceding attempt. Accepted provider reasoning is saved on the
  hidden protocol message, but `ChatMessageViewDto.From` strips it and the visible
  reflection step has no reasoning. Reproduced through ConversationRunService,
  bridge projection and the JS event handler. Persisted decisions remain present;
  this is a presentation loss, not proof of deleted durable history. Next: hand
  off accepted reflection to an identified visible step before retiring its draft;
  keep rejected drafts distinct and retain accepted display metadata on replay.
- **P1 — terminal failure is silent in project/plugin chat (Application projection).**
  `SubmitProjectChatAsync` returns a snapshot after a failed kernel run;
  `WorkspaceSessionSnapshot`/`ReadState` omit the summary reason and diagnostic.
  `statusText`/`renderChat` do not present `failed`. A browser probe with the actual
  failed snapshot shape shows an empty notice. Next: typed terminal reason/message
  projection shared by both consumers, including reopen, ProtocolExhausted,
  reflection_limit and provider failure. No success may be inferred from a
  successfully delivered bridge reply.
- **P2 — output truncation becomes generic format repair (Core LLM transport).**
  `LlmCompletionResult` has no finish reason; nonstream parsing discards it and
  streaming retains only a terminal boolean. Identical partial content with
  `finish_reason=length` versus `stop` produces identical completion objects.
  ModelProtocol then retries invalid JSON with the same configured output limit;
  its repair instruction contains no truncation-specific cause. This predates v8
  and can contribute to repeated format failures, but the user's wire evidence
  is needed to attribute their failures. Next: preserve typed termination cause
  and provide bounded, cause-specific recovery/diagnostics without replaying tools.
- **P2 — common chat still has separate delivery/presentation (Application/Web).**
  Workspace `GetResponseAsync(..., null, ...)` has no progress sink; its accepted
  messages do not retain completion reasoning. `PluginChatMessageDto` lacks stable
  message/run/step IDs, reasoning and tool outcome detail. `ProjectChat` returns
  only the last 100 assistant/user records without a history paging contract;
  the workspace renderer rebuilds the transcript on a changed snapshot. One
  physical composer/transcript container does not provide Office event/history
  parity. Next: move these existing consumers onto one typed chat projection and
  delivery owner, preserving exact source/session identity and paging.
- **P2 — historical workspace rendering after v8 (Application presentation).**
  `PresentWorkspaceMessage` parses only v8, then returns raw content for older
  assistant envelopes. A format-7 accepted answer is displayed as JSON. Workspace
  snapshot also lacks an execution/read-only compatibility flag. Next: an explicit
  supported-history/read-only presentation or unsupported-format notice, without
  migrating streams, executing v7 or adding a hidden protocol fallback.
- **P1 — returning Project → Office throws (shared ChatView; separate pending fix).**
  At audited HEAD, mount inserts the composer before `modelContextDialog`, which
  is no longer a child of `chatDropZone`. Chrome reproduces `NotFoundError`.
  Independently present uncommitted changes replace this with a composer anchor;
  the same probe succeeds on that working copy. Keep its ownership/commit separate.

**Reflection recovery itself is present.** The real Office adapter probe accepts
two reflections, rejects the third and sends corrective feedback on request four.
Another reflection ends with runtime `reflection_limit`; finish succeeds. An
invalid-format fourth reply is repaired on request five with the reflection
feedback still present. Default format allowance is 10 responses including the
first; it is separate from the one semantic chance after reflection feedback.
The base prompt says only “bounded”, not the remaining allowance, and feedback
is reactive after the third response. Review proactive budget guidance and the
bounded recovery policy; do not merely increase all limits or fabricate calls.

Verification used a temporary probe against the existing host-neutral Harness
assembly (three Office sequences, bridge/history and termination projections),
the real JS progress handler, and Chrome preview against HEAD and the working
copy. No product rebuild, full suite, real-provider call or Windows/Office test
was run. `stream-render-cost.test.js` as a whole currently fails because its first
VM fixture lacks `document`; its independent progress-handler portion passes and
reproduces the reflection handoff defect. Previous codec/scripted green checks did
not cover provider schema admission or accepted reflection through live UI/reopen.

## Native Host panel unavailable on startup — 2026-10-23

Owner: WebView bridge/init and controller chat-state read. A Windows Native Host
photo shows the static UI with chats disabled on a package whose auxiliary
`RNAssistant.JsWorker.exe` reports commit `da3549ce`; that executable does not run
the panel handshake. Source inspection shows that a missing bridge, init timeout,
host init failure or Web UI projection exception all produced the same misleading
unavailable state. The current UI now shows the actual init error and offers an
explicit retry when a bridge exists. Focused `bridge-bootstrap` passes host-neutral.
The follow-up diagnostic photo shows two prompt-library contract errors followed
by a bridge response timeout. `renderSettings` could emit those contract errors
while prompt metadata was still absent before init or after transport failure;
this secondary noise is now suppressed. Init reads chat headers, reconciles
unfinished runs and loads the active chat before replying, so slow chat recovery
is possible, but the photo does not identify the timed-out operation or stage.
The triggering Windows cause remains open until the exact pane build and runtime
log or a target-host reproduction are available; no chat data is reset for triage.

## Conversation v8 readiness review — 2026-10-23

Code review at candidate `02872af0` found two gaps against the original
v8.1 specification. Both were fixed host-neutral through `1ee68c62` and have
focused checks. Windows/UI delivery and full Harness qualification remain open.

- **Workspace presentation (spec §G phase 4 / §H.7; fixed host-neutral).**
  At `02872af0`, `PluginApplicationService.PresentWorkspaceMessage` returned only
  message text and tool names; `PluginChatMessageDto` carried no finish claims.
  Project/plugin chat omitted assessment and terminal evidence, including an
  honest partial/unverified finish. An accepted reflection with `message=""`
  became empty text with no actions, and `app-workspace-chat.js` appended an
  article/footer. Owner: Workspace typed presentation and shared web chat
  renderer. Typed claim presentation and a separate reflection step now retain
  this information without rewriting history. Projection and Node rendering
  checks cover partial/empty-message cases; target WebView2 still needs evidence.
- **Direct-finish admission (spec §C.3; fixed host-neutral).**
  At `02872af0`, `ConversationFinishEvidenceAdmission.Evaluate` rejected every nonempty results
  array when accepted-call count is zero, including an evidence-free claim.
  The specification permits `results=[]` here; it does not require it. The smoke
  case named `old-run claim rejected` enshrined that extra restriction
  even though its claim has no reference to an old run. Owner: Core finish
  admission. The gate now accepts an evidence-free
  direct claim and still rejects a foreign citation; the Core smoke covers both.

Reflection decision/provenance now has a focused compaction/reload check, and
the workspace renderer has a separate UI check. A combined process/browser
scenario remains open. The full
[phase readiness review](conversation-v8/PHASE4.md#specification-reconciliation--2026-10-23)
also retains the representative real-model and Windows qualification gates;
the [local CLI comparisons](conversation-v8/PHASE5_PILOT.md) are exploratory.

## Harness bridge cancellation flake — 2026-10-23

Two complete host-neutral v8 Harness runs (975/29 and 986/18 passed/failed)
reported `bridge: agent run keeps controls responsive` failing to return a
terminal response after cancellation. The same check passed immediately in
isolation.
Owner: Office bridge/run cancellation. Reproduce under suite load and inspect
the addressed run's terminal event and bridge reply before treating cancellation
as qualified. This is not Windows/Office/WebView2 evidence.

## Shared context archive read limit — 2026-10-23

The v8 Harness migration exposed a host-neutral gap in explicit shared-context
reads. A published archive with an 80000-character source transcript yielded a
JSON body larger than one `common.resources_read` window (at most 32000
characters). The model-facing read contained truncated JSON, so
`ModelContextCompiler` marked claims unavailable and exposed no raw source text.
The bounded fixture with a 12000-character source passes after externalized
payload hydration and authority filtering. Owner: resource read gateway and
model context compiler. A complete internal archive read with bounded claim
projection remains needed for larger valid archives; this gap is open and is
not Windows/Office qualification evidence.

## Source-size audit — 2026-10-22

Fixed source limits were removed across live text captures, HTML and file import,
text indexing, editor libraries and shared transport. A discovered `int.MaxValue + 1`
lookahead overflow in artifact search was corrected with saturated lookahead; generic
first windows preserve UTF-16 boundaries and partial evidence. Transport no longer
allocates a full declared upload at open. Runtime typed consumers, COM properties
and download producers can still materialize a complete source: available memory,
array/string/offset representability and real host behavior remain practical limits.
This is not constant-memory qualification for Office or arbitrary binary editing.
Large-tail and recovery checks also exposed nested 20-MiB CAS visitor, 8-MiB
retained snapshot and 16-MiB accepted/pending action hydration caps. These were
removed at their owners; exact integrity and single-source hydration remain required.

Remaining operation/preview/format limits are classified in the canonical
[source-size policy](../resource-fabric.md#source-sizes-and-context-budgets--2026-10-22).
The optional history/cache budgets are deliberately decoupled from source admission.
CodeOnly UserForm deletion rechecks Designer state at dispatch; actual VBE/COM
creation/deletion/restoration, cancellation and large-source WebView2 responsiveness
still require Windows evidence. The deployed .NET Framework JS worker also needs
target-host execution evidence after removal of its duplicate source/request cap;
its execution and result budgets remain unchanged. No Office/VSTO validation ran
on this machine.

Baseline comparison at `43f71591` reproduces the prompt fixtures' unrelated global
settings-callback count assertions and the old Outlook binding `path` argument and model-facing `records` view.
Those fixtures now assert retained source/failure evidence and the current semantic
binding contract. Stale browser asset-version assertions were aligned with the
existing entrypoint; no product behavior was changed to satisfy them.
The separate `resource cutover: schema mapping derived publication` failure was
resolved on 2026-10-23. The fixture first created a document-owned snapshot without
publishing it through `DocumentArtifactStore`; chat replay correctly omitted that
metadata. After modelling the intended historical chat-owned snapshot, the test
exposed a real fork/recovery bug: rebinding promoted the copy to document ownership,
so its new body disappeared on chat replay, and explicit restoration was blocked
by the degraded active pointer. The HTML owner now preserves snapshot ownership
and re-evaluates recovery after selecting a valid historical body. The focused
fixture and adjacent host-neutral HTML/fork checks pass; Windows/Office behavior
is not qualified by these results.

## Resource Context review — 2026-10-22

Scope: the [Resource Context plan](resource-context/PLAN.md), its implemented
provenance/context work and later shared large-source reads/writes through
`dae0dda8`; current consumer integration was checked alongside those changes.
Owners: existing model projection/compiler, resource gateway/authority, workspace
file and project upload services. The review reproduced and repaired:

- **Final read projection:** `sourceCoverage`, `sourceEndChar` and
  `sourceTotalLines` were removed before model delivery. The final shared projector
  now preserves typed continuation coordinates and still hides runtime identities.
- **VBA currentness:** separately retained module line windows stayed current
  after a module write or observed external drift. Both paths invalidate windows
  belonging to that component; historical bytes and unrelated modules are retained.
- **Managed text restore:** restart inspection of a restored source beyond
  256 MiB inherited the binary budget from its raw payload MIME type. Text restore
  now uses its streamed reconciliation path without that unrelated ceiling.
- **Unicode first windows:** implicit Word/PowerPoint character windows could
  split a UTF-16 pair and fail. The implicit read can shorten its end by one;
  explicit invalid selectors still refuse. The notes fixture reproduces the boundary.
- **VBA whole-read eligibility:** more than 500 lines always produced partial
  evidence, even for a small module. Bounded size probes now allow a fresh whole
  capture when it fits; independently captured windows do not become whole evidence.
- **Project upload integration:** the consumer still marked text above 1 MiB
  unreadable. A bounded model-text probe now validates the entire UTF-8 stream;
  large valid text is admitted and invalid trailing bytes remain rejected as text.

The audit keeps full in-memory VBA validation and whole-module replacement: they
protect the existing mutation path and do not add source bytes to model context.
The existing compiler/CAS/authority, exact revision guards, prepared-before-effect
journal, read-back and non-replay of unknown effects remain the selected design.
No second store/compiler, generic Office abstraction or broad rewrite is justified
by these findings. Common semantics do not imply identical provider capabilities:
bounded selectors, typed Office mutations and UI transfer budgets remain explicit;
arbitrary binary editing is outside the agreed scope. The follow-up source-size audit adds exact character windows for an over-budget VBA
line. Non-text project file views remain
in [BACKLOG](BACKLOG.md#чтение-нетекстовых-файлов-проектным-чатом--2026-10-21).

Focused host-neutral fixtures cover each repair, with existing streamed writes,
history/compaction, compiler admission and saved-request manifest checks. A
pre-existing narration fixture counted format-repair retries as extra compactions;
its retry setting is now explicit without changing production policy. This is not
a full-suite or real Office qualification. Previously recorded unrelated fixture
failures remain open; Windows/VBE/Word/PowerPoint/WebView2 evidence is still required.

## Resource Context provenance gaps — 2026-10-22

Open; owner: model-context/LLM diagnostics. The
[Wave 0 audit](../audits/resource-context-current-state.md#4-находки-и-воспроизведение)
records source evidence separately from pending runtime reproduction:

- **RC-01, fixed host-neutral:** strict-schema projection removes duplicated
  parameter schemas while retaining the message ID. The transport now marks
  changed text `Unknown` per request attempt; exact saved bytes remain authoritative.
  Focused schema/object/repair/fallback and pre-dispatch trace checks pass.
  Windows/WebView2 display of this build remains unqualified.
- **RC-02, attachment-selection slice fixed host-neutral:** the existing request trace records selected
  text/image/audio parts and explicit attachment/budget omissions after transport
  materialization, with final request positions and selected-byte digests. PDF
  page/count claims require renderer evidence; unavailable counts stay unknown.
  The parent message remains `Unknown` after attachment augmentation. Focused
  payload/trace and web inspector checks pass. Typed operation/evidence/observed-
  coverage links now survive the compiler receipt and saved request; positive
  body-delivery claims require verified synthetic hydration. Known compiler
  decisions now give typed exclusion reasons (explicit, evidence currency,
  deduplication, budget and archive-body limits); unattributed transformations
  remain `Unknown`. Zero archive-body budget skips CAS hydration. Optional archive-
  operation budget/selection skips and calls represented by retained receipts now
  have separate typed reasons. A mixed-request golden check compares saved UTF-8
  bytes and the persisted manifest for text/image/PDF/audio selection and a shared-
  limit omission. Other compiler transformations and Windows/WebView2 display
  remain unqualified.
- **RC-03, fixed host-neutral:** two identical complete reads plus a tight request
  budget reproduced a receipt pointing to an evicted body. Folded receipts now
  resolve after budget admission: no stale `retained_result` pointer, explicit
  `bodyIncluded=false`, unchanged durable reads and no delivered write evidence.
  The focused resource compiler/budget check passes. Windows evidence remains open.

The Wave 0 audit did not reproduce a live data-loss/write-effect failure.
No new authority/store/adapter is introduced; Windows qualification remains open.

## Plugin source-chat accepted history — 2026-10-21

The user's Windows screenshot showed `Native history needs one matching runtime ID`
while a Data Templates source chat tried to fix styles. Host-neutral reproduction
confirmed one matching defect: `WorkspaceConversationService` saved accepted
calls with a runtime ID only inside `ToolCalls`, omitting per-call `ToolCallId`,
`ToolName` and the exact
model-attempt origin. New calls now retain all three, including batch index; a
controlled two-call run, restart and next turn pass. Existing records lack the
successful attempt ID and cannot be repaired by inference. They remain visible;
the next turn fails explicitly with guidance to create a new chat. Windows/WebView2
delivery of this exact build remains open.

## Live prompt qualification — 2026-10-20

**Open — model-facing behavior and live eval coverage.** Owners: prompt/skill and
capability catalog owners, model protocol diagnostics, and the existing eval
fixtures. The [paired live comparison](PROGRESS.md#live-prompt-comparison--2026-10-20)
uses one cloud endpoint/profile with unchanged task bounds and acceptance.

- Minimal VBA admission is [fixed and checked live](PROGRESS.md#minimal-vba-admission-and-live-check--2026-10-20)
  at `json_object` / 32K / 4096 output: controlled sequence and two live runs pass.
  Its previous twenty-tool core left only 120 estimated message tokens at the end.
  The [six-tool Excel bootstrap](PROGRESS.md#minimal-excel-bootstrap--2026-10-20)
  lowers actual first-request input from 14,110 to 9201. Its first two combined
  runs complete 3/4 edits. The later [recovery-guidance run](PROGRESS.md#live-recovery-through-compaction-and-skill-removal--2026-10-21)
  passes 4/4 after explicit removal of the completed HTML skill and loading VBA.
  This is one successful trajectory, not a reliability rate. Simultaneous HTML/VBA
  selection can still exceed 32K; active skills and correctness checks must not
  be silently dropped. The [production-text report fixture](PROGRESS.md#excel-report-discovery-with-production-skill-text--2026-10-21)
  now passes all six workbook checks live through direct discovery and, separately,
  explicit report-skill loading. The fake stub is removed. Each case is one
  trajectory; unprompted report-skill/task-list selection and real Excel behavior
  remain unqualified.
- Excel report token overhead: the original direct/skill cases require three
  protocol repairs each after attempted write batches, rejected before execution.
  [Compact admitted-schema receipts](PROGRESS.md#compact-admitted-schema-receipts--2026-10-21)
  remove duplicate model-history descriptors only against the exact current
  callable surface. Five results shrink from 14,077 to 1561 characters; full
  durable evidence remains. The same direct-loading task passes 6/6 again with
  136,712 actual input tokens versus 174,451, but also takes 12 requests instead
  of 13 and two repairs instead of three. This pair establishes neither a general
  saving rate nor reliable format/batch compliance. Owner: capability/model-context
  projection. [Compact format schema](PROGRESS.md#compact-excel-formatting-schema--2026-10-21)
  removes repeated field definitions while preserving arguments and strict output.
  The same task passes 6/6, but cumulative input rises to 153,363 across 14 requests
  with four repairs. Reduced schema size does not yet establish overall savings
  or reliable batching. [Capability source-read semantics](PROGRESS.md#capability-source-reads-do-not-claim-selection--2026-10-21)
  now omit the ambiguous model-facing `loaded` field with local admission/replay
  checks; live model-choice improvement remains unmeasured. `write_range` now
  requires an explicit destination, with literal worksheet names and quoted
  references. Other mutation destinations and live model choice remain open.
- Repair guidance conflict is fixed in `ModelProtocolClient.CreateFormatRepairMessage`:
  generic repair no longer overrides the parser's skill-only route with direct
  schema discovery. Focused checks cover both routes and no execution before
  admission. This does not prove that the model always follows recovery guidance.
- Compaction response failure, owner `ContextCompactionRuntime`: two combined
  runs reach the helper after three verified HTML edits and fail on fenced JSON.
  [Bounded response repair](PROGRESS.md#bounded-compaction-response-recovery--2026-10-20)
  now follows the [shared attempt setting](PROGRESS.md#shared-compaction-attempt-setting--2026-10-21),
  including the first attempt, with unchanged frozen sources, strict provenance
  checks and separately budgeted requests. In the captured two-attempt live
  run that reaches repair, JSON fences disappear, but the response promotes an
  assistant choice to a user decision and cites successful mutation receipts as current observations;
  validation rejects the whole response and publishes no checkpoint. The helper
  inputs are 4871 and 4928 actual tokens, so this failure is not an overflow.
  A second run fails before compaction on an unloaded tool. The later correction
  makes the prompt use `observationEligible` and reports the offending source/kinds.
  Both subsequent live runs publish a valid checkpoint; the final candidate also
  reaches full source acceptance after explicit skill removal. Rejected-batch
  feedback now states that no calls or skill loads executed, and admission recovery
  names `action=remove` without dropping skills automatically. Repeated reliability
  and live interruption/resume remain open. No JSON stripping, larger context or
  fabricated summary.
- Initial empty model responses consume 4096 output tokens in all three new runs;
  ordinary repair recovers each initial step. One run later exhausts its two
  protocol attempts on mixed skill loads and an unloaded tool. The endpoint reports
  no reasoning content; that alone does not explain the empty completions.
- Workspace: both versions produce exact final files, then choose `done` despite
  violating the explicitly required read-after-each-edit order (0/9 sequence stages).
  Current final-file acceptance does not certify arbitrary user-prescribed ordering.
  Review evidence-reuse guidance against explicit verification requests; the trace
  establishes a model behavior failure, not its prompt-level cause.
- Neither workspace run reaches compaction. The live interruption, external-edit
  protection and resume assertions remain unexercised; controlled tests are still
  the available evidence. Make that boundary reachable in a representative live
  scenario without synthesizing model replies/checkpoints or weakening acceptance.

Actual first-request input shrinks and the combined task has one full live pass;
repeatable success remains unqualified. The successful run costs 19 requests and
282,998 actual input tokens, including recovery; workspace cumulative input also
grows in the earlier comparison. No general token, quality or latency gain is established.
Local 12B/9B profiles failed the memory preflight; cloud results
do not qualify those models or real Office/COM/WebView2 delivery.

## R61 inventory drift — 2026-10-21

Contained host-neutral / Tool Library contract-inventory owner. At `f6c3f5f0`,
the focused comparison had 74 expected and 80 actual rows: six later tool IDs
and five changed Common descriptors. Each ID, binding, mode, property path and
descriptor change was reviewed against its source; `common.resources_read`
added a semantic `partNumber`, and the other four Common differences were guidance
wording. The [inventory](R61_TOOL_PROPERTY_INVENTORY.tsv) now has 80 exact rows;
`tools: R61 built-in contract inventory` passes 1/1 after the destination wording
clarifications. This closes the baseline drift, not the separate live-model and
Office qualification gates. The earlier failing comparison remains in
`/tmp/rna-r61-current-review.log` for local diagnosis.

## Excel discovery and name-validation follow-ups — 2026-10-21

- Fixed host-neutral / Excel resource owner: range enumeration now requests the
  existing `workbook` metadata snapshot containing `UsedRange`. Missing metadata
  fails explicitly; populated ranges reach semantic discovery without cell reads.
  Shared paging retains truncation and invalidates changed coverage. Four focused
  checks include actual fake enumeration in the worksheet-name regression, with
  its injected snapshot removed. Real Excel delivery remains unqualified.
- Contained host-neutral / Excel resource owner: very large ranges now expose a
  compact structure overview and bounded sample targets without capturing cells.
  Raw reads still refuse oversize capture, including `table/records` with a small
  row limit. Five focused checks cover full-sheet metadata and selected slice reads.
  The COM metadata branch, latency on large workbooks and actual model choices
  remain unqualified.
- Contained host-neutral / Excel read owner: `excel.summarize_columns` scans up to
  2000000 explicitly selected cells in 1024-cell chunks and returns only coverage
  and typed counts/numeric aggregates. A failed chunk or changed coordinates fails;
  cancellation stops the scan. A concurrent value edit with unchanged coordinates
  is not detectable, so results are marked `sequential-observation`, not an atomic
  workbook snapshot. Windows/Excel COM latency and live model/tool token effects
  remain open. Exact row selectors, filtering and grouping remain in the
  [bounded analysis backlog](BACKLOG.md#large-excel-analysis-without-full-model-context--2026-10-21).
- Open / Excel sheet-domain owner: `ExcelWorksheetNameRules.IsValid` does not reject
  the reserved `History` name listed in [Microsoft's rules](https://support.microsoft.com/en-gb/excel/rename-a-worksheet).
  Align add/rename validation separately; the current write-target work does not
  change sheet creation or qualify host-specific naming behavior.

## Unified stabilization verification gap — 2026-10-20

**Harness / request inspector fixture, closed 2026-10-20.** The unchanged
`model context: request schema duplication size` check failed before its wire
assertions: it tried direct admission of skill-only `common.html_workspace_write_file`
and reconstructed evidence from a manual projection without the native revision.
The fixture now admits direct optional `common.markdown_save` using the native
accepted descriptor result. Production admission is unchanged. Both `model context:
request schema` checks pass, including exact retained bytes for four skill states
in two transports and schema-rejection fallback. See the
[prompt audit](PROGRESS.md#prompt-and-skill-guidance-audit--2026-10-20) for measurements;
live model quality and Windows/Office qualification remain separate evidence.

## Plugin native qualification and interrupted scratch — 2026-10-19

Owner: application plugin services and WebView transport. Host-neutral checks cover
independent grants, immutable update, prepared publication, no preview inheritance,
vendor context refusal, scoped results and uncertain file/directory effects. The
Chromium test runs the production SDK/Worker with mock native callbacks; it does
not qualify actual Windows Frame API event ordering, picker, origin interception,
permission denial, result download streams, renderer failure, multiple panes,
controller cancellation/drain or Framework pipe ACLs. Complete those checks on
Windows x64 + WebView2 + Office x64 before claiming native qualification. The
source-chat model/provider route also needs that live-host evidence; shared CLI
smoke is not a substitute. The old compiled Tabular pin remains under its listed
removal gate, not a plugin fallback.

Normal result discard and last-owner shutdown remove private scratch files and
clear their current file authority; selected data projects are never removed.
A process crash can leave orphan `plugin-staging` / `plugin-results` files and
preview scratch. Implement cleanup with an explicit process/session lease before
removing such folders: other panels/processes may still own them. Do not replay
writes, delete user-selected projects or describe abandoned results as published.

## Data Templates browser mapping check — 2026-10-18

Closed 2026-10-19. `tests/web/data-templates-export.test.js` expected the former
inline-draft notice and removed `data-mapping-path` attribute. It now waits for
the shared dictionary save and selects the mapping by its source value. Read-back
checks cover rejection without writes, successive immutable versions and their
agreement with the downloaded draft. The later cancellation check now restores
a dictionary-compatible draft and waits for the run after asynchronous project
admission. No application behavior changed. The complete suite passes in local
Chromium with 1160/360-pixel light/dark views, export/download, Worker and result
staging checks. Owner: Data Templates export tests. Windows/Office qualification
remains separate.

## Data Templates integration gates — 2026-10-16

Open feature gates, not newly reproduced baseline failures. Owner: Data Templates
application integration, with existing file/resource/WebView host owners.
The [portable M0/M2 core](../data-templates.md) passes focused JS/browser checks;
matrix records/provisional batches have no native tools or publication authority.

- Architecture boundary: the independent application source project and folder
  export now exist, with shared UI/core and exported-package browser evidence.
  The plugin foundation now replaces root UI mounting and provides scoped
  inspection/extraction/result writes. The compiled app-code hash pin remains only
  for listed legacy consumers with [removal gates](MIGRATION_MAP.md#data-templates-application-adapters--2026-10-16).
  Windows qualification of the new isolated path remains open.
  App updates must not require rebuilding C# when the host protocol is unchanged.
- Shared project commands now serve CLI and a thin Office panel through a
  compatible application source module. Core file checks, fake-controller bridge
  lifetime/worker/unknown-effect checks and browser UI checks pass. Real
  Windows/Office validation, general workspace file views and full M7
  reconnect adoption remain open. Plugin source chats now reuse the shared
  WorkspaceConversationService; their live native model/provider evidence is open. Keep Framework 4.8 compatibility and bind the
  Office source independently of workspace/project identity.
- Normalized fixtures do not prove unsaved live Excel values, a consistent
  disjoint capture or metadata availability. Close with bound provider capture,
  exact dependencies and Windows/Excel evidence; do not synthesize unavailable
  date-system, merge, formula-cache or formatting fields.
- Worker contract labels are not module hash pins or security evidence.
  The shared runtime now captures approved shipped modules against a generated lock
  and compiled package hash, and binds a revocable source resource scope. Chrome
  checks the real C#/Worker path, dedicated CSP and typed acknowledged output channel.
  A separate application-owned WebView2 adapter is implemented, but not built or
  qualified on Windows here. Close the remaining gate with actual request interception,
  navigation/permissions, hidden-controller/response-stream behavior, renderer failure,
  startup cancellation/drain and hard-stop latency. Keep project input/result pins separate.
- Application folder export is implemented; user data-project publication/export
  remains open. Probe JSON cannot act as a
  passing test receipt. Close with existing journal/authority publication,
  stale-input rejection, read-back and complete portable dependency capture.
  M2 batch acknowledgement is consumption, not publication: a later failure must
  leave earlier batches unpublished. The native channel revokes output on cancellation
  during write/validation and requires confirmed source cleanup before success. A durable
  plugin sink now uses existing file/CAS ownership, guarded streaming writes and
  explicit unknown-write reconciliation. Native qualification and crash-orphan cleanup
  remain open; this does not close general dataset publication.
- The loader's enumeration progress and 50-row pages do not prove processing of
  many large files. The shared application's preparation queue now has serialized
  captures, exact project/source pins, budgets, pause/cancel/retry, bounded pages
  and maintenance exclusion, with host-neutral lifecycle checks. The former root preparation UI is removed; the plugin selects files inside
  its explicit data grant and invokes the shared Worker service. Legacy preparation
  commands retain their independent CLI/native coverage. Source declarations persist
  through guarded manifest saves with stable domain IDs and explicit recovery;
  plugin parser dispatch is implemented; native qualification, batch requests and
  common execution events remain open.
  The separate XLSX reader now has streamed selective reads, bounded pull-byte input,
  exact numeric cells, resource budgets and Worker cancellation. The shared native
  reader now pins selection/maintenance until I/O drains and supplies bounded ranges
  over protected temporary seek staging. Host-neutral checks cover encoding variants,
  cancellation and cleanup. The resource handler now transfers actual snapshot ranges
  to the Worker under captured module pins and CSP in the test host; actual WebView2
  qualification and representative staging disk/RAM/throughput measurements remain open. Its 30,000-row
  fixture and writer interoperability do not establish 80 MB behavior or RAM cost.
  Stored formula caches have unknown freshness, and only consumed ZIP parts are
  CRC-checked; neither is a publication receipt. Close the [queue/large-file gate](../data-templates.md#large-files-and-processing-queue--planned)
  with integrated workspace-owned parsing, bounded off-UI readers, hard cancellation,
  unresolved-write handling and measured peak memory/UI/cancel latency on real
  80 MB-class XLSX batches in Windows/Office/WebView2. The sparse 80 MiB fixture
  verifies metadata-only selection, not parsing or a workbook-size guarantee.

No existing global HTML/transfer limit was raised; no imported JS, fake live
source claim, hidden executor fallback or second mutable project store was added.

## Architecture and regression review — 2026-10-15

Reviewed `a05ffe96` with the pre-existing follow-up-input test/doc changes retained.
Scope: commit/concurrency boundaries, skill admission, unknown-effect continuation,
chat UI and previously recorded fixture failures. This is a focused review, not
full-suite, live-model or Windows/Office/VSTO qualification.

**P1 fixed host-neutral / Core scalar metadata commits.**
`CommitScalarMetadata` recovered the current journal tail after a rejected stale
write and assigned that revision/hash to the unchanged stale `ChatSession`.
A disposable two-reader reproduction first commits a new model and artifact,
then rejects the old reader's title change. Before the fix, the old revision
advanced 1 → 2; a subsequent ordinary commit succeeded, restored the old model
and removed the new artifact from the current projection. Historical events/CAS
were retained; this was lost current state, not physical blob deletion.
Concurrency refusal now preserves the caller's cursor and timestamp without
replaying the log. The same subsequent commit is rejected; cold reload preserves
the winning model/artifact and permits a new explicit write. Regression covers
title, model and reasoning setters, exact journal preservation and reload.
No controller/COM behavior or on-disk format changed.

**P1 contained for new selections — 2026-10-20 / Core skill selection and Office/Runtime request admission.**
Original finding: `SkillTaskService.Select` checked only bodies/dependency schemas
against half the input budget, then persisted selection without admitting the
complete next request. A scripted Excel conversation with normal ToolStore/settings dependencies,
32,768 context tokens, default 3,072 output tokens and default prompts accepts
`common.skills_load(common.vba_code_editing)` as `ok`, then fails before the next
model call: estimated messages 23,668 tokens versus 23,422 available. After cold
reload, a new user request to remove the skill fails before any model call, with
one selection still retained. At 65,536 tokens the same two-response script
completes; that control is not a fix or real-model acceptance.
The probe uses the built Harness production owners and a fake Excel adapter;
no VBA mutation or HTTP dispatch occurs. This independently establishes an
admission/liveness defect; it does not establish the cause of every VBA test
failure below. The 2026-10-20 change stages the candidate skill/tool surface and
projected load result through the same request compiler and reserves before
replacing selection. The 32K fake-Excel regression now returns a load refusal,
reaches the next model request, and permits another turn after state serialization;
the 64K control performs one patch. Workspace uses the same staged selection
owner and its own existing request compiler. There is no LLM preflight, silent
eviction or enlarged product budget. Older already-persisted oversized selections
still require explicit reset/profile correction; Windows and live-model evidence
remain open. See the [unified report](PROGRESS.md#unified-stabilization--2026-10-20).

**Existing open risks confirmed by source review:** chat relocation still appends
the binding before physical rename; interruption between them is not covered by
the six refusal tests. The former global inspection floor was replaced on
2026-10-26 with target-correlated complete fresh evidence; unknown health and
replay guards remain protected. Missing target/time remains unresolved. See the
[V8 audit](../audits/v8-architecture-drift-2026-10-26.md) for current evidence.
Concrete owners/removal gates are in [Structural debt](BACKLOG.md#structural-debt).

Current regression evidence (filters overlap; no aggregate coverage claim):

| Check | Result / remaining owner |
|---|---|
| Harness build before/after metadata correction | Pass; two existing PDF CA1416 warnings |
| `kernel:` | 59/59 |
| `agent:` | 52/56: write-unknown characterization, VBA batch, Excel core count 19 vs 20, arbitrary-macro admission fail; Office conversation fixtures/skill admission owners |
| `kernel replay:` | 9/10: known unprojected effect expects all protocol messages excluded, while recovery now retains completed siblings; narrow incomplete-exchange assertion still needs reconciliation |
| `architecture:` | 4/5: the 13 recorded concrete-storage references still fail the conversation-port assertion |
| `tools: R61 built-in` | 0/1: the seven already recorded Common inventory differences remain |
| Metadata conflict / SQLite / stale save / relocation | 1/1 (three setters), 5/5, 1/1, 6/6 after correction |
| Compact catalog / artifact prompt | 1/1 and 2/2; old Outlook count and resource-metadata fixture entries can close |
| Web passing | `chat-sync`, `chat-inbox`, `artifact-library-projection`, `chat-transcript-layout`; last uses bundled Playwright and installed Chrome |
| Web failing | `chat-history-paging` contradicts retained commentary; `plan-document` and `run-journal` pin obsolete asset keys; `html-preview-reuse` omits `missingVendors` |

Earlier `agent: 54/54` and `kernel replay: 10/10` are historical evidence for their
tested snapshots, not a passing result for this tree. Failed checks preceded the
metadata correction; their failure must not be attributed to that correction.
Current CLI smoke suites were not rerun. The previously reported repeated-answer
incident remains unresolved; these scripted probes do not explain the photographed answer.

## CAS reuse and publication integrity — 2026-10-15

**Fixed host-neutral / Core CAS and its publication consumers.** Review began on
`main` at `85159f14` with existing skill/settings/UI/doc changes; those were left
intact and became `79af79ca` during the review. The initial Harness build passed
with two existing PDF CA1416 warnings, and `storage:` passed 75/75.

Root cause: `HasStoredReference` checked presence/length/envelope, but consumers
treated it as integrity evidence. Four regressions failed before the production
change: restoring supplied text into the same artifact left a corrupt blob;
original publication accepted a damaged part; shared-context publication accepted
damaged evidence; workspace move dispatched with a corrupt retained preimage.
New coverage also exercises extracted parts, delete/restore, projected model
claims and raw/compressed/plain/encrypted bodies.

`StoreText` now delegates to the verified byte writer; its known-reference bypass
is deleted. Reference-only consumers use the existing `HasVerifiedReference`.
Shared-context validation precedes snapshot retention, so rejection creates no
revision or head. The renamed internal availability hint has one consumer:
unchanged trusted chat artifacts. A blanket verification pass on every metadata
save was rejected because it would re-read unrelated bodies without publishing
them. No additional store, retry, persistent cache or format migration was added.

Structural comparison: text-write paths 2 → 1; metadata-only authorization checks
at seven publication/evidence/mutation sites → 0. Rejected original/context
publication leaves authority generation and revisions unchanged; rejected file
operations execute zero dispatch callbacks and leave zero prepared attempts.
Existing unchanged-artifact checks still report one externalization for initial
save plus subsequent metadata/equal-text saves, and zero for a metadata save after
reload. Stronger checks read actual CAS bytes; no latency improvement is claimed.

Final commands and results:

```text
dotnet build tests/RNAssistant.Harness/RNAssistant.Harness.csproj --no-restore -nologo -v:quiet
  PASS; two existing CA1416 warnings
dotnet build src/RNAssistant.Cli/RNAssistant.Cli.csproj --no-restore -nologo -v:minimal
  PASS; no warnings
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'storage:'
  PASS 77/77
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'workspace files:'
  PASS 12/12
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'shared context:'
  PASS 2/2
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'shared HTML: text discovery'
  PASS 2/2
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'attachments: import commit delete'
  PASS 1/1
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'artifact transfer:'
  PASS 5/5
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'document originals:'
  PASS 2/2
git diff --check
  PASS
```

Scope/risk: this does not qualify Windows/Office/WebView2, live models, the full
suite or hostile filesystem races after verification. Corrupt bodies without
known original bytes remain unavailable; no automatic historical-data repair is
performed. Rollback is limited to this slice's source/test/doc hunks; event/CAS
formats and hashes are unchanged, with no data migration to reverse.

## Chat relocation refusals and deletion race — 2026-10-15

**Fixed host-neutral / Core `ChatStore`.** Five regressions reproduced: occupied
destination file/directory and blocked parent appended a new binding to the source
before refusing the move; invalid projection normalization left the caller rebound;
deletion while awaiting the document lock recreated an already persisted chat.
The source check preceded lock acquisition, and `allowRelocatedSession` bypassed
the normal missing-stream guard. No user data was used by these fixtures.

The affected path is `ChatSessionService.LoadSession` / alias reconciliation →
`IConversationStore` → `ChatStore.MoveDocument` / `Move` → ordered document locks
→ JSONL append and rename. JSONL remains authoritative; SQLite and memory caches
follow the moved log. Preflight now runs under both locks before publishing any
binding, normalization participates in identity rollback, and all saves reject a
missing stream with a persisted revision. The recreation flag and unused ordinary
save path override are removed. Moving only the destination check would have left
the deletion race and save-policy exception intact.

Before the fix, `chat relocation:` was 1 pass / 5 failures; after it, 6/6 pass.
Refusals preserve exact source/destination bytes, revision and document lineage;
an explicit later move succeeds, and cold reads preserve history. Transient moves
remain unpersisted. This establishes zero event appends for the tested refusals,
not a timing or throughput claim.

Initial working-tree baseline at `dc164915`: Harness build and `chat sessions:`
18/18 passed. During parallel edits, the same build hit CS0246 (`ToolCall`) in the
unrelated new `Program.ExcelDeletionTests.cs`; that file was not edited here.
Final validation used a temporary source archive of `46e2d4ae` plus only this
slice's source, test methods and six registrations, with repository dependencies:

```text
dotnet build tests/RNAssistant.Harness/RNAssistant.Harness.csproj -nologo -v:quiet
  PASS; two existing CA1416 warnings and source-archive provenance warning
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'chat relocation:'
  PASS 6/6
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'chat sessions:'
  PASS 18/18
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll 'storage:'
  PASS 77/77
git diff --check
  PASS in the working tree
```

**Still open / Core chat relocation owner:** metadata append and physical rename
are separate durable operations. A crash or I/O fault after append can still leave
the new binding at the old path; no automatic retry/recovery is added. A separate
commit/recovery design with fault injection is needed, including document-wide
partial moves. Real Windows/Office Save As, the full suite and live models were not
run. Event/CAS formats and public APIs are unchanged. Rollback removes only this
slice's source/test/doc hunks, without moving histories or reverting other work.

## Workspace file identity and lease review — 2026-10-15

**Fixed host-neutral / Core `WorkspaceFileService`.** On `10f3fa53`, eight entry
points resolved a file ID before waiting for its resource lease. A managed move
could finish in that gap. Deterministic interleavings reproduced a missing head
published for the moved file, a reused source path advertised under the moved
file's ID, and recovery resolving an interrupted target write by inspecting the
now-absent source path. These are authority/recovery defects; no user files were
used or lost in the probes.

One `AcquireFileScope` now binds the locator to the acquired resource lease for
all eight callers. A changed binding fails before observation or journal changes;
the rejected lease is released. A read-only local guard would leave recovery
unsafe; a global workspace lock would serialize independent files. The selected
boundary retains per-file concurrency with one additional locator validation,
no retry and no second identity store. Stale reads no longer publish an extra
authority revision, and stale recovery leaves the unresolved attempt intact.

Baseline: Harness build passed with two existing PDF CA1416 warnings;
`workspace files:` 8/8, `host runtime:` 10/10, `storage: runtime commits` 1/1.
After adding only the shared acquisition seam and regression cases, the original
behavior passed 8 and failed 3. With binding validation, `workspace files:` 11/11,
`workspace snapshots:` 3/3 and `workspace:` 2/2 pass. Harness and CLI build pass.

Commands (repository root; filters run separately):

```bash
dotnet build tests/RNAssistant.Harness/RNAssistant.Harness.csproj --no-restore -nologo -v:minimal
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll "workspace files:"
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll "workspace snapshots:"
dotnet tests/RNAssistant.Harness/bin/Debug/net8.0/RNAssistant.Harness.dll "workspace:"
dotnet build src/RNAssistant.Cli/RNAssistant.Cli.csproj --no-restore -nologo -v:minimal
python3 -B tests/cli/read_recovery_smoke.py
git diff --check
```

**Resolved 2026-12-10.** All six v8 cases pass, including both explicit approvals,
the large-source retry guard, exact content and request counts.

**Original finding.** `read_recovery_smoke.py` passes its
five replace/patch/copy/move/delete cases, then fails its restart case on the second
`AwaitingConfirmation` (`files.replace`, after one verified `files.delete`). The
script approves only once although this case requests two mutations. The identical
failure was reproduced in an isolated source archive of `10f3fa53`; it is not caused
by binding validation. Follow-up: handle the two explicit approvals with a bounded
count and retain the existing retry, exact-content and request-count assertions.
This fixture was left unchanged; its restart scenario is not claimed as passing.

The on-disk formats are unchanged. This fix does not rewrite earlier incorrect
events or qualify races with uncoordinated editors, whole-workspace relocation,
symlinks/hardlinks or Windows/Office behavior. Reverting this code/test/doc slice
requires no data migration and reopens the reproduced race.

## Restart context continuity review — 2026-10-15

**Closed host-neutral.** Owners: Core skill selection/protocol pairing, Office
recovery and CLI context preparation. The reproduced P1 was run-wide suppression:
a completed read replayed as two messages until a later accepted call lacked a
result, when both completed messages disappeared from model context despite
remaining durable. Successful mutation receipts were affected by the same filter.

Office and CLI now use shared exact call/result pairing and suppress only
unfinished exchanges. Completed batches survive; CLI persists individual call
projections and reconstructs the accepted batch for kernel continuation. Pairing
also handles confirmation results saved under a later runtime invocation. Recovery
does not re-execute calls, erase history or reset known terminal counts.

New turns copy `SelectedSkills` through existing `run.updated`, with independent
pins and fresh request authority. Revisions, dependencies, policy and budget are
revalidated; explicit removal remains durable. Prompt schema 48 directs removal
of irrelevant skills instead of implicitly clearing all choices on each message.
Current CLI source evidence is also revalidated across turns. Previously those
scopes were omitted, forcing fresh reads of unchanged files. External drift still
invalidates old bodies; prior-turn write guards and confirmations are not reused.

Validation: Harness `chat sessions:` 18/18 (mixed recovery includes 12 role/order/
in-flight cases), `skill packages:` 6/6, `context continuity:` 14/14, `settings:`
6/6, scoped exchange deletion and native batch replay pass. MockDemo resource
workflow covers compaction, four approvals/restarts, follow-up and explicit removal.
Controlled CLI `skill_packages_smoke`, `interrupted_run_smoke`,
`omitted_read_guard_smoke` and both `compaction_resume_smoke` cases pass. These
check retained bodies, changed sources, restricted policy and unchanged write
guards. No full suite, real-model or Windows/Office/WebView2 qualification was run.

## Confirmation input ownership and persistence review — 2026-10-15

**Closed host-neutral.** Current-user selection is shared; pending-tool attachment
copies and role-only selection are removed. Model-input preparation declares its
earlier message updates in the existing commit. Inbox terminal receipts and one
Web revision reducer replace manual acknowledgement/removal merging.

Original review: owners were unchanged between
`cf7e1356` and `2e5e6a49`. The isolated probe uses the existing MockDemo assembly,
the real controller and fake Office/model ports with disposable data; no Office,
network model or user document was exercised. Concurrent storage/test edits are
outside this evidence.

- **P1 / Office confirmation input:** `AssistantController.LatestUserAttachments`
  selects the last `Role=user` message without excluding protocol results.
  With the default `ToolResultRole=user`, a capability result therefore replaces
  the actual user input when pending attachments are captured. On approval,
  the refresh callback passes empty attachments to routing and clears the real
  user's `AttachmentAnalysis`. In the image/helper probe, requests 1–2 contain
  the analysis; requests 3–4 after approvals contain neither analysis nor media.
  This also reproduces with the same helper throughout. Original attachment bytes
  remain stored; the defect is loss of model context during continuation.
- **P2 / Office explicit message persistence:** confirmation refresh can change
  `AttachmentAnalysis` on an earlier user message, but neither the kernel's
  `_pendingMessageUpdates` nor the controller's `Skip(firstMessageIndex)` commit
  names that message. With result role `tool` and an explicit helper change from
  vision1 to vision2 while awaiting approval, the next request uses vision2, but
  a fresh store load still contains vision1. A second approval calls vision2 again
  (three helper calls instead of two), and the final stored message still contains
  vision1. This is a missed consumer of the explicit-commit cutover: the previous
  broad save included earlier messages. The same probe also observes the old
  accepted-call `RunId` after controller reassignment; no independent user-visible
  failure is claimed for that field alone.
- **P2 / Web inbox reconciliation:** the existing
  [cross-window removal risk](#chat-transcript-review--2026-10-12) also has a local
  delayed-acknowledgement variant, reproduced below. Both leave a nonexistent
  pending bubble and repeated history fetches.

Implemented changes and regression coverage:

| Owner | Change and code to retire | Required regression |
|---|---|---|
| Office conversation input / model preparation | Shared `ConversationInputMessage` selection supplies the actual user message. Confirmation derives its attachments at refresh time; pending-tool copies and both role-only attachment lookups are deleted. | Nine role/routing cases through two approvals and restart, plus image steering; native images and helper analysis reach the model. |
| Office conversation writers | `ConversationRunInput.UpdatedMessages` feeds the existing kernel commit. Finalization explicitly names earlier touched messages; no generic body diff or second store. | Fresh-load analysis is checked before every model request. Helper change is persisted, second approval does not rerun it; accepted-call replay updates survive reload. |
| Office inbox projection / Web | Bounded terminal receipt lookup uses the existing event projection. A single per-input revision reducer replaces separate submit/removal echo writes. Queue-only changes do not fetch history. | Remote removal, remove-before-submit-ack, applied-before-history, stale receipts and retry with the original operation ID. |

Initial reproduction: `/tmp/rna-review-M0sQTS/{Program.cs,user-role.log,tool-role.log,inbox-repro.js,inbox.log}`.
Resolution: rebuilt Harness and MockDemo; `--confirmation-input-test` 10 cases,
existing `--unified-agent-test` and `--inbox-test` pass. Harness `inbox:` 9/9,
`storage: runtime commits` 1/1, `kernel replay:` 10/10 and `protocol context:` 6/6
pass, including failed append and known effect after preparation failure. Four Web
scripts pass: `bridge-bootstrap`, `chat-inbox`, `multi-chat-requests`, `chat-sync`.
No full-suite, real-model or Windows/Office/WebView2 qualification is claimed.

## Baseline test failures during architecture follow-through — 2026-10-15

**Closed host-neutral.** The original eight Harness failures were independently
reproduced on baseline `4d716414`; all passed at that correction. Later current-tree
failures are recorded in the [new review](#architecture-and-regression-review--2026-10-15).
No Office effect or full-suite qualification is claimed.

| Owner | Cause and correction | Evidence |
|---|---|---|
| Core storage | SQLite materialization bypassed the chat error contract. Four event readers now share validation and error translation. Corrupt JSONL remains untouched and unavailable. | All three original integrity/tail failures pass; `storage:` 75/75. |
| Core SQLite projection | Invalid SQL storage classes, typed root/header fields, missing/foreign header identity and missing schema could abort catalog/startup or hide valid history. Catalog, full load and pages now share one bounded sidecar rebuild. | Ten damage variants across four consumers, including startup recovery; exact JSONL bytes preserved. A damaged authoritative sibling cannot block healthy chats. |
| Office replay fixtures | Schema discovery cannot grant skill-only tool authority. Select the authoring skill before testing confirmation, cancellation or preparation failure; assert that the intended pending boundary is reached. | `kernel replay:` 10/10, `protocol context:` 6/6, `causal trace:` 6/6. |
| VBA fixtures | The large-source fixture omitted required resource dependencies; the approval fixture demanded a complete source without reserving enough input budget. Use the published catalog and an explicit large context; retain the constrained-context refusal/recovery phase. | `agent:` 54/54, including both original failures. |
| Startup and prompt fixtures | UI labels do not prove a started execution. Persist a typed runtime boundary before recovery. Guidance checks follow their current system/tool/skill owner. | `chat sessions:` 17/17; `settings:` 6/6. |

The Web failure also reproduced with baseline `fcba1ce1`. Its expectations
contradicted the canonical completed-history behavior: progress comments fold
with actions. `live-run-projection.test.js` now verifies collapse, reopen, reload,
failure, cancellation and steering without duplicate or lost comments; it passes
without changing production rendering.

These are 174 focused Harness checks and one Web script. Other risk-register
items and Windows/Office/WebView2 qualification remain separate and open.

## Delivered observations and bridge bootstrap review — 2026-10-15

**Fixed host-neutral; owners: Core context compiler, Office bridge/Web, CLI model
adapter.** Review probes against `4d716414` reproduced:

- **P1:** cross-host application init had no bridge token; applying it cleared the
  panel token and the next command failed before posting. Bootstrap v2 now owns
  the token/contract separately. Host switches apply only application state;
  init/navigation use the same chat projection, including inbox.
- **P2:** successful/failed `web.verify` carried source evidence without its body
  and suppressed an archived read. Deduplication now reserves coverage only after
  body materialization; missing active payloads cannot suppress usable archives.
- **P2:** CLI discarded a prior read when compaction delivered it as an assistant
  source view. `ModelContextSnapshot.DeliveredObservations` now owns delivery for
  both Office and CLI; exact current same-run guards remain with the runtime.

Focused evidence: Harness `context continuity:` 14/14, `bridge:` 37/37 and four
resource authority/source checks; CLI compaction/edit (tool/user), compaction/
restart/drift (tool/user) and omitted-source guard; seven Web scripts including
real bootstrap/chat projections; MockDemo four profiles and failed-turn
persistence. Harness, CLI and MockDemo builds pass (existing PDF platform warnings
remain). The separate baseline rendering failure above stays open. Actual
cross-host COM/WebView2 delivery requires Windows x64 + Office x64 qualification.

## Resource journal names and archived operation admission — 2026-10-15

**Fixed host-neutral / Core resource authority and model-context compiler.**
Follow-up probes against `cc48a6dc` reproduced three distinct gaps:

- **P1:** renamed/case-changed journals disappeared from the CAS root set while
  reachability stayed complete; collection deleted their body in an isolated
  temporary store. The inventory now includes every extension and admits only
  canonical journal names and known sibling-owner files. Unsupported paths block
  replay and all deletion; source files remain unchanged.
- **P2:** archived `target_exists` results lost the target when only the accepted
  call carried `relativePath`/`targetPath`. Selection now retains the exact pair;
  the compiler hydrates/projects the call and extracts semantic targets without
  inserting write arguments into the receipt.
- **P2:** 40 oversized optional results caused 40 CAS reads (484,750 bytes) while
  retaining zero receipts. Compiler admission now limits optional candidates to
  64 and cumulative input to the smaller of 256 KiB and the request payload limit.
  Bytes are charged before reads even if the resulting receipt is rejected.
  Mandatory unresolved outcomes retain their existing full-request budget rules.

Validation: rebuilt Harness, `storage: CAS` 10/10 and `context continuity:` 13/13.
Regression cases cover published/unpublished renamed sources and view parts,
explicit restoration, allowed sibling files, inline/externalized accepted calls
through save/restart for three result roles, rejected archive materialization and
unknown outcomes with zero optional budget. No full suite or Office/VSTO
qualification was run.

## Runtime final response classified as tool result — 2026-10-14

**Fixed host-neutral — 2026-10-15 / Core conversation persistence and Runtime adapter.**
The old `ChatStore.ResolveUpsertType` classified protocol-formatted final responses
without calls as `tool.result.recorded`, producing an unknown-tool row. Office and
Runtime now commit runtime facts explicitly; exact call correlation distinguishes
results from protocol media helpers. Final done/blocked/needs_input replay and
causal queries pass, as do paired batch, paused-view and media-release checks.
Existing historical streams are not rewritten. The follow-up also removed the
non-runtime snapshot writer; all production owners use explicit message commands
as described in [MIGRATION_MAP](MIGRATION_MAP.md#runtime-commit-boundary--2026-10-15).

## CAS and resource fabric review — 2026-10-14

Three defects were reproduced with isolated temporary stores against the existing
host-neutral Harness assembly; source reviewed at `4c5dd000` plus the working-tree
changes. The original review changed no production code and did not attribute an actual
user incident to the artificial filesystem-damage scenario below.

- **P1 / Core CAS maintenance and resource authority — fixed host-neutral 2026-10-15:**
  `ResourceAuthorityStore.ScanCasReferences` previously enumerated only top-level
  authority, revision and view journals. Moving a valid authority/revision pair
  into a nested directory under `resource-authority` made its payload disappear
  from the root set without making reachability incomplete. Control: one referenced blob, no
  orphans. Misplaced journals: `ReachabilityComplete=true`, zero references, one
  orphan; `Collect` deleted that blob. One safe recursive inventory now rejects
  misplaced journals and unreadable/linked paths before authority replay, blocking
  all collection. Published and unpublished source/view roots, file/directory
  links, unchanged journals and collection after explicit path restoration are
  covered. Journals are never repaired or relocated by GC.
- **P1 / Core evidence reducer — fixed host-neutral 2026-10-15:**
  `EvidenceStateReducer.Reduce` previously dereferenced the absent revision of a
  `Removed` head for both resources and current-state dependencies. The reducer
  now compares revisions only for `Known` heads; removal becomes `Unavailable`.
  Frozen reduction, working-set restoration and compilation exclude removed
  current bodies without rewriting observations. Immutable-snapshot dependencies
  remain historical; existing Library removal/restart checks retain exact bytes.
- **P2 / Core context working set and result projection — fixed host-neutral 2026-10-15:**
  Archived operation receipts previously projected a CAS header before hydration,
  losing `ResultPayload` and diagnostic fields. Working-set selection now passes
  original facts and priority to the compiler's existing hydration/projection
  path; only then are bounded receipts materialized and budgeted. Tests retain
  `code`, `field` and exact inspector provenance through a checkpoint/save/restart,
  with identical inline/CAS output for user/developer/tool roles and Error/Unknown
  outcomes in Core and Office projection. Missing selected payloads fail explicitly;
  unselected optional receipts perform no hydration. Unknown effects and unresolved
  recovery remain mandatory. Durable headers and bodies are unchanged.

The separate [authored UTF-16 reopening failure](#authored-utf-16-file-blocks-chat-reopening--2026-10-14)
is fixed host-neutral through separate raw-byte ownership and lazy decoded views.

- **P2 / Office prompt index and artifact descriptors — fixed host-neutral 2026-10-15:**
  The incomplete prompt descriptor advertised authored files as `attachment: ...`,
  while discovery/resolution used `file: ...`. The index now consumes the provider's
  shared metadata descriptor; its separate type/representation classifiers are
  removed. Authored-file targets resolve before and after UTF-16 save/restart.

The **Office retained-reader follow-up is complete host-neutral**. Whole and line
reads consume the complete text already verified by `ResourceSnapshotReadService`
within the same operation. The former page loop could reread a 2,000,000-character
CAS body 63 times; retained whole/line delivery now uses one materialization.
Generic provider pagination remains bounded. Line evidence contains only the
selected excerpt, and missing bytes fail on the next operation; there is no
persistent body cache. No wall-clock performance claim is made.

The **Core context-selection follow-up is complete host-neutral**. `ContextWorkingSet`
now supplies original archive candidates only. Active and archived bodies share
compiler currentness filtering, exact coverage deduplication, lazy hydration and
projected token budgeting. Separate working-set filtering/budget estimation and
application-side body injection are removed. A current source that fits after
projection is no longer discarded by estimating CAS bytes as characters. Optional
input work remains bounded; unresolved operation facts remain mandatory. CAS,
authority/publication barriers and append-only events stay authoritative.

Implementation validation — 2026-10-15: Harness and CLI builds pass; 25 focused
Harness checks and both controlled CLI compaction/resume cases pass. Coverage
includes prompt-target restart, whole/line materialization and excerpt evidence,
missing-body isolation, active/archive deduplication before CAS reads, projected
body budgeting, current mutation sources, removed evidence and required outcomes.
No full suite, real-model or Windows/Office/VSTO qualification was run.

Original review validation: existing `storage: CAS` 7/7 and `context continuity:` 10/10 passed without
rebuilding the project. A small separate probe reproduces the three gaps above;
its code, output and source/assembly fingerprints are retained at
`/var/folders/k9/hr_94nt142x1f43jr6g0wr_00000gp/T/rna-cas-review-20261014-y33vnjl6/`.
Only that probe was compiled. No full suite, model HTTP, Office/VSTO or Windows
qualification was performed.

Re-review validation — 2026-10-15: the existing assembly at `cc48a6dc` passed
`storage: CAS` 9/9, `context continuity:` 11/11, frozen evidence 1/1, authored-file
viewer/revision history 1/1 and document removal/restart 1/1 (23 checks). All three
original defects and the UTF-16 failure can leave the active defect list. Concurrent
working-tree hardening of GC filenames and archived call/byte admission was read
but is not covered by these no-build results. A separate small probe against a
copied assembly reproduces the prompt/discovery mismatch through the real resolver;
source, output and source/assembly hashes are retained at
`/var/folders/k9/hr_94nt142x1f43jr6g0wr_00000gp/T/rna-cas-rereview-20261015-fsqivjdf/`.
Only the probe was compiled; no full suite or Office qualification was run.

## VBA patching and completion photos — 2026-10-14

**Follow-up photos — 2026-10-15:** SceneParser reports
`vba_patch_stale_source` with no write; the user confirms an automatic stop. A later
Renderer turn loads `common.vba_code_editing`, applies one patch, rejects another
and still claims all four modules were fixed. The accepted calls/current source
and terminal run reason are needed to attribute the mismatch and stop; the photos
do not establish that the patch engine or skill retention failed. Inbox currently
pauses on cumulative execution errors as well as failed lifecycle, so its generic
banner alone cannot identify which occurred.

Another photo shows repeated SceneBuilder patches accompanied by the same
`s.ViewData.FOV = FOV` self-reference diagnosis and attempts to change `FOV` to
`fov`. VBA identifiers are case-insensitive; with a declared parameter `fov`, the
unqualified right side refers to that parameter. The VBA skill now includes this
counterexample, accepts VBE casing/spacing and requires a real remaining defect
before another edit. It also covers reserved names such as `Scale`, scope,
current procedure signatures and assignment/call typing. These are guidance
changes, not proof that the model loop or runtime effect attribution is resolved.
This wording-only follow-up was checked by diff; no rebuild, model run or Office
validation was performed for it.

The later Optional/Scale photos do not reproduce a lost write. The user clarified
that the missing change was the parameter rename `scale` to `scaleFactor`, which
the model had not attempted. The displayed patch adds `Optional`, visible in VBE;
the narrative claims a field rename, and VBE already shows
`s.ViewData.ScaleFactor = scale`. The field and parameter are separate identifiers.
This evidence does not establish absent mutation effects or compilation success;
the broader unsupported completion claims remain the model-guidance concern above.

The separate source-inspection finding is now fixed host-neutral: previously
`VbaToolHandler.Effect` mapped `Ok` plus dispatch to `VerifiedChange` without a
before/read-back comparison. The VBA mutation owner now carries typed `Changed`
evidence from actual existence/live hashes. A fake VBE restoring the original
casing returns `VerifiedNoChange`; since the 2026-11-15 retry-policy correction,
three identical results produce a progress advisory without blocking a new call.
A real identifier rename still reports a change. Exact guards,
VBE-comparable verification and unknown-effect handling remain separate.

`RunChangesService` now prefers the exact source already captured by `CaptureModules`,
through the same call's retained authority commit and revision. CAS integrity and
the terminal actual hash must agree. Restart/later live edits cannot replace that
historical body; absent or corrupt normalized read-back stays an explicit intended
preview. Owners: Office VBA mutation outcomes/handler and run-change presentation.
Validation: 12 focused Harness checks passed (VBE, retained diffs, live hashing,
write/delete drift, rename, restore lineage and native bindings). This reproduces
the classification defect with a fake VBE, not the user's exact model loop.
Real-model and Windows/Office compilation, editing and WebView2 display remain open.

Owners: Core prompts, Office VBA skill and Web presentation. Prompt schema 49
aligns preparation, skill policy, loader and catalog guidance around reuse of
included selections; failed intended edits remain pending until evidence resolves
them. VBA recovery explicitly rebuilds the rejected patch from current source
without reloading the skill. The stale-patch caption now reports a mismatch instead
of asserting that source changed. Autonomous model compliance and the original
automatic stop remain open; no Office qualification is claimed.

Validation: seven focused Harness checks pass (prompt structure/migration,
built-in skill loading, VBA schema discovery and stale-patch recovery), plus all
27 `completion-guard.test.js` checks. JavaScript syntax and diff checks pass.
No real-model run or Windows/Office/VSTO validation was performed.

**Reproduced discovery/presentation defects fixed; model and Office attribution
open.** Photos 1/2/4 show `common.skills_load` alternating with an unchanged
capability read refused as `skill_required`/`repeated_tool_failure`. The capability
reader rejected every skill-only tool regardless of selection; the no-progress
guard correctly retained that refusal. The reader now returns successful bounded
selection guidance without direct admission or a duplicate schema body. The
production conversation regression discovers/reads UniLoader, loads the VBA skill,
reads the same capability again and applies one exact patch. Existing selection,
revocation and confirmation dispatch guards pass.

Photo 3's request for code already in the project is model behavior not established
as a lost resource. Bound runtime context now describes the existing project/source
read route before skill selection; this delivery is tested, autonomous Qwen use is
not. Photo 5's `vba_code_invalid` and `vba_module_create_failed` cannot identify a
validator/backend defect without the accepted arguments and terminal evidence.
Their protections remain intact. A structurally valid Office `done` can still make
unsupported narrative claims; the UI now keeps failed attempts visible and does
not certify task completion. Exact-source preview labels no longer contradict
separate VBE-equivalent write verification.

The visible `3d_scene_authoring` enum error names an unpublished capability; no alias
or fabricated skill is added. A separate reproduced transport defect ignored
top-level SSE provider errors after answer deltas and could accept the accumulated
completion. JSON/SSE errors now produce typed provider failure without format
repair. The photo alone does not prove whether its error was an endpoint envelope
or model-quoted text; quoted content is deliberately not classified by prose.

The deeper audit found three additional boundary defects and fixed them:

- A whole-module conflict with small complete `currentContent` was classified as
  `Replan`. This diagnostic body had no canonical read evidence, while a later
  actual source read could not satisfy `Replan`. The same write therefore remained
  blocked after performing the required recovery. Whole-write conflicts for an
  existing module now use `RefreshRequired`/`whole` regardless of diagnostic size. The previous domain test
  retried manually and bypassed `AgentProgressTracker`; the new production
  conversation case checks external drift, refusal, read and identical retry.
- `AwaitingUser` suppressed terminal model materialization like a pending
  confirmation. A recorded question set left an unclosed call in model history.
  Its terminal result is now recorded before waiting; both native-tool and
  user-role transports continue after reload without repeating the question.
- Activity data above 8,192 characters moves to CAS during save; bridge metadata
  omits that payload handle. Question rendering read only `DataJson` and silently
  returned, leaving a waiting status without cards. Typed result presentation now
  hydrates the exact question set; missing content produces a visible reload path.

The completed transcript had deliberately rendered comments outside the action
disclosure. The user requires a step to fold as one unit. The UI now folds both,
and expansion shows original step/comment/call association; final answers and
attention states remain separate.

**Systemic conclusion:** the confirmed defects are mismatched consumer contracts,
not evidence of one lost VBA snapshot store. Resource existence, known revision,
body delivery in a particular request, callable admission, mutation effect and
user interaction are separate facts. Diagnostic source text cannot stand in for
a delivered observation; a successful skill load cannot satisfy an unrelated
cached failure; a saved question payload cannot be assumed to be inline in UI.
Existing `ContextReceipt`, `ToolRecoveryContract`, `UserQuestionSet`, runtime
step/call identities and append-only events already own these facts. Another
mutable memory/snapshot manager would introduce a competing authority.

Owners should enforce these cross-boundary invariants in existing components:
recovery metadata must name a condition that actually releases the rejected call;
every completed call must retain its terminal result across waits/reload; a pending
interaction must render its exact body or an explicit delivery failure; a progress
comment and its actions must share one presentation lifecycle. Keep checks at the
real conversation/compiler/store/UI seams, not only direct tool invocation.

Source retention after writes/compaction and bounded VBA reads pass existing
focused checks. Known authority is frozen per model request; an external Office
edit is detected by a later read or mutation guard, not inferred from prompt text.
Budget omission is explicit and does not delete the resource. Photo 3 still needs
the actual `ContextReceipt` and serialized request to distinguish no discovery,
omitted source, unresolved target and genuine host failure. Current default wire
guidance already prohibits repeated/paraphrased progress. Prompt edits alone cannot
resolve these contradictory recovery transitions. `needs_input` validates nonblank
text, not whether it semantically contains a useful question; it cannot create
cards without `UserQuestionSet`. Actual saved prompt overrides and Qwen behavior
require the captured request, not an assumption from repository defaults.

Owners: Office discovery/VBA, Core protocol and model evaluation, Web presentation.
Next evidence: original model request/response and tool arguments/results for the
affected chat, then the exact build on Windows x64 + Office x64. Host-neutral tests
and Chromium layout checks do not qualify COM/WebView2 or arbitrary model behavior.

## Authored UTF-16 file blocks chat reopening — 2026-10-14

**Fixed host-neutral — 2026-10-15 / Core ChatStore hydration.** A copied UTF-16
LE BOM HTML file previously blocked `ChatStore.Load`: MIME-driven eager hydration
used `ChatBlobStore.ReadText` on raw UTF-16 bytes. Authored files now stay lazy;
explicit reads use the existing encoding-aware `DocumentArtifactStore` owner.
Ordinary Save cannot re-encode owned bytes. The extended authored-HTML check covers
reopen, explicit read, repeated save, byte-identical BOM/hash/export and missing-body
isolation. No user bytes or historical events were rewritten. Windows viewer/delivery
qualification remains separate.

## Cross-host chat creation from Excel — 2026-10-14

**Contained UI / open Windows evidence.** Reported symptom: clicking PowerPoint
from Excel has no visible effect. A host-neutral regression reproduces an enabled
button silently dropping clicks during navigation; queued creation and inline
status/error fix that path. Cold activation now retains the returned application
and adapter STA instead of shell-launch followed by ROT rediscovery. The latter
remains source-reviewed only; verify installed native/VSTO/Desktop builds on
Windows with PowerPoint closed/open, multiple documents, modal dialogs, Save As,
exact tools/skills after switching and return to the original Excel chat. R52's
multi-instance attach evidence remains open. Owner: Web navigation / OfficeHosts.
Фото 2026-10-29 показывает следующий отказ при создании PowerPoint-чата из Excel:
панель вывела только общий `Request failed`, хотя bridge передал текст исключения
отдельным полем. Для этого действия UI теперь показывает исходное сообщение;
координатор добавляет этап. Фото 2026-11-20 показало отказ в `binding` при чтении
заголовка уже найденной презентации. Позднее чтение ограниченного свойства HWND
воспроизводило ложный отказ на заглушке. Типизированное чтение прошло эту пробу.
Повтор сценария Excel → PowerPoint на Windows остаётся открытым.
В NativeHostCli при включённом автосворачивании перевод фокуса на PowerPoint
может скрыть панель, привязанную к окну Excel. Проверить доступность панели
после успешной привязки.

## Working source links and completion evidence — 2026-10-14

**Residual / Resource Gateway, skill selection, run projection.** Current HTML
targets and per-file heads remove the reproduced snapshot-link churn and sibling
false staleness. Exact history remains bounded to 1,000 snapshot metadata entries;
missing/corrupt history still fails closed. Old HTML publications without per-file
heads use conservative aggregate staleness until a verified file publication.
Large-workspace publication and resolver latency need measured fixtures; host-neutral
tests do not establish WebView2 editor/preview behavior on Windows.

`GoalVerification=not_assessed` makes model `done` visibly distinct from verified
tool effects. It does not independently judge semantic completion. Gemma 4 selected
both required authoring skills and passed 4/4 exact source comparisons in the new
real-model fixture, but again omitted Task List without explicit instruction and
made two refused VBA capability attempts before selecting its skill.
Runtime requires selected skills for VBA edits and HTML operations; automatic Task
List selection for multi-deliverable work remains a model adherence gap. A selected
skill's own revision is stable under neighboring catalog changes, but catalog
source observations still follow whole-publication revisions: a neighboring change
can force a fresh semantic read even when the source bytes are unchanged.

## CLI response contract and live v7 completion — 2026-10-13

**Instruction gap fixed; autonomous completion remains open / Core model protocol,
workspace conversation and CLI evaluation.** CLI previously supplied an abbreviated
v7 response instruction while Office defaults contained the complete raw envelope.
Cloud `json_object` exhausted ten format attempts without a tool. Reusing the
existing Core contract removes that divergence; a focused HTTP regression and
real counter repair pass. Some real format errors still require bounded repair.

Cloud CSV with thinking repairs the application and passes 24/24 browser checks,
then stops without the three explicitly required final reads. The 24K notes task
preserves all final bytes and note order but omits receipt reading; it never reaches
compaction/restart. Canonical HTTP audits retain the latest tool results and exact
task, so these traces do not demonstrate missing-result delivery. Do not infer a
universal model weakness or complete context correctness from this comparison.
The local Gemma preflight separately fails memory admission. Profiles, unchanged
budgets, failed outcomes and closure priorities are in
[PROGRESS](PROGRESS.md#real-v7-model-regression-and-shared-response-contract--2026-10-13).

The 2026-10-14 prompt/context optimization smoke reproduces the CSV gap: both runs
pass 24/24 browser checks, but final reads vary from 3/3 (accepted) to 0/3 (failed).
The initial HTTP request is identical and CLI's response contract is unchanged;
the pair cannot attribute this variation to prompt simplification. Automatic Task
List selection also remains absent in the passing fake-Office workflow. The
[paired evidence](PROGRESS.md#prompt-simplification-and-incremental-context-cost--2026-10-14)
does not close model completion or real Office qualification.

The bounded 2026-10-14 placement change moves read requirements after current
results without expanding the prompt or adding a completion gate. A small replay
comparison favors that order and one fresh CSV run passes 3/3 final reads plus
24/24 browser checks; it still requires five JSON format repairs. The
[placement evidence](PROGRESS.md#final-read-requirements-follow-current-results--2026-10-14)
is preliminary; autonomous completion and format reliability remain open.

The [JSON terminator investigation](PROGRESS.md#gemma-cloud-json-terminator-failures-diagnosed--2026-10-14)
reproduces Gemma's native `<tool_call|>` suffix in plain response content. Short
prompt clarification, contract placement, instruction-role changes and thinking
off all retain failures; the strict parser and current defaults remain unchanged.
Thinking off reduces format repairs in one full CSV run but fails final acceptance:
after a failed browser check the model edits, reads and returns `done` without
verifying the new snapshot. Read acceptance alone is insufficient. The
[current browser-acceptance projection](PROGRESS.md#current-browser-acceptance-is-visible-to-the-model--2026-10-14)
now exposes existing verification currency evidence without another store or loop.
Deterministic state/repair/invalidation checks and one normal-profile full CSV run
pass; the paired thinking-off replay still terminates early in 3/3 attempts on
both sides. Visibility is verified; improved model completion is not established.

## Skill and resource workflow regressions — 2026-10-13

**Fixed reproduced causes; incident qualification remains open / Core skill/runtime,
Office controller, Library UI and HTML publication owners.** Manual confirmation
lost `SelectedSkills` while replacing the run record. The new invocation id also
failed `SkillTaskService.CheckDispatch` against the originating context receipt.
An actual-controller regression failed first on missing selections, then on
`The exact originating request bindings are unavailable` and absent HTML source.
It now passes four confirmation/restart boundaries, structured compaction while
approval is pending, exact patch/full replacement/no-op effects and historical editor
downloads. Only the exact durable pending call can refer to its originating
request; altered turn/step/call/arguments or revoked binding still fails closed.

Separately reproduced: UI supporting-file reads assumed a `references/` prefix,
and identical full HTML/CSS/JS writes changed timestamps and manufactured new
revisions/verified-change results. These are fixed. The dynamic authoring descriptor
also now preserves its registered skill-only exposure. Source checks do not qualify
browser behavior; full workspace JSON copying was removed from current-state
validation, but end-to-end large-document performance remains unmeasured.

The actual controller additionally reproduced an unreadable `common.tools_upsert`
source when Agent JavaScript was enabled: the configured descriptor changed, but
the immutable built-in publication still contained the disabled schema. Startup
and settings-save publication now use the same configured definitions as runtime
and Library. Enable/disable source reads and enabled documentation reads pass;
historical snapshots are retained, with no authoring-file fallback on reads.

Actual-controller creation/read-back of custom skill and VBA tool Library sources
and all published source downloads passes. This does not explain every reported
Library read failure; the exact error/event evidence and affected application are
still needed for attribution. Four real Gemma cloud runs independently pass exact
HTML/CSS/JS/VBA final-source comparison. Without explicit task-list instructions,
the model still omits `common.task_tracking` despite default guidance; the explicit
fixture creates/closes the list and retains both selected skills. Do not claim
automatic selection fixed, infer deletion from stale historical targets, or replace
missing model/Office evidence with a new runtime heuristic. Reproduction, profile
and counts are in [PROGRESS](PROGRESS.md#skill-and-resource-workflow-regressions--2026-10-13).

Follow-up audit of the original symptoms keeps these gaps explicit:

- **Completion / Core conversation owner:** `AgentKernel` accepts structurally valid
  `done` without a task-specific content acceptance contract. Zero requested writes,
  a wrong edit or a failed call followed by optimistic narration can still end the
  model turn. Errors/unknown effects remain in runtime health; terminal lifecycle
  and Task List completion do not prove that the requested result exists. See also
  [the false-completion evidence](#workspace-cli-false-completion-with-local-qwen--2026-10-04).
- **Selection / skill and prompt owners:** task tracking remains guidance rather
  than a guaranteed task transition. Restart/compaction retention passes, but
  publication revocation or changed required bindings intentionally suspends a skill
  until explicit reload; an independent new user turn starts with empty selections.
- **Resource recovery / Gateway and model owners:** exact current/historical source,
  competing edits, corrupt/late UI responses and stale VBA refusal pass targeted
  checks. They do not prove that a model will recover correctly from every refusal,
  nor explain the unexported incident's missing edits in the latest artifact.
- **Capacity / context, Library and HTML owners:** the 32K fixture was refused before
  model dispatch; instructions are not silently dropped. Large source/context
  pressure needs a suitable profile. Real edits still retain immutable revisions;
  snapshot-history and Library metadata enumeration scale with retained history.
  Removing empty file revisions and one full JSON copy is not an end-to-end latency fix.
- **Qualification / Office and evaluation owners:** four synthetic Gemma runs cover
  exact text edits, not arbitrary redesigns, rendered interaction, another target
  model or real COM/WebView2. The full Harness also retains the separately recorded
  baseline failures; this review ran only the relevant slices.

The repeated controller check asserts clean execution health, five successful
writes (Task List plus four HTML operations) and exactly one verified no-change,
so a failed no-op cannot pass merely because the source stayed identical.

## HTML historical member lookup — 2026-10-13

**Fixed host-neutral / Resource Gateway and artifact provider owners.** The photo
shows a workspace structure read followed by `resource_target_not_found` for its
CSS member. Member resolution enumerated only the active workspace, while member
labels omitted the parent snapshot. A focused native-tool regression additionally
reproduced a historical CSS read silently returning replacement bytes.

Member targets now qualify the exact parent; bounded document snapshot metadata
resolves historical roots and children without switching the active workspace or
rewriting retained bytes. Missing source and ambiguous/incomplete metadata fail
closed. See [Resource Fabric](../resource-fabric.md). The photo's later
`handler_failed` and repeated cancellations need incident events for attribution;
they are not evidence of deleted CSS or a qualified Windows/Office fix.

## Premature terminal narration — 2026-10-13

**2026-10-23 update:** [Conversation v8.1 phase-0 audit](conversation-v8/AUDIT.md)
now reproduces the mechanism using scripted HTTP responses and fake Excel on
`523ec66e2c3a6cf2b1829c51b669f3623e443523`: one verified sheet write, no requested
data/chart, valid `done`, then `Completed / model_done`. Exact wire and event
evidence are retained. The red admission regression fails as expected; existing
completion-rejection checks pass 3/3. UI still reports `not_assessed` for the goal.
[ADR-0016](../decisions/ADR-0016-conversation-v8-admission.md) proposes a shared
kernel finish gate and bounded reflection; production is unchanged. The specific
DeepSeek incident and real-model effectiveness remain open. Valid terminal
references alone will not prove semantic task completeness.

**Prompt contradictions corrected; incident attribution and real-model behavior
remain open / Core ModelProtocol and prompt owners.** The supplied Excel photo
shows an HTML/CSS redesign request ending with “Сейчас подготовлю современный
дизайн” and intended CSS changes, without the requested CSS deliverable. It does
not expose the accepted action, final run reason or any format-repair attempts.
A premature `done` would explain the stop, but the photo alone cannot prove it.

The audited path preserves explicit action through parser, Office/workspace
adapters, kernel and terminal history. A tool result drives another model step;
`done`, `blocked` and `needs_input` end the turn with distinct reasons. Approval,
questions, cancellation, limits, provider/format failures and unknown effects
retain their existing typed controls. No-call prose cannot schedule more work.

Concrete instruction defects: the completion review forced `blocked`/`needs_input`
whenever anything remained; initial narration was not explicitly paired with a
call; missing-call repair could be satisfied by changing only action to `done`.
Schema 42 requires continued feasible work, delivery of a tool-free answer/code
in the current message, and actual obstacles or indispensable answers for the
unfinished terminal states. Repair preserves the task rather than relabeling a
promise. The shared rule reaches schema, defaults, repair and workspace prompts.
It cannot reject a semantically premature but structurally valid `done`.

No-tool 3/3 (including both formats/result roles), kernel 55/55, model protocol
15/15 and prompt migration 3/3 pass. The separate built-in guidance check failed
on `smallest complete set of clearly applicable skills`: the pre-existing
working-tree skill policy now teaches `common.skills_load`, while that assertion
still expects the former wording. Owner: skill cutover / Harness fixtures; reconcile
that assertion separately without suppressing the completion checks preceding it.
The isolated commit candidate excludes those skill changes and passes no-tool
3/3, prompt migration 3/3 and built-in guidance 1/1 with prompt schema 42.
On 2026-10-14 the skill-policy assertion was reconciled with the current
`common.skills_load` instruction; the complete Agent regression group passes
53/53. This does not close the separate real-model premature-completion risk.
Closure of this incident needs the accepted response, `RunSummary.Reason`, repair
attempts if any, and a controlled reproduction on the reported DeepSeek model.
Real Windows/Office/WebView2 behavior is unqualified.

## Claimed HTML edit absent in current artifact — 2026-10-13

**Open incident / Conversation and HTML workspace owners.** The photo shows an
assistant claiming creation of custom CSS and insertion of a stylesheet link in
`index.html`; the visible change card lists one created text artifact. The reporter
checked both the chat resource card and the latest version in the Artifacts tab
and found the changes absent. An old chat card alone therefore does not explain
the report. Exact build, accepted calls, results and publication events are missing;
the photo does not establish whether an HTML mutation was attempted or published.

The sequential-snapshot/cursor hypothesis was checked host-neutrally through the
production native runtime: publish HTML/CSS, patch CSS, patch HTML, save/reload, then
compare both exact bodies, parent chain and selected/published head. The earlier CSS
edit survives the later HTML snapshot. A historical read cursor retains its old
source; using it with the new exact member is rejected. This is covered by
`shared HTML: sequential snapshots and stale source cursors`, not evidence that the
reported Windows run behaved identically. The existing shared HTML and native HTML
tool checks also pass. Source/write UI behavior checks pass before their unrelated
stale asset-key assertions; exact-action race checks pass. No Office/VSTO validation.

Next evidence: export this chat's accepted model responses, tool results and
trajectory/publication records with the build version. Correlate the claimed
`index.html`/CSS operations, exact workspace head and delivered UI revision. Keep
model narrative, saved file bytes and rendered appearance separate; do not close
the incident based on prompt changes or a scripted successful save.

## HTML run-change attribution can disappear during snapshot reload — 2026-10-13

**Corrected host-neutrally / HTML publication and RunChangesService owners.** New
HTML snapshots previously reached publication without `RunId`/`SourceMessageId`;
later chat linking only filled the mutable projection. The next preparation
reloaded the incomplete retained metadata. The old linker recognized only
`rnassistant.htmlWorkspaceMutation`, omitting patches and archived activity bodies.

A focused diagnostic with two successful native patches (CSS then HTML), save and
reload preserved both actual file edits but produced zero run-change entries where
two were expected. This explains a possible missing change card, not the reported
absence of edits in the latest artifact; that incident remains open.

`HtmlWorkspacePublication.ReadBack` now retains the exact execution run and matching
activity before publication. Matching uses run/step/call/tool identity. Relinking
consumes retained attribution and no longer infers it from result JSON. Existing
snapshots and no-ops keep their original attribution; old missing metadata is not
backfilled. The production conversation regression covers CSS → HTML patches,
full-run and per-call diffs, archived activity bodies, restart, exact before/after
source and a later no-op that must not claim the earlier revisions. Canonical scope
is in [Artifact Library](../artifact-library.md#implemented-shared-html-publication--2026-09-08).
Validation: `shared HTML:` (6), `html tools:` (6), `run changes:` (3), and both
canonical HTML resource-reference/archival storage checks passed; the strengthened
conversation regression explicitly verifies the later no-op's effect evidence.
Windows/Office/WebView2 delivery remains unqualified; no Office/VSTO checks.

## Repeated narration during capability preparation — 2026-10-13

**Host-neutral correction implemented; target-model quality and incident attribution
remain open / model prompt + Core context owners.** Photos from
`v16.1.0-dev / 921c504c` show repeated near-identical narration during capability
loading. The later photo distinguishes three targets: the
`common.html_workspace_authoring` skill, then the `common.html_workspace_read`
and `common.html_workspace_write_file` tool schemas. These are different
`common.capabilities_read` requests; their completed labels prove loading, not
execution of the named HTML tools. The reporter confirms that the repetition
survives completion and reopening the chat.

Code inspection supports separate preparation steps: a skill loads instructions
without admitting named tools, and exact schemas become callable at the next
model-step boundary. `ConversationKernelAdapter` replaces `_stepMessage` from
each accepted response; the UI groups by StepId and displays that step's message.
It does not automatically copy an earlier message when admitting a schema. This
supersedes the initial hypothesis of repeatedly reading one skill. The unchanged
three-identical-results guard does not combine different capability targets, and
removing no-call `continue` does not establish a fix for repeated narration.

Prompt review found concrete pressure toward redundant narration: the old default
and schema requested one or two sentences for every tool response. Prompt schema
41 now shares one `ModelProtocolWire.MessageGuidance` across defaults, schema and
repair: a brief initial approach, then only useful changes in findings, decisions,
uncertainty, blockers or stage. Routine preparation and Task List note updates can
use `message=""`; known independent missing schema reads can be batched. Comment
frequency is independent of calls and note updates. Existing saved-prompt migration
retains its recovery copy. No timer, text classifier or extra model call was added.

The context review also reproduced a retention gap: completed-operation and
repeated-read folding discarded the first accepted call's narration. The compiler
now retains nonempty narration separately with its original message identity and
assistant provenance, within the same context budget. Externalized call headers
retain the exact accepted text without hydrating large arguments; full-body
hydration verifies agreement. Missing narration metadata is explicitly incompatible,
not inferred from old placeholders. Canonical bodies and history remain unchanged.
Existing Task List notes carry current decisions, their basis and remaining
dependencies; compaction preserves uncertainty, user corrections and unresolved
conflicts. Assistant assessments cannot become observations or user decisions.
There is no second durable memory store. See the
[canonical context contract](../conversation-protocol.md#conversation-context).

Host-neutral evidence covers folded mutations/reads, latest-call preservation,
archived payloads and clone integrity, repeated compaction and restart across all
three result roles, rejected source-kind promotion, prompt/schema/repair alignment,
and UI rendering of one comment with three distinct calls. Scripted compaction
checks transport and provenance, not a real model's summary quality. Earlier UI
checks also passed against exact old Git sources. No incident event stream was
supplied: accepted messages and step/call correlations remain needed to attribute
every displayed copy. Repeated-comment rate and continuity still need a controlled
run on the reported DeepSeek model. Windows/Office/WebView2 qualification and the
photographed incident remain open; no Office/VSTO validation ran.

## Resources, links and artifacts review — 2026-10-12

Five P2 findings reproduced against `921c504c`, fixed host-neutral on 2026-10-13.
Original reproductions and corrections by owner:

- **Prompt working set / `ChatResourcePromptIndex`:** only HTML revisions are
  collapsed before constructing semantic targets. Fourteen normal saves of one
  Markdown resource produce twelve advertised targets, eleven of which fail with
  `resource_target_not_found`; discovery resolves only the current document head.
  Historical snapshots consume the manifest limit and displace other resources.
  Fixed: collapse observed revisions by working-set identity before prompt limits,
  preserving independent same-title resources, detach and exact historical access.
- **Artifact transfer / `DocumentArtifactStore.ImportOriginal`:** PDF copy/import
  stores the original bytes but changes its attachment kind to `file` and retains
  no extraction or page metadata. The same PDF through ordinary attachment
  ingestion advertises `metadata,text,media`; its independent transfer copy exposes
  only `metadata`, and an explicit text read fails. Fixed: shared attachment
  inspection retains text/media/page metadata and bounded extraction warnings.
  Copy/restart coverage also caught MIME-driven UTF-8 hydration of raw DOCX/encoded
  text; originals now remain metadata-only until their resource view is read.
- **Semantic search / `ChatArtifactResourceProvider.Search`:** metadata matches
  concatenate artifact IDs and raw `MetadataJson` into snippets. A normal title
  search exposes `artifact_md_*` and `documentId`; the model result projector
  preserves that snippet. Existing `artifacts: prompt uses bounded working set`
  failed its runtime-metadata exclusion assertion (expected 0, actual 1). Fixed:
  explicitly project public searchable metadata; arbitrary user content remains data.
- **Resource descriptors / `ChatArtifactResourceProvider.HasTextHint`:** authored
  JSON uses `ChatArtifactKinds.File`, absent from the retained-text classification.
  Discovery advertises `metadata,raw` for an imported JSON whose explicit/default
  text read succeeds with the exact body. This is incorrect discovery guidance,
  not lost JSON bytes. Fixed: advertise authored JSON/text file views from retained
  metadata without classifying opaque originals as text.
- **Artifact transfer / `ArtifactCatalogService.Import` and `SafeName`:** filename
  truncation runs before extension dispatch. A valid HTML project with a
  180-character title exports a 193-character `*.rna-html.zip` filename; copying
  it truncates off the suffix and successfully publishes an `attachment` instead
  of an editable `html_workspace`. Fixed: bound export/import filenames while
  preserving the extension; the 200-character project title round-trips independently.

Fix validation: isolated source archive of `921c504c` plus these resource changes:
`artifact` 38/38, `attachments:` 27/27, `resources:` 29/29, `shared Markdown:` 4/4.
The initial working-tree build encountered concurrent protocol edits and stale
protocol tests; those edits were preserved and excluded from this validation.
The focused suites cover copy/restart, exact bytes/extraction, media descriptors,
opaque/empty originals, extraction bounds, public search snippets, long filenames,
14 Markdown/Plan revisions, same-title identities and detach. This evidence does
not qualify the combined parallel changes or real Windows/Office/WebView2 behavior.

Original review validation: one host-neutral Harness build, then focused `--no-build` slices:
`resources:` 29/29, `resource cutover:` 36/39, `artifact` 35/36,
`attachments:` 27/27, `context continuity:` 10/10, `storage: CAS` 7/7,
`storage: html` 7/7, and `shared context:` 2/2. Filters overlap; these are execution
counts, not distinct-test coverage. The three cutover failures are the already
recorded [baseline failures](#baseline-checks-isolated-during-continuity-work--2026-10-01):
old copied-workspace restore and the two unexpected mutable-settings load counts.
They do not establish replacement of retained prompt bodies by current settings.

Eight selected web suites pass, including actual Chromium image decoding/layout
with installed Chrome. `artifact-library-projection` still fails its obsolete
`app-chat-session.js` cache-key assertion. A temporary isolated probe using the
built production owners reproduces the five cases above without model HTTP or
user data. No new durable-byte loss was observed in these scenarios; no full-suite,
real-model or Windows/Office/WebView2 qualification is claimed.

## Chat transcript review — 2026-10-12

- **Fixed host-neutral send visibility — 2026-10-13 / web inbox:** the actual Send
  button reproduced an offscreen echo after manual scroll; matching inbox revisions
  also incorrectly removed receipts before their exact history message arrived.
  Explicit submission reveals its bubble, later updates preserve manual scrolling,
  and an empty queue no longer discards an unresolved echo. Chromium covers both
  Steer and Queue through real send/state/render handlers with controlled replies.
- **Fixed host-neutral removal receipts — 2026-10-15 / inbox projection owner:** previously snapshots omitted
  both applied and removed inputs. Removal from another window cannot be distinguished
  from history lag by absence alone; a retained echo needs an explicit terminal
  receipt to resolve that case. Reproduced again on 2026-10-15. A local variant also
  reproduces: a push exposes a pending input, its removal succeeds, then the older
  submit acknowledgement arrives. `submitInboxMessage` reinserts `acceptedInput`
  before `applyChatInbox` rejects the stale snapshot. The bubble returns even though
  the runtime queue is empty; polling then repeatedly requests history for an input
  that will never appear. Bounded terminal receipts and the shared revision reducer
  now resolve both cases; see the confirmation/input review above.
- **Open older-page refresh / web history + chat projection owners:** code inspection
  shows full `getChatState`/push snapshots still carry the latest 80 messages. If a
  reader has loaded earlier pages, such a snapshot can remove the visible anchor
  even though streaming and prepend now preserve scrolling within the loaded
  window. A separate change must refresh the requested revision-bound history
  window; retaining an unverified prefix across edits/deletions is not sufficient.
  Verify a growing run with more than 240 messages, reading an older page, concurrent
  history edits and explicit return to latest. This is not established as the cause
  of the reported incident.
- **Open Windows evidence / typed inbox receipt + WebView presentation:** local
  browser tests cover immediate pending bubbles, exact-ID acknowledgement handoff,
  steer segment order, editor focus and free/follow scrolling. Controller receipt
  delivery and real Office/WebView2 behavior still need Windows qualification.

## HTML resource links and short-source report — 2026-10-12

- **Fixed host-neutral / ChatResourceReferenceService:** message re-linking removed
  every non-user HTML reference before reconstructing only inline
  `rnassistant.htmlWorkspaceMutation` results. Member reads, patch results and
  archived activity bodies therefore lost their exact links. Re-linking now
  preserves runtime refs and only adds missing mutation links. The new regression
  fails before the fix and passes after it, including repeated linking and replay.
- **Open incident correlation / HTML resources:** the reported source reduced to
  nine characters has no exact remaining text or trajectory. A 32,009-character
  regression checks the final nine-character page, partial evidence, full source
  after patch/save/reload and the original historical snapshot. These all remain
  intact; this does not establish the cause of the user's short-source incident.
  Windows/Office/WebView2 qualification was not run.
- **Open test fixture drift / web tests owner:** `html-workspace-source` passes
  its eight behavioral checks, then fails its old `app-chat-session.js` cache-key
  assertion. HEAD already delivers `closed-document-20261012-1`; the fixture still
  expects `office-chat-20260930-4`. The complete suite is not green. Focused HTML
  storage (7), replacement guard (1) and chat resource cards (3) pass.

## Attachment input review — 2026-10-12

- **Fixed host-neutral 2026-10-13 / resource upload owner:** a new photo reports
  `RESOURCE_UPLOAD_FAILED: 503` for `main.part_001.js`; the reporter estimates
  3 MB. Inspection of the pinned WebView2 SDK `1.0.2903.40` confirms that
  `COMStreamWrapper.Read` throws `NotImplementedException` for nonzero buffer
  offsets. Uploads passed their accumulated offset directly, failing at the
  second 256 KiB chunk or an earlier partial read. Reads now use a bounded 64 KiB
  scratch buffer at offset zero, then copy into the reserved body. Unexpected
  WebView response failures retain exception diagnostics and return typed JSON
  instead of an empty 503. A regression fails before the fix; all five upload
  checks pass after it, including exact bytes for 3 MiB + 17 with full/partial
  reads, invalid lengths, cancellation and lease cleanup. JS transport is 9/9.
  Harness evidence uses isolated baseline `4a2814d3` plus this fix because the
  working tree's unrelated arsenal edits duplicate `AgentArsenalProjection` in
  Compile items and lack `GetAgentArsenal` in the bridge test stub. Current-tree
  integration and real Windows/Office/WebView2 delivery remain unqualified.
- **Open Windows evidence / resource upload owner:** the shared browser writer
  now posts bounded `ArrayBuffer` chunks instead of Blob/File-backed bodies, which
  avoids relying on WebView2's reported missing request-content path. Chromium
  with a controlled bridge passes CSS picker/drop/paste, visible failures and
  chat-switch isolation; transport checks cover exact bytes and cancellation.
  This does not reproduce or qualify the user's Windows/Office/WebView2 failure.
- **Open test fixture drift / web tests owner:** `artifact-commit-projection`
  fails on its old messages cache key, and `tool-package-actions` on old
  tool/chat cache keys after their behavioral assertions pass. These expectations
  already disagree with HEAD. `prompt-review` also lacks the accent dependency
  used by the current settings form, so it stops before upload coverage. The
  attachment fix updates shared-upload body mocks, without changing those
  unrelated assertions or the settings fixture; these three suites are not green.
  S2b.7 recheck (2026-11-02): after loading the real ConversationState dependency,
  `artifact-commit-projection` passes four UI scenarios, then fails on obsolete
  `_conversationStore.Save(session)` / publication order source markers. They are
  also absent in committed `fa6f2c6a`; this is not evidence of a new UI regression.
- **Open browser-demo transport / MockDemo owner:** `MockBridgeScript` forwards
  bridge controls, but `MockDemoServer` does not serve the internal resource
  data-plane route. A browser demo upload therefore cannot exercise real chunk
  delivery even when its begin control succeeds. Add an explicit demo-only
  transport to the existing router before treating that demo as upload evidence;
  do not weaken production lease/origin checks or add a second ingestion owner.

## VBA context recovery review — 2026-10-12

- **Fixed host-neutral / VBA recovery:** an omitted-source whole-module write
  correctly refused dispatch, but its recovery appended 8K source characters
  from each end. At 24K context this mandatory error overflowed the message budget
  (20,243 vs 19,400 tokens), preventing the next model call. Large/truncated source
  now yields the semantic target and refresh policy without synthetic source/diff.
  The production-run scripted regression passes refusal → line read → patch with
  unrelated source preserved. Complete small-source recovery remains covered.
- **Open incident correlation / Office runtime:** the reported inability to reach
  or edit a macro has no exact error/trajectory yet. The reproduced budget defect
  is a possible cause, not proof of the user's original failure. The same fixture
  at 16K cannot admit even its mandatory prompts/causal frames (15,159 vs 11,550
  tokens); this is separate context headroom, not lost VBA access. Real model and
  Windows/Office behavior remain unqualified.
- **Open expectation drift / catalog Harness owner:** the R61 inventory differs
  for unchanged `common.html_data_bind`, `common.plan_doc_save`,
  `common.questions_ask`, `common.resources_read`, `common.task_list_set`,
  `excel.find_cells` and `excel.replace_cells`. Only the three descriptors changed
  by this review were updated in the baseline. The separate `tools: prompt
  metadata is model-friendly` test expects an obsolete flat HTML bind schema.
  These checks are not green; review their current contracts separately instead
  of refreshing unrelated expectations as part of the VBA fix.

## Harness follow-up review — 2026-10-05

**Update 2026-10-07:** the three P2 defects below are fixed: unrelated effects do
not release failed calls, Excel snapshot reads receive cancellation, and shared
Core working-set selection skips oversized optional receipts while retaining
unknown effects and unresolved current-run recovery. Core/Office use closed model
envelopes for resources, workspace file mutations and Excel/native VBA. Remaining
family projection work is explicitly tracked in `MIGRATION_MAP`; real Office
cancellation latency and photographed end-to-end reproduction remain open.

Current-code follow-up to the 2026-10-01 continuity audit; its original compiler,
claim-generation and skill-retention findings are not all still-open defects.
Detailed contracts, evidence and public harness comparison are in the
[system review](../conversation-protocol.md#системное-ревью-harness--2026-10-05).

- **P2 / Core recovery:** a `Replan` failure without `ResourceIdentity` is cleared
  by an unrelated verified mutation. A host-neutral probe observes the same
  invalid read rejected before a Task List effect and allowed after it. Retain
  the failure until relevant recovery or corrected arguments; do not reset it
  merely because some state changed. Owner: `AgentProgressTracker`.
- **P2 / Office read cancellation:** snapshot search calls `CaptureSearch` with
  `CancellationToken.None`; its per-cell cancellation checks cannot observe run
  cancellation. Thread the operation token through Gateway/provider reads. This
  proves a cancellation gap, not the duration or cause of the photographed hang.
  Owner: Resource Gateway / Excel search; real Office latency remains open.
- **P2 / context retention:** archived operation receipts use optional residual
  budget and stop selection at the first oversized receipt. With budget 4000,
  a long newest diagnostic prevented an older short receipt from being selected
  (0 vs 1 in the probe). No durable facts were lost. Pin bounded unresolved-effect
  metadata, select remaining receipts within budget and report omissions.
  Owner: `ContextWorkingSet` / context compiler.
- **Projection contract risk:** generic `data` has no closed metadata boundary.
  A synthetic nested hash survives the generic path; this is not evidence that
  the current Excel chart producer emits that field. The concrete nested VBA
  error-string leak is addressed in the photo follow-up below. Prefer explicit
  metadata projection while preserving arbitrary business data, not recursive
  removal by property name. Owner: model projection / domain result producers.

Validation: existing `context continuity:` 8/8 without rebuild; a temporary
host-neutral probe against the existing Harness assembly, no model HTTP and no
Office/VSTO validation. These issues are recorded, not fixed by this review.

## Workspace CLI false completion with local Qwen — 2026-10-04

Owner: shared agent completion contract and CLI acceptance evidence (M4–M5).
A real `rna-qwen35-9b-32k` creation run returned `model_done` and described
`index.html`, `styles.css` and `app.js`, but had zero tool calls and left the
workspace empty. In a controlled repair run, the model read the broken files
then returned `model_done` with zero writes while the defect remained. Its final
message ended mid-sentence. The kernel's `ToolCounts` and the file authority
correctly showed no effect; no file artifact was committed from the model's words.

Explicit feedback produced three verified creates and three reads, and a later
narrow repair produced a verified patch plus read-back. External Chromium checks
passed on the repaired app. The CLI now offers opt-in `--expect-files`,
`--min-reads` and `--min-writes` postconditions. The contract is persisted before
dispatch; assessment counts current complete file-read evidence and verified
changed file effects, not generic tool success. Scripted CLI failure and pass
runs confirmed the exit code and persisted inspection state; earlier live Qwen
runs exercised the shallower postcheck. A scripted confirmed delete after an
external edit preserved the file and failed the minimum-change contract despite
the model's `done`. Tasks without those conditions still
expose unverified `model_done`, and the conditions do not grade file content or
browser behavior. Autonomous completion reliability remains open.

A fresh local-Qwen run after the persisted contract change failed the complete
three-file task twice: first by repeatedly reading missing files, then by batching
mutations despite ten protocol repairs. Narrow single-file turns did create all
three files, but source inspection found a missing form/list and incorrect JS
delete/localStorage behavior; attempted agent repair made no write. The shallow
file/count contract passed those narrow turns but did not certify the app. This
keeps M5 browser verification and agent repair acceptance open.

The development CLI now has isolated `web.verify` and an opt-in
`--require-web-verify` acceptance condition. A successful browser smoke retains
exact file evidence; a later file mutation or observed external edit makes that
verification stale at completion. Scripted verify/repair and stale-check cases
passed, and local Qwen completed one real read/patch/read/verify repair after the
user supplied the precise DOM-ID diagnosis. The initial Qwen request still asked
for input despite accessible files, and its next turn stalled after reads and
failed verification. This does not close autonomous diagnosis, functional browser
assertions or the original multi-file task risk.
An advisory DOM-ID hint was added to a failed browser result and exposed in the
top-level tool message. Two fresh Qwen attempts still repeated either the failed
verification or a patch without accepted source evidence; the no-progress guard
stopped both without writes. The hint improves diagnosis for a human or another
model, but it is not evidence that this local model repairs autonomously.

The independent CSV dashboard grader now checks functional browser behavior
outside the writable workspace. A fresh local-Qwen task again returned `done`
without tool calls; CLI acceptance rejected it. One feedback turn produced three
files and a passing browser smoke, but the grader found broken export and invalid/
empty CSV handling (8/11 assertions passed). A second feedback turn made no
change and falsely claimed all three issues fixed. This reproduces the risk with
an independent functional oracle; model completion still cannot certify the app.

A same-task comparison on the current CLI source found Gemma 4 12B produced three
files and 10/11 browser behaviors, while Qwen 3.5 9B again returned `done` with
no tool calls. Both failed the explicit read-back/verification contract. A Gemma
feature follow-up exposed a separate CLI projection defect: the persisted failed
`web.verify` result was correct, but its current-turn model-request body was null.
The CLI projection now materializes the exact execution result, with a scripted
read/error regression. This removes one cause of blind completion; a fresh Gemma
run still skipped read-back and failed independent invalid-CSV behavior. Agent
completion and two-phase functional acceptance remain open.

## Cloud Gemma v6 protocol mismatch — 2026-10-04

Owner: Ollama OpenAI-compatible endpoint/model profile and ModelProtocol
qualification. `gemma4:cloud` through Ollama 0.35.0 returned Markdown-fenced,
wrong-shaped JSON to a strict `json_schema` request and to the full CLI task in
explicit `json_object` mode. Both fresh CLI runs exhausted ten format attempts
before any tool call or file effect. A simple `json_object` greeting did return
valid v6, so the failure is prompt/task dependent. CLI response mode is now an
explicit saved setting for controlled comparison; it does not relax v6 parsing.
Do not use this tag as a strong reference until the exact full-task protocol
probe succeeds. The local Gemma 12B evidence remains separate.

## Offline managed dependency closure — 2026-10-02

Owner: local packages and host delivery targets. The Windows photos show
`Microsoft.Data.Sqlite` and `SQLitePCLRaw.core` missing at runtime. Host-neutral
inspection found mismatched SQLite strong-name versions and a NativeHost portable
manifest without the four SQLite DLLs. The pinned packages and manifest are now
aligned. A full local assembly-reference audit found no missing non-framework DLL
in the Office or JS worker outputs, but found older worker `System.Memory`,
`System.Buffers` and `Unsafe` versions than the host copied beside it. Worker
references and generated redirects now match Core. Desktop/VSTO targets explicitly
copy the full managed and architecture-matched native closure. Local copy targets
and package integrity passed; exact Windows Desktop, VSTO and NativeHost loading
remain open evidence. The portable `lib/` relocation and x64/x86 VBA DLL search
also require an exact Windows/Office load check with rebuilt macro add-ins;
host-neutral publisher checks establish file placement only.

## Local-data reset and active WebView profile — 2026-10-02

Owner: Core storage paths and Office controller lifecycle. The Windows log shows
`ClearRuntimeData` deleting durable roots before failing to remove the open
`webview/EXCEL` profile; the surviving controller then reported a truncated
resource journal from its stale in-memory projection. The reset now validates
durable roots first, leaves the active WebView profile alone, and invalidates chat,
document-authority and resource caches after a successful explicit clear. Focused
host-neutral checks cover a late invalid root and fresh resource reads after reset.
Exact Windows/WebView2 behavior remains unverified. A filesystem failure during
deletion of a durable root can still leave a partial reset and must be reported as
an error; no automatic replay or silent recovery is permitted.

## HTML patch `replace` mismatch — 2026-10-02

Owner: Core text patch engine and HTML workspace tools. The photo shows a
two-hunk patch for `app.js`; the second `find` is CSS-shaped and returns
`text_patch_not_found`. No write occurred. The user's exact workspace source is
unavailable, so the photo alone does not establish whether that anchor belongs
to another file or differs from current source.

Host-neutral code review found a separate reproducible failure: when `find`
contains normalized newlines and source mixes LF/CRLF, fallback matching could
miss a present span. It now maps newline-equivalent matches back to original
source offsets. A missing exact anchor found in another workspace file reports
that path, while retaining the atomic no-write failure. The focused HTML patch
harness passes; the photographed Windows/model trajectory remains unverified.

## HTML editing memory growth — 2026-10-02

Owner: HTML navigation/source projection and WebView editor.
The user reports progressive slowdown after many HTML revisions in a long chat.
Code inspection and focused checks reproduce eager ancestor-body hydration and
full source replacements accumulating in CodeMirror undo history, including its
hidden editor. Empty source-cache entries also had no count limit.

Navigation now carries at most 20 metadata summaries; restart hydrates only the
active aggregate and restore reads its exact source on demand. CodeMirror clears
history on programmatic source/document changes, retains local typing undo, and
releases its hidden buffer in Preview. Source caching is capped at 200 files and
3 million characters. Preview comparisons avoid another serialized source copy;
an already cleared iframe is not navigated again on every edit render.

Targeted storage/shared HTML checks and a real Chromium/CodeMirror stress case
cover 160 large source replacements, local undo, source cleanup and narrow-panel
layout. This is not a memory profile or qualification of the reported Windows
session. Exact Windows/WebView2 long-chat evidence remains open. Full library
metadata enumeration and authority-journal startup still scale with history;
metadata pagination remains a separate Resource/Library owner task.

## Chat navigation and startup freezes — 2026-10-02

Owner: WebView navigation/bridge, controller startup and ChatStore headers.
The user reports the whole UI freezing during chat creation/selection and Office
application changes. The supplied October 1 log photo shows roughly 300–500 ms
warm header/catalog scans with zero full/incremental header replays, about 4,600
CAS references across 18 chats, and roughly two seconds for init versus 64 ms for
its WebView render. Model `headersWait` also reaches tens of seconds; those network
waits do not establish a blocked UI thread or justify changing model/context limits.

Code inspection confirmed synchronous chat creation/document navigation in bridge
UI callbacks, a full interrupted-run scan in the controller constructor, and a
filesystem metadata probe for every CAS reference on every catalog read. Rapid
selections could race exclusive host rebinding: the newer request failed busy
while the older successful response was discarded. Focus events were truthy
`force` arguments and bypassed the active-send polling guard.

The implementation now serializes navigation and init, drains catalog sync,
coalesces not-yet-dispatched selections and applies each committed binding before
the next request. Composer submission is paused during the transition. Navigation
and Office coordinator dispatch leave the UI callback; startup recovery is lazy,
single-execution and precedes chat reads/writes. Catalog size reporting shares a
fresh prefix-directory metadata snapshot per listing, rechecks misses for concurrent
publication and never reuses that snapshot as read/mutation/GC authority. Slow
navigation now reaches the runtime log as `kind=chatNavigation`; recovery has its
own timing. No event/CAS data or request limits were removed or relaxed.

The October 2 log also shows `EnsureHostSwitchReady` rejecting every Office panel
chat selection while a run is active. The coordinator now permits selection and
creation within the currently bound document while preserving the run's original
chat; it still requires the run to finish before rebinding to another document.
This host path needs an exact Windows/Office check.

Focused Node checks cover switching/creation/init races, failed-next-switch recovery,
focus polling, history paging and run revision ordering. Host-neutral harness checks
cover caller-context isolation, coordinator rebinding, cancellation responsiveness,
typed document dispatch, header cache integrity, CAS deletion/restoration and late
publication, plus interrupted-run recovery. Controller construction/lazy wiring is
source-reviewed: the bridge harness uses a controller stub, so it does not qualify
the production controller or Office adapter.

Remaining evidence: repeat cold start, rapid chat creation/selection and Excel ↔
Word/Outlook activation on the exact Windows/Office/WebView2 build with the same
history. Record recovery, header/catalog, bridge/render and COM/modal delays. Cold
full replay and persistence lock waits remain possible. Desktop `MainForm` also
marshals callbacks back to its UI thread and `AttachTarget` selects the requested
chat synchronously before replacing the pane; a separate Desktop attach slice is
still needed. No measured Windows speedup or complete freeze resolution is claimed.

Panel/model follow-up: model/mode/reasoning persistence and projection also ran in
the bridge UI callback; the closed model picker rebuilt every menu item on composer
updates, and foreground activity events rebuilt the transcript individually.
These paths now use worker dispatch, lazy/cached picker DOM and one render per
animation frame. The duplicate hidden model select and its canvas width measurement
are removed. Hidden settings model tables are not rendered from the chat tab.

Model discovery could hold exclusive host rebinding until its 30-second HTTP timeout,
close its own picker while loading, and use an unsaved settings-form API key from the
chat picker. Discovery is now single-flight and cancellable through the HTTP token;
navigation drains both discovery and its cancellation acknowledgement, plus accepted
chat preference writes. Late results cannot replace a new binding's catalog; init and
settings publication invalidate it. Different-URL/explicit-key catalog previews no
longer persist capabilities to the current server's settings. Leaving settings also
discards their preview catalog; the chat picker can reload after cancellation without
reopening. Regression review covers a failed cancellation acknowledgement as well:
the original request must still drain before navigation. This does not identify
the user's unspecified model error as a context overflow or justify reducing limits.

Node regression checks cover a 500-model catalog without hidden DOM work, cancellation
races and stale binding replies, preference/navigation ordering, and 100 foreground
activities coalesced without lost events. Four targeted host-neutral checks pass:
catalog cancellation releases binding, navigation/model controls leave the caller
context, bound session identity, and per-chat model isolation. These were run against
an isolated HEAD archive plus this slice because unrelated in-flight kernel changes
prevented the shared harness from compiling. Production controller/HTTP wiring is
source-reviewed; the harness controller remains a stub. Desktop also synchronously
discovers Outlook mailboxes on its minute timer, before its foreground-focus guard;
that COM wait and attach preparation still require a separate Desktop owner change
and Windows timing evidence.

Large-chat follow-up (2026-10-02): a 30–50 MiB JSONL file does not cross the
bridge whole; the initial message page is 80 items. A rebuildable per-chat SQLite
projection now holds header state and normalized message/artifact rows. The first
index build still validates the entire event stream on a bridge worker, with a
chat-list loading indicator; subsequent reads check an exact tail cursor, read
only validated suffixes and query history pages by ordinal. JSONL remains the
authority and the explicit CAS health audit detects/repairs a divergent index.
Scalar preference writes avoid a full message diff; generic aggregate writes
still compare all messages. The earlier 16-million-character in-memory cache,
document-scoped write locks, bound selection shell, deferred chat detail and
bounded UI projection remain in place. Temporary synthetic 30/50 MiB fixtures
with 6,000 messages and nine HTML revisions show index build 1.23/1.27 s,
indexed cold load 0.34/0.26 s, warm load 16/24 ms and generic save 0.23/0.29 s
on this host. These are host-neutral synthetic measurements; the reported chat
and Windows/WebView2 delivery have not been measured. First conversion, packaging
of `winsqlite3.dll` from Windows, and real cross-tab responsiveness remain open
evidence. See [the storage contract](../session-events.md) and
[ADR-0012](../decisions/ADR-0012-chat-sqlite-projection.md).

## Agent continuity and deterministic read loops — 2026-10-01

P1 incident evidence remains open; shared host-neutral fixes are implemented.
Owner: Conversation/model context, Core kernel and Resource Gateway.
The additional two Windows photos show the same `resources_read` path rejection
repeated for minutes, followed by an explanation naming a different error. Five
host-neutral probes established pre-fix defects independent of model quality:
the compiler replaces an original failed read with `resource_evidence_unavailable`
in all three result roles; unrelated tool admission drops a resource claim;
folded mutation provenance becomes assistant interpretation at compaction;
compaction notices disappear; six identical failed calls dispatch until the test's
iteration limit. The shared compiler/progress/working-set corrections now cover
these mechanisms, with exact terminal facts retained independently of source bodies.

Follow-up (2026-10-02): the first progress guard ended the whole run on a duplicate
failure or a second source conflict, preventing the model from acting on recovery.
Rejections now return explicit non-dispatch feedback and allow another tool or
corrected input; only three consecutive responses consisting entirely of rejected
calls stop the loop. A compact archived mutation receipt also lost its semantic
target when dropping data. Targets now survive separately from historical source
bodies, with unchanged success/no-op/error/unknown effect distinctions. These
paths are covered host-neutral; they do not close the original live incident.

Cross-turn follow-up (2026-10-02): a new user message previously reset optional
callable schemas to core even when the same chat retained exact accepted admissions.
The next turn now reuses unchanged, retained admissions within its request budget;
edited/cleared history, descriptor drift and budget overflow return to core.
Complete current skill/resource bodies already follow history/CAS and working-set
selection, so their actual inclusion still needs the exact next-request trace.
Focused host-neutral tool-pack checks cover carryover, drift, history edit and
budget fallback. Live Windows/model evidence remains open.

The [canonical analysis and ordered implementation plan](../conversation-protocol.md#agent-continuity-audit--2026-10-01)
separates operation facts from observation freshness, keeps typed provenance through
compaction and uses existing typed recovery for bounded progress. The
[tool audit](../tool-library.md#tool-ergonomics-audit--2026-10-01) covers current
schemas, contradictory guidance, result contracts and merge/split decisions.
Do not add another per-tool reread prompt as the primary remedy. Original accepted
calls/next-request bytes and exact Windows/Office/WebView2/model evidence remain
needed to attribute and close each photographed incident. Host-neutral passes do
not establish live provider or target-model behavior.

## HTML read presentation and premature completion — 2026-10-02

P1 — task continuity/completion; P2 — read presentation. Owners: Conversation/model
context, Task List/completion policy, transcript/UI presentation. Ниже сохранён
исходный аудит до исправления; реализованный follow-up и открытые границы — в конце
раздела. Исходный Windows-инцидент не закрыт.
На фото счётчики HTML/CSS показывают **символы**, не строки. В видимой части run
есть изменение `styles.css`, после которого модель утверждает также исправление
`app.js` и работу взаимодействий. Exact build, полный event stream и отправленные
model requests отсутствуют; нельзя доказать причину этого конкретного финала или
что отсутствующий в показанном участке вызов никогда не выполнялся.

Подтверждённые до исправления механизмы и границы:

1. **Подпись зависит от хранения тела.**
   [RuntimePayloadService.ExternalizeActivity](../../src/RNAssistant.Core/Storage/RuntimePayloadService.cs)
   при `DataJson.Length > 8192` сохраняет результат в CAS и обнуляет `DataJson`.
   Это происходит в `ChatStore.SaveInternal` до отчёта UI.
   [ChatCloneService](../../src/RNAssistant.Office/Services/ChatCloneService.cs)
   не передаёт runtime payload reference в bridge; отдельной краткой сводки нет.
   [activityResultCaption](../../web/js/app-agent-activity.js) читает только
   `DataJson`, дополнительно отказывается разбирать JSON длиннее 32768 символов.
   В обоих случаях успешный read получает общую подпись «Прочитано».
   [ToolResultPresentationService.Read](../../src/RNAssistant.Office/Services/ToolResultPresentationService.cs)
   также использует только `activity.DataJson`: раскрытие архивированного read
   не восстанавливает тело. Наличие файла/байтов в CAS не означает наличие preview.
   Это presentation defect; model result хранится отдельным protocol message,
   который `ModelContextCompiler` гидратирует независимо. Подпись не доказывает
   ни потерю, ни доставку тела модели.
2. **Завершение ответа не проверяет исполнение всей задачи.**
   [EvaluateFinalResponse](../../src/RNAssistant.Office/Services/ConversationKernelAdapter.Store.cs)
   возвращает `Complete`, если активного Task List нет. Список необязателен.
   При его наличии проверяется факт закрытия, а
   [TaskListService.Close](../../src/RNAssistant.Core/Services/TaskListService.cs)
   принимает model-authored `status=completed` без связи шага с mutation/read-back
   evidence. Поэтому один успешный CSS patch и финал с утверждением о двух файлах
   допустимы для runtime. Это gap семантической проверки, а не ошибка wire parser:
   `Completed` корректно означает конец run, не доказанную полноту deliverables.
3. **Точный остаток работы не закреплён после compaction.**
   `ConversationPromptComposer` включает для Task List только discovery entry
   через `ChatResourcePromptIndex`, с общим бюджетом индекса 192–600 tokens.
   Цель/шаги/статусы отдельной обязательной проекцией не передаются.
   [ContextWorkingSet](../../src/RNAssistant.Core/Services/ContextWorkingSet.cs)
   восстанавливает source/resource/capability bodies, но не гарантирует восстановление
   последнего `task_list_set` с полным списком. После ухода результата в compacted
   prefix остаются summary claims и возможность повторного чтения ресурса.
   Это риск пропуска этапов, не доказательство потери списка в исходном run.
4. **Остались противоречия инструкций.** В
   [AppSettings](../../src/RNAssistant.Core/Models/AppSettings.cs) основной tool
   prompt сохраняет admission через compaction, а `ContextCompactionPrompt`
   требует повторный `capabilities_read` и новое admission. Runtime notice самого
   compactor тоже говорит, что повторное admission не требуется. Основной workflow
   разрешает при блокере оставить список открытым и сообщить о блокере через final,
   но completion gate и `RUNTIME_CONTINUE` запрещают любой final с открытым списком;
   два последовательных final дают `task_list_open`. У Task List есть blocked step,
   но закрыть его можно только как completed/cancelled/superseded. Дополнительно
   `RUNTIME_CONTEXT.document.artifacts` советует Plan для complex task, тогда как
   основной prompt ограничивает отдельный Plan запросом пользователя/нуждой в design
   artifact. Исправление только одной строки системного промпта эти слои не согласует.
5. **Большое source read может оборвать продолжение.**
   `ResourceReadToolHandler` читает source целиком; `offset/limit` допустимы только
   для table/records, `section` — для Markdown. Gateway whole-read bound —
   2,000,000 символов, а доставка ограничена меньшим фактическим request budget.
   `ModelContextCompiler` может выбросить `PromptBudgetExceededException` с
   `CanCompact=false` для одного большого complete source. Это честный отказ,
   но модель не получает следующего шага для выбора меньшего фрагмента.
   Поиск даёт snippet targets, однако штатного запроса диапазона строк HTML/JS нет.
   Связанный large-resource gap уже есть в [BACKLOG](BACKLOG.md#large-resource-working-set-and-compacted-action-memory--2026-09-29).
6. **Read-back файла не доказывает исправление взаимодействия.** HTML tools
   выполняют static preflight (`scope=static_preflight`), не браузерный сценарий.
   Встроенный HTML skill это правильно оговаривает. «Запись подтверждена»,
   «статическая проверка прошла» и «Y-zoom/drag проверен» должны оставаться разными
   claims. Фото не подтверждает последний. Живую проверку нельзя заменить
   успешным scripted-model harness.

Исходный порядок предложенных изменений:

- **Presentation owner:** перед externalization сохранять typed bounded read summary
  (representation, returned count/unit, coverage/complete), независимо от тела;
  ленивый preview читать из CAS через существующего владельца storage с явным
  unavailable. Удалить зависимость подписи от полного JSON и согласовать producer,
  clone/bridge и UI. Не увеличивать inline limit ради счётчика.
- **Prompt/context owners:** согласовать основной/tool/helper/runtime prompts;
  сохранить authored prompts и существующий explicit review. Исправить устаревшие
  указания в документации: wire-v5 doc ещё называет prompt schema 32 при текущей 33,
  а backlog «Resource read prompt wording» описывает уже исправленные defaults.
- **Task List + Conversation owner:** из существующего состояния включать в каждый
  запрос компактную точную проекцию цели, оставшихся шагов, blockers и имеющихся
  receipts с резервом бюджета перед большими телами. Не создавать второй durable
  task store; для коротких ответов не навязывать отдельный Plan/ритуальные стадии.
  Task List сейчас требует минимум три шага — пересмотреть это для простых
  задач с двумя независимыми deliverables.
- **Completion policy owner:** связать проверяемые deliverables с semantic targets
  и требуемым видом evidence; runtime связывает их с фактическими terminal events.
  Финал при незакрытых проверяемых обязательствах возвращает модели конкретный
  остаток для продолжения. Отдельно разрешить честный blocked/input-needed исход,
  сохранив незавершённые шаги. Не определять выполнение по словам «исправил» или
  числу успешных calls. Семантическое качество полностью детерминированным gate
  не доказывается и требует model evaluation.
- **Resource/context owners:** добавить ограниченный source excerpt с понятным
  selector/coverage и восстановимым ответом о недоставленном большом body. Runtime
  сохраняет revision/cursor authority; excerpt не разрешает whole-file overwrite.
  Сохранить текущие unknown-effect non-replay и bounded no-progress recovery.

Минимальные проверки реализации: read выше 8192/32768 после save/reload и отсутствующий
CAS; два обещанных файла с записью только первого; compaction между двумя правками
с точным остатком/исходником второго; blocked final с открытым списком; oversized
source с успешным переходом к excerpt. Для целевой модели повторить эти сценарии
и оценивать фактические mutations/проверки/повторы/пропуски, а не текст финала.

Evidence исходного аудита: вызовы shipped UI functions из Node дали счётчики для
3563/6965 символов, общую подпись после simulated activity externalization для
10000 и общую подпись уже inline для 40000; `node tests/web/completion-guard.test.js`
прошёл 19/19. C# storage/preview/completion/context paths проверены чтением кода,
новый end-to-end C# repro не запускался. Build, Office/VSTO, WebView2 и live-model
проверки не выполнялись. Production code этим аудитом не изменён.

Реализованный follow-up (2026-10-02):

- Transcript/UI: typed `ReadSummary` переживает externalization и replay; caption
  не разбирает большой JSON. Preview читает точный CAS payload и явно показывает
  отсутствие тела. Прежние activities без summary остаются с общей подписью.
- Conversation/Task List: точные goal/steps/statuses/notes/reason/blocker закреплены
  в обязательном `RUNTIME_CONTEXT.active_task_list`. Допустимы 1–32 этапа; список
  необязателен. Сохраняется история уточнения цели, замены и перестановки шагов.
- Completion, пересмотр после review: удалены первоначальные `read`/`changed`
  bindings и проверка изменения baseline hash. Они мешали обоснованному no-op,
  пересмотру гипотезы и работе без полного source в контексте. Удалён и прежний
  completion gate с принудительным `RUNTIME_CONTINUE` из-за открытого списка.
  Статусы плана — `agent_assessment`; агент решает о завершении из контекста и
  фактов, может пояснить отсутствие необходимой правки. `close` не требует
  механически завершить все шаги и не меняет неуказанные статусы. `blocked` с reason
  сохраняет список без привязки к одному run. Final не закрывает список и не теряет
  незавершённые шаги; следующий запрос снова получает точное состояние.
  Tool receipts, guards записи и unknown-effect non-replay не заменяются оценкой
  агента. Снятие gate не доказывает правдивость финала модели: это остаётся предметом
  target-model evaluation.
- Resource/compiler: source/text `startLine` + `lineCount` возвращают точный excerpt
  с частичным покрытием. Не помещающееся полное тело заменяется явным notice и
  operation receipt с прежним outcome/effect; это не доказательство чтения тела и
  не разрешение whole-file overwrite. Сохраняются bounds и unknown non-replay.
- Defaults schema 36 согласует основной/tool/Task Tracking prompts с новым
  контрактом. Schema-35 migration выбирает текущие defaults и сохраняет прежние
  тексты перед записью settings. Canonical docs и reviewed inventory обновлены
  вместе со схемой tool.

Дополнение (2026-10-02): response v6 и prompt schema 38 разделили вызов
инструмента, продолжение без вызова, завершение, блокировку и ожидание ответа.
Шаг `continue` теперь сохраняется и виден следующему запросу; повторение без
действий ограничено. Итоговая карточка показывает эффект и известный остаток
Task List отдельно от решения модели. Это устраняет неоднозначность wire-формата,
но не доказывает, что target model выберет `done` только после фактического
выполнения всех требований. Исходный Windows/HTML-инцидент остаётся открытым.

Focused evidence после пересмотра: `agent continuity:` 5/5, `task lists:` 4/4;
пересмотр плана и rationale после save/reload/compaction, open/blocked final в двух
запусках, CSS-only правка без лишней записи JS, read summary/CAS и excerpts.
Defaults/guidance, schema migration, R61 inventory и unknown-effect non-replay
также прошли. UI: task continuity 1/1, completion 20/20, artifact JSON 8/8,
Plan 8/8, artifact text 10/10, run state 6/6. Это scripted-model и host-neutral
проверки, не оценка качества решений реальной модели.
Office/VSTO validation и исходный Windows/WebView2 incident остаются открытыми.

## Repeated resource reads and HTML binding failures — 2026-10-01

Six Windows photos show repeated capability loads, reads/rewrites, missing HTML or
Excel targets, and `records` requests failing with an unavailable `text` view.
Owners: model context compiler, semantic Resource Gateway and HTML workspace.
Code/host-neutral reproductions establish separate causes:

- Evidence deduplication changed an earlier successful read to
  `resource_evidence_stale` merely because a later call used the same snapshot.
  It could also erase different JS outputs. Different results now retain status/data;
  equal complete read results retain one body plus successful linked causal frames,
  avoiding repeated skill bodies consuming the request budget. Completed mutation frames
  retain their runtime `tool_call_id` correlation.
- The prompt index could advertise superseded document HTML snapshots that current
  discovery no longer resolved. Those known old roots are omitted, with history
  retained. HTML scope now includes the document-owned workspace root.
- Static JSON writes already created a text binding, but results did not supply a
  readable source target. Binding/manifest reads exposed runtime metadata instead
  of usable source/member targets. Explicit semantic projections now separate the
  source values from workspace/binding metadata; invalid self-binding is rejected
  before mutation, and an identical rebind is a verified no-op.
- The HTML skill hard-coded `stream({view:'table'})`, conflicting with records/text
  bindings. Guidance now consumes the bound view and describes actual batch fields.
  JS worker reads are separate from page execution and cannot verify its render.

The exact original model requests and accepted arguments are absent from the
photos. Repeated loading after a new user turn or skill-body compaction can be
intentional; same-turn repetition after complete current evidence still needs the
affected trajectory to distinguish model behavior from another delivery defect.
Windows Office/WebView2 and the target model remain open evidence.

## Office panel switch and shutdown race — 2026-09-30

Windows photos show repeated bridge switch-busy errors during chat navigation and
`ObjectDisposedException` from `OfficeStaDispatcher` after an in-process panel
session was disposed. The exact pending request at each switch is not recorded, so
the photos alone do not prove every refusal was false. Code inspection confirms two
risks: background catalog sync could overlap an exclusive chat selection, and panel
shutdown disposed its controller/adapter before accepted bridge work had finished.
Owner: WebView bridge/pane and `AssistantRuntime`; in-process and Desktop binding teardown.

The UI now drains an existing catalog sync before selection and pauses new polls;
timing telemetry does not reserve the binding. Bridge and resource handlers expose
a shutdown drain; runtime and in-process Office binding cleanup wait for that drain
without blocking the Office UI thread. VSTO add-in shutdown also defers its shared
dispatcher cleanup until pane requests leave. Busy switching returns a typed error without
a stack trace. Focused WebView sync and host-neutral bridge checks pass; live
Windows Office/WebView2 and long-running cancellation still need exact-build verification.

Desktop review found the same early-release path in `MainForm`: it disposed its
original Office adapter immediately after `AssistantRuntime.Dispose`, before the
runtime's accepted bridge/resource work had drained. Desktop now defers that adapter
release until `ShutdownCompletion` without blocking its UI thread. The host-neutral
checks above do not exercise Desktop/COM teardown; verify attach replacement and
window close during a long request on Windows before closing this risk.

## Repeated confirmed VBA writes — 2026-09-30

The new screenshot starts the second user request at “Вы правы”. Within that
response, Agent reports three confirmed `common.vba_write_module` actions on
`P5_Consolidator` and proposes another correction after the user had observed the
original compile error disappear. The preceding screen section shows two unverified
VBA changes from earlier activity; those are separate outcomes and do not negate
the three later read-backs.
The screenshot does not show the exact second model request, VBA source or Windows
build, so it cannot establish whether the model missed the first after-state or
ignored it. A confirmed write proves matching source read-back, not compilation.

Follow-up photo shows successful patches interleaved with stale/ambiguous patch
errors and repeated renaming of already changed identifiers. Owner: model context
compiler / VBA patch engine and guidance. Two host-neutral defects are reproduced:

- A call's input evidence was treated as its result's currentness evidence. The
  write superseded that input, so the next request could contain `outcome: Error`
  and “Prior observation is not current evidence” alongside `VerifiedChanged` and
  complete correct after-source. The compiler now filters result observations
  independently; input evidence remains available for audit/guards.
- Completed mutations folded before CAS hydration and discarded `data`, losing
  patch hunk diagnostics and structured recovery. Folding now follows full result
  hydration/projection and retains semantic data within the complete request
  budget. Missing mutation payloads fail explicitly; no terminal status is invented.

The earlier regression checked source presence only; its final-step assertion was
also on an unreachable request number. The corrected Agent test asserts actual
completion and the next request's successful write outcome outside the model stub.
Compiler tests cover fresh reads after stale input, all three result roles,
archived mutation data above 8192 characters, patch coordinates and budget refusal.
The outcome assertion failed before correction and passes afterward.

Patch now accepts exact line/column coordinates with old-text/context verification,
or unique context. Ambiguity returns explicit candidate locations. A stale selected
location cannot redirect to another matching line. Tests cover repeated text in
different procedures, a repeated old patch, newline styles and bounded diagnostics.
Guidance requires a concrete remaining defect before editing a verified after-state.
These host-neutral checks do not establish the exact photo incident's full cause
or real-model behavior; Windows/Office and the affected model trajectory remain open.

Broader result-delivery audit (2026-09-30), owner: conversation model session and
context compiler. Further defects were identified and corrected:

- Confirmation created a model session and compiled its initial snapshot before
  appending the terminal result. That cache could serve the next request without
  the already completed action. Compilation now occurs at the request boundary;
  accepted history appends invalidate cached snapshots.
- After compaction, complete current input evidence on a later assistant message
  suppressed source carry-forward, although that message contained no source bytes.
  Only actual source-bearing observations suppress the archived body. A focused
  regression reproduced zero restored bodies before correction and one afterward.
- Media preparation reconstructed materialization without ResourceEffect,
  ResourceEvidence or AuthorityCommitId. The explicit reproduction failed with a
  missing verified effect. Both media and general delivery failures now preserve
  terminal semantics/evidence; a warning does not imply the mutation did not happen.
- Large mutation archival dropped module/title labels needed before result
  hydration and after compaction. Markers now retain semantic source labels.
- Current after-source and unresolved accepted-call hydration used an uncalibrated
  byte bound. They now use the same calibrated request-capacity admission as other
  payloads, followed by the complete request budget check.

The successful confirmation regression uses 100 ordered hunks, forces result CAS
archival, verifies one dispatch and complete labeled after-source in the next
request, and checks the provider message builder preserves it. The stale-confirmation
fixture now keeps the original run identity so it tests source drift independently
of execution-identity mismatch. These checks do not exercise real Office or claim
that model decisions are deterministic when the correct result is supplied.

## Excel inspection loop — 2026-09-30

Photos show repeated successful `excel.inspect` steps, a separate 155.8 KB result
and a failed `excel.inspect charts` resource search, without visible progress to
the requested dashboard. Exact arguments, model requests and Windows build are
not supplied; the photo incident's complete causal sequence remains unverified.

Confirmed host-neutral defect before correction: `ConversationModelSession.MaterializeToolResultMessage`
archived result envelopes above 8192 **characters** and replaced their data with
`payload_externalized`, `complete` and a size. `ModelContextCompiler.RequiresExactPayload`
hydrated only resource/capability results; `excel.inspect` kept the marker even
with ample request budget. A readable tool-result artifact was created separately,
only above 8192 estimated **tokens**. Results between these thresholds could therefore
reach the model as `ok` / `complete=true` without business data or a discoverable
result resource. The full bytes remained in CAS; this was lost model input, not lost
durable data. Larger results required an additional semantic resource read.

A temporary probe invoked the production materializer and compiler from the
existing Debug harness assembly; portable-PDB SHA-256 checks matched all five
relevant then-current source files. With a 900000-token compiler budget, a 1070-character
result retained its observed chart name. A 16070-character result became a
199-character model message with no chart data and zero readable artifacts;
a 160070-character result became a 360-character message with one artifact but
no chart data. Neither archived payload was hydrated. No Office or live model was
used.

Correction (2026-09-30), owner: model context compiler / result projection (P1).
All selected non-folded result payloads now hydrate from CAS before model projection;
the resource/capability-only hydration filter is removed. The full JSON reaches the
model when the complete request fits, without a separate per-result token cap.
Storage thresholds remain storage decisions. Complete results no longer receive
an instruction to rediscover their already supplied data. Payload admission follows
calibrated request capacity; a real overflow uses existing compaction or an explicit
budget failure, without replacing generic data with a success marker. Focused tests
pass for 1/16/160 KB JSON in all three result roles, calibrated capacity and actual
overflow, plus existing result projection/current-source checks. Exact Windows,
Office and target-model reproduction remain open.

At the initial 2026-09-30 probe, AgentKernel blocked identical unknown-effect calls,
not successful repeated reads; the default 256 model iterations only bounded the eventual run length. Any
separate no-progress policy must preserve legitimate refresh/recovery. Resource
search is literal, so `excel.inspect charts` need not match the generic
`Tool result · excel.inspect` title. Correlate the Windows trajectory before
claiming this delivery defect caused every repeat in the photos.

## Agent recovery photos — 2026-09-30

The reported VBA patch loop, Excel snapshot refusal and empty-tools stall are
corrected at their host-neutral contract boundaries. The exact accepted model
arguments, source bytes, workbook UsedRange and Windows build in the photos are
unavailable, so their full causal sequence and target-model behavior remain open.
Owner: VBA mutation diagnostics / AgentKernel / Excel search / ModelProtocol.
Reproduce on Windows x64 + Office x64 + WebView2 with a redacted trajectory before
claiming the user scenario qualified; do not infer that a rejected patch wrote code.
The older R72 and R78 entries below describe their historical implementations;
the current empty-call and definite no-effect recovery rules are in
`docs/conversation-protocol.md`.

Follow-up photos (2026-10-05) show `RESOURCE_SNAPSHOT_TOO_LARGE` while the
`excel.find_cells` card names a narrow `B115:B137` range. The earlier assumption
of a broad requested range was incorrect. Two host-neutral defects could cause
this: an explicit `scope=sheet` plus `address` silently searched the sheet's
UsedRange even though the activity card displayed `sheet!address` without scope,
and regex capture retained and counted the duplicated `Formula` body
of every non-formula cell. Scope/address conflicts now reject before Excel access;
capture stores only real formulas. A 23-cell range with long values and a large
UsedRange passes the focused regression. Exact screenshot cause remains unknown
without the call arguments; no screenshot shows a `PromptBudgetExceeded` model
diagnostic. The resource target schema also now permits a direct known A1 range
read through `common.resources_read`.

The same photos show a VBA creation verification mismatch reported as generic
`vba_access_error`, and separate rejected replacement/patch attempts. Direct
creation now returns typed failure after verified removal, or unknown effect when
cleanup cannot be verified; typed rollback reaches the mutation journal. A silent
failed removal is also detected by component-count read-back. The comparable-hash
mismatch itself still needs exact submitted/live module source and Windows/VBE
reproduction. The visible hash strings are durable diagnostics, but nested exception text could
previously pass them into the model projection. The projection now redacts runtime
hashes/IDs in nested VBA result strings while retaining the error code and durable
diagnostic. A focused regression covers the archived and model-facing forms.
`vba_snapshot_refresh_required` is a deliberate stale-source guard;
the model's later creation of a different module does not resolve that source
conflict. Chart snapshot rejection now reports the invalid chart index and field
without dispatching a mutation; the photo does not identify which field failed.
The cancelled run with two unknown effects needs an exact trajectory before
assigning a code cause.

## Outlook VSTO pane report — 2026-09-29

Windows photos show two `CS0019` errors in Outlook `OfficeHosts` code; the other
missing-assembly errors follow the failed build. A separate debug photo shows the
Outlook VSTO DLL loading and two first-chance `ArgumentException` entries without
messages or stacks. Those entries do not establish why the pane was absent.

The `CS0019` expressions are corrected. Outlook Inspector/Explorer handle lookup
now uses `IOleWindow`; the prior `HWND` property lookup could yield zero and make
the ribbon action return without showing the pane. The ribbon now reports failure
to identify the active window. Owner: `RNAssistant.OfficeHosts` Outlook window
binding and `RNAssistant.OutlookAddIn` pane activation. Evidence still needed on
Windows x64 + Office x64 + VS 2022: rebuild `Debug | x64`, check the Outlook
COM Add-in load state, click Open Assistant in Explorer and Inspector, and capture
the full exception text/stack if either path fails. No Office qualification is
claimed from the source correction.

## VBA patch incident — 2026-09-08

Original incident open; overwrite defect reproduced and corrected host-neutral.
User reports: assistant claims changes succeeded while requested code was
reported absent. Photos 1–2 show two DemoModule diff rows labelled unverified;
photo 2 shows a subsequent source read and patch attempt. Photo 4 contains
`Debug.Print` in SumRange, FormatHeader and CleanData after the later attempt.
The photos do not expose the initial accepted patch arguments, tool results,
exact read coverage, journal terminal or Windows build revision. Model prose
about a failed/overwritten patch is not execution evidence.

Initial code inspection and 19 focused host-neutral checks established:

- `VbaPatchEngine` / `VbaMutationService.ApplyPatch` reject stale or ambiguous
  hunks before dispatch; ordered replacements are applied to candidate text only.
- `VbaReadBackRejectsWriteDrift` injects backend success without changing source:
  result is `error`, code `vba_patch_verify_mismatch`, terminal `not_applied`.
  Unreadable/divergent final state is `unknown`; terminal persistence failure is
  also `unknown`. Current native/result projection retains these statuses.
- `RunChangesService.AddVba` requires matching live-text hashes for the retained
  diff. A write accepted by VBE-comparable verification can still get the same
  `unverified` label when VBE changes formatting. This is a diagnostic ambiguity,
  not proof that read-back accepted missing executable statements.

Run-diff follow-up (2026-09-08): retained original → intended code is now visible
for unverified results, including comparable-only formatting matches. A separate
planned label and subtotal distinguish it from exact confirmed source; the header
includes all available comparisons. This removes
the hidden-preview limitation; it does not establish the actual source for the
original Windows incident or close its evidence gate.

Owners: VBA mutation/verifier, model result projection, run changes projection.
Follow-up reproduction: one accepted model response contains an exact patch adding
`Debug.Print`, a source read, then a whole write containing the old source plus a
new header. Before correction, the whole write returned `ok`: `MutationCorrelation`
collected evidence from all chat messages, including the sibling read whose result
the model had not yet received. Both writes could match their own read-back; this
is an observation/authorization ordering defect, not concurrent COM dispatch or a
missing full-module patch buffer. Accepted calls now retain their input-snapshot
evidence and the VBA native owner uses that exact call's evidence. The regression
rejects the stale overwrite before dispatch and permits a corrected write after
the next model response receives the current source. Manual/editor guards and
multiple managed writes remain supported.

Next evidence: export the affected chat's accepted calls/results and exact source
read responses, plus correlated `mutation.prepared` / `mutation.terminal` and
before/intended source from `%AppData%/RNAssistant/vba-journals` / shared CAS; record
the actual Windows build revision. Determine whether the missing change was in
the accepted patch, rejected before dispatch, rolled back, left unknown, or replaced
by a later write, and what result reached the model. Do not infer the exact
cause for the original incident from photos alone. Windows/Office reproduction and
the diff-label ambiguity remain open; the reproduced sibling-observation defect is
fixed host-neutral.

Исходная база: `v16.0.4`. Приоритеты ниже — стартовая оценка из master plan,
не утверждение о воспроизведённых дефектах. Phase 0 не проверяла runtime/Office.
Отдельно отмеченные результаты Phase 1A получены с fake LLM/Office, не на реальном COM.
Phase 1B проверяет host-neutral correlation; production controller/Office/WebView
не исполнялись. Known baseline failure указан отдельно от новых trace tests.
Phase 1C проверяет runtime guard, replay/DTO и JS-проекцию без Windows execution.
Phase 2A проверяет ModelProtocol с fake endpoint; live tLLM не проверен.
Phase 2B закрывает R20 на host-neutral tests; provider retries проверены с fake
transport и injected delay, без реального network/backoff qualification.
Phase 2C1 проверяет только новый Core v3 contract; live parser/history остаются v2.
Phase 2C2 проверяет context wiring на host-neutral loop и current-v3 history reader;
active v2 client context не enforce. V3 cutover/old-chat guard и Windows ещё не проверены.
Phase 2C3A проверяет shared active wire и probes; v2 остаётся. Existing prompt-reset
characterization подтверждает R27 как gate будущего cutover, не как новый regression.
Phase 2C3B заменяет этот reset preservation/review flow; Core settings/loop и JS
проверены, production controllers/WebView/DPAPI — нет.
Phase 2C3C переключает actual wire/history на v3 и проверяет preflight, run IDs, singleton
safety, refusal и review/reset на prompt schema 12. Windows/live-provider gates остаются.

Screenshot corrections (2026-09-07, host-neutral): final warning now labels
`WriteError`/`WriteUnknown` as attempt history. Write errors do not by themselves
assert unresolved final failure; unknown effects retain a confirmation warning.
Historical counters remain authoritative and unchanged. Per-effect reconciliation
still requires explicit correction evidence and is not implemented by wording.
Owner: kernel summary / run projection.

Both accepted/rejected parser diagnostics now use the same best-effort helper.
Failure is reported without stopping repair; cancellation/attempt limits remain.
Mandatory runtime acceptance, execution and request/response storage still fail
closed. Owner: ModelProtocol + ModelTracePersistenceService. This fixes optional
parser-trace availability, not persistent storage corruption or queue contention.

Trace queue concurrent-waiter fix (2026-09-28): each scheduled write now carries
its own failure outcome. Previously the first terminal waiter could clear the
shared queue failure after all writes completed, letting a second terminal waiter
report success although its write was skipped. Both waiters now receive the failed
write outcome; a later request can retry only after the failed queue drains. This
is a host-neutral fix; live model/Windows behavior remains unqualified.

Chat navigation / persistence contention (2026-09-07, partially contained): user reports freezes
while streaming, loading artifacts and switching chats. `ChatStore.PersistenceSync`
is static across chats; `SaveInternalLocked` performs artifact externalization,
projection/diff and durable append under it. `SelectChat`/`GetChatState` currently
load and build the full projection, including Office document state. Bridge
dispatch now moves chat catalog/state/selection and complete agent/tool calls to
cancellable worker boundaries; bound Office work still uses its existing STA
dispatcher. This removes Office UI starvation and keeps cancel/navigation delivery
reachable during a long run. A cold validated replay or waiting for an append may
still delay completion of an individual navigation request. LLM raw stream traces
are already batched at 64 Ki characters or one
second of buffer age; this is not evidence of a durable save per token. Owners:
ChatStore + ChatSessionService/controller projection + Web bridge dispatch. Next
storage slice must separate host-neutral loading/projection from bound Office
capture and make lock wait observable/cancellable without weakening flush/commit
barriers. Measure
lock wait, replay/CAS, projection and bridge/UI durations on the actual Windows
candidate before assigning the dominant cause. The host-neutral stream UI fix
removes repeated history serialization/DOM detachment and batches background
sidebar paints; bridge worker dispatch contains UI starvation but does not close
this storage/navigation gate.

Navigation follow-up (2026-09-28): `SelectChat` now records load, active-selection and
full-projection durations above 250 ms in the runtime log; the WebView console
records bridge versus render duration for slow chat switches and exact HTML source
load duration above 250 ms. Full chat-state updates retain an already loaded HTML
source for the same exact revision and file metadata; a bounded in-memory exact
source cache avoids another download when revisiting a chat.
Follow-up inspection found that the 60-second focused WebView poll scans all chat
headers and reloads the active projection. For a chat exceeding the per-entry
projection cache limit (about 4 million characters), each load can validate and
replay the complete JSONL. Skill source selection also loads the addressed chat
before opening the small source; the editor evicts clean text from other skills,
so switching back reopens it. A model request trace synchronously waits for CAS
storage and a durable event append before HTTP dispatch, and these writes share
the static persistence lock with session saves. The background poll now skips an
active send; explicit refresh remains available. Runtime timings above 250 ms now
separate catalog active load, header scan, full chat detail, skill chat/open and
model trace persistence. These are code-path findings, not a measured Windows root
cause. The existing model diagnostics UI already separates preparation, response
headers and first chunk; compare those stages with trace persistence and WebView
bridge/render timing on the affected Windows host before changing storage cache
limits or replay rules.

Windows timing photo (2026-09-29): 25–26 chats account for about 70 MiB of JSONL;
header reads take roughly 0.6–0.9 s. One startup reports session 1.7 s, chats
0.6 s, libraries 2.0 s and projection 0.06 s; its bridge handler takes 4.4 s,
serialization 0.09 s for about 1.1 million characters, and browser render 0.11 s.
One completion reports `finalSave=26ms` and `responseProjection=2525ms`: the visible
“saving history” interval chiefly covers response preparation, not the final
JSONL append. The completion response rebuilds tools and skills and scans chat
headers; Agent mode invalidates the document VBA catalog before that response.
The response now logs those sub-times separately and uses a broader progress label.
The canonical save also reused its already serialized post-change projection for
the in-memory cache, removing a second full session serialization per save; event
bytes, hash validation and durable append ordering are unchanged.
Model setup separately reports compaction around 3 s and catalogs around 1.4 s.
Several failed model requests last about 42 s without an HTTP status, while later
successful requests show roughly 2–5 s to response headers and 70–144 KiB request
bodies. These are stage observations, not proof that JSON format causes the provider
delay or that a 70 MiB stream is safe to trust without replay validation.
The WebView message projection now omits hidden protocol bodies, extracted
attachment text and activity guard material; completion logs no longer repeat
tool `dataJson`, and bridge output avoids the intermediate token tree. Next Windows
run should compare response characters, handler/serialization time, header cache
behavior and the newly separated prompt/tool/skill times on the same chat; inspect
failed-request endpoint/cancellation evidence before changing model request limits.

Resource cutover / catalog freeze (2026-09-07, fixed host-neutral): the generation
captured by `UseInput` is carried into the model session and compared against its
final frozen `CaptureMany` tuple. Intervening publication refuses with
`RESOURCE_CATALOG_CHANGED` before compilation/dispatch; fresh binding is required,
without automatic model/tool replay. Existing request/repair retains its original
publication and settings/budget. The extended frozen-prompt regression covers
publication between capture and freeze, unchanged receipt on refusal and successful
fresh rebind. Owner: existing catalog capture / model-session boundary. Real
Windows execution remains unqualified.
See the finite closure order in [Resource Fabric](../resource-fabric.md#master-acceptance-reconciliation--2026-09-07).

Resource cutover / generic search capture (2026-09-06, fixed host-neutral): Gateway
now publishes typed live document/VBA scan captures independently of matches, then
binds bounded snippet evidence to the published logical revisions. Zero-match drift,
historical no-I/O reads, missing-CAS refusal, partial VBA coverage and body-free
backup metadata pass focused checks. The matched-snippet publication path is removed;
no global polling/background rescan. Owner: Gateway + live document/VBA providers.
Real Windows/COM qualification and other host-specific search consumers remain open.

Resource cutover / Outlook (2026-09-06, open): `MailItem.Body` materializes a whole
COM string (the former character ceiling is removed); exact-capture completion
does not prove bounded source allocation. Owner: Outlook backend/resource cutover.
The former session-wide `ResolveMail(entryId)` lookup is contained host-neutral:
Inspector lookup uses only its retained mail; folder lookup supplies StoreID and
checks parent StoreID/EntryID before capture. Discovery reads bound headers only.
Real COM membership/unsaved-mail and large-mail execution remain unqualified;
no scope/large-mail Windows gate is closed.

Resource cutover / allocation deferral (2026-09-07, explicit user decision): Outlook
whole-string allocation above remains unresolved. Inspector's initially deferred
full-JSON-then-truncate path is now replaced by bounded early-stop serialization,
including bounded string escape buffers; its compiler/input snapshot is unchanged.
Owners/triggers are recorded in [BACKLOG](BACKLOG.md#user-deferred-source-allocation--2026-09-07).
This host-neutral correction does not qualify Outlook source allocation,
real WebView2 responsiveness, Windows/Office or a release candidate.

| ID | Priority | Риск | Владелец | Защита / фаза | Статус |
|---|---|---|---|---|---|
| R01 | P0 | Model completed скрывает write error/unknown или отсутствие write | AgentKernel / Application / UI | Phase 1C warning + Phase 3B2 shared kernel summary, actual event replay; production delivery R21 | contained host-neutral 1C; Windows qualification open |
| R02 | P1 | tLLM protection вместо JSON | ModelProtocol | 2A/2B: typed boundary, clean repair, общий лимит и fake protection/HTML tests; former v4 validation/repair проверены 2C3C + R29; current v6 contract описан в canonical protocol, live endpoint qualification отдельно | contained for fake content; live-provider gate open |
| R03 | P0 | Write применён, ответ потерян | Domain/Host | 6D–6J contain typed VBA writes; 7C and 11T1–11T8 move every current Office mutation family to exact typed owners with precondition/read-back verification and a dispatch marker before the first possible effect. 11T9–11T10 complete VBA/controller/custom switches and delete the result fallback. Verified no-op/change are distinct; apply/read-back failure after possible dispatch is non-retryable unknown | contained host-neutral for all current mutation families through 11T10; real Windows partial-effect/rollback/read-back qualification remains open |
| R04 | P0 | Patch направлен не в ту книгу | HostRuntime | 5B1: общий operation gate до guard/preparation, manual/resource/editor reads, повторная проверка после ожидания/confirmation и нейтральный session port. 5B2: direct selection/context/catalog reads switched host-neutral. 11T0/7D–11T8 bind exact Excel/Word/PowerPoint/Outlook objects or windows for their retained lifetime and remove execution-time active-document/window fallback; WQ0/WQ-SESSION квалифицируют принятое identity assumption | open evidence; all current host target fallbacks are removed host-neutral, but real COM proxy identity, close/reopen, Save As, multi-window and desktop/VSTO/native composition remain unverified |
| R05 | P1 | Schema исчезла из контекста либо snapshot изменился под тем же tool ID | ToolPack | 8A pins descriptor/schema + typed policy + handler/entry point/scope/host + package fingerprint in one immutable execution snapshot. 8B replaces callable LRU with atomic full-budget extensions/new revisions and no eviction/partial publication. 8C persists accepted/rejected decisions before publication and rematerializes only the exact accepted `TurnId` extension chain; drift/broken chain visibly falls to core until an accepted rebase, while raw/rejected evidence has no authority. [8A](PHASE_8A_TOOL_PACK_SNAPSHOT.md), [8B](PHASE_8B_CALLABLE_TOOL_PACK.md), [8C](PHASE_8C_TOOL_PACK_EVENTS.md) | contained host-neutral through confirmation/compaction/crash replay; Windows/live-provider WQ-PACK open |
| R06 | P1 | Модель не знает о tool | ToolPack/Discovery | 8B finite exact mode/host core plus 11O6 reassessment publish the complete routine profile (Excel + VBA write/patch); complete compact registry plus exact read admits rename/restore/delete/macro and other optional schemas atomically and reports rejection visibly. [Evidence](PHASE_11O6_MINIMAL_CORE_PACK.md) | fixed host-neutral for core/discovery/admission; live-provider and Windows WQ-PACK open |
| R07 | P1 | VBE нормализует source | VBA | 6A: один comparable canonicalizer и raw CAS hash отдельно; 6B: typed host read validation без повторного source unescape. Реальный VBE/read-back требует Windows | contained host-neutral 6A/6B; Windows/VBE qualification open |
| R08 | P0 | Journal расходится с live state | VBA | Read-only recovery; 6C–6G centralize module preparation/read-back. 6I package correlates session lifecycle and marker state; 6J rename classifies exact complete-before/complete-intended/mixed identities without replay. Prepared CAS reaches each backend | contained host-neutral through admitted module/package/rename boundaries; Windows reconciliation gate open |
| R09 | P0 | Cancellation после COM dispatch | Host/Domain | 6D module, 6I package and 6J rename: cancellation before dispatch records inspected terminal and rethrows; after dispatch is inspected and maps to non-retryable unknown unless intended/before state is proven. Session package cleanup uses a non-cancelled explicit mutation in `finally`. Real HostRuntime/COM cancellation remains WQ-SESSION/WQ-VBA | contained host-neutral for admitted typed VBA pipelines; Windows gate open |
| R10 | P1 | UI показывает устаревший статус | UI/Persistence | 9D5: every full projection carries session revision; per-chat UI monotonic guard rejects late detail and keeps a newer catalog summary, while canonical stream CAS rejects stale writers. [Evidence](PHASE_9D5_RUN_VIEW_STATE.md) | fixed host-neutral 9D5; Windows multi-window/WebView acceptance open |
| R11 | P0 | Replay меняет outcome | Runtime / Persistence | Phase 3B2 stored `RunSummary`; 9D1–9D5 extend actual normal/error/unknown/pending/cancel/append-fault/recovery replay through equal immutable `RunViewState`, without policy recomputation. [Evidence](PHASE_9D5_RUN_VIEW_STATE.md) | fixed host-neutral through Phase 9; Windows restart/WebView matrix open |
| R12 | P2 | Локальное исправление затрагивает десятки файлов | Architecture | Freeze, boundaries, change budget; все фазы | monitored |
| R13 | P2 | Версия/tag на каждый commit | Release process | Правила заменены; repeat-build/commit и release gates tests, Phase 0 | mitigated |
| R14 | P1 | Legacy/new paths сосуществуют бессрочно | Migration | 11T0/7D–11T9, 11J/11K and 11T10 switch every active consumer, delete generic host catalog/dispatch plus definition/result/UI projections and add forbidden-symbol/source-inclusion checks. [Evidence](PHASE_11T10_ACTIVE_LEGACY_REMOVAL.md) | resolved host-neutral 11T10; Windows WQ validates the typed direct behavior separately, not legacy coexistence |
| R15 | P1 | Feature flags становятся второй архитектурой | Application | Временный явный release scope, Phases 10–12 | open |
| R16 | P1 | Новые build metadata / ClickOnce не проверены на Windows | Release process | Сохранить исходную AssemblyVersion 16.0.4.0; qualification до release | open |
| R17 | P2 | Чужие незакоммиченные изменения попадут в Phase 0 | Governance | Проверить исходные файлы и stage только явный список Phase 0 | monitored |
| R18 | P2 | Source archive без Git потеряет build identity | Build | Явные SHA/branch/tree-state properties; отказ вместо скрытого fallback | documented |
| R19 | P1 | Two-stage release/signing scripts ещё не выполнены на release workstation | Release process | На Windows проверить prepare-without-tag → exact candidate/WQ → immutable signing → finalize/tag; обычные commits workflow не запускают | open; host-neutral gates cover MSBuild/runtime evidence contracts only |
| R20 | P1 | Лимит 20 retries допускал 21 invalid response вместо 20 attempts | ModelProtocol | Phase 2B: initial включён в total 1–20, valid на 20 принимается; provider retries/fallback считаются отдельно; red→green boundary tests | resolved host-neutral 2B |
| R21 | P2 | Optional trace может быть неполным; controller wiring/реальная UI delivery не проверены | Diagnostics / Application | Fixed-stage error log без payload; no effect decisions from trace; `ui.projected` — только DTO, CAS failure допускает пропуск marker после release lease; Windows validation в Phases 1C/5–9/12 | documented 1B; open |
| R22 | P1 | Full harness: compact catalog ожидал устаревшие host tool counts | ToolPack / Tests | 8A audited current public catalogs (Excel 15, Word 9, PowerPoint 9, Outlook 5), updated only stale expectations and retained removed-alias rejection | resolved host-neutral 8A |
| R23 | P2 | Legacy ToolResult не всегда различает частичный/неизвестный effect; успешный mutating call может быть no-op или иметь слабую domain verification | ToolRuntime / Domains | 3B2 preserved historical uncertainty; Phase 4 introduced typed runtime/result evidence, mandatory 11T/11J/11K switched every current family, and 11T10 deleted the final result/UI conversion. Historical missing evidence stays exact `unknown` and is never reconstructed from prose | resolved for active runtime host-neutral in 11T10; real Windows effect/read-back behavior remains WQ evidence |
| R24 | P2 | Media сохраняются и могут отправляться повторно на protocol repair: больше traffic и дольше lifetime | ModelProtocol / Resources | Один materialized accepted prompt, bounded retry/budget и release в finally; fake image integration pass; проверить реальные media/endpoint budgets до qualification Phase 12 | documented 2A; open |
| R25 | P2 | Provider retry после timeout/потери ответа может повторить оплачиваемую генерацию и увеличить latency | ModelProtocol / Release | Не более двух transient retries на весь step, delays 1s/2s с cancellation; raw ceiling N+3; no Office tool replay, no auth/429 retry; проверить реальные timeout/media/endpoint budgets до Phase 12 | documented 2B; open |
| R26 | P1 | Неполный accepted-run restore или неверная batch projection допустят неверную связь calls / unsafe batch | ModelProtocol / Runtime | R29: runtime IDs/origins и полный preflight. Current policy допускает в одном ответе только независимые локальные reads; каждая mutation — singleton. Batch authority source-owned и не восстанавливается из serialized catalog flags; unknown effect никогда не replay | contained host-neutral; production controller/Office qualification open |
| R27 | P1 | Schema mismatch / UI save могли молча заменить custom prompts или подтвердить старую схему | ModelProtocol / Settings | 4B introduced v4 + Tool Result v1/schema14; 8B advances to schema15 for callable-pack admission; 8C advances to schema16 for durable turn replay. Saved schema15 and older/future markers preserve text during ordinary/failed save; only explicit review/reset approves current instructions. Shared guard remains before preparation/confirmation | fixed host-neutral through schema16; production controller/WebView/DPAPI qualification pending |
| R28 | P2 | Пользователь сообщает об отсутствии live streaming на последнем HEAD; transport / projector / WebView причина не установлена | ModelProtocol / Application / UI | Сохранить progress forwarding при switch 3B2; диагностика существующего SSE → message/reasoning → bridge path, UI qualification Phase 9 и live-provider gate Phase 12 | reported 2026-08-28; not reproduced |
| R29 | P1 | Model-owned tool-call ID вызывал отказ всего ответа и новую генерацию полезного payload при служебной коллизии | ModelProtocol / Runtime | Атомарный v4 switch: kernel выдаёт ID до accepted persistence, сохраняет exact raw attempt/position origin; confirmation/result/replay используют тот же ID. [Evidence](R29_RUNTIME_CALL_IDS.md) | fixed host-neutral R29; original incident payload и Windows/live-provider qualification открыты |
| R30 | P1 | Target Resource/Tool Result contract возвращает CAS `content_ref` как второй model transport либо теряет `ResourceRef` при упрощении результата | Resources / ToolRuntime | Phase 8D переводит list/resolve/search/read на exact native read-only handlers поверх одного gateway, сохраняет bounded data + exact `ResourceRef`; media bytes живут только в request-local materialization, без нового durable transport. [Evidence](PHASE_8D_RESOURCE_DATA_PLANE.md), [ADR-0004](../decisions/ADR-0004-resource-data-plane.md) | fixed host-neutral; Windows/live Office/VBA/media WQ-PACK open |
| R31 | P2 | Встроенный common.prompt_authoring требовал unique model call id вопреки v4 ownership | Prompts / ModelProtocol | 4B: guidance исправлен, schema14/custom review сохранены; targeted skill-content/default prompt/probe checks pass. Runtime IDs/parser R29 не менялись | fixed host-neutral 4B; live skill incident not reproduced |
| R32 | P2 | Диагностика требовала сложной навигации между views/payload; JSON отображался разными read-only renderers, не было общего раскрываемого причинного журнала | Diagnostics / UI | [Phase 9 spec](R32_DIAGNOSTICS_JSON_VIEWER.md): `run-causal` source evidence → общий bounded/lossless viewer → direct latest/exact run journal; no inferred effects, no second durable store. Incident correction: filtered rows no longer turn absence of a loaded terminal row into global `Нет terminal`; metric explicitly stays selection-scoped. [Evidence 9C](PHASE_9C_RUN_JOURNAL_UI.md) | mitigated host-neutral through 9C UI plus selection-scoped terminal correction; Windows/WebView/reload/confirmation/live-append acceptance open |
| R33 | P1 | Exact patch принимал неоднозначный hunk с перекрывающимися совпадениями | VBA | После отдельного 6A: counter проверяет все стартовые смещения (`aaaa` / `aaa` → 2); ambiguity отклоняет весь patch до confirmation/write/нового backup/journal. [Evidence](PROGRESS.md#r33--overlapping-exact-matches) | fixed host-neutral 2026-08-29; 2 regression tests red→green, 8 targeted pass; real Windows/VBE regression pending |
| R34 | P2 | Успешный, но malformed VBA project/module payload мог считаться пустым/недоступным catalog и попасть в минутный cache; raw parsing дублировался | VBA / Tool discovery | 6B: единый typed `VbaReader` валидирует fields/identity/hash/truncation, malformed success прерывает load без partial cache, valid `modules: []` остаётся cacheable; regression red→green. [Evidence](PROGRESS.md#phase-6b--typed-vbareader) | fixed host-neutral 2026-08-29; real VBE/Trust Access/catalog refresh pending |
| R35 | P0 | LLM Markdown очищался устаревшим `DOMPurify 3.1.6`, входящим в уязвимый диапазон GHSA-v2wj-7wpq-c8vv | UI / Security | Отдельный user-requested hotfix: exact upstream `3.4.14`, npm integrity + vendored SHA-256, обе лицензии; `marked → DOMPurify` boundary и CSP сохранены | fixed host-neutral 2026-08-29; headless Chromium malicious-markup checks pass, real Windows WebView qualification open |
| R36 | P1 | Existing UI vendor inventory был неполон: не было единого file manifest/hashes/license texts/transitive asset audit; KaTeX ссылался на отсутствующие fallback fonts, часть icon provenance не отражалась | UI / Supply chain | Exact allowlist 36 runtime files, versions/commits/integrities/hashes/licenses; KaTeX WOFF2-only, Feather source attribution, fail-closed network/worker/WASM policy и admission test. [Evidence](R36_WEB_VENDOR_GATE.md) | fixed host-neutral 2026-08-29; первый новый vendor обязан расширить manifest, real Windows WebView2 qualification open |
| R37 | P1 | Accepted call с Markdown/developer tool-result role мог записаться как `tool.result.recorded`: writer ошибочно связывал semantic call/result с наличием native `ToolCalls`; повторный message upsert мог также дублировать accepted/start/finish causal rows | Persistence / Diagnostics | Current writer классифицирует новый accepted call только по runtime-owned `AcceptedCallOrigin` + `ToolCallId`; result role остаётся независим. Execution boundaries теперь принадлежат переходу состояния exact tool-call/run, а дальнейшие annotations/hydration сохраняются как `message.updated`. Explicit removal decision удалил historical inference: wrong-type retained operation показывается incompatible/reset-only и не входит в tool-execution | fixed host-neutral; semantic boundaries emit once, writer/reader have no compatibility inference, Windows diagnostics UI qualification remains open |
| R38 | P2 | Предпочтённый Web Awesome Tree использует ESM graph, который не регистрируется из текущего `file://` WebView host; скрытый custom bundle или host switch расширил бы build/security scope | UI / Hosting / Supply chain | 9B3: не собирать fork и не менять host; pinned zero-dependency Wunderbaum UMD за bounded local-array `TreeAdapter`, exact manifest/license и zero-network gate. [Evidence](R38_TREE_VENDOR_SWITCH.md) | mitigated host-neutral 9B3 for one consumer; Web Awesome/virtual host, other trees and Windows WebView2 qualification open |
| R39 | P2 | Diff renderer мог скрыто стать вторым diff algorithm или показать UI-generated projection как authoritative mutation evidence | UI / VBA diagnostics | 9B4 gate: проверить все consumers/DTO; Diff2Html admitted только для source-owned bounded unified diff. Текущие before/after consumers сохраняют один legacy bounded formatter без нового vendor. [Evidence](R39_DIFF_VENDOR_GATE.md) | contained host-neutral; vendor deferred, future unified-diff contract and Windows VBA/WebView qualification open |
| R40 | P1 | Restore confirmation guard фиксировал current module, но не exact backup; подмена `backupId` после preparation могла применить неподтверждённый source | VBA | 6G: dedicated guard связывает exact backup id/module/type/canonical live-source hash и current target existence/source hash; mismatch блокируется до journal/dispatch. Raw CAS hash остаётся storage evidence. [Evidence](PHASE_6G_VBA_RESTORE.md) | fixed host-neutral 2026-08-30; real Windows confirmation/VBE qualification open |
| R41 | P1 | Временный VBA package может остаться после применённого session install при потерянном terminal/cleanup; marker-insensitive probe затем считает совпадающий source обычным `installed` и может выполнить его без очистки | VBA packages / Recovery | 6I: один typed package owner; durable lifecycle id записан в install/cleanup и exact session marker. Probe объединяет live marker/source/type с append-only journal, блокирует run/persistent overwrite при незакрытом lifecycle даже после marker strip; recovery read-only, cleanup только fresh explicit journalled Uninstall. Prepared CAS additionally refuses post-prepare source/type/marker drift before install mutation. Terminal/cancellation/restart/cleanup/marker fault cases pass. [Evidence](PHASE_6I_VBA_PACKAGE_LIFECYCLE.md) | fixed host-neutral 2026-08-30; production Windows/VBE/Trust Access qualification open |
| R42 | P1 | Legacy rename guard связывал source только по hash, не по component type, а executor path не передавал cancellation в prepared→dispatch boundary; одинаковый source после type race мог быть переименован вне подтверждённого состояния | VBA rename / Recovery | 6J: rename-specific typed guard связывает оба имени, source hash/type/code-only state и correlation; backend повторно проверяет hash/type до COM. Cancellation проверяется после durable prepare и effect классифицируется before/intended/mixed; terminal loss recovery read-only. [Evidence](PHASE_6J_VBA_RENAME.md) | fixed host-neutral 2026-08-30; production Windows/VBE/confirmation/cancellation qualification open |
| R43 | P1 | `excel.inspect` перечислял workbook collections без общего bound и для defined name читал `RefersToRange.Value2` без cell ceiling; большой named range мог materialize незапрошенный массив и задержать COM/память | Excel read / Bounds | 7B: один typed inspect owner, 200-item/100-series bounds и truncation; defined names возвращают metadata без `Value2`; `read_range` ceiling передаётся backend и проверяется до values/formulas materialization, затем dimensions проверяются повторно domain owner. [Evidence](PHASE_7B_EXCEL_READ.md) | fixed host-neutral; real Excel COM/protected-sheet/large-workbook qualification open |
| R44 | P1 | HTML data bind/refresh вызывал `_adapter.ExecuteTool` напрямую; partial native switch `excel.inspect`/`excel.read_range` оставил бы отдельный legacy result/limits/error path | Excel read / HTML | 7B injects тот же typed read adapter под уже взятым live-document access; switched public IDs не достигают host adapter, второй operation root/fallback отсутствует. [Evidence](PHASE_7B_EXCEL_READ.md) | fixed host-neutral; Windows WebView2/Excel refresh qualification open |
| R45 | P1 | После mandatory append failure controller правильно не сохранял mutated `UnpersistedSummary`, но reconciliation вызывался только при startup; в том же процессе durable open dispatch мог остаться в UI как running до restart | Persistence / Recovery / UI | 9D2: оба controller path release ownership, discard memory и через один `ChatSessionService` reload exact stream/reconcile once. Pre-dispatch pending сохраняется; possible dispatch становится unknown; fabricated terminal, append retry и tool replay отсутствуют. [Evidence](PHASE_9D2_RUNSTORE_RECOVERY.md) | fixed host-neutral 9D2; Windows controller/WebView qualification open |
| R46 | P1 | Broad Office `AppendTrace(type, ...)` не различал authority/diagnostic и mandatory/best-effort; новый consumer мог записать произвольный event type или принять marker за replay authority | Persistence / Diagnostics | 9D3: closed `SessionEventKind` descriptors + один `IEventStore`; storage lifecycle закрыт для port writes, accepted `session.commit`/ToolPack authority отделена от rejected/causal markers, direct Office string append/read удалён, raw `ChatStore` event API internalized. [Evidence](PHASE_9D3_TYPED_EVENT_STORE.md) | fixed host-neutral 9D3; Windows controller/WebView persistence qualification open |
| R47 | P1 | Session/controller/kernel consumers зависели от broad concrete `ChatStore`, поэтому application code мог обойти intended projection boundary, смешать aggregate operations с artifact/CAS/event internals или создать второй write path при следующем изменении | Persistence / Application | 9D4: один минимальный `IConversationStore` + `ChatConversationStoreAdapter` над тем же backend; active aggregate consumers switched atomically, replaced public conversation API internalized. Recovery выражен intent operation, raw lifecycle/CAS не опубликованы; concrete controller access ограничен artifact/HTML revision owners. [Evidence](PHASE_9D4_CONVERSATION_STORE.md) | fixed host-neutral 9D4; Windows controller/restart/multi-window qualification open |
| R48 | P1 | UI собирал outcome из model `ResponseStatus`, flat `RunExecutionSummary` и Activity; verified change/no-change терялись, legacy `ok` мог выглядеть доказанным, а поздний bridge response — заменить более новую историю | Application / UI / Persistence | 9D5: один immutable `RunViewState` из `KernelState` + source-owned effect evidence; unverified success stays unknown, bridge/catalog/message consumers switched atomically, session-revision ordering and stale integration covered. Flat type/getter/fields/readers removed. [Evidence](PHASE_9D5_RUN_VIEW_STATE.md) | fixed host-neutral 9D5; Windows WebView/reload/confirmation/live-append acceptance open |
| R49 | P1 | Три host-specific physical files (`DocumentIdentity`, `VbaProjectSupport*`) оставались в host-neutral Office assembly; это противоречит owner boundary и позволяет новым COM dependencies обойти OfficeHosts | Architecture / Host | 10B1/10B2 перенесли exact files в OfficeHosts без aliases/duplicate backends. Скрытая internal marker dependency заменена узким public read-only Office.Vba contract, broad friendship не добавлена; boundary-test запрещает обратных Office consumers. [Audit](PHASE_10A_BOUNDARY_AUDIT.md), [10B1](PHASE_10B1_DOCUMENT_IDENTITY_MOVE.md), [10B2](PHASE_10B2_VBA_HOST_BACKEND_MOVE.md) | fixed host-neutral 10B2; production OfficeHosts/VSTO compile, WQ0 и real Windows/VBE qualification open |
| R50 | retired (was P0) | Встроенный runner мог дать ложный pass или затронуть пользовательский документ | Qualification / Application / Host | Qualification Center, packs, helper и in-app admission удалены 2026-09-30; в текущем runtime нет отдельного test executor. Историческое решение: [ADR-0010](../decisions/ADR-0010-qualification-evidence-authority.md). | retired with removed feature; Windows/Office behavior remains open evidence |
| R51 | P1 | Artifact UI смешивает draft и durable semantics: committed resource может не появиться в library до terminal response, generic upload показывает только metadata, Plan помечен JSON, а `v1`/edit/delete по extension создают ложную модель версий и authority | Resources / Application / UI | 11A1 queues the full committed state before model transport and its live correction queues the same revisioned state after every durable tool result, including confirmation continuation. 11A2 adds one replay-derived server projection for immutable/versioned/derived classes and exact heads/history. 11B1–11B3 establish complete exact Plan lineage/UX. 11C1–11C3 establish one HTML lineage/checkpoint owner, inert exact upload import, binding completeness/integrity and guarded export of one pinned CAS revision without JSON normalization. 11D1 adds exact bounded text/source and complete-only sanitized Markdown viewers over the shared gateway without a second transport. [11A1](PHASE_11A1_ARTIFACT_COMMIT_PROJECTION.md), [11A2](PHASE_11A2_ARTIFACT_LIBRARY_PROJECTION.md), [11B1](PHASE_11B1_PLAN_REVISION_GUARD.md), [11B2](PHASE_11B2_PLAN_RESTORE_TOMBSTONE.md), [11B3](PHASE_11B3_PLAN_HISTORY_HANDOFF.md), [11C1](PHASE_11C1_HTML_LINEAGE.md), [11C2](PHASE_11C2_HTML_IMPORT_PREVIEW.md), [11C3](PHASE_11C3_HTML_BINDING_EXPORT.md), [11D1](PHASE_11D1_TEXT_MARKDOWN_VIEWERS.md) | contained through 11D1 host-neutral; live tool-result timing fixed host-neutral, while image/PDF/audio viewers, other committed-resource removal and Windows WebView qualification remain open; WQ/Phase 12 unchanged |
| R52 | P0 | Текущий cross-host выбор чата/документа использует COM/ROT attach: при нескольких Office instances или устаревшем HWND target может быть неоднозначным либо неверным. После bind принятый run закреплён за exact document session, но это не доказывает правильность выбора исходного процесса | Host / Application | Текущий путь: `OfficeHostChatCoordinator` → `OfficeComAdapterProvider` → exact adapter/controller rebind. [Host Fabric](../host-fabric.md) отложен как owner-endpoint registry/lease и typed dispatch на STA владельца без cross-process COM fallback | UI cross-host chats реализованы host-neutral; multi-instance Windows/Office verification и endpoint architecture остаются открытыми |
| R53 | P0 | Browser/files/shell превращают Office assistant в ambient local execution authority; prompt/file/page может расширить доступ, выйти из root, уничтожить данные или использовать Office как application-control bypass | Local Automation / Security | Staged [Local Automation contract](../local-automation-agent.md): prior workspace-session ADR, immutable explicit grants, Resource Fabric reads, guarded/Recycling mutations, browser isolation, typed non-shell process runner and signed isolated worker; raw shell/desktop are separate deny-by-default capabilities | open; design accepted docs-only, no local automation capability is admitted or implemented |
| R54 | P0 | Skill-shaped upload или stale custom package может получить trusted instruction authority без explicit install; flat overwrite/delete теряет provenance/history, а показ skills как chat artifacts смешивает global deletion, context transport и host scope | Skills / Capabilities / Storage / UI | Phase 11 [Skill Library contract](../skills.md): installed package != ChatArtifact, explicit confirmed import, immutable package revisions over core+references, append-only tombstone/restore, exact capability read only, later-run catalog refresh and selected endpoint host scope | open; progressive reads implemented, target history/import/UX accepted docs-only and deferred without expanding WQ-A/Phase 12 |
| R55 | P1 | Release evidence другого build или неподтверждённые сценарии могли быть объявлены квалификацией | Release | In-app admission удалён. Формальный релиз сохраняет signed detached manifest; скрипт проверяет подпись и exact commit/version, а release owner сверяет сценарии и hashes по [release process](../operations/RELEASE_PROCESS.md). | open manual review gate; no in-app pass claim |
| R56 | P0 | Library показывает tool другого host/revision как доступный либо authoring меняет catalog уже принятого run; flat overwrite/delete теряет package provenance и может shadow built-in/skill id | Tools / Host Fabric / Capabilities / UI | Phase 11 [Tool Library](../tool-library.md): сначала read-only selected-endpoint inspector над immutable snapshot, затем exact package history/conflicts, no-shadow, confirmed import and next-run-only refresh after Host Fabric pinning | open; target accepted docs-only, current flat authoring/UI and Windows multi-host behavior not qualified |
| R57 | P1 | Отдельный список проблем мог стать вторым outcome store или скрыть unknown | Diagnostics / UI / Privacy | Proposed Issue Center снят со scope. Текущая [история чата](../trajectory-query.md) читает существующие события, детали и payload открывает по запросу; VBA journal остаётся recovery evidence. | simplified UI delivered; Windows/WebView2 delivery remains open |
| R58 | P1 | Массовая «typed migration» поверх generic `ExecuteTool(ToolCommand)` или unbound/nullable session скрывает старый target/dispatch path, размножает compatibility backends и создаёт ложное ощущение надёжных tools | Office domains / ToolRuntime / Host | 11T0/7D–11T8 switch all current Office families to exact bound sessions/direct typed backends; 11T9A–11T9C and 11J/11K switch VBA/controller/authoring owners. 11T10 deletes `GetBuiltInTools`/`ExecuteTool`, generic catalog, compatibility definitions/results/UI projections and retired fake queues; exact policy/binding is mandatory at snapshot capture. [Evidence](PHASE_11T10_ACTIVE_LEGACY_REMOVAL.md) | resolved host-neutral 11T10; WQ0/WQ-SESSION/host Windows evidence remains open and any failure fixes only the typed direct path |
| R59 | P0 | OpenAI-compatible endpoint может прислать terminal `finish_reason`, но не `[DONE]`/EOF, оставив фактически завершённый model step активным до общего 30-минутного timeout | ModelProtocol / Transport | Streaming reader принимает non-empty `choices[0].finish_reason` как terminal evidence, bounded одну секунду дочитывает optional usage/`[DONE]` и завершает response без inference из model text. Cancellation и общий request timeout сохраняются | fixed host-neutral; open-stream и final-usage regressions pass, real Qwen/live endpoint Windows qualification open |
| R60 | P1 | После direct Outlook switch четыре legacy harness fixture всё ещё ставили queued `outlook.create_draft` result и ожидали generic adapter dispatch; native handler их не потреблял, поэтому full harness был ошибочно красным | Tests / ToolRuntime | 11T10 moved the affected fixtures to direct typed fake state/fault hooks, deleted the retired command/result queue and repeated the complete matrix without restoring Outlook legacy dispatch. [Evidence](PHASE_11T10_ACTIVE_LEGACY_REMOVAL.md) | resolved host-neutral 11T10: full harness 589/589; the original 572/576 result on parent `32a6f7a` remains historical characterization |
| R61 | P0 | Model-facing tool schemas смешивают semantic intent с runtime transport/guard state, поэтому модель или человек в Library вынуждены подставлять URI, UUID, artifact IDs, revisions и cursors; загруженные skill bodies повторяют эту choreography, а flat text-only test form скрывает реальные типы и ограничения | Tools / Skills / Resource Fabric / ModelProtocol / Tool Library UI | Mandatory Phase 11 [all-tool contract audit](../tool-library.md#mandatory-all-tool-contract-audit-r61) и [failure/ownership audit](R61_TOOL_CONTRACT_AUDIT.md): отдельные minimal intent schema и runtime-owned execution context над тем же ToolRuntime; no fabricated opaque values, per-family atomic tool/skill cutover, UI-only built-in documentation, typed Library test controls and reported layout fixes | completed host-neutral through 11O7: semantic intent switches, minimal core, built-in documentation, typed Library Test and layout have focused evidence. The exact R61 inventory was refreshed on 2026-10-21; live-provider tool choice and Windows WebView2/Office WQ-PACK remain open. R54/R56 package-history and selected-endpoint work are separate deferred scopes, not unfinished 11O7 work. |
| R62 | P1 | Ошибка после начала основного `SendChat` закрывала activity и flat `LastRun.Status`, но оставляла authoritative `KernelState` в `running`; после bridge refresh UI бесконечно показывал, что модель думает или выполняет действие | Application / Persistence / UI | Main new-run error path теперь, как уже существующий confirmation path, вызывает `AgentRunState.Interrupt` до diagnostic/save/rethrow. Записанные tool counts/effect evidence сохраняются, возможный незавершённый effect остаётся conservative unknown, retry/replay не добавлен. Source-wiring regression фиксирует обязательный terminal переход | fixed host-neutral 2026-09-02; 3 targeted run-view/tool-error/model-failure regressions pass, MockDemo actual-controller compile 0 errors / 3 existing CA1416 warnings; Windows WebView model/tool-error retest open |
| R63 | P1 | После native cutover HTML workspace `common.html_data_bind` / `common.html_data_refresh` брали document gate, но выполняли вложенный Office data-source read вне owner STA; реальный Excel fail-closed возвращал `document_session_thread_mismatch` | HTML Workspace / HostRuntime | Session-aware source callback направляет только вложенный Office read через exact bound `HostRuntime.ReadDocument`; HTML/CAS работа остаётся вне document gate, retry/fallback не добавлен | fixed host-neutral 2026-09-02; bind/refresh bound-dispatch regression red→green, real Windows Excel/WebView qualification open |
| R64 | P1 | Matching x86 PDFium/Skia are now vendored and packaged, but real Office x86 loading/rendering/model-send behavior has not been executed; a loader/export mismatch could still fail only on the target machine | Resources / Attachment routing / Packaging | Never cross-load the x64 pair. Windows x86 qualification must cover text-readable import/extraction, PDF preview, scanned-page rendering, explicit loader errors and image-capable model sending before x86 support is claimed | updated 2026-09-02: PdfPig closure is IL-only `32/64`; exact-package PE32 x86 PDFium/Skia hashes and host-neutral package wiring are recorded; real Windows x86 execution remains open |
| R65 | P1 | В сложной HTML/VBA задаче модель начала mutation до загрузки подходящих skills и исследования source, создала Skill раньше основного решения, вложила лишний `arguments` в вызов write, упростила dashboard после preflight error и завершила run как успешный без binding/verification evidence | Prompts / ModelProtocol / Skills / HTML | Schema 23 ввела readiness, Task List, root arguments, source → primary deliverable → bind/test → requested reusable authoring и evidence reconciliation; schema 24 закрепила это как явный six-stage workflow с completion gate; schema 25 усиливает open Task List как незавершённый финал. Format repair удаляет лишний `arguments`; HTML/Skill guidance запрещает placeholder degradation и преждевременное skill authoring | contained host-neutral in defaults/repair/skill guidance; saved prompts require explicit review/reset, live-provider and Windows Excel/WebView regression remain open |
| R66 | P1 | Full-document HTML preview вставлял workspace JS после внедрения ECharts и мог найти literal `</body>` внутри minified vendor string; ECharts повреждался, browser выдавал SyntaxError, а vendor text отображался вместо dashboard | HTML Workspace / WebView UI | Scripts вставляются относительно closing body/html исходного документа до vendor head injection. Full-document regression исполняет ECharts и workspace JS; зависимость `Dependencies/echarts.min.js` проецируется отдельно как loaded/read-only, а не как mutable workspace file | fixed host-neutral; local Chromium verifies ECharts 5.6.0 + canvas, exact Windows WebView2 preview/export remains open |
| R67 | P1 | Built-in skills и editable prompt layers могли расходиться с текущими tool schemas: host skills не называли точные операции/DoD, HTML guidance не задавал устойчивую multi-file структуру и ECharts/layout/accessibility lifecycle, а drift exact ids обнаруживался только в live run | Prompts / Skills / Tool catalog / HTML | Schema 24 разделяет authority system/skill/tool, задаёт six-stage lifecycle и запрещает terminal scaffolding; schema 25 усиливает finish gate для Task List и live HTML render evidence. Все common/host built-ins получили prerequisites, exact tools, recovery и DoD; HTML требует split HTML/CSS/JS, bundled read-only ECharts, responsive accessible UI and evidence boundary. Harness разрешает каждую capability-ссылку против catalog и pin-ит изменённый descriptor revision | contained host-neutral; saved prompts require review/reset and target-model complex Excel/VBA → HTML plus Windows WebView2 qualification remain open |
| R68 | P1 | `common.html_data_refresh` менял JSON только в transient workspace projection и не создавал новый active artifact; следующий `getHtmlWorkspace` гидратировал старую ревизию, поэтому кнопка `Данные ↻` выглядела успешной, но preview возвращался к прежним значениям. Экспорт также мог молча скачать chart page без runtime, если bundled ECharts не загрузился | HTML binding / Artifact lineage / Export | Refresh после changed reread фиксирует replacement authoritative HTML head без нового Undo step и возвращает exact resource evidence; verified no-change не создаёт artifact. Regression меняет Excel cell и проверяет JSON плюс artifact snapshot/history. Standalone assembly исполняет pinned ECharts и bound `rnassistant.table.v1` до workspace JS, не содержит Office bridge и fail-closed при отсутствующей dependency. HTML skill/tool descriptions задают точную table shape, source→bind→authoring order и refresh/export DoD | fixed host-neutral 2026-09-03; real Excel cell edit → toolbar refresh → WebView2 rerender and downloaded-file ECharts interaction remain open on Windows |
| R69 | P1 | Artifact Library отправляла immutable `rnassistant.chart` artifact в generic JSON preview, потому что ECharts renderer принимал только inline tool activity | Artifact Library / WebView UI | Chart renderer принимает exact artifact JSON; Artifact Detail выбирает domain preview до безопасного JSON fallback, а Details сохраняет точный payload. Cache keys и browser regression покрывают новый route | fixed host-neutral 2026-09-03; real Windows WebView2 Artifact Library preview remains open |
| R70 | P1 | Один Agent run мог создать chart artifact и HTML workspace revision для одной визуализации; карточка ответа показывала `Ресурсы · 2` (`Диаграмма · HTML workspace`), хотя в чате была одна диаграмма | Chat resource cards / Skills / HTML | Run resource cards скрывают supporting HTML workspace, когда в том же run есть chart artifact, но оставляют HTML-only workspace видимым. HTML skill guidance требует выбрать один visual surface и не вызывать `excel.create_chat_chart` для тех же данных при ECharts/HTML dashboard | fixed host-neutral 2026-09-03; real Windows WebView2 resource-card count and target-model behavior remain open |
| R71 | P1 | После успешного refresh JSON bound data обновлялся, но generated HTML dashboard мог оставаться пустым/старым: модель угадывала имя data source или обращалась к Excel label (`Продажи`) вместо canonical key (`продажи`); также run мог завершиться с открытым Task List | HTML binding / Preview / Prompts / Task List | Table transform сохраняет canonical `columns[].key` и добавляет first-row label aliases в rows; assembled HTML добавляет `RNAssistant.data.first/defaultName` и warning fallback при единственном data source; preflight повышает missing data-source reference до error, когда workspace data уже существует. Schema 25 и task-tracking skill запрещают successful final с open Task List | fixed host-neutral 2026-09-03; real Windows WebView2 live refresh/export and target-model behavior remain open |
| R72 | P1 | Empty `tool_calls` мог завершить model loop после промежуточного ответа модели | ModelProtocol / AgentKernel / Persistence | Conversation-response v5 завершает loop только при `final=true` и пустых calls. `final=false` с пустыми calls отвергается до acceptance и получает bounded format repair; повторный invalid ответ не dispatch-ит tool. `final` не является evidence effect/status | fixed host-neutral; live-provider and Windows target-model qualification remain open |
| R74 | P1 | HTML skill guidance accidentally generalized one user example into a preferred dashboard layout shape, and the general completion gate did not explicitly require final read-back plus bug/regression review before handoff | Prompts / Skills / HTML quality | HTML skill is neutralized around page purpose, information architecture, semantic HTML/CSS/focused JS, bundled ECharts only when needed, and content-driven layout with no fixed widget template. Prompt schema 27 requires latest user-visible read-back, likely bug/regression check, in-scope repair loop and explicit fit-to-handoff decision before successful `final=true` | fixed host-neutral 2026-09-03; saved prompts require review/reset and target-model behavior remains open |
| R78 | P1 | User reports an Agent run that said the task was done but continued repeating actions. Screenshot shows different successive writes to `index.html`/`styles.css` and Task List at 1/3. Exact causal sequence is unknown without the trajectory | ModelProtocol / AgentKernel / ToolRuntime / HTML Workspace / Task List | v5 ends only on `final=true` with empty calls; non-final prose may claim completion. ModelProtocol rejects empty non-final calls before acceptance; successful different writes may still continue. A singleton-mutation boundary now rejects batches containing writes. HTML `write_file` was confirmed to replace existing source without model-visible current-source evidence, while context reduction drops the authored source from later write-result frames. Existing-file replacement now accepts a complete source read actually shown to the model in any accepted request of the same run while that file member and its exact content hash stay unchanged. Focused host-neutral tests cover unseen/current/stale replacement, omitted evidence, unrelated file edits and cross-run isolation. Correlate accepted calls/results, source reads, effect records, Task List revisions and compaction boundaries in the affected run | overwrite and source-carry paths contained host-neutral; original loop cause and target-model/Windows/WebView2 behavior still open pending trajectory |
| R79 | P1 | Freshly created HTML files were found, but the model read their exact file targets with workspace-only `structure`; repeated view errors stopped the run | Resource reader / HTML workspace | Model-facing read negotiates this exact mismatch to complete `source`, names the actual representation, and retains exact read evidence. Find/skill usage states which view belongs to root and file; all other unsupported views still fail | fixed host-neutral 2026-09-28; target-model/Windows/WebView2 regression open |
| R80 | P1 | Active Task List could silently lose unfinished stages or permit `final=true` while still open; a Windows screenshot shows `task_list_not_terminal` after an attempted completed close with the list at 1/6, followed by run failure | Task List / Agent completion | Saves preserve goal and prior step text/order; different scope requires `superseded`. Completed close still requires every step completed. Rejected close now names unchanged unfinished indexes; a tool call between premature finals permits correction, while consecutive premature finals fail | mitigated host-neutral; focused harness passes, exact Windows/target-model recovery remains open |

R78 observation follow-up (2026-09-28): a complete read shown to the model in an
earlier accepted request of the same run now remains valid for whole-file HTML
replacement while that file's member identity and exact content hash match.
Unrelated workspace file changes and later context reduction no longer force
repeated reads. A changed file, foreign run or read never shown to the model is
still rejected. The affected Windows run trajectory is still needed to confirm
the exact historical sequence.

R78 context follow-up (2026-09-29): completed mutations were folded without
their exact after-state; compaction could remove the last complete source/text
read. Current published VBA, Markdown, Plan and HTML file source is now carried
as an authority-checked model observation, including across compaction. Older
versions remain folded or stale. Oversized current source fails the request
budget explicitly. Host-neutral tests cover the next HTML overwrite with this
observation; the reported run's historical cause and live model/Windows result
are still open.

Historical R78 follow-up described a `repeated_refresh_required_failure` guard
after three `ConflictNoEffect/RefreshRequired` calls without a satisfying read.
The 2026-10-01 source audit finds no such guard/code in the current runtime;
`AgentKernel` has an identical-unknown-call guard and overall iteration limits.
Do not count the historical statement as current protection. The shared recovery
and no-progress work is open in the current continuity incident above. Model
projection now omits source hashes; exact evidence remains runtime-owned.

## Архитектурный аудит 2026-08-28

Baseline `15dea46` (Phase 3B2). Проверены target contracts и Phases 4–12 master plan против canonical conversation/resource/session/VBA docs и точечных runtime contracts. Это аудит документов и границ, не повторная проверка всего runtime или Windows qualification. R29 — подтверждённый design bug; остальные строки уточняют противоречия/пробелы плана и существующие риски, не объявляют новые runtime failures воспроизведёнными.

| Контур / риск | Найденное противоречие или пробел | Исправленное требование и gate |
|---|---|---|
| ID / R29 | Master §7.1 продолжал представлять model-generated ID как окончательный контракт | Действующий v3 отделён от обязательного runtime-ID correction. Raw response неизменяем, mapping хранится в accepted event; replay не генерирует ID, collision не вызывает model repair после switch |
| Effect evidence / R01, R23 | `WriteOk` invocation count можно было принять за verified writes; policy `verification` не доказывает actual read-back | §§7.3–7.6: typed evidence отдельно от policy/status, no-op отдельно от фактической записи; Phase 4 fake-handler и Phases 6/7 domain cases |
| Batch/control ownership / R26 | Phase 4 поручала whole-response batching ToolRuntime, хотя порт исполняет один call; target v1 не объяснял pending/awaiting-user | Полный batch проверяют ModelProtocol/kernel до первого dispatch, на runtime policy; ToolRuntime сохраняет typed control signals и возвращает record, kernel учитывает/сохраняет один раз. Не считать любой read independent local |
| Resources / R30 | §7.8 предлагал CAS `content_ref`, а §7.4 не сохранял transport для больших результатов | Удалён новый envelope/transport; сохраняются ResourceRef и существующие bounded readers/serializer references. Gates Phases 4/8 |
| ToolPack / R05, R06 | Snapshot по IDs и запрет LRU не определяли изменение handler/policy, compaction и admission limits | §7.7/Phase 8 pin-ят schema+policy+binding, проверяют budget до publication, восстанавливают exact schemas после compaction. Намеренный переход к конечному immutable core pack сохранён, текущий LRU не меняется заранее |
| Host / R04, R09 | Сериализация только writes оставляла guard-read/read-back вне явно заданного критического окна | §7.9/Phase 5: один bound target/reentrant gate для live read/prepare/write/read-back и manual/resource paths, без ожидания LLM/пользователя под document lock; tests гонок/identity/lock order |
| VBA / R07 | Нормализация transport/comparable source не была явно отделена от raw CAS identity | §10/Phase 6: JSON decode один раз, raw bytes и comparable hash различаются; literal backslashes/строки/комментарии не меняют смысл |
| Persistence / R03, R11 | «Разделить events» и «каждый write возвращает terminal result» допускали второй store или выдуманный terminal при сбое persistence | Phases 6/9 сохраняют один chat stream и domain journals, ordered durable barriers и unresolved evidence после сбоя; no replay effects. Actual minimal replay из 3B2 не объявляется полной Phase 9 матрицей |

Также исправлены stale v2/model-owned status и media-repair формулировки в canonical session/conversation docs: они противоречили active v3 и существующей materialized-step lifetime. Последующая реализация должна читать актуальный контракт, а не исторический пример. Diff/локальные ссылки проверяются без build/tests; R28/R29 и Windows gates этим аудитом не закрываются.

## Live report 2026-08-28 — duplicate call ID и streaming

Пользователь указывает последний HEAD (локально `c1628ce`); build SHA на фото не виден. На фото событие `#32 agent.response.rejected`, stage `model.attempt.rejected`, `FailureKind=invalid_model_response`, `Attempt=0`: `Tool call id already exists in the accepted run: call_html_upsert_dashboard. Use a new id.`

- R26 / ModelProtocol Phase 2C3C, ID ownership switch Phase 3B2: источник текста — `ConversationResponseParser`, проверка ID по accepted-run context до dispatch. Этот attempt не выполняет calls и не доказывает ни отказ HTML executor, ни конечный провал run: ModelProtocol допускает bounded repair. Нужны предыдущий accepted call/result с тем же ID и последующие rejected/accepted/terminal events, чтобы отличить повтор ID моделью от ошибки scope/confirmation bookkeeping; защиту не ослаблять и ID скрыто не переписывать. Повтор ID не доказывает повтор той же операции или arguments.
- R28: streaming не отключён фазой. `LlmClient` использует `StreamResponses`; `ConversationStreamProgressProjector` извлекает только root `message` и отдельный provider reasoning, `AssistantWebBridge` передаёт deltas в `app-core.js`. HTML внутри tool arguments не показывается как поток ответа, пустой/поздний `message` может выглядеть как пауза. Это возможное объяснение, не установленная причина жалобы. Для локализации нужны настройка streaming, provider/model, request/response и stream chunk events с таймингами из того же run; отдельно проверить доставку в реальном WebView на Windows x64 + Office + VS 2022.

Уточнение пользователя: после repair получен неполный HTML и показана страница без части кода. В текущем `ModelProtocolClient` repair заново генерирует ответ из accepted history + ошибки, без отклонённого payload; `HtmlArtifactToolExecutor.UpsertFile` заменяет всё содержимое, а `ValidateFile` проверяет путь/размер/тип, не полноту HTML/JS. Это объясняет возможную цепочку, но оба payload и результат записи не предоставлены. Проверка Git: до cutover `dbb8ce1` прежний parser проверял уникальность только внутри ответа; с 2C3C действует accepted-run scope. ID задаёт модель, prompt требует уникальности, schema задаёт непустую строку с description, а локальный accepted-ID snapshot не является ограничением генерации. Host-neutral duplicate tests доказывают отказ, не отсутствие повторов у live provider. Повторное использование ID моделью могло существовать раньше и стать видимым после усиления проверки. Первичная диагностика — ModelProtocol/Phase 2 follow-up; при неверном scope — runtime owner/3B2. Автоматического устранения этого сценария будущим kernel switch план не гарантирует; перед runtime fix нужен отдельный согласованный scope.

R29 зафиксирован отдельным багом, а не допустимым поведением незавершённой фазы. Полный `*.events.jsonl`/trajectory export не предоставлен: точная пара исходного/repaired HTML и корректность accepted-ID scope пока не проверены. Runtime fix, harness, live-provider и Office validation здесь не выполнялись.

## R29 — Runtime должен владеть идентификаторами вызовов

**Текущий статус:** исправлен host-neutral отдельным v4 correction после 3B2 и architecture audit; [точная проверка и ограничения](R29_RUNTIME_CALL_IDS.md). R28 не исправлен. Windows/controller/live-provider gates остаются открытыми; original/repaired HTML пользователя не предоставлены.

- **Исходный дефект:** v3 prompt/schema/parser требовали model-generated ID и run-wide уникальности. ID — служебная связь call → pending confirmation → execution/result → history/trajectory, а не содержимое пользовательской задачи. Обязательность ID в runtime не обосновывает обязанность модели его придумывать. Ранее введённая проверка защищает целостность учёта, но оставляет ненужную причину отказа и полного repair; это ошибка распределения ответственности в контракте.
- **Происхождение и границы:** model-generated IDs существовали до v3; Phase 2C3C (`dbb8ce1`) расширила проверку с одного ответа до accepted run. Новый kernel 3B1 также принимает calls с ID и проверяет повторы, поэтому один switch 3B2 баг не устраняет. Повтор ID не доказывает повтор операции; выдача разных IDs сама по себе также не предотвращает повторение одного действия. Automatic tool retry/deduplication сюда не добавлять.
- **Реализованное исправление:** модель возвращает `message` и calls с `name`/`arguments`; единственный runtime owner назначает уникальный ID каждому принятому вызову после валидации, до записи accepted call, confirmation и dispatch. ID сохраняется один раз и используется для результатов, history/native tool-role transport и continuation; replay не генерирует его заново. Назначать ID только готовому результату слишком поздно. Оригинальные `message`/`name`/`arguments` не требуют новой генерации из-за ID.
- **Scope исправления:** отдельный protocol correction Phase 2 со start/confirmation и kernel consumers Phase 3. Model-facing version, §7.1 master plan, canonical protocol/ADR, schema/prompts/parser и accepted history writers/readers переключены атомарно на v4. Model-ID path удалён без скрытого переименования или dual-contract fallback; несовместимая история — explicit skip/reset без удаления данных. Новая domain/UI feature и реализация Phase 4 сюда не входят.
- **Критерии закрытия:** модель не генерирует ID; последовательные calls и batch получают разные runtime IDs; один call сохраняет ID через confirmation, compaction/replay и смену runtime RunId; results во всех поддерживаемых roles однозначно связаны с calls. Длинный HTML проходит из валидного ответа в tool посимвольно без ID-triggered repair, rejected attempts ничего не исполняют, replay не повторяет effects. Проверки безопасности/schema/arguments сохраняются. Production controller/WebView — отдельная Windows x64 + Office + VS 2022 validation; качество HTML как программы не гарантируется одной этой правкой.

Новые дефекты вне текущей фазы фиксировать здесь или в [BACKLOG.md](BACKLOG.md),
не исправлять попутно. Исключение P0 требует отдельного явно ограниченного изменения.

## Baseline checks isolated during continuity work — 2026-10-01

Clean source archive of HEAD `dfa154e28e0d90c4195f01fdab6dd4243e70b13c`
reproduces three failures also seen with the continuity changes:
`PromptResourcesReadPublishedTemplates` (50 mutable settings loads, expected 0),
`PromptResourcesFailClosed` (8 loads, expected 0), and
`ResourceSchemaMappingDerivedPublication` (old copied workspace restore fails).
Owner: catalog/settings read boundary and resource fork/restore. Investigate as
separate slices; do not waive these tests or label the full harness green. No user
history or copied artifact was deleted to make the checks pass.

## Excel structural deletion and false cancellation labels — 2026-10-15

Owners: Office Excel deletion domain/bound backend; Core execution metadata and
Office/Web presentation. A screenshot showed `clear_range` repeatedly targeting
an extra table header, with runtime replay refusals displayed as cancellations.
The cancellation mapping is reproduced in code and corrected with explicit
`WasCancelled` metadata. The exact original COM failure cannot be established
from the screenshot alone.

`excel.delete_rows_columns` now supports explicit table/worksheet scopes. Table
header clear refuses before dispatch and points to structural deletion. Target
preparation survives approval; drift and possible partial effects never authorize
replay. Five focused fake-backend scenarios pass, including the seven-to-six
column example, both axes/scopes, invalid selection, drift, divergent/unavailable
read-back and confirmation state. Cancellation projection and Web checks pass.

**Open Windows/Excel evidence:** the new COM path was not built or executed here.
Verify table column/row deletion with totals, hidden headers, last data row,
formula reference rewriting, nearby data, worksheet shifts, protection, bound
workbook switching/closure and partial COM failure. Cell/structure read-back is
not qualification of formatting, charts or dependent formula semantics.

The full R61 inventory check still reports seven Common catalog differences
outside this change: `common.file_create/copy/patch`, `common.resources_search`,
`common.resources_outline`, `common.resources_read` and `common.skills_load`.
The updated Excel rows match the captured catalog. Owner: Common catalog/property
inventory maintenance; review those contracts before refreshing their baseline.
This task does not alter those Common contracts.

## Устаревшая product-shell-parity fixture — 2026-11-02

`tests/web/product-shell-parity.test.js` останавливается до проверок production:
ищет `#main .page-header` в замороженном Demo, где сейчас `#workspace-region`
и Dockview. Owner: Web test fixture. Сверить селекторы с действующим Demo отдельно;
этот сбой не является evidence о геометрии Office/WebView2.
`tests/web/chat-composer-layout.test.js` в изолированном DOM вручную ставит
`navigation-closed` без реального Shell layout: при 740 px composer сжимается до
26 px, rail перекрывает context meter. Реальный `web/index.html` в Chromium
раскладывается корректно; fixture требует отдельного обновления.
