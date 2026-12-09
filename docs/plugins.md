# Plugins

## Explicit registration import — 2026-11-16

The requested upgrade recovery adds an explicit native migration through
`PluginStore.ImportLegacyRegistration`, exposed by typed Application/bridge
contracts. Diagnostics → Health → Прежние данные → **Восстановить регистрацию**
adopts the exact retained PluginId, source WorkspaceId/root, name/appearance,
Enabled/Hidden flags, active release/version/revision and the complete supported
saved-version catalog. Version IDs, ordinals, labels, dates, actors, removed entries
and saved-operation receipts are retained. No plugin instance or old invocation is
created, and import never calls Check, Apply or an executor. Enabled is preserved
configuration; opening the plugin later uses its ordinary lifecycle.

`registrationRevision` pins the full plugin namespace, including saved versions,
not merely the current registration head. The importer validates historical
metadata, dependencies and all package/vendor CAS bytes with the configured key.
The source folder may be offline: retained release bytes are sufficient. Unsupported
cross-namespace dependencies, incomplete bytes, ambiguous identities and protection
failures refuse the whole plugin before publication. Bounds are 64 MiB per old
journal, 8 MiB per record, 10 000 metadata revisions, 256 MiB per package and 128 KiB
per staged metadata/atomic-heads record. An oversized catalog is reported explicitly.

Immutable metadata is staged first; all plugin heads and a deterministic receipt
are published in one native authority commit. A native PluginId without that exact
receipt is a conflict, including a built-in seed or a registration created through
Connect. It is never overwritten. The read-only `getLegacyPluginImport` checks the
receipt without needing old files and returns the current registration; later native
changes remain authoritative. If acknowledgement is lost, UI offers only that
receipt query. A partial staging interruption does not expose a partial catalog.
Legacy journals and source files are neither rewritten nor removed.

## Explicit source reconnection — 2026-11-16

Diagnostics → Health → Прежние данные explicitly lists retained registrations
through a bounded read-only
LegacyPluginRecoveryService. It validates the configured CAS protection, registration
identity, saved source root, plugin.json and workspace identity; missing/changed/
linked/incomplete sources are reported without changing the retained files.

`reconnectLegacyPlugin` accepts only the retained plugin ID. Native lookup resolves
the root and both identities, then the existing Connect path checks expected
WorkspaceId before association writes and expected PluginId before registration.
Those guards are runtime-only and cannot be supplied through bridge JSON. Recovery
does not recreate source manifests. New registrations remain disabled; existing
matching registrations retain their state. This separate source-only action does
not transfer releases/versions; use registration import above for that purpose.
Users may inspect the source, then perform normal Check,
Save and explicit Apply. Plugin catalog refresh after a mutation waits for any older
read and fetches a fresh result, so a late pre-mutation list cannot hide the change.

## Saved viewer deletion — 2026-11-13

A read-only saved preview does not hold VersionInUse. Exact command operations and
saved preparations do. Delete revokes viewers of that entry immediately, then the
existing version-state notification presents Removed; immutable evidence is retained.

## Bound conversation reads — 2026-11-14

Browser locator/version checks and plugin Run ownership use the same conversation
port owned by WorkspaceConversationService. They read only exact metadata/header,
never construct an independent ChatStore or load the transcript. HTML version
services require their conversation port explicitly, including Office transfer
consumers. PluginStore uses supplied conversation/resource/file owners for native
publication. Supplied ports must form a complete composition; partial injection
fails before owner creation. A missing read port cannot authorize a Run actor. Retry still resolves
the original saved-version operation before considering a new write.

The default PluginStore used by retained visual-selection validation also loads the
configured storage protector. Its resource journal and CAS must use the same key as
the publishing application; an unavailable configured key fails before owner
creation. Runtime clear replaces all PluginApplicationService conversation-dependent
services together and reconnects HTML version notifications once to the new owner.

These bindings preserve workspace/run checks, immutable saved sources and existing
publication authority. They do not switch global production storage. Native plugin
version tests cover exact actor, no-effect refusal, receipt reuse, rebuild and
isolated journal/CAS restore. Application backup v3 includes retained registrations,
publications and managed source copies; external source contents and Windows evidence
remain separate. See [CAS maintenance](cas-maintenance.md#full-application-backup-and-clean-restore--in-review-2026-11-16).

## Common Browser annotations — 2026-11-13

Plugins share `stageBrowserVisualSelection` with all local HTML sources. Native capture
pins the package/member and recipient; the existing Workspace attachment/CAS intake
validates release or ordinary HTML file provenance. History uses the same page identity.
The plugin-specific staging/discard bridge operations and DTOs are removed; draft
removal uses the common chat resource operation. No new annotation persistence owner.

F3b cutover (2026-11-13, `16.16.0-dev`): Check → Save → Apply uses one saved-entry
catalog in the existing authority. Save creates a user checkpoint without activation;
Apply pins an exact saved entry and expected active entry/release/revision. Run intent
belongs to its real source workspace/session/run. `plugins.versions` exposes ordinals
and labels; `plugins.apply` optionally accepts `version` (ordinal text or unique label),
otherwise uses that run's own last Save result. Historical entries can be viewed,
compared and deleted without deleting CAS; active/live/pending entries are protected.

Plugin source and saved views use the common Browser. Old candidate Apply, published
history writer, provider view/iframe/template/CSS were removed. Changed notifications
refresh metadata; lost receipts reconcile their original operation. Capture/hash checks
run on bounded worker work, never mtime guards. The shared native Browser now executes
the local package; Windows evidence remains open.

Local Browser package status (2026-11-13, `16.23.0-dev`): visible pages and hidden
command controllers share one lazy isolated environment, exact origins and response
network policy. The existing SDK/data/command owners remain authoritative; older
iframe descriptions below are historical. Windows/WebView2 qualification is open. Plugin Check now uses
WorkspaceFileService CaptureSet: pinned plugin.json, the complete declared member-set,
streamed CAS payloads and sorted file scopes/held read handles through publication.
The resolved package is bounded to 512 files/256 MiB; vendor bytes remain exact CAS
references. No sequential re-read/mtime scan is treated as an atomic snapshot.
Check creates no user version. Explicit Save owns the user checkpoint.
Package GET resolves a case-only path alias to one captured member; collisions remain
forbidden. A missing optional asset is a normal 404, not a 403 bridge failure, while
origin, method and package authority checks stay unchanged.


Статус: основа v1, 2026-10-19. Владелец — application plugin services;
причина решения — [ADR-0015](decisions/ADR-0015-plugins.md).
Это canonical contract установки, публикации, допуска и протокола плагинов.
Документ действует до удаления контура или передачи контракта другому владельцу.
Windows/WebView2/Office qualification остаётся отдельной.

## Сущности и полномочия

| Сущность | Идентичность | Полномочия |
|---|---|---|
| Изменяемые исходники | `SourceWorkspaceId` | Обычный workspace, files tools и его собственный чат |
| Опубликованный код | `PluginId` + runtime-owned `ReleaseId` | Неизменяемый CAS-снимок; происхождение от исходников не даёт права их менять |
| Выбранные данные | `DataWorkspaceId` + runtime-owned `ProjectId` | Отдельный отзывной доступ к папке, ограниченный возможностями пакета |

`ProjectId` канала — идентичность выданного доступа. Поле `projectId` внутри
Data Templates `project.json` остаётся доменной идентичностью существующего формата;
оно не является полномочием канала. Manifest, vendor lock, каталог, source identity
и успешное чтение ресурса не выдают никаких прав исполнения или доступа к данным.
Папки исходников и данных не могут совпадать или содержать друг друга; проверяются
workspace identity, canonical paths и отсутствие symlink/reparse-переходов.

Runtime clear получает эксклюзивный файловый lease; живые plugin instances,
публикация, vendor resolution/import и исходный чат удерживают совместный lease.
Очистка отказывается работать до их завершения, включая другой процесс/панель.
Явная очистка runtime удаляет registry/CAS и чаты согласно общему контракту;
source/data папки сохраняются, после неё исходники подключаются явно заново.

Глобальная установка не открывает проекты. Пользователь явно выбирает папку данных
в native picker; v1 диалог сообщает о доступе на чтение/запись. Каждый файловый RPC
проверяет экземпляр, выданный `ProjectId`, возможности manifest и право операции.
Команда с `writesData:false` не получает запись даже при writable grant.
Новая публикация не наследует grant предыдущей. Предпросмотр использует отдельную
папку `%AppData%/RNAssistant/plugin-preview-data/<pluginId>/`, не рабочий проект;
обновление снимка сохраняет его тестовые данные.

## Владельцы и хранение

| Владелец | Ответственность |
|---|---|
| Core `PluginModels`, `PluginPackageFiles`, `PluginStore` | Закрытые manifest contracts, состав, registry heads и immutable release metadata через `ResourceAuthorityStore`/CAS |
| Core `VendorCatalog` | Точные версии, зависимости, файлы, SHA-256 и лицензии; никогда не запускает JS |
| Application `PluginApplicationService`, `PluginInstance` | Create/connect/check/apply, выдача/отзыв доступа, command lifecycle и guards |
| `WorkspaceFileService` | Единственный владелец выбранных файлов; exact reads, журнал, guarded streaming write, read-back и explicit reconciliation |
| Application `PluginResultStore` | Ограниченные временные результаты команды через тот же file/CAS owner; не проект данных и не второй durable read model |
| Application `Workspace/WorkspaceConversationService` | Existing `ConversationRunService` → `AgentKernel`, чаты исходников и общий ToolRuntime |
| Office `PluginWebViewHost` | Frame API, отдельные origins, скрытый controller/Worker, byte transport, native picker и drain |
| `web/plugin-host` | Host-owned SDK/runner; не входит в редактируемую поставку плагина |
| `web/js/app-plugins.js` | Навигация, создание, публикация, iframe и workspace-чат; не владелец полномочий |

Registry хранит связи с исходниками и активный release, без копии workspace.
Публикация удерживает полное дерево файлов и разрешённых vendor bytes в CAS;
исходники после проверки могут изменяться без изменения ранее полученного снимка.
Временный результат адресуется в SDK семантическим относительным именем, а его
transport handle остаётся внутри SDK/runtime. Результат доступен только исходному
экземпляру/его командам на той же публикации. Discard и закрытие последнего
экземпляра освобождают private scratch и его current file head; сохранённый
пользовательский результат в data project не удаляется. После аварийного завершения
процесса private scratch может остаться; это открытый cleanup gate, не основание
восстанавливать или автоматически повторять операцию.

## Пользовательский цикл

После divider находятся иконки плагинов и `+`, настройки остаются снизу.
Наведение или фокус на значке показывает общую подсказку справа; у пользовательского
плагина она содержит действия «Редактировать» и «Удалить с панели».
Редактор меняет название, иконку и её цвет на панели через общий каталог и генератор.
Название плагина вводится один раз над открытой палитрой. В импорте SVG остаётся
отдельное название иконки; добавление сохраняет её в общем каталоге и выбирает сразу.
При новом выборе значка по умолчанию используются «Исходные цвета SVG».
«По теме» задаёт нейтральный цвет текущей темы. Сохранённое оформление сохраняется
при открытии формы до нового выбора.
«Исходные цвета SVG» сохраняют несколько цветов, градиенты и прозрачность
(для `currentColor` — цвет темы); «Свой цвет» задаёт одноцветное оформление.
Переключение режима не меняет исходный SVG.
Тот же выбор доступен при создании плагина.
`PluginStore` сохраняет typed `PluginAppearance` в существующей регистрации с
exact-head guard и read-back. Это оформление переживает публикацию, перезапуск,
удаление/восстановление на панели и удаление исходной иконки из библиотеки;
оно не меняет manifest, PluginId, исходники, текущие экземпляры или release.
Удаление отзывает открытые
экземпляры и доступ к проекту, скрывает регистрацию из панели и доступных tools,
но сохраняет исходники, чат, данные и опубликованный release. Встроенный Data Templates
убирается с панели тем же способом; его исходники и публикация сохраняются.
Наведение или фокус на `+` показывает скрытые плагины для
восстановления и ниже действие «Создать плагин». Обычное нажатие `+` сразу открывает
форму; восстановление возвращает прежний release и состояние включения.
Форма содержит одно поле названия плагина сверху. Ниже всегда раскрыт выбор базовых значков из общего
`RNAssistantIcons`, сохранённых SVG и текстовое описание нового значка. По кнопке
«Нарисовать» текущая модель создаёт обычный SVG с цветами; после проверки он сразу
сохраняется в библиотеке и копируется в исходники при создании плагина. Базовые
значки нельзя удалять.
При создании исходники по умолчанию получают отдельную уникальную папку в
`%AppData%/RNAssistant/plugin-workspaces`; полный путь возвращается в каталоге.
Другой путь указывается только по выбору пользователя. Уже созданная пустая папка
допустима, а непустая не перезаписывается; готовый `plugin.json` подключается отдельно.
Ответ модели с единственным SVG внутри пояснения или Markdown-блока извлекается и
проходит ту же проверку. Host сохраняет SVG целиком, включая заливки, градиенты,
CSS, transforms, локальные defs/references и текст. Координаты и палитра не
пересобираются. Размер показа нормализуется до 24×24 с сохранением пропорций;
произвольный корректный `viewBox` остаётся, а отсутствующий выводится из width/height
(для полностью неуказанного размера используется 24×24).
При неверном SVG модель получает одну попытку исправления с предыдущим ответом и
точной причиной отказа. Для ответа выделяется 8192 токена, на попытку — 120–150 секунд; настройки пользователя
не меняются. Невалидный результат не сохраняется, причина отказа видна в UI.
Пользовательский SVG можно добавить вручную или получить из проверки исходников; `plugins.check`
сохраняет каждый валидный SVG-значок manifest в `%AppData%/RNAssistant/plugin-icons` с
идентичностью по SHA-256 путей. Повторная проверка не создаёт копию. Удаление
записи из библиотеки не затрагивает уже скопированные исходники и публикации.
Каталог значков сохраняется при очистке runtime-данных.
При выборе сохранённого SVG новая папка получает свою копию `icon.svg`; при выборе
базового значка manifest хранит его имя. Модель генерации изображений не нужна;
рисование SVG идёт через текущие model settings и сохраняет проверенный SVG.
Библиотека v2 хранит SVG и его digest. Прежние path-only записи при чтении
декодируются в SVG с сохранением ID, без перезаписи файла; старое оформление регистрации декодируется
в SVG при чтении. Новые записи и bridge DTO не содержат массивов путей.
В mock preview создание рисунка и запись исходников имитируются в памяти вкладки.
Scaffold содержит `plugin.json`, UI, CSS, пример Worker-команды и README для агента.
Описание передаётся в чат исходников. Чат использует общие вопросы, confirmation
и cancel; endpoint/API key остаются у settings owner. Как Office и другие project
чаты, он сохраняет model override в `ChatSession.Model`; null означает default.
Один typed `setProjectChatModel` command обслуживает project/plugin, проверяет exact
workspace/session и lease без ожидания, возвращает model/revision. Уже принятый run
использует записанную `ModelConfiguration`; смена общих настроек не подменяет его
модель при approval/continuation. UI/владельцы — [S2a](ui/UI_ARCHITECTURE.md#s2a-общая-модель-чата-и-черновик-возможностей).
Иконка плагина открывает отдельную вкладку общего Browser, сохраняя текущий чат.
«Чат исходников» в toolbar открывает существующий общий ChatView; действия в дереве
чатов не открывают предпросмотр. Data Templates показывает предметные разделы внутри
Browser. Создание и оформление плагина остаются в менеджере. При изменении объявленных файлов исходников открытая
панель предпросмотра через короткую задержку проверяет пакет и обновляет iframe.
Значок обновления запускает ту же проверку вручную. Ошибка проверки сохраняет
последний рабочий экран и остаётся видимой в шапке предпросмотра; ранее открытый
iframe продолжает показывать прежнюю версию. При первом открытии без рабочего iframe
ошибка оставляет пустой preview с сообщением; опубликованная версия автоматически
не подставляется. Reload повторяет проверку, изменение исходников обнаруживает прежний
watcher; «Открыть активную версию» остаётся явным действием пользователя.
Ошибка контракта команды указывает
индекс, ID и неверное поле в `plugin.json`. После подтверждённой правки файла
в текущем plugin-source run ответ модели с `outcome=completed` принимается только
после успешного `plugins.check`, если он доступен, после последней правки.
Частичный или неуспешный итог остаётся допустимым. Проверка подтверждает
структуру пакета, не работу интерфейса. Ни проверка, ни предпросмотр не публикуют
версию. Действия публикации находятся в панели
разработки; это прежние application operations.
Размещение и размеры принадлежат Dockview. HTML и plugin используют общие Browser и
PreviewSurface. «Аннотировать» из «Исходника» переводит в предпросмотр. Если плагин
открыт без привязки, пользователь выбирает чат проекта. Комментарий сохраняется в
черновике этого чата. Дерево файлов доступно в обоих режимах, кнопка в его шапке
открывает корень проекта. Меню «Версии» сверяет пакет рабочей копии при открытии меню.
«Применить» относится к проверенному кандидату в workbench.
«Восстановить эту версию» находится в меню вкладки опубликованного release. Inspector — отдельная вкладка общего Office/project/plugin UI.
Шаги строятся из сообщений выбранного запуска того же чата
исходников; значок в ленте раскрывает точный шаг. Контекст показывает папку и
документ запуска из snapshot сессии. Возможности показывают сохранённые навыки и
инструменты из `contextReceipt.Arsenal`; предыдущий запуск и отсутствие состава
обозначаются явно. Из шага открывается сохранённый запрос и ответ модели в этой
же панели, из итогов запуска — его запросы. Чтение привязано к проекту и беседе;
при их смене закрывается, поздние ответы не подставляются. Возврат к просмотру сохраняет живой iframe. Обновление
есть в заголовке предпросмотра. Сворачивание сохраняет выбранную беседу и черновик.
Кнопка аннотирования включает выбор элемента iframe. Native host внедряет общий
Inspector только в frame точного instance. Комментарий и номер попадают в
защищённый черновик общего composer выбранного чата исходников.
Выбор другого чата исходного проекта сохраняет frame и состояние правой панели;
смена проекта скрывает предпросмотр. Повторный выбор того же плагина возвращает его
предпросмотр. Переход к другому плагину или явное обновление preview меняет
instance. При возврате к разработке изменившиеся исходники проверяются перед
новым предпросмотром.

Чаты исходников и workspaces используют один `app-project-chats.js` для выбора
сессии, отправки, остановки, подтверждений, истории и наблюдения за запуском.
`app-plugins.js` отвечает за предпросмотр, версии и визуальные аннотации; второго
состояния или обработчика чата у плагина нет. Оба используют `app-workspace-chat.js`, общий
`renderAgentRunArticle` для сохранённого и текущего запуска, `renderMessageArticle`
для остальных сообщений, Markdown, пустое состояние и размеры composer с Office-чатом.
Office, проект и плагин монтируют один transcript/composer. Общий ChatView
направляет отправку, остановку и подтверждения текущему owner; `project` и
`plugin` используют один набор handlers. История плагина доступна
во время выполнения, а переход к другой сессии не направляет в неё поздний ответ.
Копирование, раскрытие действий, ввод Enter/Shift+Enter, рост до шести строк и
вопросы общие; работа с Office-вложениями и document history остаётся у Office owner.
Принятый workspace-ответ v8 хранится в общем event stream; runtime связывает
вызовы с точными ID. Project и Plugin используют общий с Office
`ChatMessageViewDto` и `renderMessageArticle`: сохранённые tool activity,
reflection, narration и model results проецируются без сырого protocol body
и runtime guards. Tool activity содержит свой разрешённый UI-описатель действия.
Терминальное состояние идёт через
тот же Core `RunViewState` и общие подписи ошибок. История Office и workspace
использует общий контракт страниц по 80 записей с индексами durable transcript;
проект и плагин могут загрузить ранние сообщения без изменения event stream.
Ранние страницы проекта и плагина читаются адресно через SQLite-проекцию, без
загрузки всех сообщений сессии; проверка привязки к workspace сохраняется.
Открытие и polling по-прежнему собирают полное состояние для recovery/run view.
Итог workspace-запуска сохраняется на последнем показываемом сообщении запуска;
ошибка до первого принятого ответа добавляет отдельное диагностическое сообщение.
После следующего запуска прежняя ошибка или неподтверждённый эффект остаются видны
в истории, включая загруженные ранние страницы.
Локальный workspace-run передаёт живой предпросмотр модели через общий bridge
`progress` в текущий проектный или плагинный чат. Область события — точная пара
workspace/session; переключение экрана не направляет его в другой чат. Опрос
сохранённого состояния обеспечивает reconnect и завершение после пропуска события.
Для запуска из другого процесса тот же опрос читает текущий ограниченный
предпросмотр через IPC владельца run; после остановки владельца он исчезает.
Планирование и reasoning передаются в существующий workspace input contract;
модель берётся из общих настроек. Черновики раздельны по сессиям и сохраняются при
ошибке доставки; повтор того же ввода использует тот же request ID.
Первое принятое сообщение сразу даёт новому чату короткое название по тому же
`ChatTitleBuilder`, что и Office-чат. При включённых умных названиях отдельный
запрос к текущей модели уточняет его после завершения ответа; заголовок панели и
дерево проектов обновляются после уведомления о сохранённом изменении, без
отдельного опроса чата каждые две секунды. Ручное переименование
имеет приоритет над запоздавшим ответом модели. Новая беседа разработки плагина
начинается как «Новый чат» и именуется после первого сообщения.

Общая кнопка `+` над деревом создаёт отдельную workspace-сессию с пустой
историей; прежние беседы и черновики остаются в дереве «Проекты». Там выбирают,
переименовывают и удаляют чаты исходников. Отдельного меню истории плагина нет.
История хранится только у `WorkspaceConversationService`/`ChatStore` и переживает
перезапуск. `getPluginChat` подключает исходный workspace для дерева; общий
контроллер выбирает сохранённую или первую беседу.
Если история пуста, `getPluginChat` возвращает пустое состояние без создания сессии; `+`
создаёт её явно. Задача из формы создания плагина также создаёт сессию перед
отправкой. Отдельный серверный кэш выбранного чата удалён.
Создание, чтение, отправка, confirmation и отмена используют общие project-chat
operations с точными `WorkspaceId`/`SessionId`; отдельные plugin submit/control
contracts удалены. Поздний ответ не переключает выбранную пользователем сессию.
Backend workspace-чата принимает подготовленное выделение HTML-элемента только
как draft текущей сессии с точной ссылкой на сохранённый release того же source
workspace. Принятый input и user message сохраняют ссылку и CAS-вложение; агент
находит и читает его через общий `common.resources_*`. Bridge выводит источник
из живого bound instance и сверяет workspace/session; отправка повторно проверяет
сохранённый release, включая checked candidate. Готовая аннотация не переносится
на новую версию. Выделение DOM не даёт полномочий менять исходный файл.
`workspace.plugin_authoring` теперь ведёт правку по аннотации через чтение
принятого вложения, проверку объявленных в `plugin.json` исходников и существующий
`files.patch`; затем нужны read-back, `plugins.check` и проверка именно нового
предпросмотра. Совпадение `id` или `data-ui-id` — только кандидат: неоднозначный,
изменившийся или созданный JavaScript элемент нельзя связывать с первым похожим
файлом. Автоматической гарантии DOM→source mapping и проверки поведения в
реальном WebView2 пока нет.
Сессия прежнего формата доступна только для чтения. Неподдерживаемый протокол
ответа и неполная метаданная запись вызова показывают явное уведомление вместо
сырого JSON; дальнейший model turn отклоняется без скрытого восстановления
исходного model-attempt ID. Для продолжения нужна новая сессия.
После явного удаления истории повторное открытие разработки возвращает исходный
workspace в дерево без новой сессии; файлы плагина остаются на месте.

1. Встроенная **проверка** захватывает immutable candidate, проверяет manifest,
   протокол, состав, хеши и plugin vendor admission. Typed `hasChanges` сравнивает
   проверенный пакет с активной публикацией и учитывает отключённое состояние;
   UI показывает «Применить» только при `hasChanges=true`. Это не проверка бизнес-логики.
   UI и каждый agent run имеют отдельный candidate intent. Equivalent-content Check
   сохраняет handle этого actor и переиспользует immutable package (manifest,
   source и resolved vendor bytes), не создавая новую release metadata.
2. **Предпросмотр** открывает именно проверенный снимок; тестовые данные отделены.
3. **Применить** сверяет исходный workspace, candidate и ожидаемый active release,
   атомарно публикует registry head и проверяет его чтением. Известная ошибка до
   переключения оставляет предыдущую версию; потерянный receipt даёт `effect_unknown`.
4. Открытый экран и текущие команды остаются на старой публикации. **Открыть активную**
   создаёт новый экземпляр; новая команда со старого экрана получает явный отказ.
5. **Отключить** запрещает новые рабочие вызовы, отменяет команды и отзывает доступы.
   Исходники, workspace-чаты и пользовательские data projects сохраняются.

Меню «Версии» перечисляет только опубликованные release, от новых к старым,
по 12 метаданных за запрос. Cursor привязан к точной ревизии регистрации:
при изменении публикации список перечитывается. Проверенные, но неопубликованные
candidate в историю не входят. Пакеты и их файлы не читаются для списка;
выбранная версия открывается отдельным изолированным предпросмотром по её точному
release ID. «Восстановить» сверяет ожидаемую активную версию, проверяет файлы
одного выбранного пакета потоком из CAS и переключает active head с read-back.
Исходный workspace при этом не перезаписывается: после отката его отличия от
восстановленной публикации остаются доступными для отдельной проверки и применения.
Версии сохраняются как immutable revisions, а не как загруженные в память срезы.

Встроенный Data Templates копируется в редактируемый workspace только при первом
подключении. Последующая проверка и предпросмотр используют его текущие файлы,
поэтому правка CSS либо ссылок на CSS в `index.html` способна изменить вид
предпросмотра без изменения активной публикации. Поставляемый `index.html`
содержит ссылки на объявленные в `plugin.json` стили; конкретное состояние
пользовательского workspace нужно смотреть на той машине, где оно изменено.

Дерево «Проекты» перечисляет подключённые workspaces с их отдельными workspace
sessions. Пользователь может подключить существующую папку или создать новую;
чаты привязаны к точному `WorkspaceId`, а не к Office document session или
текущему grant плагина. Подключённый workspace доступен чату для изменений.
Смена, отключение и удаление плагина не удаляют workspace-чаты. Create/rename/delete,
fork/edit/delete-message, submit/cancel/resolve идут через `WorkspaceConversationService`
и typed bridge. Правка user-сообщения требует exact revision, обрезает последующую
ветку истории и запускает новый run; fork сохраняет точный префикс и CAS-вложения.
При отправке владелец Workspace проверяет адрес и существующую квитанцию по
индексу. Новый запуск загружает полную сессию один раз под lease чата. Повтор
того же запроса возвращает прежнюю квитанцию и ограниченную страницу истории.
Данные подключения записываются при их изменении.
Удаление истории удаляет сессии выбранного workspace и скрывает его из дерева,
сохраняя папку и файлы; оно доступно и когда папка временно отсутствует.
Повторное подключение возвращает прежний `WorkspaceId`.
Отмена возвращает точный статус запроса; stale и неподтверждённая отмена не
показываются как успешное завершение.
Общий project/plugin adapter при `project_chat_stale` читает свежий snapshot и
повторяет Stop один раз для того же run, пока исходное представление ещё активно.
Смена run/представления и terminal state прекращают повтор; неизвестная доставка
не повторяется. Kernel по-прежнему проверяет exact run/cursor и фиксирует отмену.
Служебные tool results с ролью `user` проходят общую скрытую `ChatMessageViewDto`
проекцию, как в Office: не становятся ответами «неподдерживаемый протокол» и не
разбивают ленту запуска. Реальные несовместимые assistant-записи явно пропускаются.
В проектном чате меню «+» позволяет добавить файл с компьютера; также работают
перетаскивание в чат и вставка файла. Загрузка идёт фрагментами до 256 КиБ,
не более 20 МиБ на файл и 10 файлов/50 МиБ за выбор. Приложение публикует
точные байты в `chat-files/` выбранного workspace через владельца workspace
files с журналом и проверкой после записи; исходный файл не заменяется.
Успешный путь текстового UTF-8 файла добавляется в черновик сообщения, чтобы агент
мог прочитать его целиком или частями через workspace resources. Проверка кодировки
проходит потоково по всему файлу, сохраняя только небольшое окно текста. Остальные
файлы сохраняются в проекте, но их содержимое пока недоступно модели в этом
чате; UI сообщает это явно. Файлы проекта не прикладываются автоматически.
Неопределённое завершение загрузки требует проверки показанного пути в папке
проекта перед повтором.
Обычный проектный чат при каждом новом сообщении закрепляет текущий открытый Office
document за точным run, включая confirmation. `WorkspaceId` и история остаются прежними:
Office document authority хранится только в run target. Доступные host tools и
`common.resources_find/read` с `type=office` используют этот target; при закрытии
или переключении документа Office-действие явно отказывается до dispatch, не
перенаправляется на новый документ. Следующее сообщение захватывает текущий target
заново. Chat-owned Office artifacts, включая `excel.create_chat_chart`, остаются
у document chat.

Чат исходников плагина определяется по зарегистрированному `SourceWorkspaceId`,
в том числе для скрытого плагина и при открытии его беседы через дерево проектов.
Он не захватывает Office target, не получает Office tools и `type=office` в
`common.resources_find/read`; это ограничение действует также при продолжении run
и подтверждении. Prompt указывает модели работать с исходниками плагина в выбранном
workspace. Обычный проектный чат сохраняет доступ к своему закреплённому Office target.

Команды живут независимо от iframe: закрытие экрана не отменяет принятую работу.
Явная отмена, отключение, завершение хоста или пятиминутный deadline закрывают
управляемый controller/Worker; native I/O дренируется перед завершением.
Смена публикации никогда не подменяет код выполняющейся команды.

## PluginManifestV1

Единственный source manifest — `plugin.json`. Неизвестные поля, несовместимый
`hostProtocol`, traversal, ссылки, дубликаты путей/команд, неполный состав и
неразрешённые зависимости отклоняются. Все entrypoints должны входить в `files`.
ID: `[a-z][a-z0-9-]{0,63}`, версия точная `major.minor.patch[-suffix]`.

```json
{
  "formatVersion": 1,
  "id": "example",
  "name": "Example",
  "version": "1.0.0",
  "hostProtocol": 1,
  "entry": "index.html",
  "icon": "puzzle",
  "files": ["plugin.json", "index.html", "app.js", "commands.js"],
  "capabilities": ["project.read"],
  "commands": [{
    "id": "hello",
    "description": "Return a greeting",
    "entry": "commands.js",
    "argumentsSchema": {"type":"object","properties":{"text":{"type":"string","description":"Greeting"}},"required":["text"],"additionalProperties":false},
    "resultSchema": {"type":"object","properties":{"text":{"type":"string","description":"Greeting"}},"required":["text"],"additionalProperties":false},
    "writesData": false
  }],
  "vendors": []
}
```

Schemas используют существующий `ToolSchemaSupport`: закрытый корневой object,
`properties`, `required`, `additionalProperties:false`; каждое корневое поле имеет
`description`. Host проверяет аргументы и результат. Manifest лишь запрашивает
`project.read`/`project.write`; write command также требует `writesData:true`.
`icon` задаёт имя значка из общего реестра `web/js/app-icons.js` либо путь к
`icon.svg` внутри `files`. Статический SVG ограничен 128 КиБ, 2048 элементами
и глубиной 64; прежних ограничений 4 КиБ / 1–6 или 1–16 путей / 1024 символа
в `d` нет. Допустимы обычные фигуры, группы, transforms, заливки, обводки, CSS,
текст, градиенты, маски, clipPath, фильтры и ссылки на локальные SVG IDs.
Скрипты, обработчики событий, animation, foreignObject, внешние ресурсы,
растровые изображения и DTD не входят в формат статической векторной иконки.
Недопустимый документ не сохраняется; модель получает точную причину для одной
попытки исправления, включая неполный SVG/XML.
Панель получает `iconSvg` и необязательный `iconColor`: `null` — нейтральный цвет
темы, `original` — исходная палитра, `#RRGGBB` — свой однотонный цвет. Показывает рисунок как
изолированное SVG-изображение (`img`/CSS mask), без вставки пользовательского SVG
в DOM приложения. Сохранённый рисунок берётся из текущей публикации; до первой
публикации — из исходников. Имя плагина остаётся доступной подписью.

Vendors перечисляются как `{"id":"fuse","version":"7.1.0","mount":"vendor/fuse"}`.
Все транзитивные зависимости должны быть явно смонтированы точными версиями.
Пересекающиеся mounts допустимы только для одинаковых bytes; коллизия запрещена.
Пакет: до 512 файлов, 8 MiB на файл и 32 MiB суммарно. Команды/dependencies — до 32.

## SDK и command service

UI подключает `/.host/sdk.js`, затем использует `RNPlugin`:

```js
const project = await RNPlugin.pickProject();
const call = RNPlugin.invoke('hello', {text: 'Привет'}, message => showProgress(message));
const answer = await call;
// Явная отмена: await call.cancel();
```

Worker entrypoint регистрирует обработчики без DOM, Office и внешней сети:

```js
RNPluginCommands.register('hello', async (args, context) => ({text: args.text}));
```

`context.files`: `open(path)` с bounded `readRange`/`close`, `readText`,
`writeText`, `createWriter`, `root` с directory/file handles и `reconcile(path)`.
`context.results.create(name)` создаёт временный writer; `results.open(name)`
возвращает retained file/stream. `context.progress(message)` передаёт progress.
Writer принимает последовательные chunks, `close` публикует, `abort` удаляет staging.
Открытие существующей записи закрепляет exact observation до dispatch. Read-only
команды могут создавать временный результат, но не писать пользовательские файлы.
Native filesystem handles не реализуют recursive delete: неясный save сохраняет
частичные файлы как evidence и требует явной проверки.

Одна операция закрепляет release, grant и принятые source snapshots. Файлы/результаты
ограничены 256 MiB, native chunk — 256 KiB, полное JS `arrayBuffer` — 16 MiB;
для большего файла используются ranges. До 256 открытых readers, 4 writers,
128 результатов/1 GiB на живого владельца; SDK — 32 pending RPC, message — 1 MiB.
Неопределённый эффект остаётся неопределённым после последующих успешных записей.
Автоматического retry нет; `reconcile` инспектирует существующие bytes и сохраняет
неопределённость причинности первоначальной операции.

UI и workspace-агент вызывают один `PluginApplicationService.InvokeAsync`.
`plugins.<id>.<command>` подключены через существующий ToolRuntime с manifest schemas,
замороженным release binding, policy, prepared state, journal/read-back evidence.
Выбранный grant фиксируется до confirmation; его замена отклоняет продолжение.
`plugins.check`, `plugins.save`, `plugins.versions`, `plugins.apply` доступны source
workspace с exact session/run. Check и Save принимают пустые arguments; Apply —
optional semantic `version`, Versions — optional `before` ordinal (до 12 metadata rows).
Runtime pins saved-entry identity independently of CAS release and current source.
Foreign Save/source edits do not revoke saved Apply; active change/disable/hide do.
Prepared handles are bounded to 128, pruned after the owning run ends, and never
restored as approvals after restart. Model reads use `core.find/read/search`; candidate,
release, entry IDs, ResourceRef, native paths and grants remain runtime-only.
Полезный результат команды — её доменные данные/семантические имена.

Workspace application source импортируется в Framework/CLI через `.projitems`.
Сохранён namespace `RNAssistant.Runtime`, реализации в `RNAssistant.Application/Workspace`.
Chromium verifier вынесен за `IWorkspaceWebVerifierFactory`: CLI подключает BrowserHost,
Office не получает зависимость от .NET 8; при отсутствии factory `web.verify` не объявлен.

## Изоляция

Каждый iframe получает уникальный `https://instance-….rnassistant-plugin.invalid`
origin. Main bridge не принимает plugin messages. Host связывает точный iframe,
instance, entry URL и типизированный protocol v1 через
[WebView2 Frame API](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/frames).
Navigation/destroy отзывает канал; nested frames, popups и host objects запрещены.
Свой CSP разрешает только захваченный код, self Worker/byte routes и локальные styles;
внешняя сеть, формы и объекты запрещены. Команды работают в скрытом in-private
controller с Worker и тем же admission; открытый экран им не нужен.

Protocol/file routes не являются общим filesystem/http proxy. Каждый exact resource
проверяет origin, живой экземпляр, retained member/handle, диапазон и grant. Transport
ограничивает запросы и ответы; `plugin://`/`file://`/Office bridge недоступны плагину.
Windows проверка Frame events, redirect, permissions, download stream, cancel/drain,
renderer failure и нескольких панелей обязательна до native qualification.

При закрытии панели, локальной страницы или команды владелец WebView2 отвечает
отказом на оставшиеся запросы и завершает каждый deferral до закрытия контроллера.
Фоновое чтение учитывается до выхода обработчика. Поздний поток освобождается.
Ошибка завершения одного native-запроса пишется в локальную диагностику.
Harness проверяет однократное завершение и поздний возврат при ошибке обработчика.
Реальная смена панели с открытым материалом и остановка Worker требуют Windows.

## VendorManifestV1 и отдельный допуск

Для всех vendor-пакетов обязательна [локальная работа без телеметрии и внешних
запросов](development-rules.md#локальность-зависимостей), включая вложенные
ресурсы и экспорт. Поставляемый каталог `web/vendor-packages.json` генерируется без выполнения JS:
`node tools/generate-vendor-packages.js`. Источники — существующий vendor inventory
и portable Data Templates vendor lock. Локальные поставки:
`%AppData%/RNAssistant/vendors/<id>/<version>/vendor.json` и listed files.
Можно импортировать папку через UI или разместить её вручную и обновить каталог.
Scanning показывает metadata, ничего не исполняет. Resolve проверяет весь граф,
циклы, точные версии, SHA-256 и фиксирует содержание версии через authority/CAS.
Граф ограничен 64 пакетами/32 MiB; каталог — 300 версиями.
Изменение уже разрешённой версии запрещено; изменение выпускается новой версией.

```json
{
  "formatVersion": 1, "id": "example-lib", "version": "1.0.0",
  "description": "Purpose", "source": "local", "license": "MIT",
  "licenses": ["LICENSE"],
  "files": [{"path":"library.js","sha256":"<64 lowercase hex>"}, {"path":"LICENSE","sha256":"<64 lowercase hex>"}],
  "entrypoints": [{"path":"library.js","kind":"Script"}],
  "dependencies": []
}
```

Entrypoint kinds: `Script`, `Style`, `Module`, `Worker`, `Asset`.
`vendor.json` не включает себя в `files`. `source` — provenance, не URL автозагрузки.

| Контекст | Допуск |
|---|---|
| HTML-материал | Собственная sandbox/CSP; classic scripts/styles. Modules/Workers отклоняются; inline delivery дополнительно отклоняет внешние assets. Точная local зависимость задаётся `rn-vendor:id@version` в HTML/JS. |
| Плагин | Проверенный состав и package mounts, изолированный Worker, отдельно выданный project grant. |
| Экспорт | Полнота переносимого состава, hashes, licenses; без native SDK, grants, credentials и user data. Data Templates exporter отдельно сверяет plugin dependencies с portable vendor lock. |

Общего флага approved нет. Например Module разрешается как plugin/export package,
но отклоняется HTML admission. Допуск пакета не доказывает работоспособность библиотеки
в конкретном браузере и не переносится между контекстами.

## Data Templates и проверки

Первый обычный plugin — `web/data-templates/plugin.json`. При первой установке он
копируется в отдельный source workspace и проходит тот же Check → Save → Activate. Форма
`project.json`, UI/core, browser processing и standalone folder export сохранены.
Native `ui/plugin-adapter.js` даёт scoped directory handles и передаёт inspection/XLSX
в общий Worker service. `extract` создаёт временный canonical result;
`extract-to-file` сохраняет его в выбранную относительную data path с подтверждением
ToolRuntime. UI сохраняет прежние `results/.../data.json` и receipt формата проекта.

Exporter, inventory, vendor gate и export tests переключены на `plugin.json`;
`application.json` удалён вместе с root-DOM adapters. `application.lock.json` —
только generated export inventory, не второй source manifest. Старый compiled
Tabular pin остаётся лишь у перечисленных [migration consumers](stabilization/MIGRATION_MAP.md#data-templates-application-adapters--2026-10-16),
не как fallback нового plugin path.

Минимальные проверки: Harness `plugins:`, source inclusion; browser
`tests/web/plugins.test.js` (реальный Chromium Worker, mock native transport,
creation/publication/lifetime, XLSX/result read-back); vendor gate и HTML vendor tests;
затронутые Data Templates file/engine tests. Полный standalone export-suite проходит
в Chromium, включая версии общего справочника, mapping, результаты и отмену.
Browser mock не квалифицирует WebView2, DPAPI, native picker или live model provider.

Память, conversation events, прямые Office-мутации, внешние API, marketplace,
автозагрузка vendor из сети и перенос остальных вкладок не входят в v1.


### Независимые сохранённые версии — S3b.3b, 2026-11-02

Выбор строки «Версии» открывает адресную Browser-вкладку `(pluginId, releaseId)`;
повторный выбор возвращает её, включая текущий опубликованный release. До четырёх
открытых release views. Содержимое создаётся прежним openPlugin с releaseId:
preview instance и пробная копия данных, не историческое состояние рабочих данных.
Выбор не меняет source candidate/workbench, чат или черновик. Hide сохраняет ready
iframe; close закрывает instance, запоздалый open закрывается без показа.

Меню действий читает текущую публикацию через `getPlugins`; до ответа, при ошибке
каталога или отсутствии active release восстановление недоступно. `expectedActiveReleaseId`
фиксируется для этого меню, а не в Dock route. Изменение публикации после открытия
меню вызывает runtime conflict без автоматического повтора; повторное открытие меню
читает head заново. Поздний ответ закрытого меню/view игнорируется, iframe сохраняется.
После подтверждённого restore исходники и сохранённый preview
не меняются; прежний mutable candidate/instance инвалидируется владельцем Plugins.
Следующее открытие разработки проверяет исходники заново. Runtime/SDK/authority не
переписываются. С 2026-11-03 mutable workbench/annotations принадлежат отдельному
PluginView по pluginId (до четырёх), включая candidate/watch и cleanup. Rail и Dock
вкладки выбирают один и тот же экземпляр; hide сохраняет frame и останавливает polling.
