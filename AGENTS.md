# RNAssistant Agent Rules

Отвечай коротко и по делу. Экономь токены и контекст: сначала используй `rg`, читай
только нужные диапазоны и запускай минимальные релевантные проверки. Не запускай
VSTO/Office validation на этой машине.

С Windows-машины пользователь может передавать **только фотографии экрана**.
Не проси логи, диагностические выгрузки, файлы, дампы или передачу иных данных.
Исследуй код и локальные воспроизведения; нужную диагностику делай читаемой на
экране для фото. Недоступное Windows evidence оставляй открытым, не блокируя
независимые исправления. Это постоянное ограничение, не спрашивай его повторно.

RNAssistant — локальный Office/WebView2 assistant без server-side runtime. Чаты и
контекст принадлежат документам; Office tools выполняются локально.

## Текущий режим

- Точка входа в документацию — `docs/README.md`; постоянные правила —
  `docs/development-rules.md`.
- Перенос основных контуров на новую архитектуру завершён host-neutral. Проект в
  режиме сопровождения рабочего baseline: приоритет — воспроизводимые ошибки,
  ложный успех, потеря данных, зависания и наблюдаемость. Новые возможности допустимы
  с явным scope и owner; прежний общий feature freeze и маршрут Phase 11 → WQ →
  Phase 12 больше не управляют обычной разработкой.
- `main` — ветка обычной последовательной работы. Не создавай ветку на каждую задачу;
  отдельная ветка нужна лишь для параллельной работы, рискованного эксперимента или
  явно запрошенного PR. Существующие незавершённые изменения не перемещай и не
  коммить автоматически. Один commit — один инвариант или понятное изменение.
- Начало `docs/stabilization/PROGRESS.md` — текущий статус и открытые риски;
  `STABILIZATION_MASTER_PLAN.md` и phase reports — история завершённой миграции.
  Непроверенные Windows/Office/WebView2 сценарии остаются открытым evidence для
  соответствующего поведения и формального релиза, но не блокируют независимые
  исправления. Не выдавай host-neutral проверку за реальную Office qualification.
- После замены пути переключи consumers и удали старый path и мёртвые зависимости.
  Временный adapter фиксируй в `MIGRATION_MAP.md` с owner и условием удаления.
- Совместимость со старыми чатами/форматами не является целью: несовместимый stream
  явно reset/skip, без скрытого fallback, dual-write и удаления пользовательских
  данных. Pipelines остаются отключены.

## Перед изменением

По `docs/README.md` выбери canonical document области и прочитай его нужный раздел.
Начало `PROGRESS.md` читай для приоритета и открытых рисков; исторический master plan,
evidence и ADR — только когда нужны причина, точная проверка или прежнее решение.
Не загружай все docs/tests «на всякий случай».

Выбирай минимальное достаточное решение по текущему контексту. Оценка необходимости
усложнения не требует отдельного ревью, отчёта или дополнительных прогонов.
Принятые решения пересматривай при новых существенных фактах или изменении scope;
граница уточнений и подробности — [Приоритеты решений](docs/development-rules.md#2-приоритеты-решений).

**Исправляй весь класс ошибок с общей причиной.** По исходному примеру сформулируй
инвариант, найди его владельца и все затронутые пути. Устрани причину у владельца.
Проверь исходный случай и другой характерный сценарий, если правило общее.
Частное поведение обоснуй контрактом. Укажи границы исправления и проверки.
Подробнее — [Исправление класса ошибок](docs/development-rules.md#исправление-класса-ошибок).

Соседний дефект не смешивай с текущим исправлением: зафиксируй в `RISK_REGISTER.md`
или `BACKLOG.md`, а проблему потери данных/ложного успеха исправляй приоритетно.
Рефакторинг оправдан, только если он упрощает ближайшее конкретное изменение,
удаляет названную зависимость/старый путь и имеет локальную проверку. Размер файла,
`partial` или общий призыв «почистить legacy» сами по себе не основание.

## Обязательные границы

- **Главный критерий выбора vendor-решений — полностью локальная работа без
  телеметрии и внешних запросов.** Правило охватывает прямые, вложенные и
  транзитивные зависимости, плагины, нативные библиотеки и их ресурсы.
  При добавлении и обновлении проверяй фактическую поставку по
  [правилам локальности](docs/development-rules.md#локальность-зависимостей).
- `RNAssistant.Core`: models, settings, storage, LLM/model protocol и pure parsing;
  без Office/VSTO/WinForms/WebView2.
- `RNAssistant.Office`: application orchestration, typed bridge, shared runtime,
  services и tools; без host-specific COM.
- `RNAssistant.OfficeHosts`/`RNAssistant.*AddIn`: bound host adapters, COM, ribbon и
  VSTO. Host-neutral behavior сюда не добавляется.
- `web`: static UI без npm/bundler; feature logic — в тематических `app-*.js`,
  `app.js` — boot/shared rendering.
- **Главное архитектурное правило:** модель принимает смысловые решения, а runtime
  сам выполняет все технические действия, которые можно однозначно, безопасно и
  детерминированно выполнить без изменения исходного намерения модели. Сначала
  устраняется дефект в слое, который породил ошибку. Только после этого runtime может
  восстанавливать действительно неизбежные технические ошибки модели или внешней
  среды. Recovery не компенсирует собственные баги контекста, состояния, ownership
  или lifecycle и не скрывает первопричину повторным чтением/разрешением ресурса.
  Правило обязательно для каждого tool, обработки ошибок и lifecycle агента.
- Все modes идут через `ConversationRunService` → `AgentKernel`; только kernel
  считает lifecycle/outcomes. Model wire — conversation-response v8
  `action + reason + (tool_calls | decision | outcome + results)`; `message`
  необязателен для execute/reflection. Для
  `finish` обязателен непустой ответ, `outcome` — оценка модели, не runtime proof.
  IDs, guards, URI/revision/cursor и authority принадлежат
  runtime, а не модели/UI.
- Model-facing reads используют только `core.find/read/search` и semantic target;
  revision-pinned `rna://`/durable `ResourceRef` остаются runtime-only evidence. Chat events — append-only source of truth;
  immutable bodies — CAS; projections не становятся вторым durable store.
- Различай знание о прошлом и основание для действия. При смене актуальности
  сохраняй доступный исходный снимок как исторический в пределах контекста.
  Для изменения runtime отдельно проверяет актуальность, покрытие и право записи.
- ToolRuntime исполняет exact descriptor/policy/binding. `ok` не доказывает effect;
  possible effect без read-back — `unknown` и автоматически не повторяется.
- Run закреплён за exact document session. Guard/preparation/dispatch/read-back
  сериализует HostRuntime/DocumentAccessGate; gate не держится во время model/user
  wait.
- Office document — authority live VBA; mutation пишет `prepared` до COM и terminal
  после read-back. Незавершённое не replay/restore автоматически. UserForms — только
  CodeOnly; Designer/FRX не входят в текущий protocol.
- Новые bridge contracts — typed DTO в `Contracts`, без anonymous response shapes,
  ad-hoc `JObject` parsing и string status inference.

## Код и проверки

- `AssistantController` — orchestration façade; reusable behavior принадлежит
  тематическому service/domain owner. Не вводи service locator, второй store/read
  model, generic Office abstraction или массовый namespace rename.
- Сохраняй C# 7.3/.NET Framework 4.8. Новый `.cs` обязательно добавляй в old-style
  `.csproj`. Не меняй generated `*.Designer.cs`/VSTO metadata без необходимости.
- Не храни secrets в репозитории; API key остаётся под DPAPI CurrentUser.
- Выбирай проверки по риску через `tests/RNAssistant.Harness/README.md`. Existing
  подходящее coverage не требует новых тестов; процент покрытия не является целью.
- На MockDemo и в изолированных прогонах по умолчанию включай автоподтверждение.
  Ручной режим используй только для явной проверки подтверждений.
- Пользовательские сценарии проверяй через обычный вход RNAssistant, production
  UI и bridge на MockDemo с изолированными данными и Fake Office. Понимание задачи
  проверяй живой моделью в пределах разрешённого бюджета. Задание давай обычным
  языком. Эталон, порядок действий и критерии проверки держи у независимого
  проверяющего. Исправления вноси в общий продуктовый путь. При изменении
  сценария переноси его на этот стенд. Детали и границы локальных тестов —
  [правила проверок](docs/development-rules.md#product-scenarios).
- Docs-only: diff и затронутые links/anchors, без build/harness. Изменённое
  COM/VSTO/controller delivery требует отдельной Windows x64 + Office x64 + VS 2022
  проверки до заявления о его квалификации.
- Перед commit выполни
  `dotnet msbuild tests/RNAssistant.Harness/RNAssistant.Harness.csproj -t:ValidateVersionFormat -nologo -v:minimal`.
- Один завершённый продуктовый срез — одно повышение product version в завершающем
  commit и запись в `CHANGELOG.md` → `[Unreleased]`: patch для исправления/улучшения
  существующего поведения, minor для новой возможности, major для намеренного
  нарушения опубликованного контракта. Docs/tests-only, промежуточные commits и
  рефакторинг без изменения поведения — без bump. Порядок, `-dev` и первый переход
  после прежней заморозки — в `docs/operations/VERSIONING.md`.
  Обычный bump не требует отдельного release approval или Windows qualification,
  не запускает release workflow, не создаёт tag и не означает автоматический commit/push.

## UI: модернизация production

- Пользователь 2026-11-02 сменил стратегию: один production UI, одна Shell и один
  Dockview, общие tokens/components, постепенная миграция функциональными срезами.
  Demo P0–P3 заморожен как UX-reference, не развивается в копию приложения.
  Prototype Package — источник UX/дизайна; его запрет production и порядок P0–P4
  больше не управляют работой. P4 автоматически не начинается.
- Перед UI-изменением прочитай canonical
  [Architecture](docs/ui/UI_ARCHITECTURE.md),
  [Screen Map](docs/ui/UI_SCREEN_MAP.md),
  [Design System](docs/ui/UI_DESIGN_SYSTEM.md) и нужный срез
  [Migration Plan](docs/ui/UI_MIGRATION_PLAN.md). Согласования —
  [Decisions](docs/ui/UI_DECISIONS.md). Старые UI_LAYOUT_UX и ui-design — история.
- Пользователь разрешил продолжение после аудита: Office/Workspace/plugin должны
  иметь единое поведение чата. Сначала устранить конкретные расхождения общего
  компонента, затем перенести его в Dockview; большой предварительный рефакторинг
  не нужен. Различия target/capabilities не должны создавать отдельные chat UI.
  Каждый срез проходит визуальное ревью; runtime/Bridge/storage не переписывать.
- Завершённый Dockview Demo P1/P2 выбран пользователем эталоном стиля,
  компоновки и поведения навигации. Его действующее описание перенесено в UI_DESIGN_SYSTEM / UI_SCREEN_MAP;
  UI_LAYOUT_UX — история. Не придумывай оболочку заново и не возвращай popup вместо
  утверждённой вкладки выбора «+». Содержимое экранов берётся из production.
- Сначала ищи существующего владельца и компонент. Office/Workspace/plugin уже
  используют общий composer и ленту; не создавай параллельные chat UI/stores.
  Dockview владеет placement, view — presentation, domain — данными, host — APIs.
- Геометрия, spacing, типографика и состояния повторяемых UI-элементов принадлежат
  общим tokens/components. Исправляй владельца и удаляй заменённые overrides;
  не копируй значения по экранам, HTML и JS. Проверяй вычисленные размеры рядом
  с эталоном Demo: одинаковый viewport и состояние, а не только похожие selectors.
- Исходная стратегия сохранена как [reference](docs/ui/reference/RNAssistant_UI_Architecture_and_Agent_Rules.md);
  её сверка A–H / S1–S5 — в Migration Plan. Не объявляй перенос Shell завершением
  миграции всех views. Registry/команды и удаление дублей уточняются в каждом срезе,
  а не откладываются на финальную чистку; Shell S1b сохранена; Settings/rail S1c (`26f4d87f`) принят пользователем.
  Scope и остаток очереди — в Migration Plan; автоматического старта S2 нет.
  Принятие UI не означает push, выпуск сборки или Windows/Office qualification.
- Сохраняй pagination/bounds, incremental streaming, lazy payload/media, caches,
  receipts, async generations, exact session/run ownership и оптимизации.
  Для heavy views задай mount/activate/deactivate/dispose; close UI не отменяет run.
  Shared UI не зависит от Shell/private bridge. Не создавай второй registry,
  docking engine, vendor loader, SDK/framework или платформу документации.
- До среза сними релевантный baseline; после — проверь behavior/performance,
  focus/narrow/zoom, open/close/move/split/restore, stale responses и cleanup.
  Используй минимальные нужные проверки; Windows/Office evidence остаётся отдельным.
- Каждый срез обратим и сохраняет работоспособный UI. Временный adapter/dual path
  имеет owner, флаг при необходимости и условие удаления в MIGRATION_MAP.
  После проверки переключи consumers и удали заменённые реализации/зависимости.
- Эксперименты Proposed/In Review до явного согласия. На ревью: запуск, 2–5 действий,
  конкретные изменения и открытые ограничения. Обновляй четыре canonical UI-docs
  по ответственности; не создавай параллельные нормативные документы.

## Definition of Done

Scope и owner однозначны; responsibilities не смешаны; новый contract typed и без
hidden fallback. Изменённое поведение имеет минимальную релевантную проверку или
явный открытый gap. Заменённый path удалён, canonical doc актуален;
`PROGRESS.md` обновляется при изменении общего статуса или приоритета.
Непроверенные Windows/release gates не объявляются закрытыми.
