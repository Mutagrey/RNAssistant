# Диагностика: структура, владельцы и проверка

## Время шага — In Review, 2026-12-10

В диагностике приложения и в «Ходе работы» видны номер и причина попытки,
ожидание допуска, подготовка контекста, первые данные и местное время последних
данных. При потоковом ответе промежуточные обновления ограничены одним в секунду.
Первые данные транспорта могут предшествовать тексту модели.

При следующем запросе видны время вызовов, итог последней мутации и время
добавления терминальных событий инструментов. Контрольное чтение входит во время
вызовов. Отдельное число суммирует измеренные участки записи текста Workspace
и диапазонов Excel. Пропущенное измерение не приравнивается к нулю.
Панель хранит 12 последних запросов в памяти. После закрытия или при отсутствии
следующего запроса итог операции проверяется по журналу. Для решения о таймаутах
собрать интервалы тишины и активной генерации на целевой машине.

## Диапазон событий — 2026-12-10

В журнале исходных событий границы диапазона включительны. Счётчики показывают
весь чат и все совпадения до применения курсора. Для одного диапазона журнал
считает по индексу и читает записи страницы. Дополнительные фильтры требуют
чтения истории. Видимость события в обоих случаях определяется по всему снимку.

## Фото ошибки Office — 2026-12-10

В журнале запуска выберите запуск, действие или отдельное событие. Рядом с
описанием сбоя показаны доступные код, Run, Step и версия открытой панели.
Для группы берётся первое проблемное событие среди загруженных строк. При
фильтре или неполной странице более ранние события могут быть за пределами
выборки. Версия относится к просмотру, включая просмотр старой истории.
Для разбора прерывания Excel достаточно фото этой области с исходным сообщением.

## Browser action evidence — 2026-11-20

В журнале и результате действия `ObservedAfterInput` показывает завершённый ввод со свежим осмотром. `postcondition_not_met` сохраняет осмотр и статус ошибки. `Unknown` сохраняет запрет повтора. Доставку PNG показывает состав запроса модели с image part.

## Содержимое запросов модели — 2026-11-20

В настройках защиты истории есть два переключателя. Первый включает временный захват в памяти на 10 минут. Второй сохраняет новые тела до 24 часов с DPAPI CurrentUser. Оба по умолчанию выключены. Каждый режим ограничен 8 МиБ на тело, 64 МиБ и 256 записями. Чтение не продлевает срок. Inspector показывает доступность для конкретного запроса и ответа. Для streaming доступен нормализованный JSON ответа.

Защищённые записи лежат в каталоге профиля `model-diagnostics`. Их исключают из резервной копии и удаляют при очистке runtime data. Постоянный журнал хранит manifest, размер, хеш и состояние захвата. Переход из журнала запусков открывает Inspector выбранной попытки. При отказе захвата Workspace и Office записывают код и идентификатор корреляции. Ошибка обязательной записи manifest прерывает отправку в модель.

## Прежние данные — In Review, 2026-11-16

Вход: **Диагностика → Приложение → Задержки и хранилище → Прежние данные**.
Кнопка явно читает прежние каталоги и показывает их фактические пути/количество,
ошибки отдельных записей и доступность исходников. Само открытие диагностики
не сканирует архив. Одна страница текста и каталога заменяет предыдущую; скрытая
панель отменяет чтения и игнорирует поздние ответы.

Typed bridge: `listLegacyChats`, `readLegacyTranscript`, `listLegacyPlugins`,
`importLegacyChat`, `startLegacyChatMigration`, `getLegacyChatMigrationStatus`,
`cancelLegacyChatMigration`, `getLegacyChatImport`, `importLegacyPlugin`,
`getLegacyPluginImport`, `reconnectLegacyPlugin`; chat/archive DTO —
`BridgeDtos.LegacyRecovery`, plugin import DTO — Application `PluginContracts`,
orchestration — `AssistantController.LegacyRecovery` / `PluginApplicationService`.
Чтения и перенос выполняются вне UI/STA. Reconnect
разрешает источник по сохранённому plugin ID и передаёт ожидаемые native identities
существующему Connect; произвольный путь из UI не принимается. Принятая команда
подключения или переноса завершается независимо от видимости диагностики.

«Перенести в историю» переносит выбранный чат; «Перенести все чаты»
запускает один host-owned фоновый job, который сам читает архив страницами по 25
и переносит доступные чаты последовательно. Job не принадлежит видимости Dock-view:
переход в чат, скрытие диагностики и перезагрузка WebView не останавливают уже
принятую работу; «Остановить после текущего» завершает текущую запись и не запускает
следующую. Закрытие runtime отменяет job. Состояние job хранится только в памяти;
после перезапуска приложения повторный запуск безопасен, потому что уже принятые
чаты возвращают durable `alreadyImported` receipt.

Пока job работает, общий StatusBar показывает `Перенос истории: обработано из
всего` и текущий чат. Итог отдельно называет подтверждения, отказы, пропуски и
неизвестный результат; Unknown останавливает job и требует read-only проверки.
Фоновый job держит storage activity marker, поэтому CAS maintenance, backup и
`Очистить данные` ждут его завершения, но обычное чтение каталога чатов не ждёт
глобальный `run-registry` на весь перенос. Долгая проверка хранилища или backup,
наоборот, могут временно задержать запуск переноса; это показывается как ошибка
занятости, без автоматического повтора.

Файлы `locks/*.lck` — это маркеры, а не сохранённое состояние владельца. Удаление
такого файла не освобождает уже открытый Windows handle и не является способом
«почистить» зависание. Если окон нет, owner всё ещё жив в `EXCEL.EXE`,
`RNAssistant.Desktop.exe`, Workspace-процессе или maintenance-операции; сначала
завершают эти процессы/ожидание, затем повторяют чтение. Очистка runtime data
остаётся отдельной destructive-командой и не используется для снятия lock.

«Восстановить регистрацию» переносит плагин с его сохранёнными версиями.
Статус привязан к исходной записи и ревизии. После неизвестного результата
доступно только чтение «Проверить перенос»; оно не повторяет запись. Квитанция
удалённого после переноса чата не восстанавливает его повторно. Подтверждённый
перенос обновляет обычные каталоги и существующие адресные views без смены
выбранного чата. Ошибка refresh не отменяет уже подтверждённую квитанцию.

Архив и границы чтения: [Session events](session-events.md#explicit-legacy-archive-access--2026-11-16).
Native перенос: [Session events](session-events.md#explicit-native-history-import--2026-11-16).
Регистрации, версии и отдельное подключение исходников:
[Plugins](plugins.md#explicit-registration-import--2026-11-16).
Для пользователя состояние этой панели и версия сборки доступны для фото; выгрузки
логов/файлов не требуются. Проверка не утверждает заранее, что старые файлы сохранены.

## Полная резервная копия — In Review, 2026-11-16

В **Диагностика → Приложение → Задержки и хранилище** команды «Создать копию» и
«Восстановить в новый каталог» используют typed bridge
`createApplicationBackup` / `restoreApplicationBackup` и существующий
`CasMaintenanceService`. Пользователь вводит абсолютные пути вне live data root;
существующий каталог не перезаписывается. Результат показывает число/размер файлов,
внешние Workspace-пути и отсутствующие на машине проекты. Восстановление выполняет
проверку, rebuild индекса и публикацию в отдельный каталог; текущую панель оно не
переключает, поэтому UI явно сообщает о последующем выборе восстановленного data root.
Формат, owners и ограничения: [CAS maintenance](cas-maintenance.md#full-application-backup-and-clean-restore--in-review-2026-11-16).

## Сохранённые файловые логи — In Review, 2026-11-16

Вход: **Диагностика → Приложение → Журнал → Файлы**. Режим **Эта панель**
сохраняет прежний недолговечный журнал сообщений Web UI и отдельное действие
«Очистить экран». Чтение файлов не загружает историю чата и не требует его выбора.

Владелец файлов — `Core.Storage.DiagnosticLogStore`, политика —
`AppSettings.DiagnosticLogs`. `RuntimeLog` и `DesktopLog` используют общую
ограниченную фоновую очередь. `AssistantController.Logs` — тонкий adapter;
typed DTO и операции находятся в `BridgeDtos.Logs` / `BridgeOperationCatalog`.
`app-logs.js` владеет только представлением одной страницы и lifecycle чтения.

| Лимит | По умолчанию | Допустимое значение |
|---|---:|---|
| Размер активного файла | 5 МиБ | 1–100 МиБ |
| Общий объём диагностических файлов | 50 МиБ | 2–1000 МиБ, не меньше двух максимальных активных файлов |
| Срок после последней записи | 7 дней | 1–365 дней |
| Число файлов, включая активные | 20 | 2–200 |
| Одна диагностическая запись | 64 КиБ | Фиксированный предел с видимым маркером усечения |
| Страница интерфейса / максимум read API | 64 / 128 КиБ | Без накопления страниц в DOM |

Ротация перемещает заполненный файл в уникальный архив и начинает новый.
Исходный большой файл не читается и не копируется целиком. Старые файлы удаляются
по возрасту, общему объёму и количеству; при уменьшении лимитов очистка выполняется
сразу. Запись проверяет квоты после каждой ограниченной пачки. Фоновое обслуживание
при запуске writer и затем примерно раз в 30 секунд работает без открытого viewer.
Другой writer может применять предыдущую политику до 30 секунд из-за кеша настроек.
Изменения лимитов и общие настройки используют общий write lock `SettingsService`:
retention update меняет только свою секцию, а устаревшая общая форма сохраняет
актуальные лимиты. Файл `settings.json.lck` — инфраструктура синхронизации, не лог.

Очередь ограничена 1024 записями и 2 097 152 UTF-16 символами (около 4 МиБ текста).
Переполнение даёт счётчик пропущенных записей и WARN при следующей возможности.
При повреждённых настройках логирование сохраняется с последней известной либо
конечной стандартной политикой; viewer показывает ошибку чтения настроек.

### Чтение и действия

- По умолчанию выбирается `rnassistant.log`, иначе самый свежий доступный файл.
  Список показывает размер, время изменения и пометку текущего файла.
- «Ранее» заменяет страницу предыдущей; «К последним» возвращает tail.
  Поиск и копирование работают с показанным фрагментом. Многострочный stack trace
  остаётся обычным текстом; HTML/Markdown из логов не исполняется.
- Автообновление проверяет metadata раз в две секунды только у видимого раздела.
  Прокрутка вверх и поиск ставят его на паузу. Скрытие/закрытие отменяет чтения;
  поздние ответы прежнего файла или поколения не применяются.
- «Очистить выбранный файл» оставляет файл длиной 0; «Удалить выбранный файл»
  удаляет его; «Очистить все диагностические логи» удаляет все управляемые файлы.
  Диалог подтверждает точную область. Эти команды меняют уже записанные байты:
  активные/уже поставленные в очередь сообщения могут снова создать или наполнить файл.
- Результат сообщает обработанные файлы, освобождённые байты и отдельные ошибки.
  Недоступный/заблокированный файл не превращается в ложный полный успех;
  превышение квоты, числа файлов или срока хранения остаётся видимым.

### Область и согласованность

Общий каталог новых записей: `%APPDATA%/RNAssistant/logs` (для custom root —
`<root>/logs`). Разрешены только `rnassistant.log`, валидные `yyyyMMdd.log`
и точные архивные имена этих источников, которые выдаёт owner. Нет рекурсивного
обхода, произвольных путей, wildcard-удаления или перехода через reparse points.
Другие `.log`, chat JSONL, `storage-v2`, CAS, VBA-журналы и workspace не входят в scope.
Прежние Desktop файлы `%LOCALAPPDATA%/OfficeAssistant/logs` не импортируются,
не показываются и не удаляются автоматически; после обновления новые записи туда
больше не поступают.

Чтение, запись и изменения сериализуются именованным mutex на каталог.
Потоки файлов закрываются внутри операции; удерживаемого `StreamWriter` нет.
Snapshot фиксирует длину и поколение: дописывание сохраняет старые страницы,
очистка/удаление/ротация инвалидирует их даже после повторного роста файла.
Общий epoch консервативно сбрасывает старую страницу и при изменении другого
файла в том же каталоге. Это cursor metadata размером 32 байта, не второй журнал.

### Проверки

Host-neutral: Harness filter `diagnostic logs:`; Node
`tests/web/diagnostic-files-state.test.js` и `performance-diagnostics.test.js`.
Проверяются bounded Unicode pages, clear/regrowth, ротация и retention,
сохранность посторонних файлов/истории, ссылки, повреждённые настройки,
параллельные владельцы и отдельные процессы, typed bridge и UI lifecycle.
Браузерный сценарий `tests/web/diagnostic-files.test.js` подготовлен; локальный
Chromium запуск заблокирован средой (socket EPERM). Визуальное ревью и проверка
Windows x64 / Office x64 / WebView2 остаются открытыми. На Windows: открыть журнал,
прочитать/найти stack trace, поставить паузу, очистить файл при продолжающейся
записи, убедиться в его повторном наполнении и сохранности истории чата.

## Selected Inspector and retained evidence — 2026-11-13

Счётчик контекста закрепляет чат. Оценка следующего запроса читается при раскрытии
и относится к его черновику. Только явный выбор запуска открывает сохранённые
данные. При закрытии исходного чата прогноз становится недоступен.

Inspector, Diagnostics and request preview resolve one explicit InspectionContext at
the existing Diagnostics navigation/query owner. ConversationPanel supplies the exact
Office chat/document or Workspace/session snapshot and draft. There is no fallback
to global activeChatId, global context/usage or a selected plugin. The context carries
live/retained mode and optional exact run/step/request; it is a projection, not a store.

Inspector defaults to «Ход работы»: status/unknown and bounded navigation (last 20
loaded steps) link to the existing Run Journal. The duplicate detailed action timeline
and its CSS are removed. Historical message links pin owner/run/step; selecting another
chat or Browser does not retarget them. The visible header distinguishes pinned data
from following the selected chat. Historical context/capabilities/usage delegate to
the captured request; they never present the latest live state as old evidence.

Live context, arsenal and usage use the same exact conversation. Late responses and
closed/rebound contexts are rejected. Next-request preview captures that conversation's
draft even if another chat becomes selected; closing its owner disables preview.
Closing Inspector does not cancel a run. Hidden views stop pending heavy reads; request
pagination, byte limits, leases, cancellation and immutable provenance stay unchanged.
Application/storage/logs and Model Lab keep their Advanced Diagnostics entry points.

Checks: scoped two-Office and Workspace/plugin Chromium fixtures; retained request
navigation/comparison/lazy-body/state/cancellation fixture; bounded model-context unit
suite; selective Dock layout restoration. Narrow 420px/125% Inspector uses the existing
Dock onlyWhenVisible renderer with retained root/lifecycle, avoiding the always-rendered
overlay's scaled width. Native Windows qualification remains separate.

Дата решения: 2026-10-30. Owner: Office diagnostics services / Web diagnostics
presentation. Основа аудита: `098b91cf8b18092f59b9497600275f98a8bde4d3`, чистый `main`.
Это пересмотр информационной архитектуры, а не закрытие прежней qualification.
Protocol, event/CAS и runtime authority остаются у своих canonical owners.

Текущая компоновка и evidence S3a — в [UI Screen Map](ui/UI_SCREEN_MAP.md#структура-запроса--production-2026-11-02) и [Migration Plan](ui/UI_MIGRATION_PLAN.md#s3a-запрос-и-общие-controls-диагностики--production-2026-11-02).

## Аудит до перехода

| Поверхность / вход | Назначение и источник | Действия / дублирование |
|---|---|---|
| Правая панель: Контекст | Выбранный документ, чат, материалы; ChatView snapshot | Открыть материалы. Контекст выбранного объекта теряется при уходе в настройки |
| Правая панель: Возможности | `getAgentArsenal` / workspace `contextReceipt.Arsenal` | Навыки, инструменты, переход в библиотеку. Это текущая доступность, не состав прошлого запроса |
| Правая панель: Использование контекста | API usage + `inspectPromptContext` | Оценка следующего запроса, группы и previews; дублирует окно от кольца токенов |
| Кольцо → Prompt Context Inspector | `PromptContextInspectorService`, отдельный download lease | Бюджет, резервы, источники, raw preview. Второе представление тех же estimates |
| Правая панель: Ход работы; footer ответа | Загруженные runtime projections, exact run/step/call | Краткий итог, шаги, результат инструмента; ссылки в другой раздел настроек |
| Model Context Inspector: actual / preview | `ModelContextInspectorService`, trace metadata, CAS; preview compiler | 5 вкладок, отдельные режимы ширины, история/aliases/download/export. Readable, raw, ресурсы, T/E, composition; отсутствует сравнение |
| Settings → Agent: тест совместимости | Старый совместимый probe через LlmClient | Сохранение настроек и запуск, собственный renderer результатов; частично повторяет A/B/C |
| Settings → Service: связь с моделью | Короткий connection probe | Ещё одна точка запуска модели с неочевидным scope |
| Settings → Service: Протокол модели | `ModelDiagnosticsService` → общий Core scenario runner | Дерево A/B/C, 1–3 повтора, Stop, таблица, inspector, report; собственные raw `pre`, eager formatting |
| Settings → Service: История чата | `ITrajectoryQuery`, run-causal/raw/aggregate/VBA projections | Дерево run → step → action → event, фильтры, cursor, CAS payload, export. Связь с Inspector меняет экран и теряет состояние |
| Settings → Service: Ход работы | `app-logs.js`, ограниченный журнал текущей панели | Фильтры/копирование/очистка. Название совпадает с историей runtime, данные недолговечны |
| Settings → Service: Проверки и данные | Bounded performance samples, CAS health | Timings, audit/GC, reset. Не относится к результату выбранного запуска |
| Результат инструмента / изменения / ресурсы | Existing typed tool-result preview, resource viewer, VBA/text diff | Сохраняются как предметные viewers; не ещё одна диагностика |
| Agent protocol example | Черновик controls в настройках | Учебный пример нового ответа и истории; не сохранённый запрос и не проверка модели |

`app-json-viewer.js` сохраняет типы и точный источник, ограничивает DOM/глубину.
В Inspector же content иногда декодировался как V8 непосредственно UI, а JSON
строка выглядела как объект. Эта интерпретация устранена: readable content помечен
строкой/историей, решение и отказ берутся из typed metadata владельца.

## Карта экранов и маршрутов

Единая кнопка **Диагностика** открывает singleton-вкладку Dockview. Три раздела:

1. **Запуски** — закреплённые document/workspace + chat + run. Вначале итог и
   причина, затем последовательность запросов/ответов. Представление «События» и предметные
   связи доступны как технический уровень того же источника.
2. **Лаборатория** — явный запуск встроенного сценария, ожидаемое поведение,
   assertions, результат, exact/ограниченные request/response. Не использует
   документ. Открытие не запускает модель.
3. **Приложение** — журнал этой панели, задержки и обслуживание хранилища.
   Их состояние не является исходом пользовательской задачи.

Запуски используют общее дерево и один reader рядом (In Review, 2026-11-03).
«Все запуски» рядом с источником снимает фильтр запуска/шага и позволяет выбрать
другой запуск того же чата; при необходимости загружается следующая страница.
Выбор строки показывает итог/причину, действия — результат/аргументы, события —
данные/связи. Нажатие группы также раскрывает/сворачивает ветку, стрелка меняет
только раскрытие; body загружается только по явному действию.
Группа запроса объединяет его ответ и связанные действия; технические границы
шага не создают группы и остаются в служебных событиях. Обзор запуска сразу
показывает запросы и результаты инструментов, обзор запроса — его состав и исходы.
Используется общая таблица, максимум 30 строк до «Ещё», без загрузки тел.
Повторные запросы показывают записанный `RequestCause`: сбой API (вид ошибки, HTTP,
пауза), format repair, отказ завершения, перепроверка partial, reflection feedback
или новый входящий ввод. Причина и feedback доступны сразу в обзоре запроса;
«Ответ модели, вызвавший повтор» лениво открывает исходный payload по exact
run + source model attempt. Нет привязки к ближайшему событию; отсутствующий исходник
явно отмечается. Это метаданные существующего request trace, без нового журнала/store.
Parser acceptance подписан как принятие формата, не как runtime-доказательство finish.
Групповая подпись протокола поэтому «Протокол ответа принят». Runtime-rejected finish
показывает «Завершение отклонено» с сохранённым code/explanation; обычный read
остаётся «Прочитано/Завершено», а поздняя запись результата в журнал получает
отдельную подпись «Результат сохранён». Эти подписи не выводятся из текста ответа
модели и не заменяют effect health.
`llm.response` без CAS payload больше не предлагает фиктивный общий loader: UI
проверяет точный `data.payload.eventId` и при его отсутствии объясняет, что сырые
байты не сохранялись, оставляя доступным semantic retained attempt. Пустая карточка
reasoning не создаётся при нулевом/отсутствующем count без текста; реальный текст
сохраняется. Run footer суммирует известный usage всех уникальных provider attempts,
включая rejected/repair, дедуплицирует terminal projections и явно помечает
неизвестный расход; контекст-кольцо остаётся размером одного запроса.
Снимок настроек запроса показывает фактический HTTP timeout.
Надпись «Повторная попытка» в live-чате сама по себе не определяет причину нового
запроса. Если API не вернул ответ, UI показывает этот факт вместо подстановки
соседнего ответа. Политики provider retry, format repair и semantic отказа различны.

Срез finish 2026-11-04: `RequestCause.Feedback` содержит код и конкретную причину
semantic отказа; исходная связь сохраняется через reflection. Фактический следующий
request содержит ограниченную цитату разобранного finish и проблемного claim с
явными признаками усечения. Это нормализованный v8, не исходные provider bytes;
исходный payload по-прежнему открывается лениво. После трёх одинаковых отказов без
новых tool results/ввода run завершается с reason `repeated_finish_no_progress`,
а terminal message сохраняет последнюю причину. Точный контракт —
[v8](protocols/CONVERSATION_RESPONSE_V8.md).
Этот исход имеет lifecycle Failed: pending сообщения остаются на паузе по
[общей политике Inbox](session-events.md), независимо от наличия нового peer ответа.
UI в этом срезе не меняется. Открытый gap: обзор исходного запроса может показывать
Parser=Accepted / Runtime=NotRecorded; semantic причина находится у следующего
запроса и в итоге запуска, а не в отдельном verdict исходной попытки.

Свёрнутые ветки создаются при раскрытии. Повторный вход во время загрузки не
перезапускает одинаковое чтение; refresh и ошибка дозагрузки сохраняют уже видимую
историю и позицию. При смене чата прежняя история очищается сразу.
Компоновка, lifecycle и ревью — в [Screen Map](ui/UI_SCREEN_MAP.md#запуски--in-review-2026-11-03)
и [Migration Plan](ui/UI_MIGRATION_PLAN.md#диагностика-и-дерево-запусков--in-review-2026-11-03).

Rail/status bar всегда открывают текущий чат и его последний известный ход.
Возврат в уже открытую Dock-вкладку сохраняет прежний источник/выбор. Вверху
видны document/project и название чата; нажатие открывает этот чат. Другой чат
выбирается действием «Диагностика чата» в существующем дереве Office/проектов/плагинов.
Открытая диагностика не следует за composer автоматически; её чтения и связанные
переходы остаются привязаны к указанному источнику.

Из запуска открывается **Запрос** в отдельной вкладке существующего Dockview (S3a, 2026-11-02). Вначале **Обзор запроса**:
какая попытка, сохранён ли ответ, принят ли parser/runtime, конкретная причина.
Три задачи: **Состав / Ответ / Изменения**. Оглавление Состава ведёт к выбранному сообщению, параметрам, пропускам, ресурсам и доказательствам. Сообщение читается как Markdown/JSON/Текст; точные сообщение/запрос доступны из соответствующих меню. Состав/настройки относятся к сохранённому запросу,
не к текущей форме Settings. Новый response format и history transport раздельны.
«Назад к запуску» сохраняет фильтр, раскрытия, выбранный объект и прокрутку.

Правая панель — рабочий контекст, доступные возможности и краткий ход выбранного
запуска. Ссылки открывают общий маршрут. Кольцо токенов и раздел использования
контекста ведут к одному renderer оценки следующего запроса; прежнее отдельное
окно оценки удалено. Предпросмотр явно подписан «Ещё не отправлено».
Настройки отвечают за будущие запросы: самостоятельные diagnostic results и
кнопки скрытого сохранения перед тестом удалены; остаётся переход в лабораторию.

Основные маршруты:

- Ответ чата → выбранный запуск → попытка с отказом `tool_calls[0]` → точный
  ответ → следующая попытка → сравнение → назад с прежним фильтром.
- Кольцо → фактические API tokens / оценка будущего контекста → сохранённый
  запрос → вход → источник / T/E / ресурс → исходник без подмены типов.
- Лаборатория → негативная schema → ожидаемый HTTP 400/422 → Pass assertion;
  ошибка bridge и отмена показаны отдельно от Fail проверки.
- Диагностика → Приложение → задержки / журнал / CAS по явному действию.

Наглядные ключевые состояния до массовой реализации:
[макеты](../prototypes/diagnostics.html): отказ и повтор, пустой/неполный ответ,
ожидаемый отказ лаборатории; переключаемые узкая/широкая компоновка и темы.

## Границы кода

| Ответственность | Owner |
|---|---|
| Источник истины, admission/effects | Existing event stream + CAS; Core ModelProtocol/AgentKernel/ToolRuntime |
| Запросы, scope, bounded страницы, payload lease | `ModelContextInspectorService`, `ChatDiagnosticsScope`, `ITrajectoryQuery` |
| Read-only summary/comparison | Небольшая projection рядом с ModelContextInspectorService, typed DTO; без повторного admission |
| Сценарии/assertions/transport | `ModelDiagnosticScenarios`, `ModelDiagnosticRunner`, `LlmClient`; Office service — adapter |
| Оценка ещё не отправленного запроса | `PromptContextInspectorService` + existing compiler |
| Навигация / восстановление presentation state | Web diagnostics navigation; только scope/выбор/фильтр/scroll, без durable store |
| Получение тела / отмена | Existing bridge + ResourceDownload; request version и exact scope |
| Отображение | Существующие journal, model context, lab и shared JSON/text viewers |

Не создаются общий diagnostics backend controller, event pipeline, transport или
сценарный engine. Визуальные компоненты используют product tokens, editor tabs,
navigation tree, table, buttons, forms. CSS добавляет компоновку, не палитру.

## Последовательность внедрения и приёмка

1. Снять синтетический baseline чтений/DOM/времени на одинаковых длинных данных.
2. Переключить единый вход, перенести существующие readers, убрать старые routes
   и дублирующую оценку; проверить возврат и привязку Office/workspace/plugin.
3. Ввести typed summary, серверный scope и сравнение сохранённых запросов;
   показать поле отказа, независимые форматы, полноту записи. Payloads по действию.
4. Упростить лабораторию, переиспользовать viewers, сохранить выбранный результат
   при поступлении других; отмена и ошибки не превращаются в model Fail.
5. Проверить основные маршруты на synthetic bridge: rejected call → retry,
   unknown effect, нет тела, partial/cancel/error, stale reply, 320px/1440px,
   light/dark, длинные подписи, клавиатура. Повторить baseline; публиковать числа,
   не обещать ускорения без измерений. Только нужный Harness slice, без Office.
6. Удалить заменённые DOM/CSS/handlers, актуализировать canonical docs и риски.

## Состояние прежнего плана на момент аудита

| Этап | Код и evidence | Остаётся |
|---|---|---|
| P0/D0 baseline | Exact synthetic HTTP fixtures, audit | Реальная Office трасса, budget/unknown цепочки |
| P1/D1 A/B/C | Общие 23 сценария/контроля, typed UI runner, cancellation/redaction | Real endpoints NotRun |
| P2–P5 context/reference | Revision 3 T/E, criterion, compiler/dedup, historical evidence реализованы | Не читать прежние revision-2 baseline строки как текущий контракт |
| D2 context regression | Scripted read/patch/compaction/skills + Harness | Полная exact-wire матрица budget/unknown и реальные модели |
| D3 Inspector | Messages, resources, composition, canonical evidence, raw, navigation частично | В этом scope: summary, request comparison, навигация/типы/состояния. Полная provenance всех смысловых blocks — отдельно |
| D4 Scenario Lab | Встроенные сценарии, повторы, seed, report | Редактор/импорт пользовательских сценариев, persistent history, матрица endpoints — явно вне этого UI redesign |
| D5 Qualification | Host-neutral synthetic checks | Windows x64 / Office x64 / WebView2, real models, restart/confirmation и фактическая latency |

Новый UI не изменяет статус этих gates. Windows evidence возможно только в виде
фото экрана; локальные исправления от него не блокируются.

## Реализовано и проверено — 2026-11-01

Последовательность выше выполнена. Новый вход и reader используют существующие
`app-trajectory.js`, `app-run-journal.js`, `app-model-context.js` и
`app-model-diagnostics.js`. Владельцы новых частей:

- `app-diagnostics-navigation.js` — маршрут и закреплённые owner/chat/run,
  возврат к запросу/запуску/чату; данные не хранит.
- `ModelContextRequestProjection` — summary из trace/commit и ограниченное
  структурное сравнение сохранённых CAS-запросов. `ModelContextEvidenceProjection`
  предоставляет общий проход по принятым сообщениям. Parser trace не становится
  доказательством принятия runtime или эффекта инструмента.
- `app-model-context-details.js` — отображение typed summary/comparison;
  `app-model-context.js` — получение, отмена, выбор и lifetime viewers.
- `LlmClient` — снимок реально действовавших параметров перед dispatch внутри
  существующей трассы. Нет credentials; новый формат ответа и роль истории
  независимы. Для старой записи без снимка показано отсутствие данных.
- `app-context-meter.js` — только кольцо и переход в общий usage renderer
  `app-chat-inspector.js`. Оценка загружается при раскрытии и сохраняет раскрытия.

Удалены отдельный Prompt Context popup, его DOM/JS/CSS и обработчики,
режимы dock/wide/focus для запроса, страницы Service в Settings, самостоятельные
connection/compatibility probes, bridge операции/DTO/сервисы этих probes и их
мёртвые зависимости. Core A/B/C runner остаётся единственным владельцем проверок.
Raw preview download service остаётся нужен предпросмотру следующего запроса.
Новые `.cs` зарегистрированы в старом `.csproj`. Временных adapters нет.

### Ограничения загрузки и состояния

Итог использует metadata, Input/Raw делят одно прочитанное тело. Тело разбирается
один раз на выбранный запрос. Показано 50 сообщений на страницу; JSON viewer имеет
свои пределы DOM/глубины. Сохраняются активное и два последних представления DOM;
остальные viewers освобождаются, раскрытия reader восстанавливаются из небольшого
presentation state. Смена запроса/owner освобождает cache. Изменившаяся metadata
инвалидирует summary/response/resources/evidence; неизменяемые байты не перечитываются.
Скрытие останавливает polling, отменяет pending request/trajectory/lease;
возврат повторяет только прерванное чтение. Поздний ответ не меняет другой объект.

Сравнение: только более ранний запрос того же запуска, до 8 MiB на тело и 8000
сообщений; одинаковые начало/конец, позиционное сопоставление середины, до 200
изменённых сообщений и 40 полей на запись с явной пометкой ограничения. Это
структурное сравнение JSON, не минимальный текстовый diff. SHA-256 ведёт к точным
байтам; JSON-строки не декодируются в объекты. Отсутствующее/повреждённое тело,
дубли JSON properties и дополнительные данные после JSON дают unavailable.

Readable и JSON ведут к исходному сохранённому телу. Обрезка захвата, текстовый
preview большого тела, скрытие секретов в лаборатории и отсутствие снимка явно
подписаны. Полный сохранённый payload ограничен существующим download limit
50 MiB; отмена не означает, что сервер модели отменил уже отправленный запрос.

### Проверки

Все проверки синтетические, без реальной модели и без Office/VSTO:

- Harness `model context:` — 14/14: exact scope, parser/commit, comparison,
  missing/corrupt CAS, cancellation, композиция/источники/доказательства/preview.
- `model diagnostics UI:` — 4/4; `storage: model request trace precedes dispatch`
  — 1/1: typed runner, изоляция настроек, trace до отправки и frozen settings.
- `diagnostics-navigation` — отказ `tool_calls[0].arguments` → повтор → сравнение
  → сообщение → событие → возврат; unknown evidence, строки JSON, отсутствие
  eager payload/model probes, отмена скрытого журнала, late reply, empty/error,
  320/420/1440 px, обе темы и клавиатура.
- `model-context-layout` — прежние проверки композиции, пропусков, границ чтения,
  resource/message links, PDF coordinates перенесены на новый маршрут;
  `model-context` — поведение reader и недоступные/чужие ответы.
- `chat-inspector`, `workspace-inspector`, `chat-composer-layout` — общий usage,
  Office/workspace/plugin owner, возврат фокуса, раскрытия, узкая панель.
- `model-diagnostics-layout` — selection всей строкой/клавиатурой, expected negative
  result, cancel/error, смена сохранённого endpoint без hidden fetch, lazy viewers.
- `run-journal`, `context-usage`, `context-json-viewer`, `performance-diagnostics`
  и `chat-history-layout` — существующие предметные проверки. Старое source-ожидание трёх аргументов
  `appendAgentRunViewState` обновлено к существующему четвёртому аргументу.

Просмотрены реальные product screenshots на synthetic bridge:
[отказ](audits/diagnostics-ui-20261030/rejected-wide-light.png),
[частичная запись · 320 px · dark](audits/diagnostics-ui-20261030/partial-320-dark.png),
[источники · narrow](audits/diagnostics-ui-20261030/sources-narrow.png),
[лаборатория](audits/diagnostics-ui-20261030/lab-narrow.png),
[прогноз контекста](audits/diagnostics-ui-20261030/usage.png),
[состояние приложения](audits/diagnostics-ui-20261030/application-health-narrow.png).
Скриншоты являются примерами, проверки выше проверяют остальные состояния.

### Сопоставимое измерение

`tests/web/diagnostics-performance.test.js`, Chrome 156.0.8078.79 на macOS,
1440 × 900, повтор 2026-11-01 с проверкой загрузки stylesheet; один fixture: 2000 сообщений, 4 473 924 UTF-8 байта. Пять открытий,
по три перехода Input → Raw → Input. До: checkout assets из `098b91cf`;
после: reader с metadata summary и bounded DOM cache. Bridge/download отвечают
синтетически без дискового I/O; измерение включает browser/Playwright ожидания
и отрисовку. Это проверка относительной стоимости UI, не измерение Office,
сервера модели или backend event scan.

| Показатель | До | После |
|---|---:|---:|
| Медиана открытия начального экрана | 24 ms | 9 ms |
| Медиана от открытия до Input | 76 ms | 56 ms |
| Медиана трёх Input/Raw roundtrips | 6503 ms | 1803 ms |
| Metadata / body reads при открытии | 1 / 1 | 1 / 0 |
| Body reads после всех переходов | 1 | 1 |
| Строк / DOM nodes в Input | 50 / 472 | 50 / 472 |
| JS heap после пяти прогонов, GC, открытый reader | 6 765 988 B | 6 857 548 B |
| JS heap после закрытия и GC | 6 766 772 B | 6 858 284 B |

[Исходные замеры до](audits/diagnostics-ui-20261030/before.json) и
[после](audits/diagnostics-ui-20261030/after.json) содержат все samples, включая
первый холодный Input. Начальные экраны теперь различаются содержанием, поэтому
для сравнения одинакового чтения также приведено время до Input. Повторные
переходы стали дешевле за счёт отсутствия повторного parsing/rendering. Память
не уменьшилась: около +92 KB; это snapshot JS heap, без RSS/ArrayBuffer и без
утверждения об отсутствии долгосрочной утечки.

Повтор: запустить тест через Node с Playwright (`NODE_PATH`) и установленным
Chrome (`BROWSER_EXECUTABLE`). `DIAGNOSTICS_PERF_OUTPUT` сохраняет JSON;
`DIAGNOSTICS_SOURCE_ROOT` выбирает отдельную распакованную baseline-копию
`web`, `prototypes` и `src/RNAssistant.Office/Contracts/BridgeOperationCatalog.cs`.
Тест не создаёт checkout и не запускает сборку автоматически.

## Открытые границы после внедрения

- D3: полная provenance каждого смыслового блока и attribution отдельных
  инструкций/навыков/частей смешанных сообщений не завершены. Показываются только
  записанные compiler facts; отсутствующие сведения не достраиваются UI.
- D4: пользовательский scenario editor/import, persistent comparison history
  и endpoint matrix остаются вне этого scope. Встроенная лаборатория реализована.
- Metadata запрос выдаёт ограниченную страницу, но существующий service читает
  полный validated event stream. Стоимость backend на длинной истории здесь
  не оптимизирована и браузерным замером не квалифицирована. Отмена bridge/UI
  защищает доставку и освобождает чтения тел; синхронный scan/сборка preview не
  прерываются внутри своего вызова. Это остающийся предел отмены backend.
- Workspace preview следующего запроса и полная сводка всех источников в верхнем
  кольце отсутствуют. Структурное сравнение — только внутри одного запуска.
- Real endpoints, Windows x64 / Office x64 / WebView2, controller delivery,
  restart/confirmation и реальное наблюдение отказа `tool_calls` остаются открыты.
  Фото Windows может дополнить evidence; локальный UI не закрывает эти gates.
