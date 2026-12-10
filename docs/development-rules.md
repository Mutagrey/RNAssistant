# Правила разработки RNAssistant

Статус: канонические постоянные инженерные правила проекта.

Этот документ определяет общие правила ответственности, контрактов, размещения
кода, изменений и проверок. Он не копирует точные domain/protocol contracts и не
задаёт временный порядок стабилизации.

Краткая карта владельцев и правило выбора документа находятся в
[docs/README.md](README.md).

## 1. Владение документацией

| Документ | За что отвечает | За что не отвечает |
|---|---|---|
| Этот документ | Постоянные инженерные правила и Definition of Done | Точное runtime-поведение отдельного domain |
| [Architecture](architecture.md) | Текущие слои, зависимости, владельцы и основные потоки | История миграции и evidence |
| Domain/protocol docs | Точный текущий контракт соответствующей области | Общий процесс разработки |
| [Stabilization master plan](stabilization/STABILIZATION_MASTER_PLAN.md) | История маршрута переноса и прежних gates | Очередь текущих задач или постоянные правила |
| [Progress](stabilization/PROGRESS.md) | Рабочий baseline, текущие приоритеты и непроверенное evidence | Новый источник архитектурных правил |
| ADR | Причина и контекст принятого решения | Оперативный статус реализации |
| Phase/evidence reports | Исторические команды и результаты проверки | Текущий контракт |
| README | Установка, запуск и пользовательский обзор | Каноническое описание protocol/runtime |

Если документы противоречат друг другу, не выбирать удобную трактовку молча.
Для поведения исправляется domain/protocol doc, для текущих приоритетов — начало
`PROGRESS.md`, для общего правила — этот документ. Исторический ADR или phase
report не отменяет более новый канонический контракт.

## 2. Приоритеты решений

В порядке убывания приоритета:

1. Сохранность пользовательских данных.
2. Отсутствие ложного успеха.
3. Детерминированность и fail-closed поведение.
4. Наблюдаемость и восстановимость.
5. Простые границы и один владелец состояния.
6. Тестируемость.
7. Производительность и совместимость.
8. Ширина функциональности.

Нельзя сохранять fallback или совместимость, если они скрывают ошибку, меняют
target или делают внешний эффект недоказуемым.

По ходу работы оценивай необходимость усложнения на основе уже доступного контекста.
Предпочитай существующего владельца и минимальное достаточное решение. Новый слой
оправдывается текущей задачей; пункт плана или возможный будущий consumer сами по себе
не требуют нового кода. Это часть обычного рассуждения, без отдельного этапа ревью,
отчёта или обязательных tool calls. Принятые решения не пересматривай без новых
существенных фактов или изменения scope. Рутинные и обратимые решения в согласованном
scope принимай самостоятельно; уточняй только существенный выбор, который нельзя
разрешить по контексту и который меняет пользовательское поведение или объём работы.
Проверки определяются изменённым поведением, конкретным риском и требованиями §9;
само это правило не запускает новые или повторные build/test/review. Действующие
инварианты и обязательные проверки сохраняются.

### Исправление класса ошибок

1. Рассматривай сбой или тест как пример. Сформулируй ожидаемое поведение независимо
   от данных примера и найди первое место, где система нарушает этот инвариант.
2. Проследи, какие потребители и параллельные реализации зависят от того же правила.
   Учитывай применимые инструменты, хосты, режимы и агентов. Исправь общую причину
   у владельца поведения и охвати все затронутые пути в рамках задачи. Локальное
   решение обоснуй границей контракта. Обобщай только подтверждённое общее поведение.
3. Не подгоняй код, промпт, данные или критерии успеха под конкретный прогон.
   Если ошибочен сам тест, обоснуй изменение ожиданий действующим контрактом.
4. По §9 проверь исходный случай и, для общего правила, существенно другой сценарий
   с той же причиной. Если есть риск чрезмерного обобщения, проверь и границу, где
   правило должно перестать действовать. Используй существующее покрытие, добавляй
   проверку только для недостающего риска.
5. В результате кратко укажи область действия исправления, фактически проверенные
   сценарии и открытые пробелы, включая затронутые пути за пределами задачи.

## 3. Границы и ответственность

### Главное архитектурное правило: смысл решает модель, технику исполняет runtime

Модель принимает смысловые решения: цель, предмет и намерение действия. Runtime
самостоятельно выполняет все технические действия, которые можно однозначно,
безопасно и детерминированно выполнить без изменения этого намерения: в пределах
существующих policy, guards, authority и confirmation он нормализует вход,
восстанавливает собственные connections/adapters, выполняет допустимый bounded retry,
исправляет transport/protocol mechanics, завершает lifecycle/cleanup, фиксирует
evidence и устраняет технические причины ошибки.

Правило обязательно для проектирования каждого tool, обработки ошибок и жизненного
цикла агента. Сначала устраняется дефект в слое, который породил ошибку. Runtime
восстановление допустимо только после этого и только для действительно неизбежной
технической ошибки модели или внешней среды, которую нельзя устранить до границы
восстановления. Recovery не является способом компенсировать ошибку собственного
контекста, состояния, binding, ownership или lifecycle.

Техническая ошибка механизма не должна автоматически становиться новой задачей для
LLM. После исправления слоя-источника runtime определяет, может ли он устранить
неизбежную причину, не меняя исходное намерение модели, и только затем возвращает
модели смысловой результат или неразрешённый смысловой выбор. Модель не получает
задачу вручную обходить внутренние сбои через другой tool call, другой набор
технических шагов или repair механизма.

Восстановление обязано сохранять причину и факт выполненного действия в typed
evidence; успешный recovery не превращает исходную ошибку в скрытый успех. В частности,
запрещена цепочка «слой сформировал неверный контекст или потерял состояние → возникла
ошибка → runtime повторно прочитал или разрешил ресурс → первопричина исчезла из
результата». Неверный контекст, потерянное состояние и stale identity исправляются у
владельца, а не маскируются повторным acquisition. Повторяющаяся recovery-компенсация
вокруг собственного пути является сигналом дефекта и требует удаления компенсации
после исправления слоя-источника.

Автоматическое исправление не расширяет authority, не меняет semantic target, не
повторяет возможный внешний эффект с состоянием `unknown` и не угадывает неоднозначное
намерение. Если для продолжения нужен такой выбор, runtime останавливается fail-closed
и возвращает typed failure с предметным контекстом. Цель правила — устранить целые
классы лишних решений модели, а не только сократить число tool calls.

| Контур | Владеет | Не владеет |
|---|---|---|
| `RNAssistant.Core` | Модели, storage, LLM transport, ModelProtocol, pure parsers/algorithms | Office, COM, VSTO, WinForms, WebView2 |
| Application façade/controller | Начало и продолжение use case, leases, cancel, confirmation, передача typed результата | Domain semantics, COM workflow, JSON protocol repair |
| `ToolRuntime` | Exact id lookup, schema/policy validation, confirmation gate, dispatch/effect record | LLM provider, UI, внутренние правила Excel/VBA/HTML |
| Tool handler | Тонкий typed adapter от tool contract к одному domain owner | Полный workflow domain или второй store |
| Domain service | Предметные правила, guards, mutation boundary, read-back и domain outcome | UI rendering, provider protocol, выбор активного документа |
| `RNAssistant.OfficeHosts` | Bound Office session, STA/COM, host identity и interop backend | Model loop, chat lifecycle, пользовательская интерпретация результата |
| Resource Fabric | Identity, canonical URI, revision, bounded list/search/read и CAS references | Execution authority, confirmation, mutation outcome |
| Persistence | Append-only факты, CAS, replay и projections | Выбор следующего шага и вывод успеха операции |
| `web` | Typed UI state, ввод и presentation | Tool dispatch, effect inference, durable state |

Новый domain не должен требовать изменения `AgentKernel`. Изменение UI не должно
менять правила выполнения tool. Добавление resource provider не должно менять
ModelProtocol.

### Локальность зависимостей

Обязательный критерий допуска любой сторонней зависимости — полностью локальная
работа без телеметрии и внешних запросов. Он действует для существующих поставок,
новых компонентов и обновлений, включая вложенный код, транзитивные пакеты,
плагины, DLL, workers и экспортируемые материалы.

- Поставляй локально весь необходимый код, шрифты, стили, данные и прочие ресурсы.
  Зафиксируй версию, происхождение, целостность и лицензии. URL источника служит
  для подготовки поставки.
- Исключи сбор и отложенную отправку телеметрии, аналитику, отчёты о сбоях,
  сетевую активацию, проверки обновлений, CDN, догрузку и сетевой fallback.
  Учитывай запуск, простой, ошибки и завершение. Даже заблокированная попытка
  внешнего запроса нарушает критерий.
- Проверь код и настройки фактической поставки, затем профильный сценарий
  с чистым кешем, отключённым внешним доступом и наблюдением попыток обращения.
  Фиксируй версию, покрытые пути и пробелы проверки. Для непроверенного поведения
  сохраняй открытый риск. При нарушении исключи механизм из поставки или замени
  компонент до его принятия.
- Явные сетевые операции продукта, например запрос к настроенной модели или
  открытие выбранной страницы Browser, принадлежат соответствующему владельцу.
  Разрешение такой операции ограничено её назначением. Сторонний компонент
  обязан выполнять свою локальную функцию автономно.

## 4. Контракты и владение состоянием

- У состояния, решения и durable факта должен быть один владелец. Остальные слои
  получают typed command, result или projection.
- Межслойные и bridge-границы типизированы. Anonymous payload, ad-hoc `JObject`
  parsing и произвольные строковые статусы не добавляются как application contract.
- Model-facing schema описывает semantic intent: цель и действие, понятные модели
  и человеку.
- `ResourceRef`, URI, revision, cursor, offset, UUID, content hash, collection
  fingerprint, confirmation и prepared guard принадлежат runtime. После
  переключения семейства они не входят ни в model-facing schema, ни в обычный
  Tool Result/`RUNTIME_CONTEXT`/history projection: exact значения остаются только
  в typed durable event и execution evidence. Модель получает semantic target и
  предметный результат, а не opaque handle; замена `ResourceRef` на новый
  `candidateId` запрещена.
- Согласованное исключение для межагентного общения: короткий публичный `agent_id` из
  `agents.list`/provenance служит только адресом `agents.send`, без resource authority
  и доступа к истории собеседника. Storage chat/chain/run IDs остаются runtime-only.
- Исключения ограничены exact public tool/skill id, когда это реальная выбираемая
  semantic identity, и runtime-generated `tool_call_id` внутреннего Tool Result (не model wire).
  В JSON-профиле модель связывает результаты через batch-local `call_index`;
  внутренний `tool_call_id` нужен только для сопоставления принятого вызова с результатом,
  никогда не является argument и не создаётся моделью. Короткое имя `T1` остаётся
  в журнале и Inspector; finish цитирует отдельно выданное eligible `E1`
  по reference revision 4 в [текущем контракте](protocols/CONVERSATION_RESPONSE_V8.md). `R1@v2`
  допускается только как метка наблюдения в owned context header: это не runtime
  revision, не target инструмента и не authority. Канонические значения остаются закрытыми.
- Resource — данные, Tool — действие. Resource read не выдаёт execution authority.
- Потеря актуальности отзывает основание для работы с текущей версией. Уже
  прочитанное остаётся историческим наблюдением для сравнения и расчётов.
  Runtime помечает происхождение, учитывает бюджет и границы доступа, отдельно
  проверяет актуальное основание для мутации. Повторное чтение требуется,
  когда задача зависит от текущего состояния и доступных данных недостаточно.
  Подробности в [Resource Fabric](resource-fabric.md#historical-input).
- Safety-critical решение не принимается по словам в model message, exception text
  или UI label.
- Контракт должен быть минимальным и закрытым. Большой union из несвязанных
  действий не лучше множества избыточных tools.
- Fallback, alias, compatibility adapter и формат совместимости всегда явны. У
  временного adapter есть owner, consumers, причина и ближайший removal gate.

Текущая детальная граница model-facing tools определена в
[Tool Library](tool-library.md), а Resource Fabric — в
[resource-fabric.md](resource-fabric.md).

## 5. Protocol и внешние эффекты

- Protocol version меняется атомарно: parser, schema, prompts, history preflight и
  consumers переключаются вместе, без dual-write и скрытой нормализации.
- Текущий model response — [conversation-response v8](protocols/CONVERSATION_RESPONSE_V8.md):
  `action`, `reason`, поля действия и `message` последним, если он присутствует;
  для execute/reflection `message` необязателен. Вызов содержит только
  `name` и `arguments`. Runtime назначает IDs.
- `execute` требует непустой `tool_calls`; `reflection` сохраняет решение и
  продолжает ограниченный цикл; `finish` завершает run с честными `results`.
  Эффект ответом модели не доказывается.
- `ok` означает успешное выполнение контракта tool, но не обязательно изменение.
  Изменение доказывается отдельным dispatch/read-back evidence.
- Возможный внешний эффект после dispatch, который нельзя подтвердить, имеет
  состояние `unknown` и никогда не повторяется автоматически.
- Write/mutation recheck выполняется непосредственно перед dispatch, а результат
  определяется read-back или явной невозможностью его получить.
- Provider retry, protocol repair и tool retry — разные политики. Model repair не
  может повторно исполнить уже принятый tool call.
- UI lifecycle, execution health и model narrative остаются независимыми.

Точный wire contract хранится в
[conversation-protocol.md](conversation-protocol.md) и
[CONVERSATION_RESPONSE_V8.md](protocols/CONVERSATION_RESPONSE_V8.md).

## 6. Persistence, target и concurrency

- Единственный durable источник чата — append-only typed event stream. Session,
  history, headers, UI state и trajectory являются replayable projections.
- Большие неизменяемые payloads хранятся в SHA-256 CAS. Производная SQLite-проекция
  чатов допускается по [ADR-0012](decisions/ADR-0012-chat-sqlite-projection.md):
  её можно удалить и пересоздать из JSONL; она не становится источником истины.
  Другой durable индекс или mutable snapshot требует отдельного решения.
- Materialized model request сохраняется до network dispatch.
- Write target выбирается до run и закрепляется за exact document session.
  Переключение активного окна не меняет target уже принятой операции.
- Guard, preparation, dispatch и read-back одной document operation сериализуются
  одним владельцем. Gate не удерживается во время ожидания модели или пользователя.
- Recovery восстанавливает факты, но не переисполняет возможный внешний эффект.
- Удаление CAS разрешено только после полной fail-closed проверки reachability.

Точные durable contracts определены в
[session-events.md](session-events.md) и
[cas-maintenance.md](cas-maintenance.md).

## 7. Файлы и физическая структура

- Размер файла — сигнал для оценки, а не формальный gate. Цель — одна понятная
  ответственность и локально проверяемое ближайшее изменение.
- `AssistantController` содержит orchestration и composition, но не reusable
  domain behavior. Самостоятельное поведение выносится в тематический service.
- Tool handlers и host adapters остаются тонкими; сложный workflow принадлежит
  domain service.
- `partial` допустим для организации façade или как короткий механический шаг, но
  сам по себе не создаёт новую границу ответственности.
- Не создавать `Common`, `Manager`, `Engine`, общий callback-bag или универсальную
  state machine без конкретной границы и действующих consumers.
- Новый `.csproj` нужен только при реальной dependency/platform boundary.
- Folder задаёт тематического owner, но не требует массового namespace rename.
- Сохраняются C# 7.3 и .NET Framework 4.8. Новый `.cs` явно добавляется в old-style
  `.csproj`.
- Host-neutral код не размещается в VSTO/add-ins. `web` остаётся static, без
  npm/bundler.
- Secrets не хранятся в репозитории; API key остаётся под DPAPI CurrentUser.

Рефакторинг оправдан, только если следующее конкретное изменение после него можно
понять и проверить без чтения несвязанных областей. Снижение числа строк само по
себе не является результатом.

## 8. Изменения и миграции

Обычный change затрагивает один domain, его релевантные tests и только необходимые
docs/UI projections.

После основного архитектурного cutover обычная работа идёт в `main`
([ADR-0011](decisions/ADR-0011-working-baseline-and-trunk-development.md)). Ветка на каждую
задачу не нужна; отдельная ветка оправдана параллельной разработкой, рискованным
экспериментом или явным PR. Наличие старой `stabilization/16.1` не запрещает
исправления в `main`; незавершённые чужие изменения нельзя автоматически переносить,
коммитить или удалять. Приоритет — реальные дефекты и качество работающей системы.
Новая возможность требует конкретной пользовательской цели, владельца и проверки,
но не разрешения из исторической фазы. Release qualification не блокирует обычный
bugfix; непроверенное Office поведение не объявляется квалифицированным.

Завершённый продуктовый срез получает одно повышение версии в завершающем commit
вместе с записью в `CHANGELOG.md` → `[Unreleased]`: исправление/улучшение существующего
поведения — patch, новая возможность — minor, намеренная несовместимость опубликованного
контракта — major. Docs/tests-only, промежуточные commits и рефакторинг без изменения
поведения не повышают версию. Классификацию и bump выполняет владелец изменения;
отдельное release approval для обычного patch/minor не нужно. Применяются
[Versioning](operations/VERSIONING.md), включая suffix и переход от прежней заморозки.
Номер development-версии не требует Windows qualification и не закрывает её gaps.
Tag, публикация и release workflow остаются отдельными явно назначенными действиями;
правило bump не даёт разрешения на автоматический commit/push.

- Source-generating tools и patches проверяют итоговый owner/module после правок,
  а не только отдельные hunks. Изменённый source не должен оставлять duplicate
  top-level procedures, declarations или заменённые legacy copies, если сам язык
  явно не разрешает такую форму. Модель может удалить superseded duplicate только
  когда intended final implementation однозначен; иначе tool завершается
  fail-closed вместо угадывания, какая копия должна победить.

Предпочтительная последовательность для смены контракта:

1. Зафиксировать рискованное текущее поведение, если без этого оно неочевидно.
2. Ввести минимальный новый контракт.
3. Переключить всех consumers текущего slice.
4. Проверить новый путь.
5. Удалить заменённый implementation, fallback, alias и obsolete tests.
6. Обновить канонический документ и текущий progress.

Introduce/adapt/switch/delete не обязаны быть четырьмя commits. Проверенный
switch/delete допустим одним атомарным изменением. Длительное сосуществование
legacy/new/fallback runtime запрещено.

Не смешивать behavior change с массовым форматированием, rename, новой product
feature или работой другого domain. Найденный соседний дефект фиксируется в risk
register/backlog, если он не угрожает данным и не создаёт ложный успех.

## 9. Тестирование по риску

### Доступ к пользовательской Windows-машине

Пользователь может передавать только фотографии экрана. Не запрашивать логи,
экспорты диагностики, файлы, дампы или иной перенос данных с этой машины.
Причины исследовать по исходникам, локальным воспроизведениям и фото; нужные
стадии, коды ошибок и результаты показывать в читаемом экранном представлении.
Отсутствующее host evidence сохранять как открытый gap; оно не блокирует
независимые исправления. Не повторять запросы на недоступную передачу данных.

Цель тестов — защитить значимый инвариант и дать локальный сигнал о регрессии, а не
достичь процента покрытия. Процент coverage может быть диагностикой, но не является
Definition of Done.

### Что обязательно проверять

- Pure parsers, schema validation, reducers, guards и нетривиальные algorithms.
- Изменённое поведение: нормальный сценарий и значимая ошибка.
- Write/mutation: отказ до dispatch, успешный read-back, no-change и
  failure/unknown после возможного dispatch.
- Исправленный дефект: regression на его причину на ближайшей устойчивой границе.
- Model-facing schema/discovery: deterministic contract checks; representative
  model/live eval только когда изменение заявляет улучшение выбора, аргументов или
  prompt usability. Scripted правильные аргументы не доказывают понятность модели.
- Persistence/replay/CAS/concurrency: повреждение, interruption и recovery там, где
  изменение затрагивает эти состояния.
- Security, permissions, bounds и destructive operations.
- Versioned wire/bridge/API contract при изменении его формы.

### Что не тестируется автоматически по умолчанию

- Trivial getters/setters, константы, простые constructors и механические DTO
  mappings без отдельного риска.
- Поведение framework/vendor, которое проект не изменяет.
- Каждая внутренняя ветка после того, как публичный инвариант уже надёжно покрыт.
- Косметический CSS/layout без логики.
- Generated/VSTO metadata обычным host-neutral unit test.
- Один и тот же инвариант во всех слоях только ради увеличения coverage.

### Минимальная достаточная проверка

| Тип изменения | Проверка |
|---|---|
| Только документация | Diff и затронутые links/anchors; без build/harness |
| Локальное Core/Office-neutral поведение | Минимальный релевантный harness filter |
| Static UI или typed bridge | Релевантный JS/contract test |
| Model-facing contract/usability | Contract tests и назначенные representative eval scenarios |
| Несколько подсистем или общая инфраструктура без достаточного targeted coverage | Full host-neutral harness |
| COM/VSTO/controller delivery wiring | Windows x64 + Office x64 + VS 2022 gate |
| Release milestone | Только явно назначенная release/qualification matrix |

Full harness не заменяет Windows/COM проверку. Число файлов или assemblies само по
себе не требует full run. Успешный результат переиспользуется только при неизменных
релевантных sources, tests, dependencies, build settings и environment.

Команды и filters перечислены в
[Harness README](../tests/RNAssistant.Harness/README.md).

### Сравнение моделей

Модель — конфигурация environment/profile одного RNAssistant runtime, а не
вариант реализации агента. При переключении допустимо менять только `BaseUrl`,
`Model`, лимит контекста, явный response mode, instruction role по поддержке endpoint,
reasoning/thinking и capability metadata. Смена `SystemPromptRole` сохраняет текст
инструкций; роль фиксируется в run metadata, без автоматического выбора по имени модели. `AgentKernel`,
`ModelProtocol`, `ToolRuntime`, tool schemas, skills, workspace, правила проверки
и acceptance tests остаются теми же. System prompts меняются только по отдельной
причине, не ради адаптации к слабой модели.

| Модель | Назначение | Стартовый контекст (Mac 24 GB) |
|---|---|---:|
| `gemma4:12b` | Основная локальная development: ежедневные agent loop, tools, workspace, HTML/JS | 32K |
| `gpt-oss:20b` | Другое семейство: cross-model regression prompts/harness/tools | 16K; 32K только после проверки памяти |
| `qwen3.5:9b` | Adversarial robustness: JSON, неверные tools, преждевременный `done`, recovery и защита от ошибочных действий | 32K |
| `qwen3.8:27b` | Milestone и production-parity qualification | 16K после проверки памяти и входного бюджета; 8K только для проверки отказа по контексту |
| `deepseek-v4.1-flash:cloud` | По выбору пользователя для облачных проверок на синтетических данных через локальный Ollama. В Workspace CLI проверены v8, `json_object`, чтение и запись файла | 32K в проверенном сценарии |
| `gemma4:cloud` | Reference-сравнение через Ollama 0.35.0: v7 `json_object` проверен на реальных CLI/Office-neutral траекториях; полная M4/M5 acceptance открыта | По условиям endpoint; фиксировать фактический лимит |

Для повторения проверки DeepSeek использовать `http://127.0.0.1:11434/v1`,
`--instruction-role developer --tool-result-role user --response-mode json_object`,
`--context-tokens 32768 --reasoning-mode reasoning_effort --thinking off` и отдельный
`RNA_STATE_ROOT`. CLI проверяет наличие тега в локальном каталоге Ollama.
В прогоне 2026-12-10 модель (манифест `4ac3801a8d7e`) успешно вызвала
`core.read` и `core.write`. Проверены точное содержимое результата и сохранность
исходного файла. Строгий режим `json_schema` требует отдельной проверки.

Обычный цикл: `gemma4:12b` ежедневно → `qwen3.5:9b` после значимого изменения →
`gpt-oss:20b` для cross-model regression → `gemma4:cloud` для сложной/reference
задачи после успешного актуального protocol probe → `qwen3.8:27b` на milestone. Успех сильных моделей
при провале 9B может быть нормальным пределом модели; не усложнять harness
эвристиками ради прохождения всех задач 9B.

Перед сравнительным прогоном завершить run и сохранить session/event log. Затем
выгрузить предыдущую тяжёлую модель (`ollama ps`, при необходимости
`ollama stop <model>`), выбрать новый профиль, создать новую test session или явно сбросить
model context, проверить endpoint и точный model tag/digest, записать context и
reasoning mode в run metadata. Запустить ту же задачу с одинаковым исходным
workspace. Не переключать и не обновлять model tag в активном run, кроме
отдельного failover-теста.
После переключения проверить `ollama ps` повторно. На 24 GB Mac держать в памяти
только одну тяжёлую локальную модель; не увеличивать context до максимума модели
автоматически. Ollama OpenAI-compatible endpoint получает `num_ctx` из локального
Modelfile; RNAssistant должен иметь такой же или меньший лимит планирования.
Для CLI с 4096 output tokens профиль 8K не вмещает даже пустой Agent-запрос:
после output и safety reserve остаётся 3072 входных токена, из них 3071
зарезервирован под продолжение, затем нужен ещё format-repair reserve. Поэтому
8K нельзя использовать для сравнения качества Agent. Для 16K сначала проверить
состав запроса/резервы и фактическую память на целевой машине; загруженные tools,
skills и история могут превысить и этот лимит.

На `6fc913d4` фиксированная CSV-задача уже не проходит начальный compiler budget
при 16K/4096: 5647 токенов сообщений против 3196 после schema/repair/continuation
резервов. Простой v6 probe GPT-OSS проходит на 16K и 32K, но временный 32K/f16
профиль на этой машине сохраняет warning pressure; полный CSV run не начинался.
Это проверка допустимости профиля, не оценка качества модели; подробности в
[PROGRESS](stabilization/PROGRESS.md#gpt-oss-input-and-endpoint-qualification--2026-10-07).

Requested thinking и фактическое reasoning фиксировать отдельно. У проверенного
GPT-OSS `/api/show` объявляет `low|medium|high` с default `medium`, и ответ содержит
reasoning даже при `reasoning_effort: none`. Поэтому `--thinking off` в сохранённых
настройках не доказывает отключение reasoning у endpoint. Значения и default
зависят от модели; [Ollama описывает их в thinking metadata](https://docs.ollama.com/capabilities/thinking).

Для диагностики памяти на Mac измерять `vm_stat` (дельты `Swapins`/`Swapouts`),
`memory_pressure -Q`, `vm.swapusage` и процессы во время всего прогона. Сам объём
уже занятого swap не заменяет измерение текущей подкачки и давления памяти;
см. [пояснение Apple](https://support.apple.com/en-euro/guide/activity-monitor/actmntr1004/mac).
Не удалять swap-файлы и не отключать системный pager ради теста.

У Ollama 0.35.0 на этом Mac обнаружен отдельный кэш прошлых prompts до 8192 MiB.
Для ограниченного эксперимента можно запустить отдельный локальный сервер с
`LLAMA_ARG_CACHE_RAM=0`, `LLAMA_ARG_CTX_CHECKPOINTS=0`,
`OLLAMA_NUM_PARALLEL=1`, `OLLAMA_MAX_LOADED_MODELS=1`,
`OLLAMA_FLASH_ATTENTION=1` и `OLLAMA_KV_CACHE_TYPE=f16`. Значение `0` отключает
оба отдельных механизма: кэш прошлых prompts и context checkpoints слота
([llama.cpp](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md#server-specific-params)).
У проверенного bundled runner Ollama 0.35.0 checkpoints по умолчанию имеют предел
32; у Gemma 12B они занимали примерно 320 MiB каждый. Отключение только prompt
cache оставляло этот дополнительный расход памяти. Эти checkpoints сервера не
являются durable context checkpoints RNAssistant: передаваемая история, frozen
compiler, compaction и лимит контекста не меняются. Повторная обработка префикса
может стать дороже. Проверить поддержку в `llama-server --help` и применение по
runner log: `context checkpoints disabled`, `prompt cache is disabled`, Flash
Attention и фактический `n_ctx_slot`.
Это явный эксперимент с endpoint, не новая настройка agent loop и не глобальное
изменение пользовательского Ollama. Выгрузить модель и остановить временный
сервер после прогона. Если увеличен wall-clock timeout, отдельно сохранить
результат на прежнем рубеже; позднее завершение не выдавать за pass старого бюджета.
Увеличение iteration/tool budgets также оформлять отдельным диагностическим
прогоном; оно не заменяет результат исходной ограниченной проверки.

Допуск по памяти фиксировать отдельно от acceptance задачи. Короткий greeting
probe не проверяет рост памяти на длинной истории. Порог «абсолютно ноль swap-in»
может отклонять нормальное фоновое чтение ранее выгруженных страниц; сохранять
точные дельты и порог, не скрывать такой отказ. Для прогона 2026-10-12 использованы
четыре нормальных замера через пять секунд, не менее 25% по `memory_pressure -Q`,
не более 2 MiB swap-in и ноль новых swap-out за окно. Во время всей задачи —
непрерывные замеры и остановка своего теста при critical pressure либо устойчивом
warning с новой выгрузкой страниц. Это измеренный профиль допуска, не гарантия
отсутствия давления позже и не разрешение менять исходные проверки/бюджеты задачи.

Ollama Cloud [не поддерживает structured outputs](https://docs.ollama.com/capabilities/structured-outputs).
Поэтому простой JSON greeting не квалифицирует облачный `json_schema`-маршрут.
Явный `json_object` требует отдельного evidence текущего protocol/tool trajectory; строгий
parser и общий runtime ради cloud-модели не ослабляются.
У `gemma4:cloud` актуальный `done`-контроль проходит, а реальные tool-ответы могут
содержать нативный `<tool_call|>` после JSON. Поэтому успешный терминальный ответ
не квалифицирует tool-путь. В [сравнении 2026-10-14](stabilization/PROGRESS.md#gemma-cloud-json-terminator-failures-diagnosed--2026-10-14)
изменения промпта/роли/thinking не устранили сбой; сокращение format retries само
по себе не является улучшением, если полная acceptance задачи провалена.

Для сравнения зафиксировать RNAssistant commit, task, исходный workspace, tool
catalog, skills, acceptance tests и по возможности temperature/reasoning policy.
Для каждого run сохранить model/tag и digest, context, response mode, instruction role, thinking/reasoning mode,
число LLM и tool calls, protocol violations, tool errors, retries, final action,
результат независимой acceptance-проверки и duration. Терминальное действие модели
(текущий v8 `finish`, исторический `done`) не является критерием успеха. Каждый
провал пометить хотя бы одной категорией:
`MODEL_ERROR`, `PROTOCOL_ERROR`, `CONTEXT_ERROR`, `TOOL_ERROR`, `HARNESS_ERROR`,
`STATE_ERROR`, `VERIFICATION_ERROR`, `ENVIRONMENT_ERROR`. Повторение на нескольких
сильных моделях — повод исследовать RNAssistant/harness; изолированный провал 9B
сам по себе не требует новой runtime-эвристики. Проверки host-neutral не
закрывают Windows/Office/WebView2 qualification.

## 10. Документация изменения

- Текущее правило живёт в одном canonical document; остальные документы ссылаются
  на него и не копируют подробный контракт.
- `architecture.md` описывает текущую систему, а не хронологию фаз.
- README не содержит второго normative protocol.
- ADR сохраняет решение и rationale; его не переписывают под текущий статус.
- Phase/evidence report остаётся историей проверки.
- В начале `PROGRESS.md` находятся только рабочий baseline, текущие приоритеты,
  открытое evidence и необходимые ссылки. История не становится обязательным контекстом.
- При смене canonical document старый явно отмечается superseded и удаляется после
  обновления consumers/links. Массовое перемещение документов не смешивается с
  изменением runtime.
- Не создавать новый `roadmap`, `audit`, `followups`, `notes` или `cleanup` файл,
  если информация помещается в canonical doc, `PROGRESS`, `RISK_REGISTER`,
  `MIGRATION_MAP`, `BACKLOG` или ADR. У нового долгоживущего документа заранее есть
  owner, ссылка из `docs/README.md` и retirement condition.

## 11. Definition of Done

- Изменение находится в разрешённом scope и имеет одного владельца.
- Контракт минимален, типизирован и не добавляет hidden fallback/dual-write.
- Значимое изменённое поведение проверено минимально достаточным способом.
- Для write/effect честно различены verified change, no-change, error и unknown.
- Заменённый путь и мёртвые зависимости удалены; оставшийся adapter документирован.
- Новые/перемещённые `.cs` включены в old-style project.
- Обновлён владеющий canonical doc; краткий progress меняется при смене общего
  статуса, приоритета или qualification evidence, а не после каждого commit.
- Непроверенный Windows/Office/release gate явно остаётся открытым.
- Для завершённого продуктового среза версия и Unreleased note обновлены один раз;
  для docs/tests-only, промежуточного или behavior-preserving изменения bump не нужен.
  Перед фактическим commit выполнен `ValidateVersionFormat` из [Versioning](operations/VERSIONING.md#ordinary-validation).
  Обычный commit/bump не создаёт tag и не запускает release workflow.
