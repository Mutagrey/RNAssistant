# Карта экранов, навигации и состояний

При закрытии агентом вкладка Browser исчезает из текущей и сохранённой
раскладки. При потере исходного контекста открытая панель показывает причину.

В меню привязанной страницы Browser доступна команда «Взять управление».
После передачи там доступна команда «Вернуть управление агенту».

## Название и ID инструмента — In Review, 2026-12-10

Библиотека предлагает ID по приложению, например `excel.new`. Повторная
копия получает окончание `.copy2`. Редактор сохраняет собственное название
JS-инструмента. В копии VBA редактор обновляет ID в манифесте первого модуля.
При ручном переименовании пользователь меняет ID в поле и в манифесте.

## Название и ID навыка — In Review, 2026-12-10

В Библиотеке новый навык получает свободный ID вида `skills.common.new`.
Копии получают отдельные ID с окончаниями `.copy`, `.copy2` и далее.
При смене ID редактор обновляет совпадавшее с ним название. Собственное
название сохраняется при правке и копировании оригинала.

## Подсказка следующего сообщения — In Review, 2026-11-25

В Office, Workspace и чате плагина подсказка появляется в пустом поле после
завершения, ошибки или остановки запуска. `Tab` или кнопка **Tab** вставляет
полный текст в черновик. Команда отмены в поле убирает вставленный текст целиком,
команда повтора восстанавливает его. `Esc` или начало ввода скрывает предпросмотр.
Переключатель «Подсказки следующего сообщения» в «Интерфейсе» включён по умолчанию.

## Навыки и удаление в деревьях — In Review, 2026-11-20

Библиотека группирует навыки по приложению из поля Host. Общие навыки находятся
в «Общие», Workspace — в «Проекты». Инструменты сгруппированы по первому
сегменту идентификатора. Служебные подписи «По запросу» и «Core» убраны со строк.

У пользовательских навыков и глобальных пользовательских инструментов доступна
корзина. Первое нажатие показывает галочку, второе удаляет показанную ревизию.
Черновик без публикации удаляется локально. Escape отменяет подтверждение.
То же поведение используют корзины Рабочей области, Материалов, HTML и VBA.

## Чаты и Browser рядом — In Review, 2026-11-20

| Действие | Результат |
|---|---|
| Новый чат из открытого чата | Отдельная вкладка рядом. Следующие чаты используют подходящую соседнюю группу |
| Открыть Browser из чата | Существующая страница открывается на своём месте или переносится в соседнюю группу, если была вкладкой исходного чата. Другие страницы используют группу Browser |
| Агент открывает страницу | Чат и страница видны одновременно. Курсор и выделение остаются в текущем поле |
| «Обсудить в чате рядом» | Связанный чат открывается на своём месте. Новый чат или чат из группы Browser использует последнюю группу чатов, при необходимости создаётся соседняя. Дерево показывает точный чат |
| Слишком мало места справа | Использовать область снизу при достаточной высоте. В низком окне показать целевую вкладку в текущей группе |

Повторный ручной переход к той же странице проекта показывает существующую
вкладку с её связью. Повторный Play блока перезапускает его в той же вкладке.
При расширении сохраняются вкладки, открытые в узком окне, и учитываются закрытия.

## Переход к содержимому запроса — 2026-11-20

Журнал выбранного запуска показывает счётчики этого запуска. Действие «Показать весь чат» расширяет область. Из попытки модели открывается Inspector соответствующего запроса. Управление захватом находится в настройках защиты истории. Просмотр каталога материалов сохраняет текущую страницу при поступлении обычного сообщения или события хода запуска.

Счётчик контекста открывает «Токены и прогноз» для исходного чата.
«Следовать выбранному чату» снимает закрепление.

## Схемы чата — 2026-12-10

В ленте обычная схема открывается после завершения сообщения. При отказе
загрузки картинки или наличии изображения в SVG доступен исходный код схемы.

## Журнал запуска — In Review, 2026-12-10

Выбор запуска или действия показывает первую проблему в загруженной выборке.
Для отдельного события видны его собственные код, Run, Step и причина, когда
они записаны. Версия обозначает открытую панель.

## Открытие документа из чата — In Review, 2026-12-09

Для HTTP(S) и локального документа другого приложения кнопка «Открыть документ»
показывает полный адрес в стандартном диалоге подтверждения. Отмена завершает
действие. После передачи в Windows чат сообщает о передаче запроса.
Поддерживаются книги XLS/XLSX/XLSM/XLSB, документы DOC/DOCX/DOCM и презентации
PPT/PPTX/PPTM. Остальные файлы и UNC-пути открывают вручную.

## Retired Office chat rebind — In Review, 2026-11-19

Если открытый Office-чат исчез из текущего storage, следующий успешный catalog
refresh переводит общий context на canonical `activeChatId` каталога и закрывает
устаревшую вкладку. Library/Материалы получают рабочий адрес вместо повторного
«Чат недоступен» и сохраняют активным общий catalog sync, пока видимы. Импортированный
чат автоматически не выбирается. Ошибка чтения canonical чата оставляет существующий
unavailable/retry экран.

## Дерево проектов и чатов — In Review, 2026-11-19

Название проекта выбирает последний сохранённый чат либо первый доступный.
Кнопка «Открыть папку проекта» открывает корневую папку проекта в Проводнике,
в том числе у проекта без чатов. Иконка папки слева от названия в шапке чата
и команда в `…` дерева открывают папку документа Office либо корень проекта,
включая чаты плагинов. В меню документа и проекта доступна та же команда.
Для документа без локального пути Shell показывает причину.
При наведении или клавиатурном фокусе действия проекта появляются справа в порядке
«+ / открыть / корзина / `…`»; у чата справа видны корзина и `…`. В `…` остаются
диагностика, переименование, действие плагина и группы чата; удаление не дублируется
в меню. Первый клик по корзине заменяет её на подтверждение, второй выполняет
удаление; Escape отменяет ожидающее подтверждение. Названия строк не перекрываются
действиями, а клавиатурный фокус и narrow/coarse-размеры используют общий
NavigationTree.

## core.replace confirmation preview — In Review, 2026-11-19

В общем dock подтверждения Office и Workspace `core.replace` показывает target,
«Затронуто мест: N» и раскрытый ограниченный `before → after` diff. Если в preview
попали не все совпадения или длинные фрагменты сокращены, над diff видно
«Предпросмотр усечён…». Пока пользователь не подтвердил действие, запись не начата;
Unknown/source drift после подтверждения сохраняют существующие состояния отказа и
повторного чтения.

## Browser: одна строка header — In Review, 2026-11-18

Верхняя строка Shell и MaterialSurface никогда не переносится на вторую строку.
Browser держит back/forward/reload, сжимаемый адрес, режимы, версии и одно меню `…`
в одной строке при 420 px и 125%. На compact-ширине аннотация и «Обсудить» доступны
пунктами того же `…`; поиск также уходит туда, если для него нет места. Адрес
сохраняет минимум 64 px и показывает усечённый locator с полным title.
Пока точная страница находится в `Starting`, вместо пустого HTML-поля виден общий
статус «Открытие страницы…»; он скрывается только принятым `Ready` snapshot.

Меню версий открывается сразу и сначала показывает «Обновление версий…», затем
актуальные действия и историю. Меню «…» и подсказки адреса перекрывают только свою
область. Остальная страница видна. Escape возвращает полный просмотр.

## Отмена активного запроса — In Review, 2026-11-18

После Stop terminal-состояние чата публикуется только после освобождения exact
session lease. Поэтому «Остановлено» одновременно означает, что composer снова
готов принять новое сообщение или edit, а exact run исчезает из общего счётчика
«Запросы». Пока cancellation ещё выполняется, running/stopping состояние остаётся
видимым и ввод блокируется штатно.

Отмена видна одной строкой выполнения. Полученный фрагмент ответа доступен
в раскрытии «Ход работы» этого запуска.

## MaterialSurface and Markdown modes — In Review, 2026-11-17

Material and Browser objects use the same shell: optional left navigation, one header,
format/provider controls, expandable search and common actions, a full-bleed content
slot, and a bottom status bar. Ordinary materials show a one-line title; Browser uses
its address as identity. The same left-side file tree opens from «Страница» and
«Исходник». The tree starts collapsed. In Preview it highlights the live page, and
choosing a file shows that file in Source. The heading button opens the project folder
or the containing folder of the document linked to the material. Artifact and Browser
versions share one menu: save, history and apply are actions inside it. Download remains
a visible material action. One `…` owns copy-link/reload, home, project, export,
compare, screenshot, edit-source and catalog commands; search is not duplicated in that
menu.

Source shows a loading status while a file is read. Returning to the displayed file
cancels the pending selection. The editable HTML workspace shows the save requirement
in its status bar and keeps the dirty file selected.

For PDF and images, moving the thumbnail/gallery rail into the sidebar does not shrink
the document page or canvas: the remaining content slot fills the surface. A successful
exact material shows no refresh button; failed reads alone expose retry, while the same
recovery command remains available in the material overflow menu.

The Material sidebar is resizable through the same `splitter` behavior as other product
trees; its width persists across Material/Browser views. Collection navigation switches
to compact vertical rows in that sidebar. PDF pages have no rounded page frame. MD source
starts at the content edge; formatted MD/plan content keeps the document inset. An MD
analysis failure shows its retry next to the reason in the status bar, not as an isolated
toolbar button.

Saved material Markdown has a play icon for the formatted document, a code icon for
read-only source and a graph icon for explicit Markdown and wiki references. In the
graph, **Рядом** shows the opened document and its direct links, **Все** shows the
scanned scope, and **Иерархия** changes the layout. Selecting a node shows outgoing
and incoming mentions with their source lines. **Вписать** resets the canvas view,
and **Обновить** reads the scope again. The shared bottom status bar displays the
number of visible nodes and edges.

The adjacent outline toggle opens the local NavigationTree: heading hierarchy and
outgoing links grouped by destination and **Обратные ссылки**. Heading selection
scrolls to the rendered anchor. An outgoing mention opens its source line, and a
backlink opens the exact referring material.

The project row's **… → Граф Markdown** opens the same graph in a dialog. The
first scan starts at the project root. **Сканировать** accepts a relative folder.
The details pane shows paths and source lines. Selecting a mention moves to its
connected node. Partial scans and unresolved references carry explicit statuses.

Partial text keeps page navigation and can request the existing full read.
Only complete readable text gets formatted/source/outline modes. Failed analysis
offers retry and retains source. Narrow views initially keep the sidebar closed;
opening it uses a local overlay, and selection dismisses that overlay. Per-view
mode and expansion state belong to the existing viewer instance. In a Material
panel the frameless viewer fills the available content and height; the outline and
rendered body scroll inside that surface rather than making a short card. Crossing
into the narrow width closes an open outline; the navigation button reopens it as a
local overlay. PDF thumbnails, image/collection rails and text/Markdown search/status
use the same slots. Browser keeps its address/provider row in the same single header
line at narrow width; lower-priority actions move into the existing overflow. Tree
and viewer insets are owned by shared MaterialSurface spacing rather than nested
toolbars or per-view wrappers.

## Черновик чата — W9, In Review, 2026-11-16

Ввод в Office/Workspace/plugin по-прежнему мгновенно отображается и сохраняет свою
адресную запись. Запись на диск объединяется: пауза 250 мс, максимальное ожидание 1 с,
сохраняется последняя редакция. Отправка и штатное закрытие форсируют flush; ошибка
записи не подтверждает закрытие и оставляет текст для повторной попытки.
Обновление каталога плагинов и работа с иконками оставляют доступным ввод в
открытых чатах. Сообщение появляется в ленте после записи в историю своего чата.

## Browser после повторного reset — In Review, 2026-11-16

После повторной очистки/инициализации вкладка Browser с тем же tab ID продолжает
показывать выбранный source и обновляет список сохранённых версий. Позднее закрытие
старого экземпляра не делает текущую вкладку пассивной. Визуальная компоновка не
меняется; Chromium/WebView2 visual acceptance открыта.

## Полная резервная копия — In Review, 2026-11-16

Диагностика → Приложение → Задержки и хранилище содержит один Health panel:
«Создать копию» открывает общий Dialog с путём нового каталога; «Восстановить в
новый каталог» принимает двумя строками backup и destination. Existing/new path
validation принадлежит Core. Busy не закрывает принятую команду; success показывает
file count/bytes и external roots, unknown/error не заявляет публикацию. Restore
success сообщает, что индекс построен, а текущий процесс не переключён. Long paths
переносятся в `pre`, controls доступны в narrow/125%; нативной визуальной проверки
этого среза пока нет.

## Power Query — In Review, 2026-11-16

Путь пользователя: Office-чат → запрос агенту → раскрытая карточка соответствующего
вызова. Поиск показывает semantic target `Excel query: <name>` в общем списке.
Чтение показывает M-исходник как plain text, привязки или состояние в общей области
содержимого; изменение исходника — общий diff этого шага. Результат worksheet load
открывается агентом как обычный `Excel table: <name>` и показывается общим table block.

Состояния сохраняются в существующих result/error/Unknown presentation и JSON:
исходник сохранён; native execution ожидается/завершено/не определено; данные
проверены/не прошли критерий/проверены не полностью. `not_checked` остаётся видимым
результатом ограниченной проверки. Status показывает время наблюдения, отсутствие
live probe, отдельно состояние ожидания и завершение native operation. Успешное
сохранение M не обозначает обновлённые данные. Stop/timeout завершают ожидание
агента; UI не показывает неподтверждённую native cancellation.

Отдельный `excel.query.validate(kind=source)` показывает в существующей JSON-вкладке
syntax `passed/failed/not_checked`, первую диагностику с UTF-16 позицией и
`sourceMatchesCurrent`. Отдельный hidden parser host не является экраном навигации;
закрытие/reset панели прекращает его ожидание, а cleanup остаётся у прежнего
поколения до окончания.

Новых экранов, пунктов навигации и специальных Power Query controls нет. Просмотр
сохранённого status не опрашивает Excel автоматически. Вторая панель не меняет
captured chat/run/call карточки; возврат в скрытую панель возобновляет её обычный
observer сохранённой presentation. Реальный Office/WebView2 и wide/narrow/125%
review для этих результатов остаётся открытым.

## Восстановление после обновления — In Review, 2026-11-16

Восстановленная Browser-вкладка ждёт готовности приложения. После успешного retry
загрузки она открывается, если осталась активной. Недоступный чат показывает причину
и существующее «Повторить загрузку»; его фоновые inbox-запросы прекращаются.
Переключение вкладок не возобновляет опрос отсутствующего чата.

Диагностика → Приложение → Задержки и хранилище → **Прежние данные**:
«Проверить прежние данные» явно читает старые каталоги, показывая путь и число записей.
История: список по 25 чатов, причина недоступности, «Открыть текст», переход к началу
и следующему фрагменту, «Копировать фрагмент». Reader показывает архивный текст без
composer; вложения перечислены по именам, отдельные CAS тела результатов не экспортируются.
«Перенести в историю» переносит выбранный поддерживаемый чат в основной список с его
исходным scope. «Перенести все чаты» запускает host-owned фоновый job: он читает
архив страницами по 25 записей и переносит доступные чаты последовательно.
Скрытие диагностики или переход в другой раздел не останавливают job; «Остановить
после текущего» завершает уже принятую запись и не запускает следующую. Общий
StatusBar показывает `Перенос истории: N из M` и текущий чат. Итог разделяет
подтверждения, отказы, пропуски и Unknown; Unknown останавливает job. Строки,
доступные на открытой странице, по-прежнему показывают точные отказы/квитанции.
Повторный запуск после перезагрузки безопасен и использует durable receipts.

«Проверить перенос» только читает receipt выбранной identity/revision. Потеря ACK
не запускает новую запись; отсутствие подтверждения оставляет Unknown. Неподдерживаемые
данные, ошибка чтения, неполный журнал и предел размера показываются явно.
Успешный receipt обновляет основной каталог и существующую вкладку именно этого
чата, без выбора другого чата. Скрытый view читает историю после возвращения.
Ответ `targetDeleted` показывает «Чат перенесён ранее, затем удалён» и не создаёт
чат заново. В общей ленте перенесённые сообщения отмечены «Перенесённая история»;
старые запуски не возобновляются.

Плагины: имя, сохранённая папка, доступность, «Восстановить регистрацию»,
«Проверить перенос» и отдельное «Подключить исходники». Перенос возвращает регистрацию,
сохранённые версии и публикации; недоступная папка исходников сама по себе его не
запрещает. Сохранённая конфигурация, включая enabled, принадлежит native результату;
успех переноса не означает успешной проверки или запуска плагина. Эти состояния
показываются отдельно. Reconnect нужен для отдельного подключения сохранившихся
исходников и не считается переносом версий.

После подтверждения plugin rail и Workspace catalog читаются заново, а существующие
Browser-вкладки этого плагина адресно обновляются. Скрытая вкладка ждёт активации;
закрытая не восстанавливается, locator и привязка к чату сохраняются. Ошибка обновления
списка отображается рядом с подтверждённым переносом, не превращая его в отказ.
Windows/Office/WebView2 и wide/narrow/125% visual acceptance остаются открытыми.

## Файловые логи — In Review, 2026-11-16

Диагностика → Приложение → Журнал: **Файлы** (по умолчанию) / **Эта панель**.
Files: selector с размером/датой, «Ранее», «К последним», автообновление/пауза,
поиск по фрагменту, reader и статус byte-window. Меню: копировать фрагмент,
очистить файл, удалить файл, удалить все диагностические логи. Раскрываемое
«Хранение» содержит четыре лимита и очистку по действующим лимитам.
Одна страница 64 КиБ; прокрутка вверх/поиск останавливают слежение. Режим Panel
сохраняет прежние фильтры и «Очистить экран», не меняющее файлы.
Empty/loading/error/partial receipt/over-limit отображаются в этой же поверхности.
Native Windows и визуальное ревью остаются открытыми; контракт —
[Diagnostics](../diagnostics.md).

## Попытки модели в чате — In Review, 2026-12-11

В Office, Workspace и чате исходников плагина попытки доступны в «Ходе работы»
с количеством записей загруженной истории. Подписи и причины различают сбой запроса,
отказ протокола, отказ проверки решения и отмену. По раскрытию попытки видны
полученный фрагмент, решение, рассуждение, отказ провайдера и отметки об усечении.
Несохранённая попытка отмечена в заголовке раскрытия и доступна при возврате в чат
в пределах того же процесса.

Во время повтора работает одна строка статуса текущего ответа. При остановке
строка выполнения показывает сохранённую причину. После успешного повтора
пользователь видит принятый ответ и может открыть предыдущую попытку.

### Ход работы и итог — In Review, 2026-12-11

Соседние однотипные вызовы образуют этап, например «3 чтения». Раскрытие этапа
показывает отдельные действия. Внутри этапа раскрытие следующего действия убирает
предыдущее. Пока запуск выполняется, открыт активный этап. Ошибка, неизвестный
результат действия и запрос подтверждения видны рядом с этапом сразу.

У успешно завершённого запуска видны сводка «Ход работы», ответ и материалы.
Сводка раскрывает пояснения и действия в исходном порядке. Промежуточное решение
Office, Workspace и плагинов показывает `decision` и отдельный `message`, когда
он есть. Поле ввода и лента вписаны в одну колонку по ширине панели чата.


## Ошибки чтения чата — In Review, 2026-11-14

Office/Workspace/plugin используют одну ленту, live-блок и empty state. Поддерживаемые
ресурсы показываются общими карточками по capabilities адаптера. Чужой выбранный
чат не подставляет свои ресурсы и не меняет адрес открытия.

Верхняя полоса: точная цель, стадия/elapsed, «Ход работы»,
меню. При ширине панели ≤520 px ход работы доступен через меню; скрытые
кнопки отсутствуют в tab order. Контекст, Stop/модель/reasoning остаются у composer.
Подтверждения и вопросы находятся в общем dock над вводом во всех sources.
Полная ошибка сохранённого run видна один раз в ленте; header ведёт к его Inspector.
Office/Workspace/plugin показывают live tool activity одной общей строкой;
Workspace snapshot заменяет её durable сообщением без второго row, а поздняя
activity завершённого run игнорируется.

Initial failure показывает причину и «Повторить загрузку» вместо пустого чата.
Refresh failure оставляет историю, draft, раскрытия и позицию чтения; retry
повторяет только адресное чтение. Результат/вопрос A открывается для A при фокусе B.
Для typed `project_chat_missing` cached Workspace view прекращает свой 10-second
observer до успешного ручного retry того же чата; retry не выбирает другой chat и
не очищает draft.

## Browser screenshot — In Review, 2026-11-14

В меню «Действия страницы» добавлено «Скачать снимок страницы» (PNG видимой области).
Доступно для Ready preview, в том числе без чата; Source/Unavailable отключены.
Приватные или непроверяемые области показывают отказ через общий status.

## Browser explicit binding — In Review, 2026-11-14

«Обсудить» открывает связанный чат рядом; если связи нет — создаёт чат документа или
проекта страницы, связывает только эту вкладку и открывает его. Дерево раскрывает
ветку и выделяет чат. Постоянная надпись «Без привязки к чату» удалена.
«Действия страницы → Связать с другим чатом…» предлагает чаты того же источника и
создание нового. Выбор/создание чата через дерево не перепривязывает Browser.
Back/restore сохраняют unbound состояние; черновики остаются в исходных чатах.
Для retained HTML документа без оставшегося контекста документа в рабочей области
создание явно требует сначала открыть документ; другой выбранный документ не берётся.

## Browser navigation correction — In Review, 2026-11-13

Browser Back/Forward within the live native page preserves SPA fields/scroll.
Address query/hash is preserved; source/export follow the current local member.

## 07 current screen ownership — In Review, 2026-11-13

| Screen | Owner / data | Commands and entry | Saved descriptor |
|---|---|---|---|
| Browser / Home | LocalBrowser runtime + domain source/version owners | Local links, «+», project/resource actions; common Page/Source/diff/find/annotations | Browser tab + local locator + owner; no runtime IDs |
| Conversation | ConversationPanel + exact document/Workspace session | Tree, chat links, Browser «Обсудить»; common composer | Exact conversation route |
| Inspector | Diagnostics.context + selected ConversationPanel snapshot/draft | Header toggle / usage; defaults to «Ход работы» with live attempt timings for the selected run or pinned step | Singleton placement only; historical pin is transient |
| Run Journal | Existing trajectory/query owner | Inspector status/step, chat actions, Diagnostics; bounded reader | Diagnostics singleton; exact scope retained in current view |
| Captured request | ModelContext + existing trace/CAS readers | Exact run/step/request links; comparison/export | Request singleton; no live scope in preference |
| Advanced diagnostics | Existing storage/log/performance/Model Lab owners | Diagnostics chooser/search and section navigation | Diagnostics singleton |
| Source/editor/materials/settings | Existing domain views and commands | Common chooser, source action and rail | Existing valid descriptors retained |

Inspector header identifies chat/document or project and pinned run/step. «Следовать
выбранному чату» explicitly leaves the historical pin. Historical details open the
captured request; «Предпросмотр следующего запроса» is live and uses that exact draft.
Closed sources show unavailable, with retained evidence still reachable by exact scope.
Browser focus leaves the selected conversation intact. No second activity journal.
Known obsolete Browser/provider descriptors continue through the existing selective
layout normalizer; valid tabs/order/groups and corrupt preferences remain preserved.
No new layout schema/reset or preference migration is introduced by 07.

## Find on the current page — In Review, 2026-11-13

«Действия страницы → Найти на странице» or Ctrl+F opens the common search row. Enter
advances, Shift+Enter goes back, Escape closes and returns focus to the native page.
Counts explicitly refer to available text; truncated captures say so. Search does not
read private values. Navigation/source mode/hiding closes the row and clears highlight.

## Native element annotations — In Review, 2026-11-13

Local HTML Browser pages use the same selection button for documents, separate HTML
resources, Workspace projects and plugin working or saved pages. Clicking it in Source
opens Preview. For an unbound page, choose a chat in the source project to begin selecting.
Select an element → enter a comment → «Готово» adds an attachment to the source chat's
existing draft. «На странице» reveals an annotation only in an open exact-source
Browser with the exact saved entry; equal bytes in another version do not qualify.
Otherwise it explains which source is required. Changing the current chat
never changes the recipient. A page opened without a chat requires explicit chat
binding. Draft and sent annotations keep numbered markers over the exact page even
after selection mode closes; clicking a marker opens its editor/details. Removing a
draft from the chat removes its overlay. Page/source changes preserve the comment
and require a fresh selection. The comment overlay temporarily hides the native HWND.

## Browser export choices — In Review, 2026-11-13

HTML Browser menu: «Скачать автономный HTML» creates the selected interactive page
with captured bindings for file://; «Скачать исходники проекта (ZIP)» transfers the
editable project. The editor uses the same HTML export after its dirty guard. Live
Office/tool calls need the app. Offline page data is a fixed snapshot.

## Interactive local page — In Review, 2026-11-13

A ready local Browser opens in «Страница». «Исходник» remains in the toolbar and
«Сравнение» is available from the page-actions menu when the provider supports it;
unsupported native hosts show source plus the actual unavailability reason. The
page menu hands control to the user and requests a pause of the bound run. The same
menu returns control to the agent. Page closure is independent of the conversation
run. Internal new-window links open a scoped Dock tab. Native overlays yield to
Shell menus and dialogs.

## Agent open — In Review, 2026-11-13

A run can open an explicitly discovered local source in the common Browser. The tool
waits for visible attachment; duplicate requests reuse that tab. Under B02 the same
source-only view and execution-unavailable message remain. Manual close resolves an
unknown open before a new attempt; neither saving nor activation is implied.

## Saved Workspace transfer — In Review, 2026-11-13

Saved Workspace HTML exposes «Скачать проект в файлы» and «Создать проект из снимка»
in the common page menu. Both work when the original folder is offline. Copy creates
an independent project; pending/unknown results block automatic repetition. Completion
can select saved document, plugin and Workspace entries; Removed is never substituted.

## Browser provider routes — In Review, 2026-11-13

Material HTML/raw HTML, editor Preview and plugin rail open Browser. Reopening the
same rail source reuses its exact tab; sibling tabs remain independent. Raw HTML
shows Create project; project Save stays visible with its reason. Page actions offer
exact export/copy, source editor and source chat as capabilities permit. Comparison
selects saved checkpoints, including Workspace versions. Binary/oversized members
show a refusal. Removed entries stay Removed; no latest substitution.

## StartSurface / Shell — In Review, 2026-11-13

«+» opens the existing choose-N tab: Browser, Materials, Library, available VBA and
«Открыть чат». The latter focuses the existing navigation search; it creates no chat.
Technical views and Settings are searchable contextual entries. Successful selection
closes the chooser; refused opens retain it. Singleton selection moves the same view.
Browser Home uses the same surface for local catalog results and scoped recents.
Clear history affects UI metadata only. The top Panels and group-maximize buttons
are removed: split/maximize are in group «⋯»; rare presets remain in Layout. Native
window Menu calls the same owner commands directly. Window maximize is distinct.

## Plugin Browser — In Review, 2026-11-13

Rail plugin → Browser source. Save создаёт checkpoint, clock выбирает working/saved
entry, отдельная корзина удаляет запись после подтверждения. Apply активирует явно
выбранную или сохранённую в этой вкладке запись; Save её не активирует. Unknown даёт
команду проверки исходной операции в том же меню. Saved/Removed не подменяются latest.
Старые plugin tabs удаляются из restore по одному; остальные user tabs сохраняются.


## Local Browser source-only — In Review, 2026-11-13

В выборе «+» доступен Browser → Главная `/`. Вкладка сохраняет свой browserTabId
при local navigation. Back/Forward/Home/Reload работают через host session;
адрес принимает только local locator, completion не исполняет ввод автоматически.
Источник — выбор файла и bounded read; режим «Страница» показывает причину B02.
Source-only не считается ready live page. Полные StartSurface и version actions
следуют в F3/F4; это ещё не окончательное сокращение экранов по 07.


## Local-only Settings — In Review, 2026-11-13

Подключение содержит API/model catalogue/key/HTTP headers для LLM и пустой раздел
«Разработчик». HTML origins, site grants, password/key-path/policy publication UI
удалены. Внешние page links не открывают системный браузер. Ранний срез не меняет
placement и остальные views; старое описание signed access ниже superseded.


## Рабочая область: общее дерево и добавление — In Review, 2026-11-11

Один заголовок «Рабочая область», поиск и **«+» рядом с поиском**. По уточнению
пользователя «+» содержит всё меню добавления: «Новый чат» в текущем контексте,
«Добавить проект…» и группу нового документа Office — Excel/Word/PowerPoint/Outlook.
Недоступные Office actions объясняют ограничение; pending/error видны в sidebar.
Dockview «+» по-прежнему открывает вкладку выбора экрана и не заменён этим меню.

В дереве две сворачиваемые секции: Office → документы → чаты/группы и
Проекты → проекты → чаты/группы. Одинаковое нажатие заголовка документа/проекта
раскрывает ветку; «…» содержит новый чат, группу, открытие и удаление истории.
Секции не перекрываются: Office-каталог возвращает только чаты документов Office,
а проектные и plugin-чаты (`Host = Workspace`) видны только в «Проектах»; поиск
по дереву следует тому же разделению и не создаёт второй узел.
Меню чатов имеет одинаковые названия/порядок; plugin может дополнительно открыть
свой исходный интерфейс. Один чат сохраняет свою вкладку и exact target.

«Добавить проект» открывает одну форму пути. По умолчанию подключается существующая
папка; флаг «Создать новую папку» использует existing create command. Escape/Отмена
закрывают форму, во время запроса «Скрыть» оставляет команду выполняться; поздний
ответ не забирает выбор. Кнопки постоянного refresh и нижних launcher больше нет;
повторная загрузка предлагается только при ошибке каталога.

## Browser: ручное управление и доступ — In Review, 2026-11-11

Пока агент управляет страницей, дочерняя панель блокирует физический ввод.
«Взять управление» и «Вернуть управление агенту» меняют владельца ввода.
В режиме пользователя фокус можно перевести в Shell или чат. Ручное управление
сохраняется до явного возврата. Перед следующим действием агент читает страницу заново.

Настройки → Подключение: небольшой индикатор «Конфигурация» без списка и пути;
свернутый раздел «Разработчик» показывает только password и «Войти».
После unlock доступны маски сайтов, checkbox любых HTTP(S)-сайтов при ручной
навигации, редактируемый путь private .bin с default из сборки, путь конфигурации/версия политики и кнопки
«Подписать и сохранить», «Открыть каталог», «Закрыть режим разработчика».
Сохранение атомарно обновляет deployment-config.bin рядом с secret.bin;
выход/закрытие секции/уход из Settings/10 минут очищают editor. Приватный ключ нужен
при сохранении, не при входе. Агент всегда ограничен подписанным списком.
«HTTP-доступ HTML-превью» остаётся отдельным списком.
[Ревью](../browser/05_TEST_MATRIX.md#signed-access).


## External Browser P5a — In Review, 2026-11-11

Host с `RNA_BROWSER_PILOT=1` добавляет во вкладку выбора «+» пункт
«Внешний браузер · эксперимент». Одна вкладка: editable HTTP(S) address,
назад/вперёд/reload, локальная контрольная страница и экранная диагностика.
Hide/move/split/restore сохраняют page; close/reopen создают новую. Popup/download
и permissions отклоняются явно. Без native capability пункта нет; восстановленная
вкладка показывает недоступность. [Ревью](../browser/05_TEST_MATRIX.md#p5a).
P6a: страница принадлежит разговору, из которого открыта. Hide/move/navigation не
переназначают владельца; close/reopen создаёт новую привязку. Прочитать страницу можно
из исходного document chat или bound Workspace; [ограничения](../browser/03_CONTRACTS.md#p6a-semantic-read).

### Видимые действия Browser — In Review, 2026-11-11

P6c остаётся в текущей Browser view: указатель движется к actual target, подсвечивает
его и показывает «Заполняю»/«Нажимаю». Click имеет короткий pulse; затем «Проверяю»
и только по принятому runtime результату — «Проверено», «Действие не выполнено» либо
«Результат неизвестен». Policy confirmation использует прежний UI.

После 2,5 s без действий курсор/подсветка/метка плавно исчезают. Ручной ввод/движение
мыши внутри страницы, scroll/resize, hide/close/navigation убирают декорацию сразу;
возврат к view и late result не проигрывают её заново. Системная мышь и focus остаются
у пользователя; read сам не показывает курсор. [Scope и ревью](../browser/05_TEST_MATRIX.md#p6c).

## Native window — In Review, 2026-11-11

Первый native pilot — launcher Excel → NativeHostCli. Окно принадлежит активной
книге Excel и не создаёт отдельный taskbar preview. В native header навигация
стоит перед названием, справа идут Inspector и `…`, затем через разделитель
pin окна, компактный/полный режим, maximize/restore и закрытие. Панели и оконные
действия остаются прямыми в Compact и при узкой ширине; вход в navigation из
Compact сначала возвращает Full. Отдельной кнопки раскладки в native header нет;
остальные hosts сохраняют кнопку-иконку раскладки.
Системной строки заголовка нет с первого появления формы, включая загрузку/сбой
WebView2. До монтирования панели окно показывает версию, состояние запуска или
ошибку подготовки. Свободная область header переносит окно и при старом Runtime.
Версия Runtime не определяет видимость кнопок. При недоступной Shell остаётся закрытие Alt+F4.
Существующий «Развернуть группу» остаётся командой Dockview. Меню окна содержит
«Расположение панелей…» и редкие настройки. Pin, компактный/полный режим и maximize/restore
остаются прямыми иконками верхней строки.
«Настройки окна…» открывает автоматическое сворачивание и возврат окна на экран;
при pin автоматическое сворачивание недоступно и отображается выключенным, его
сохранённая настройка не сбрасывается. «Открыть…» появляется только в Compact,
где скрыт групповой «+». Кнопка компактного режима меняет иконку и возвращает
полное окно при следующем нажатии. В капсулу окно переходит автоматически при
уходе фокуса, если это разрешено оконной настройкой.

| Действие | Результат |
|---|---|
| Full → «Компактная панель» | Тот же выбранный Chat View; прежние draft/edit/scroll/composer, скрытые views сохраняются |
| Compact → та же кнопка | FullNormal с прежними bounds и Full placement |
| Native maximize/restore | FullMaximized в work area; Restore возвращает FullNormal либо Compact до максимизации |
| Открыть Companion | Последнее интерактивное представление, включая FullMaximized; точка Restore не теряется |
| Pin | Запрет auto-collapse; обычный z-order, без TopMost; форма принадлежит Excel HWND |
| Уход фокуса без pin | После debounce Companion; капсула видна только у связанного активного Office HWND |
| × / Alt+F4 / системный Close | Один общий guard закрытия: сохранить черновики, остановить запросы и освободить session/WebView/forms |
| Системное Minimize | Настоящая минимизация; Companion не появляется; Restore возвращает прежнее представление |
| Повторный launcher из другой книги | Старый `Application.Hwnd` разрешается в окно активной книги; закрыть прежний exact session после guard/flush и создать новый; старый run не переназначать |
| «Вернуть окно на экран» | Сброс только native placement; чаты/Dock layout/models не меняются |

Companion: click открывает, native drag перемещает без click-open и сохраняет точку;
основная форма при парковке минимизирована без изменения policy на SystemMinimized.
Возврат выполняют Companion или launcher Excel; explicit SystemMinimize запрещает
капсулу. Контекстное меню даёт Full/Compact/Close/reset. Статус — краткая сводка
существующих live run snapshots; завершение не открывает окно. При исчезновении
anchor капсула скрывается; target выполняющегося run не меняется. Новый профиль или
host kind получает явный отказ без уничтожения прежнего сеанса. `Host_ClosePanel`
сохраняет прежний смысл настоящего shutdown, включая штатную отмену/cleanup.

Без selected Chat View Compact показывает переход в Full, не создаёт чат.
Сырые presentation/visibility/chrome/anchor не выводятся в обычном меню и tooltip.
Ошибки оконных команд и новый diagnostic из native snapshot выводятся штатным
сообщением Shell; неизменный diagnostic не повторяется при каждом revision.
Из Compact пункты навигации/Inspector явно открывают нужную панель после Full,
даже если она была открыта в сохранённой раскладке. Windows evidence открыто.

## Очередь выполнения — In Review, 2026-11-05

Настройки → Агент: «Одновременно выполняемых шагов (0 — без ограничения)», default 4,
целое 0–64. Tooltip объясняет границу шага и освобождение slots на ожиданиях.
Максимум участников — соседнее независимое поле; общего бюджета выполнения нет.
В ленте обычная строка активности «Ожидаю свободный слот выполнения…» до admission,
далее прежний progress. Stop сохраняется; новые карточки/кнопки/сообщения не добавлены.

## Максимум агентов — In Review, 2026-11-05

Настройки → Агент: «Максимум агентов в совместной работе (0 — отключить)», default 8,
целое 0–64. Tooltip поясняет исходный чат, созданных и приглашённых участников;
1 — только исходный, 0 — отключение. Сохранение/reset идут прежним маршрутом.
В ленте удалена строка «Продолжить общение» для message quota. «+», файлы, сжатие,
восстановление совместной работы и Run controls сохраняют существующее поведение.

## Настройки внутри вкладки — In Review, 2026-11-05

Переход wide → narrow / 125% сохраняет Settings в границах своей Dock-группы.
Выбранный раздел, форма и несохранённые изменения остаются при скрытии/возврате.
Переключение разделов через дерево или компактный select сохраняет прежние routes.

## Пауза и остановка Run — In Review, 2026-11-04

В прежней компактной строке Inbox: «Выполнение приостановлено» и «Продолжить».
Для сохранённого Run после завершения runtime добавляется «Остановить»; для живого
остаётся обычный Stop composer. Сохранённый agents.wait использует прежнее
«Продолжить ожидание» и ту же отмену. Смена Run/ревизии показывает отказ с обновлением,
не управляет новой работой. До receipt обе кнопки disabled; ошибка не стирает черновик.
Открытие/закрытие вкладки ничего не запускает и не останавливает. «+», вложения,
сжатие и выбор нескольких участников сохраняют прежний вход.
[Широкий вид](review/agent-run-controls-wide.png),
[узкий / 125%](review/agent-run-controls-narrow.png).

## Чат внутри вкладки — исправление, In Review, 2026-11-04

Лента и composer остаются в границах собственной Dockview-группы при split,
переходе wide ↔ narrow и 125% CSS zoom. Неактивный чат сохраняет view/черновик/scroll;
возвращение показывает актуальную историю. Открытые вкладки и сохранённая раскладка
не сбрасываются. Проверено на общей presentation Office/Workspace/plugin в Chrome;
Windows/WebView2 остаётся отдельной проверкой.

## Продолжить нескольких участников — In Review, 2026-11-04

В любом чате области: **+ → Продолжить совместную работу…**. Компактное общее меню
показывает сохранённые ожидания в документе/проекте: название и небольшой agent_id,
выбор участников и «Продолжить выбранных (N)». По умолчанию никто не выбран.
«Выбрать показанные», «Следующие чаты» и «Обновить список» используют bounded pages;
выбранные строки остаются видны при смене страницы, максимум 32. Соседняя команда
открывает нужный чат; его вкладка не требуется для продолжения.
После команды каждая строка показывает принятие, изменение состояния или отказ;
неподтверждённый ответ требует обновления списка, без автоматического повтора.
Лента не получает новых сообщений/карточек. Обычное «Продолжить ожидание» остаётся
локальным. Это выбор участников, не уже реализованные именованные группы.
Повторное нажатие «+» из выбора участников открывает обычные действия чата:
файл, Office selection, материал, планирование и доступное по контексту сжатие.

## Universal Browser: toolbar и обсуждение — In Review, 2026-11-05

Страницы остаются вкладками общего Dockview. Строка Browser:
`← → (↻ | ■) [аннотация] [сведения · адрес] [▶ </> · чат · экспорт/публикация · версии · ⋯]`.
При загрузке reload заменяется на stop; после завершения возвращается reload.
В фокусе адрес занимает всю строку, а нижняя панель действий скрывается, чтобы не
перекрывать список ресурсов; после ухода фокуса поле сворачивается. Узкая панель
открывает правые controls через ⋯. Три точки всегда последние справа. «Сравнение»
находится в ⋯, отдельной третьей кнопки режима нет. Подпись «Сохранённый проект…» убрана. Название, версия,
зависимости и хранение открываются по иконке у адреса: «В приложении · CAS» либо
«В папке». Это способ хранения, не публичный доступ и не обещание шифрования.
Локальный синтетический просмотр: [toolbar](review/browser-controls-toolbar-20261116.png),
[фокус адреса](review/browser-controls-address-20261116.png),
[420 px / 125%](review/browser-controls-narrow-20261116.png).

Saved HTML сохраняет read-only адрес, ▶ / `</>`, file picker и 32K source pages.
Аннотация слева общая для всех локальных HTML и снимков с привязанным чатом.
Актуальный native-путь описан в начале документа. Reload живого
HTML читает свежие исходники; изменения других агентов обновляют чистую view, скрытую —
при activate. Dirty buffer сохраняется. Reload сохранённого снимка остаётся exact.
Clock сохранённого HTML доступен и без captured head/при одной версии. Каждое открытие
меню показывает свежую историю документа, включая публикации других чатов. Новую версию
открывает только явный выбор пользователя; текущий снимок и ввод остаются на месте.

Upload плагина вызывает прежнюю guarded публикацию. «Сохранение проекта» у saved HTML
предлагает скачать архив либо создать копию исходников в приложении (P2a, In Review).
Успех открывает workspace; меню затем предлагает открыть тот же проект. Поздний ответ
после ухода из view не меняет навигацию. Отказ допускает новую явную попытку; неизвестный
результат блокирует повтор и предлагает проверить каталог/папку. Исходный снимок сохранён.
Перенос SDK/data/vendor-зависимостей и публикация standalone plugin ещё не реализованы.
«Открыть активную версию» и «Отключить» плагина остаются в ⋯.

«Обсудить» в live/saved HTML или plugin/release открывает связанный существующий
Chat View рядом. Повторное нажатие активирует тот же экземпляр; на narrow чат
активируется в общей группе вкладок. Вложенной панели чата нет. Адресат аннотаций
не меняется при навигации; plugin закрепляет исходный чат после явного открытия.
HTML использует свой exact chatId. Закрытие Browser не отправляет сообщения и
не отменяет Run; аннотации остаются черновиками до отправки пользователем.

«Сравнение» скрыто в ⋯ без capability; back/forward видны, но выключены без navigation provider.
P2b (2026-11-11): modes/actions подтверждает typed runtime target. До успешного чтения
saved target проектные действия скрыты; ошибка привязки показывает явный отказ.
Source-only не создаёт iframe. Read-only live оставляет preview, но отключает редактор
и аннотации; чужой ответ не заменяет прежнее содержимое. Отдельный HTML использует общий интерактивный Browser и аннотации.
Версии показывает только provider с историей. Произвольные URL ещё в плане.
Решение 2026-11-11: Browser-вкладка сохраняет страницу/ввод при скрытии и переносе;
× вкладки освобождает страницу, повторное открытие загружает её заново. Списка sessions
и отдельного «Завершить сессию» нет; закрытие native window завершает его сеанс.
Dirty source editor сохраняет свой guard. Import добавляет source workspace,
закрытие Browser не отменяет import/Run и не удаляет сохранённые данные.
P3a (2026-11-11): первое открытие plugin source с failed check показывает ошибку без
подмены опубликованной страницей. Reload проверяет исходники снова; «Открыть активную
версию» остаётся явной командой. Уже открытый preview при failed refresh сохраняется.
P3b: действия сохранённой plugin-вкладки проверяют текущую публикацию при каждом
открытии меню. До ответа/при ошибке restore недоступен; публикация, изменившаяся после
проверки, даёт conflict без retry. Перезагрузка pinned страницы не требуется.
[Широкий вид](review/browser-address-wide.png),
[420 px / 125%](review/browser-address-narrow.png); [процедура ревью](../browser/05_TEST_MATRIX.md#toolbar-review).

## Продолжение ожидания — In Review, 2026-11-04

Живой agents.wait отображается существующей waiting activity. После закрытия runtime
или восстановления чата прежний Inbox banner показывает «Продолжить ожидание», даже
если очередь сообщений пуста. Нажатие явно продолжает тот же Run; открытие вкладки
само его не запускает. Для живого ожидания отдельный pause banner не добавляется.
Переходы и live Stop сохраняют текущие routes; cold Stop добавлен выше.
Windows/Office/WebView2 evidence открыто.

## Совместная работа — Proposed, 2026-11-04

Уточнение пользователя заменяет прежний макет: в ленте только компактная подпись
отправителя (цветной маркер, имя, аккуратный agent_id) и обычное тело сообщения.
Нажатие подписи, включая ID, сохраняет существующий переход к чату отправителя;
копирование и дополнительная кнопка перехода не добавляются.
Получатель, тип «запрос/ответ», message_id и стадии доставки постоянно не показываются.
«Ответ на …» необязателен; обычный ответ может быть понятен из текста. Связь reply_to
для runtime waiting не обязывает отображать отдельную строку в UI.

История и Inbox используют один renderer. Новых зеркальных сообщений поверх send tool
result нет; переписка B↔C не копируется в A. Ошибки и очередь сохраняют существующую
presentation. Расширенная диагностика принадлежит Inspector, не каждой строке ленты.

Inspector ещё проектируется отдельно: сначала компактный список участников с текущим
действием/состоянием, затем детали выбранного участника. Граф общения, граф зависимостей
и время доступны как дополнительные виды по запросу. Их прежний макет не принят.
Факты runtime и сводки модели различаются; закрытая вкладка не делает агента offline,
idle не доказывает completion. Переходы и exact-run Stop используют existing routes.

Production UI этим уточнением не изменён. Полная схема sender→recipient/receipts,
представленная в предыдущем макете, отклонена как шум.

Правка агента в другом HTML не переключает открытый редактор. Для выбранного HTML
новая публикация приходит обычным обновлением состояния; несохранённый код остаётся
до явного обновления исходников. Недоступная публикация показывает recovery без записи.

## Группы в дереве чатов — In Review, 2026-11-05

Пользователь запросил именованные группы и вложенность созданных агентом чатов.
Реализованная структура использует текущую навигацию:

```text
Документ / проект
  Шахматы                         ← группа
    Создать и сыграть             ← обычный чат
      Проверка правил             ← созданный им чат
      Второй игрок                ← созданный им чат
  Другой чат                      ← без группы
```

Группа может содержать и независимо созданные чаты. Один чат в нескольких группах
открывает ту же вкладку; группа не копирует историю. Если создателя нет в этой группе,
дочерний чат показывается на её верхнем уровне. Вне группы действует та же вложенность,
если создатель тоже показан вне групп. Удаление группы/создателя не удаляет дочерние чаты. Членство в группе и
закрытие ветки/вкладки не запускают и не отменяют выполнение.
На документе/проекте — «Новая группа чатов…»; в меню «…» чата — «Группы чата…»
со списком memberships (30 на странице). Пустая группа остаётся доступной в дереве.
Неизвестный результат показывает «Группы недоступны» и сохраняет последнее дерево;
переход в чат вне группы не убирает группы. Успешный пустой snapshot удаляет их из
представления. Обычное обновление перечитывает
состояние, команду не повторяет. У самих чатов нет иконки; внутри группы слева маленькая точка цвета агента.
У группы собственный значок участников, у документа/проекта прежние значки.
Лента/composer/«+» не меняются.

Меню группы: «Переименовать группу», «Удалить группу»; пояснение удаления — «Чаты
сохранятся». Меню чата в группе разделяет «Убрать из группы» и «Удалить чат везде».
Второе использует существующее подтверждение с явным указанием удаления истории
и всех вхождений. После удаления последней связи чат виден под документом/проектом;
после удаления группы её открытые чаты продолжают работать. Общий маршрут открытия
сохраняет одну вкладку независимо от того, из какой группы она открыта.

### Ввод и подтверждение группы — In Review, 2026-11-07

«Новая группа чатов…» и «Переименовать группу» открывают встроенный диалог с полем
«Название группы»; при переименовании текущее имя выделено для замены. Пробелы по краям
убираются, пустое имя и неизменившееся имя не вызывают запись. Enter отправляет форму
один раз; Enter во время IME composition не отправляет. Escape и «Отмена» до отправки
закрывают диалог без команды. Tab/Shift+Tab остаются внутри диалога.

«Удалить группу» показывает её имя и пояснение «Чаты и их история сохранятся».
Начальный фокус — на «Отмена»; удаление выполняется только явным подтверждением.
Имя выводится текстом, включая длинные строки и символы HTML. После отправки controls
блокируют повтор, кнопка «Закрыть» лишь скрывает представление и не отменяет запись.
Ошибку видно внутри диалога и в исходном каталоге; после явного обновления можно открыть
действие заново. Неопределённая мутация автоматически не повторяется.

Закрытие возвращает фокус к актуальной кнопке исходной строки, а после её удаления —
к доступному элементу навигации. Переключение области дерева Office/Workspace
(включая переход в чат плагина) или reset закрывает прежний диалог, не переназначая
его команду. Отображение проверяется с реальным
Dockview, узкой навигацией, длинным именем и масштабом 125%; статус проверки — в
[Migration Plan](UI_MIGRATION_PLAN.md#встроенные-диалоги-групп--in-review-2026-11-07).

## HTML, Библиотека и VBA — In Review, 2026-11-03

### Inline HTML в сообщении — In Review, 2026-11-19

Завершённый fenced `html` в обычной ленте Office/Workspace/plugin сразу показывается
статической страницей с disabled scripts. Play открывает точный исходник в отдельной
transient Browser-вкладке; только там выполняются пользовательские скрипты, без сети
и внешних документов, с закрытием по вкладке или bounded lifetime. Source/copy/expand
остаются у static card; Browser address read-only, source mode отсутствует. Остальные
Markdown fences не меняются. Static preview не является Browser/artifact route и не
даёт странице доступ к Shell или bridge. Automatic subresources запрещены CSP, а
authored links и meta refresh нейтрализуются в preview-копии без изменения source.

«Код»/редактирование текущего HTML открывает вкладку исходного чата. Другой чат
получает свою вкладку, повторное открытие возвращает прежние правки. Выбор файла,
код и страница находятся внутри неё. После смены версии несохранённый текст остаётся;
нужно явно обновить исходники. Закрытие грязного HTML требует подтверждения,
выполняющаяся запись блокирует закрытие. Удаление чата с такими правками блокируется.

«На странице» у отправленной аннотации открывает её исходный чат/плагин. Переключение
активного чата не переносит комментарий или вложение в другой draft.

Библиотека и VBA доступны через rail и выбор экрана «+», перемещаются/закрываются/
восстанавливаются в общем Dockview. В текущем окне закрытие этих retained редакторов
сохраняет черновики. В каждом семействе пока одна вкладка; холодное восстановление
несохранённого кода не обещается. Навигация VBA — общий NavigationPane.

В карточке навыка ID, приложение, описание и доступность находятся над
`SKILL.md`. «Файлы» открывает список с действиями по файлам. В узкой группе
ID и приложение идут друг под другом. При малой высоте форму можно прокрутить
отдельно от исходника.

## Общение агентов — In Review, 2026-11-03

С 2026-11-04 сохранённые чаты одного документа/workspace доступны друг другу
независимо от открытых вкладок. Закрытие вкладки сохраняет выполнение, ожидание,
адрес и приём новых сообщений; явный Stop остаётся отдельным действием.
Созданный через `agents.spawn` чат появляется в обычном каталоге без открытия вкладки.
После перезапуска остаётся явное продолжение очереди; закрытый Office target не
подменяется другим документом. Специализированные графы Inspector пока в плане.
Входящее сообщение имеет подпись «Агент a-… · название чата»; нажатие открывает отправителя
обычным маршрутом Dockview. В очереди доступны просмотр и удаление, без редактирования
и «Отправить сейчас». Исходящая tool-карточка содержит адресата, текст и receipt.

С 2026-11-05 число сообщений не ограничивается отдельной квотой; баннер её
продления удалён. Настройки → Агент задают максимум участников (описан выше).
После Stop/перезапуска сохраняется обычное явное продолжение очереди/Run.
Completed со старыми failed/unknown попытками не требует «Продолжить очередь» для
позднего ответа; Failed/Cancelled сохраняют паузу, в том числе `repeated_finish_no_progress`.
В активном run сообщение применяется после текущего model/tool действия, перед
следующим, даже без `agents.wait`. Уже выполняющийся вызов не отменяется.
При `agents.wait` run остаётся активным, шаг показывает
ожидание; ответ будит его, а reasoning/streaming видны в чате получателя без смены фокуса.
Для ревью: открыть три чата с одинаковыми названиями; проверить три ID и `is_self`;
поручить A спросить B/C и ждать, проверить подписи и продолжение того же run; затем
проверить поздний ответ после окончания хода и явный Stop. Максимум 1 — проверить отказ приглашения второго участника.

Обновлено: 2026-11-04. Owner: Web presentation.
Исходная карта — source audit baseline 4ea3d6e4; ниже сохранена карта будущих срезов.
S1a объединяет bounds/composer presentation; S1b размещает общий conversation и
настоящий Inspector в одном production Dockview. Settings подключён срезом S1c; остальные целевые views Proposed;
Независимые Office/Workspace/plugin Chat View реализованы (In Review, 2026-11-03);
полная parity capabilities остаётся отдельным остатком S2.
Canonical карта UI; владение/lifecycle — [Architecture](UI_ARCHITECTURE.md),
компоненты — [Design System](UI_DESIGN_SYSTEM.md).

## Команды оболочки S1b

Owner: Shell chrome — `app-layout.js`, placement/команды workspace —
`app-dock-workspace.js`, меню — общий ActionMenu; эталон — завершённый P1/P2,
перенесённый из [истории компоновки](UI_LAYOUT_UX.md#оболочка).

| Команда | Реальный результат / граница |
|---|---|
| «+» в группе | Вкладка `choose-N` с поиском, фокусом в поиске и Enter; не создание чата |
| Область справа / снизу | Dockview создаёт группу с той же вкладкой выбора; исходная вкладка остаётся |
| Выбор экрана | Закрывает chooser, открывает экран или переносит существующий singleton сюда без клона |
| «⋯» → закрыть вкладку / закрыть группу | Только выбранная вкладка / вся её группа; остальные группы и domain run продолжают жить |
| «⋯» → собрать в одну группу | Объединяет существующие вкладки без повторного чтения данных |
| Верхние navigation / Inspector | Прямые controls остаются в Compact/narrow; навигация сначала возвращает Full, затем открывает панель; отдельная группа Inspector скрывается/возвращается с прежним размером |
| Pin, компактный/полный режим, maximize/restore | Прямые иконки header. Pin имеет `aria-pressed`, состояние остальных команд следует native snapshot |
| «+» → каталог экранов; в Compact — «Открыть…» | Общий каталог подключённых экранов, включая Диагностику и Запрос; возвращает закрытый или активирует открытый |
| «Расположение панелей…» в native меню; в остальных hosts — кнопка раскладки | Пресеты «Чат и инспектор», «Одна группа вкладок»; сохранить/вернуть пользовательскую раскладку |
| Настройки | Singleton Dockview view S1c; вход снизу rail, повторное нажатие активирует существующую вкладку |
| Диагностика | Singleton Dockview с разделами Запуски/Lab/Приложение; сохранённый Запрос — отдельный singleton |
| «Запросы N» в нижнем status bar | Работающие запросы Office/Workspace/plugin текущего runtime; строка открывает exact чат, отдельный Stop отменяет exact run без открытия вкладки |

В поле ввода «Остановить» относится к показанному выполнению. При смене
исполнителя кнопка доступна для нового запроса, даже если прежний ответ задержался.

Chooser использует компоновку Demo, показывает «Ничего не найдено» при пустой выдаче.
В контрольной точке Chat View (In Review) он включает чаты доступного Office/Workspace
каталога: выбор открывает target в этой группе или переносит уже открытый экземпляр.
«+» остаётся выбором экрана, не создаёт новую domain-запись чата.
Открытие чата из дерева сохраняет остальные вкладки. Разные чаты можно видеть рядом;
input/model/edit/scroll принадлежат каждому. Inspector следует фокусу в чате.
Выбор Office-чата текущего документа сразу показывает нужную вкладку, даже пока
native selection ждёт своей очереди. Выбор другого документа сохраняет native
проверку привязки. Закрытие вкладки во время загрузки и позднее фоновое обновление
не открывают её снова; старый ответ не меняет более новый выбор пользователя.
Отправка и поток одного чата не блокируют дерево и ввод другого чата. Повторный
клик «Предыдущие» разделяет pending read; последующее «К последним»/«Предыдущие»
имеет приоритет над старым ответом даже при той же revision и позиции истории.
Новый пустой чат показывает общее приветствие с акцентной иконкой Demo.
В низком split оно читается прокруткой от начала; подсказка заполняет composer
своего чата, первое сообщение заменяет приветствие и возвращает обычный follow.
Close/reopen/restore не изменяют document/session ownership и не останавливают run.
Закрытый чат остаётся в нижнем меню до завершения запроса. Stop показывает
«Остановка…» и блокирует повторное нажатие до ответа; устаревшая строка не отменяет
новый run этого чата. Empty/error и повторное чтение отображаются явно; ошибка Stop
не исчезает от фонового обновления списка. Escape возвращает фокус в кнопку меню.

Workspace/plugin прикрепляют файлы в общие карточки composer, включая отправку во
время run. При Queue сообщение сохраняется до следующего хода; доступны общие
редактирование, удаление и «Отправить сейчас». После Stop очередь ждёт явного
«Продолжить очередь». Неприменённое уточнение старого run не воспроизводится в новом;
его текст можно явно вставить в ввод. Поздний upload/ACK меняет только свой черновик.
Старая раскладка единственного `conversation` без target явно сбрасывается с
уведомлением; история и черновики не мигрируют и не удаляются.
«Панели» — компактное меню подключённых видов с отметкой уже открытого.
Общие меню поддерживают Arrow Up/Down, Home/End, Tab, Escape/возврат focus.
StatusBar показывает mode/connection и раскладку только при видимом workspace;
агрегация фактических фоновых operations ещё относится к последующим срезам.
Его кнопка диагностики целиком помещается в нижнюю строку; длинный материал
прокручивается внутри своего view, сохраняя положение StatusBar.

Текущие ID: `chat:<encoded source/workspace/session>` (один экземпляр на exact chat),
`conversation` (пустое стартовое состояние), `inspector`
(четыре настоящих раздела context/abilities/usage/activity), `settings`, `request`, `diagnostics`.
`choose-N` — временный
элемент Shell, не продуктовый экран и не второй каталог. Незавершённые chooser tabs
сохраняются вместе с layout; поисковая строка — только в памяти view.

Rail пока переключает прежние sections; их переходы, lazy render и deactivation
остаются у `switchTab`. Целевой принцип Demo «навигация меняет дерево и не закрывает
вкладки» сохраняется: разделы скрывают рабочую область, но не уничтожают её.
Все разделы внутри Dockview этим срезом не объявлены перенесёнными.

При узкой рабочей области группы собираются во вкладки. Широкая раскладка
возвращается при расширении; закрытая в узком режиме панель не воскресает.
Split недоступен, если обе части не помещаются. Точные пороги S1b In Review,
проверяются по ширине рабочей области, а не копируются из Demo без учёта дерева.
Native plugin preview и Office HTML preview пока сохраняют прежнее размещение;
их верхний контрол общий, iframe/session не пересоздаются из-за chat docking.

Подтверждённое направление S3b (после завершения S3a): plugin preview открывается
отдельным view рядом с общим Chat View или в другой группе. Открытие/закрытие
предпросмотра не подменяет чат; выбираются и перемещаются независимо. Старый
связанный toggle/splitter удаляется в этом срезе. Пока это план, не текущий placement.

## Боковая навигация — поведение Demo

Owner — `RNAssistantShellLayout` в `app-layout.js`, единственный владелец режима,
видимости, ширины и закрытия. Перенос по прямому запросу пользователя 2026-11-02.

- При ширине Shell больше 1000 px дерево занимает место рядом с рабочей областью.
  Видимость по явной команде, pin и изменённая ширина сохраняются.
- Все разделы используют один диапазон ширины и splitter из общих tokens.
  Стрелки изменяют ширину; Home/Enter/двойной клик восстанавливают исходную,
  End раскрывает до максимума. Перетаскивание ограничивается диапазоном;
  сворачивание остаётся у кнопки Shell/повторного клика раздела.
- До 1000 px дерево открывается поверх содержимого. Полоса разделов и видимая
  часть рабочей области остаются доступны.
- Нажатие другого раздела показывает его навигацию; повторное нажатие активного
  переключает её видимость. Верхняя кнопка делает то же для текущего дерева.
- Выбор чата мышью, Enter или Space, переход фокуса или клик за пределами дерева
  плавно закрывают незакреплённую панель на любой ширине. Раскрытие ветки, поиск
  и переход в меню дерева остаются внутри панели. Pin перед названием действует
  на левую боковую панель во всех её разделах. Escape из панели закрывает её явно.
- Фоновая смена selection не захватывает фокус. Выбор/создание чата из навигации
  сохраняет клавиатурное продолжение в дереве. Действия строки видны при наведении
  и фокусе без изменения размеров строки; на touch остаются доступны постоянно.
  Для единственной кнопки «…» строки рабочей области отведён стабильный слот;
  длинное название прокручивается
  внутри строки при наведении/клавиатурном фокусе. Направляющих линий у вложенности нет.
  Повторная отрисовка с тем же выбором сохраняет прокрутку дерева; новый выбор
  показывается в области видимости.
- Кнопка нового чата создаёт сохраняемую пустую запись; к ней можно вернуться при
  активном ответе в другом чате. Автоматический пустой черновик исчезает из дерева
  при уходе с него.
- Изменение ширины переключает размещение дерева с сохранением видимости и pin.
- До 640 px Dockview собирается в одну группу и отключает drag/split; при расширении
  возвращает широкую раскладку. Дополнительное ограничение по доступному месту
  сохраняется для слишком узкого workspace даже в широком окне.

Незакреплённая отдельная группа Inspector плавно скрывается при уходе фокуса.
Размер, положение и DOM сохраняются. Pin перед названием раздела Inspector
независим от pin дерева. В смешанной группе Inspector работает как вкладка.
Единственная видимая рабочая группа остаётся доступна.
Крестик и «Закрыть группу» остаются отдельными командами фактического закрытия.
HTML/plugin preview пока управляется прежним adapter через общий верхний контрол.

JSON-профиль на странице «Агент»: формат ответа → краткое описание истории →
уведомление миграции при наличии → раскрываемый пример ответа/следующего запроса.
Пример отражает черновик; применение только после ACK. Native-варианты находятся
в лаборатории; отдельные verdict для содержимого, связи, видимости ID и native-цикла.

## Настройки и меню rail S1c

- «Подключение» показывает адрес API и ключ, адрес каталога и HTTP-заголовки
  открываются в общем раскрываемом блоке. На странице «Модель» параметры ответа
  идут перед каталогом, а обновление находится у списка.
- «Агент» начинается с настроек выполнения. В «Интерфейсе» тема, акцент и размеры
  идут перед отдельной группой настроек чата.
- Gear открывает настройки в группе чата; повторное нажатие активирует существующую
  вкладку на её текущем месте. «+» и «Панели» используют тот же descriptor.
- Поиск и категории перемещаются вместе с формой. При недостатке ширины группы
  тот же список разделов доступен через компактный select. Глобальное дерево
  документов/проектов остаётся независимым; gear не переключает его open/closed.
- Крестик/закрытие группы спрашивает о dirty форме; «Отмена» оставляет всё на месте,
  подтверждение закрывает вкладку с сохранением правок в памяти до перезапуска.
  «Применить» — существующее действие сохранения. Pending save блокирует закрытие;
  ошибка и новые правки во время запроса остаются видимыми и неприменёнными.
- Наведение на gear показывает шесть разделов и версию; выбор открывает нужный
  раздел единственной вкладки. У остальных rail buttons сохранены подписи,
  у plugins — существующие действия. Короткая задержка hover убирает случайные
  открытия и запросы при пересечении полосы курсором.
- В меню можно перейти курсором через зазор, Tab/стрелками — с клавиатуры.
  Escape закрывает его и возвращает фокус без повторного открытия. Уход курсора
  закрывает подсказку; устаревший async plugin response не заменяет новое меню.

## Модель чата S2a

Маршрут: существующий composer → выбор модели, в том же `conversation` view.
Office, project и plugin source показывают одинаковое меню: default, сохранённая
модель вне каталога, каталог с общими badges. Отдельная вкладка/форма не создаётся.

| Состояние / действие | Общее поведение |
|---|---|
| Явный выбор | Сохраняется в exact chat; остальные чаты и глобальный default не меняются |
| По умолчанию | Сохраняется отсутствие override; следующий run берёт текущую общую модель |
| Сохранение / ошибка | Отправка ждёт ACK или read-back при потерянном ответе; подтверждённый отказ сохраняет прежнюю модель, draft не меняется |
| Переход A → B | Поздний ответ A не меняет controls/draft B; возврат читает сохранённый выбор A |
| Running / approval | Выбор заблокирован; принятая модель закреплена за run |
| Каталог настроек | Неприменённые возможности/preview не меняют composer; Apply действует после ACK |

Остальные общие функции чата не должны иметь самостоятельный UI по типу host.
Ресурсы, инструменты и разрешения предоставляет domain adapter; оставшиеся
различия attachments/context перечислены в Migration Plan, не считаются устранёнными.

## Entry points и оболочки

S2b.12: полный ответ Office нормализуется отдельно для адресного source; лента
получает этот snapshot явно. Настройки и контекст не сбрасывают открытую страницу
истории при следующем full refresh. Размещение и внешний вид прежние: одновременно
смонтирован один чат; независимые Dock chat tabs ещё впереди.

S2b.11: Office stream/reasoning/activities принадлежат своему chat/run. При смене
чата фоновые обновления не попадают в выбранную переписку; возврат показывает
актуальный поток. Освобождение UI не останавливает выполнение и поздний progress
не воссоздаёт закрытый source. Новых экранов/вкладок и изменений геометрии нет;
независимые chat tabs ещё не включены.

При создании Office-чата показывается пустая переписка, новая строка добавляется
в существующее дерево; заменённый несохранённый черновик удаляется. Остальные чаты
не исчезают. Ответ создания не запрашивает их историю/полный каталог. Повторный
клик во время навигации по-прежнему заблокирован; размещение и controls прежние.

S2b.10: контекст и метаданные материалов освобождаются вместе с Office source.
Поздние add text/selection, remove и clear не заменяют контекст после повторного
открытия того же чата. Открытые независимые материалы сохраняют свой target;
HTML working copy/редактор и визуальная компоновка прежние.

S2b.9: Office history/model/mode/reasoning имеют одного владельца данных;
скрытый Office full push не заменяет открытый Workspace. После reset старые ответы
истории/настроек не обновляют новый owner даже при том же chat ID. Пустой Office
без документа остаётся пустым. Экран и компоновка прежние; независимые chat tabs ещё не включены.

S2b.8: переключение проекта/плагина заменяет данные конкретного представления,
сохраняя черновики в прежнем store. Поздняя отмена старого визита A не показывает
ошибку после A→B→A. Hide/reparent сохраняют историю; dispose освобождает её owner.
Размещение и внешний вид прежние, независимые chat tabs ещё не включены.

S2b.7: полный ответ другого чата/Workspace отклоняется с ошибкой до смены истории
и настроек. Фоновый full push не выбирает чат; смена Office host проверяет адрес
init. Новых экранов или изменений компоновки нет.

S2b.6: Office/Workspace/plugin используют общую привязку текста к черновику.
Подтверждение отправки очищает отправленный draft, сохраняя новый ввод и отдельную
правку сообщения. Поздняя ссылка на файл попадает в обычный draft исходного чата.
Повторный snapshot того же draft не сбрасывает cursor. Размещение экранов прежнее.

S2b.5: модель, план и reasoning используют единые controls/команды. При сохранении
Send ждёт результата, текст можно продолжать вводить. Office mode меняется после
подтверждения; после A→B→A ожидающий старый ответ заменяется свежим чтением для A.
Другой target сохраняет свои настройки и ввод. Новых экранов или placement нет.

S2b.4: скрытая conversation не запускает UI-опрос; при возврате подписки догоняют
пропущенные обновления, объединяя повторные запросы. Скрытие отклоняет поздние
ответы; dispose освобождает подписки. Domain run/receipts сохраняются. Ошибка старой
delete-команды не показывается в другом чате или после повторного открытия исходного.
Завершённая Workspace/plugin вкладка получает состояние следующего queued run через
адресное уведомление; скрытая вкладка догоняет его при возвращении. Поздний прогресс
предыдущего run не заменяет показанное состояние. Новых экранов и controls нет.

S2b.3: кнопки сообщений/запусков и истории принадлежат показанному target.
Переключение чата во время удаления нескольких сообщений останавливает оставшуюся
последовательность с уведомлением. Hide/reparent того же view сохраняет его actions;
«Открыть ход работы» использует адрес исходного сообщения.

S2b.2: незавершённая правка сообщения сохраняется при переключении Office/project/
plugin и повторной загрузке snapshot; отмена восстанавливает исходный ввод и cursor
только в соответствующем чате. Отложенный focus не переходит в другой target.
Недоступную отправку нельзя вызвать через Enter или submit формы. Это общее
поведение существующей вкладки; нескольких одновременных chat views ещё нет.

S2b.1 меняет внутреннее владение transcript, без новых экранов или CSS. Office,
Workspace и plugin используют один ConversationView для кеша/прокрутки/frames.
Перемещение не пересоздаёт view; скрытие откладывает paint; возврат к недавно
просмотренному target восстанавливает позицию чтения. Во время загрузки позиция
не считается восстановленной. Одновременных chat tabs ещё нет: ввод, команды и
доставка snapshots должны сначала получить explicit view scope.

| Вход | Что реально запускается | Будущее назначение |
|---|---|---|
| Desktop / Office shells | Один [web/index.html](../../web/index.html), AssistantPaneControl/typed bridge | Одна RNAssistant Shell; существующий host adapter |
| Office documents: Excel, Word, PowerPoint, Outlook | Тот же UI; document/session binding и capabilities различаются | Контекст/недоступность показываются во View, COM не попадает в UI Core |
| Workspace / plugin source chat | Тот же messages/composer с owner project/plugin | Общий conversation view, domain-specific adapters |
| Plugin application | Plugin iframe + host SDK; command execution через существующий PluginWebViewHost | Сохранить sandbox/transport; Dockview размещает host-owned view |
| Data Templates standalone | [data-templates/index.html](../../web/data-templates/index.html), общий предметный shell | Сохранить standalone entry, общий UI API по мере выделения |
| Prototype Demo | [prototypes/ui/index.html](../../prototypes/ui/index.html) | Замороженный UX-reference; не вторая production Shell |
| Product preview / C# MockDemo | [product-preview](../../prototypes/ui/product-preview.html), [MockDemoServer](../../demo/RNAssistant.MockDemo/MockDemoServer.cs) | Проверочные fixtures/hosts, не архитектура production |

## Полный реестр основных областей и подэкранов

### Общая навигация и независимые объекты — Proposed, 2026-11-02

Материалы, Библиотека и будущие Файлы — источники одной панели навигации Shell.
У источников разные данные и действия; заголовок, поиск, фильтры, состояния,
дерево/список и открытие объектов используют общие компоненты. Переключение
источника не закрывает рабочие вкладки и не заменяет их содержимое.
«Все материалы» остаётся обзором каталога, а не ещё одним viewer.

Сначала экраны раскладываются по общим семействам; частный экран получает
поведение композицией этих элементов, сохраняя предметного владельца:

| Семейство UI | Конкретные consumers | Общая часть / предметная граница |
|---|---|---|
| Навигация/каталог | Материалы, Библиотека, каталоги чатов/проектов; будущие Файлы | Tree/list, поиск, scope, paging, действия строки; состав и queries у adapter |
| Просмотр объекта | Материалы разных форматов, HTML/plugin, точные тела диагностики | View instance, source/status/actions, ViewerRegistry; provider/read scope различаются |
| Редактор/форма | Prompt/skill/tool, HTML code, VBA, Settings | Dirty/save/error/close contract и общие forms; validation/save остаются предметными |
| Разговор | Office/Workspace/plugin chat | Один conversation UI и lifecycle; host capabilities и runtime address различаются |
| Операция/наблюдение | Запуск, журнал, Model Lab, проверки хранилища | Общие состояния, Progress/OperationView, таблицы/детали; запуск/отмена/исход принадлежат service |
| Инспектор | Контекст и детали выбранного объекта/запуска | Явный target, детали и deep links; не отдельное хранилище или UI-вычисление authority |

Это семейства поведения, не шесть новых базовых классов или один универсальный
renderer. Внутренние предметные экраны standalone plugin остаются приложением
плагина; их переносимость не означает второй host Shell или второй chat UI.

Схема широкого экрана (компоновка — действующий Demo/Dockview):

```text
Rail | Источник: Материалы   | Группа A: [Отчёт.md] [Данные.json] | Группа B: [HTML] [Плагин]
     | scope / поиск / меню | выбранный format viewer           | общий browser surface
     | дерево или список    | действия выбранного объекта       | действия его provider
```

В узком режиме существующий Dockview собирает группы во вкладки; navigation
открывается прежней кнопкой Shell. Вкладки сохраняют свои target и состояние;
preview не перекрывает чат собственным overlay/splitter. Inspector следует
явно выбранному объекту только там, где такой режим реализован; не притворяется
универсальным инспектором данных автоматически.

| Маршрут | Ожидаемое поведение |
|---|---|
| Материалы → Markdown → PDF → назад к Markdown | Две независимые вкладки; прежняя прокрутка Markdown и страница PDF сохранены; дерево сохраняет фильтр |
| Материалы → HTML; затем plugin из rail | Общая browser presentation, два разных target/provider; у плагина остаются его права, публикации и связь с source chat |
| Библиотека → навык/инструкция/инструмент | Предметные details/editor через тот же open route; просмотр не включает объект в чат. Несохранённая правка защищена своим owner |
| Чат → материал → смена активного чата | Вкладка остаётся на прежнем exact document/object/revision с видимой подписью источника |
| Повторно открыть тот же объект | Активировать уже открытую вкладку. Явно выбранная другая версия — отдельный target |
| Файлы → документ | Будущий adapter к разрешённому root и typed paged API; сегодня такого product screen/контракта ещё нет |

Действия различаются: открыть просмотр, редактировать, подключить к чату,
скачать, удалить. В частности, `select` каталога больше не должен скрыто вызывать
изменение active artifact/link. Этот переход поведения входит в миграцию, не
объявляется уже исправленным. Для недоступного/удалённого объекта вкладка явно
показывает состояние, не подменяет его текущим выбором дерева.

Общий Browser — просмотр разрешённого HTML/provider, не произвольный интернет-браузер.
JSON/Markdown/source переключаются внутри viewer; PDF/image получают свои controls.
Разные места открытия одного target используют один route и одну реализацию.

Целевой ID — presentation identity, не URI/authority runtime. В первом срезе
conversation singleton; параметризованные chat IDs ниже — последующая цель.

| Экран / подэкраны сейчас | Реализация / владелец данных | Цель и default placement | Ключевые состояния |
|---|---|---|---|
| Rail, разделы, contextual sidebar, поиск | [app.js](../../web/js/app.js), [layout](../../web/js/app-layout.js), rail-popovers, NavigationTree | Shell; слева navigation, сверху общие действия | active/hidden/overlay, keyboard focus, narrow |
| Документы Office и чаты, новый Office target | [chat.js](../../web/js/app-chat.js), [chat-session](../../web/js/app-chat-session.js), ChatSessionService | Навигация слева → chat:office:session | init, metadata list, binding, unavailable/closed doc, error/retry |
| Проекты, каталоги проектных/плагинных чатов, новый проект/чат | [project-chats](../../web/js/app-project-chats.js), PluginApplicationService | Та же навигация → chat:workspace:workspace:session | empty/catalog loading, missing project, selected/running/unknown, rename/delete |
| Office conversation | [chat-state](../../web/js/app-chat-state.js), [messages](../../web/js/app-messages.js), chat-inbox/run/edit | Общий Chat View в центре | recent/older pages, edit, live, waiting, error, cancelled, unknown |
| Workspace conversation | [workspace-chat](../../web/js/app-workspace-chat.js), [project-chats](../../web/js/app-project-chats.js), WorkspaceConversationService | Тот же Chat View, иной adapter | readonly, pending receipt, live, confirmation/questions, stopped/recovery |
| Plugin source conversation | [plugins](../../web/js/app-plugins.js) + WorkspaceChat | Тот же Chat View, связанный source workspace | source changed, run, build/preview/publish failures; не host completion по таймеру |
| Composer: действия, модель, reasoning, plan, draft, edit | [chat-composer](../../web/js/app-chat-composer.js), [model-picker](../../web/js/app-model-picker.js), [WorkspaceChat dispatch](../../web/js/app-workspace-chat.js) | Внутри Chat View. Правая кнопка в поле сообщения открывает «Вырезать», «Копировать», «Вставить как текст» и «Выделить всё» | empty, dirty, attachment preparation, send/stop, disabled, reply required |
| Вложения, context chips, управление контекстом | [attachments](../../web/js/app-attachments.js), [context](../../web/js/app-context.js), context-data/meter | Локальные controls + deep link в Inspector | queued/preparing/ready/error, unavailable attachment, selection, removal |
| Вопросы/подтверждение/изменения run | [questions](../../web/js/app-questions.js), [agent-approval](../../web/js/app-agent-approval.js), run-changes | Форма появляется над полем сообщения при ожидании. «Ответить» переводит фокус в текущий вопрос. | awaiting_user/confirmation, submitting, rejected, unknown; при недоступном наборе вопросов доступна повторная загрузка |
| Inspector: Контекст | [chat-inspector](../../web/js/app-chat-inspector.js), context-data | inspector с explicit conversation scope, справа/центр | loading/empty/unavailable/current, disclosure/focus |
| Inspector: Возможности агента | Тот же Inspector, capability library/services | Раздел того же inspector | selected/pending/available/unavailable/permission required |
| Inspector: Токены и прогноз | context-meter, model-context summaries | Раздел того же inspector | usage unknown/known, local estimate отдельно от actual usage |
| Inspector: Текущий запуск | run-view-state, agent-activity, task-list | Раздел inspector, deep link в Diagnostics | live/completed/failed/cancelled/awaiting/unknown, grouped steps |
| HTML Browser и аннотации | [browser-viewer](../../web/js/app-browser-viewer.js), HtmlWorkspace, preview-surface, visual-inspector/annotations | Отдельная вкладка HTML, placement у Dockview | loading/ready/error, reload, selection/annotation, preserved frame session |
| Материалы: дерево, общий каталог, история версий | [artifact-catalog](../../web/js/app-artifact-catalog.js), [artifact-versions](../../web/js/app-artifact-versions.js), ArtifactLibraryProjectionService | materials navigation + resource view в центре | paged heads/history, search/filter, removed/unavailable, revision |
| Markdown / текст / JSON | [text-viewer](../../web/js/app-text-viewer.js), [json-viewer](../../web/js/app-json-viewer.js), ViewerRegistry | resource:ref, центр; один viewer на нужный формат | load/read error, preview/source, truncation, copy/download |
| PDF / изображение / коллекция / task list | [resource-viewer](../../web/js/app-resource-viewer.js), [sequence-viewer](../../web/js/app-sequence-viewer.js) | Тот же resource view | pages/zoom/rotation, lazy media, unavailable/leased/disposed |
| HTML workspace: preview, код, assets/data, export | [html-workspace](../../web/js/app-html-workspace.js) и тематические модули, resource owner | html:resource в центре; preview отдельным browser view при необходимости | dirty/saving/conflict, preview lifecycle, inspection, export error |
| Библиотека: навыки, инструкция навыка, файлы | [skills](../../web/js/app-skills.js), skill-fields-view, library-groups | library navigation + library:kind:id detail | list/search/selection, dirty, validation/save/read failure |
| Библиотека: prompts | [prompts](../../web/js/app-prompts.js), shared instruction editor | Тот же detail, subtype prompt | dirty/preview/validation/save failure |
| Библиотека: tools — основное/schema/implementation/test/docs | [tools](../../web/js/app-tools.js), tools-actions/structured/documentation | Тот же detail, subtype tool; внутренние EditorTabs | definition/test busy/result/error/unsaved, доступность host |
| VBA: код, diff, запуск, история | [vba](../../web/js/app-vba.js), vba-project/actions/completion, VBA services | vba:document:module, центр + navigation | Office unavailable, loading, dirty/guarded write, execute result, history |
| Плагины: каталог/add/settings/source/release/preview | [plugins](../../web/js/app-plugins.js), plugin-host/sdk.js, PluginApplicationService | plugin:id view + contextual navigation | enabled/disabled, loading, source dirty, preview/publish failure |
| Data Templates: источники, шаблоны/черновики | [browser](../../web/data-templates/ui/browser.js), loader/source-intake, template-library/editor | Один plugin view; его предметная навигация | paged source list, unsupported files, draft/validation/save |
| Data Templates: параметры, mapping, формат | parameter-editor, mapping-editor, project-dictionary-controller | Подэкраны того же plugin view | selected/invalid/dirty/published; неподключённые форматы явно отмечены |
| Data Templates: processing, results, project files | processing/operation-view, browser-project-results/files | Plugin view, факт операции в общем StatusBar через будущий публичный API | running/progress unknown or measured/cancelled/failed/completed/staged |
| Настройки: connection/model/context/agent/interface/protection | [settings](../../web/js/app-settings.js), models/model-data/model-render, [HTML](../../web/index.html) | settings, singleton Dockview view; шестерёнка снизу слева | loading/dirty/saving/validation/error, model catalog preview/cancel |
| Диагностика: Запуски, фильтры, события/trajectory/payload | [diagnostics-navigation](../../web/js/app-diagnostics-navigation.js), run-journal/trajectory/payload | diagnostics:runs, tool view | scoped loading, live follow, paged events, pending cancel, read errors |
| Reader запроса: Состав/Ответ/Изменения | [model-context](../../web/js/app-model-context.js), model-context-details / model-context-contents | singleton `request`, exact owner/run/event внутри reader, центр или справа | metadata-first, lazy bodies, unavailable/truncated, bounded retained views |
| Лаборатория моделей | [model-diagnostics](../../web/js/app-model-diagnostics.js) | diagnostics:lab | selected scenario, running/cancel requested/finished/failed, redacted evidence |
| Приложение: health/performance, backup и журнал | [diagnostics](../../web/js/app-diagnostics.js), [logs](../../web/js/app-logs.js) | diagnostics:application | connected/unavailable, timings, verified backup/restore, log filters/copy/clear; не второй task runtime |

В «Подключение → Дополнительные параметры» список называется «HTTP-доступ
HTML-превью»: точные адреса HTTP bridge, не ограничение сайтов external Browser.
Подсказка явно указывает назначение и отсутствие поддержки масок в текущем коде.

«Файлы» в текущем продукте распределены между project/plugin navigation,
контекстом, материалами и Data Templates. Универсального самостоятельного Files
view из Demo в production нет. Его цель — общий navigation component с domain
adapters, а не новый файловый store. Инструменты уже находятся в Библиотеке;
старые route aliases tools/html в switchTab не являются самостоятельными экранами.

### Навигация S3b.1 — In Review

Материалы и Библиотека используют один header: название → поиск → «+»; поиск
раскрывается на месте названия, Escape очищает фильтр и возвращает фокус кнопке.
Ни поиск, ни выбор материала не подключают его к чату. Таблица каталога и дерево
ведут через один material target route; «Подключить/убрать», «Использовать в чате»,
«Редактировать» — отдельные действия существующих owners. Для неактивного HTML/
плана прежний редактор требует явного «Использовать в чате»; это ограничение
singleton editor до следующих срезов, а не побочный эффект просмотра.

Loading/error/retry/paging находятся под деревом. Первый кадр рисует не более 50
загруженных материалов; «Показать ещё» раскрывает локальные пачки по 50 без нового
bridge read. При достижении 500 показана причина ограничения и предложение уточнить
поиск. Удаление открытого материала возвращает к каталогу; фильтрация сохраняет
открытый материал.
Узкую навигацию открывает общий toggle Shell: отдельный mobile layout Материалов
и прежний лимит высоты дерева 150/180 px удалены.

VBA, документы/чаты, проекты и будущие Файлы используют ту же модель подключения;
очередь и пределы — [таблица S3b/S4](UI_MIGRATION_PLAN.md#s3b-общая-навигация-и-независимые-просмотры--proposed).

### Независимые материалы S3b.2 — In Review

Rail Материалы открывает каталог в основной Dock group. Дерево/таблица и chat card
открывают один `material` view по actor chat + document + exact URI; повторный target
активирует существующую вкладку, новая revision открывается отдельно. Header показывает
название и исходные документ/чат/версию; format viewer содержит readable/source/JSON
и свои контролы. Меню содержит download/copy-link/reload и доступные команды Catalog.
Фильтр, переключение чата или выбор другого источника не меняют сохранённый target.
Выбор rail Чат показывает conversation; вкладки материалов остаются рядом и доступны.

Ready view сохраняет свой DOM/mode/scroll на возврате, move и restore текущего окна.
Loading отменяется при hide; поздний lease закрывается; ошибка показывает retry.
Unknown/слишком большой формат имеет объяснение и доступ к оригиналу. Текст читается
по 32 000 chars (последние 16 страниц), full readable ≤512 000, image preview ≤8 MiB;
PDF сохраняет имеющиеся page/thumbnail limits. Не более шести material views.
Download использует streaming save при поддержке browser API; fallback ≤8 MiB с
явной причиной отказа. Восстановление после перезапуска возвращает target, но пока
не mode/search/scroll специализированного viewer.

S3b.3a вынес live HTML preview в Browser; S3b.3b открывает сохранённые HTML-проекты
в адресных вкладках. Raw HTML file
пока показан инертным исходником. Library и VBA editors — S4. Эти ограничения
не заменяются дополнительными browser/chat UI. [Ревью](UI_MIGRATION_PLAN.md#s3b2-независимые-просмотры-материалов--in-review-2026-11-02).

## Сквозная навигация — предлагаемое поведение

1. Rail выбирает контекст левой навигации. Выбор leaf вызывает общую команду
   открыть/активировать view; не создаёт его копию при перемещении.
2. «+» выбирает экран в текущей группе; split right/below создаёт область с выбором.
   «Закрыть группу» закрывает только её views, не отменяет domain runs.
3. Чат → материал открывает resource identity; чат → подробности запуска передаёт
   owner/session/run/event. Inspector следует выбранному conversation; pin
   требует отдельного согласования и видимой подписи scope.
4. Закрытый view восстанавливается из навигации. Runtime и черновик не принадлежат
   Dockview JSON. Неверные сохранённые layout entries сбрасываются явно и локально.
5. При узкой ширине сначала сворачивается navigation, затем группы становятся
   вкладками. Конкретные пороги Demo не утверждены как production thresholds.
6. Материалы, библиотека, diagnostics, plugin работают при скрытом Chat View.
   Настройки доступны снизу слева; управление областями вынесено наверх.

## Запуски — In Review, 2026-11-03

Кнопки диагностики в rail и status bar открывают текущий чат и его последний
известный запуск, сбрасывая прежнюю выборку. Нажатие самой Dock-вкладки или
возврат через «Панели» сохраняет источник и выбранный элемент.
В деревьях Office/проектов/плагинов действие «Диагностика чата» открывает выбранный
источник без смены текущего composer. Верхняя строка document/project + chat —
ссылка обратно в этот exact чат; технические IDs доступны в tooltip.
Переход из ответа: «Открыть ход работы» → «История и диагностика» в Inspector
сохраняет конкретный run/step. Повторного заголовка
«Диагностика» и кнопок возврата к другим Dock-вкладкам внутри нет.
Прямой переход «Причина и детали» открывает весь exact run, а не только фильтр
«Проблемы»: сохранённая диагностика остаётся видимой, даже если отдельной строки
со статусом проблемы в журнале нет. Если recovery скрывает ошибку checkpoint,
reader показывает исходную техническую причину, а не только общий факт прерывания.
Рядом с document/chat scope находится «Все запуски»: снимает ограничение запуска,
шага или события и показывает дерево того же чата. Страницы читаются через «Ещё».
Строка группы выбирает объект и переключает раскрытие; повторное нажатие сворачивает
ветку. Стрелка меняет только раскрытие; Enter/Space повторяют действие строки.

| Выбор | Один reader рядом с деревом |
|---|---|
| Запуск | Итог, число запросов/действий; сводка запросов с исходами и результатами инструментов |
| Запрос | Запрос и ответ со временем/состоянием, действия с target и результатом; переход к полному составу запроса |
| Действие | Итог, target, результат или аргументы в общем JSON viewer |
| Событие | Время/номер, пояснение, данные или связи; тело загружается явно |

Основная группа — обмен запрос/ответ; повторная попытка является отдельным запросом.
У повтора в названии видна причина, в reader — feedback и кнопка исходного ответа
модели. API retry явно отличается от format repair/отклонённого finish и входящего
сообщения. Фильтр «Попытки и отмены» включает такие запросы. Если исходный ответ
не загружен или отсутствует, reader говорит об этом явно. В полном запросе доступны
отправленная корректировка и фактический timeout из сохранённых настроек.
Технические «шаг начат/завершён», chunks и verdicts собраны в свёрнутые служебные
группы; отдельного уровня «Модель» нет. Отсутствующая связь явно остаётся
«Без привязки…»; соседство событий не создаёт корреляцию. Обзор выбранной группы
показывает результаты сразу, без второго дерева; строки ведут к существующим
объектам. Длинный обзор открывается порциями по 30 строк. На узкой вкладке дерево
располагается над деталями, «Открыть запрос» находится в строке заголовка reader.
При загрузке область чтения сохраняет размер. Повторный вход в ту же pending
выборку не начинает чтение заново. Refresh/ошибка следующей страницы сохраняют
загруженный журнал; ошибка видна в строке состояния. Другой источник очищает reader.
Выбор, раскрытия и фильтр сохраняются при возврате из Запроса и reopen;
move/split/restore не пересоздают дерево.

## Структура запроса — production, 2026-11-02

Пользователь попросил сначала продумать переработку: компактный состав запроса,
удобное чтение сообщений как Markdown/JSON. [Макет содержимого](review/request-structure.html)
использует production tokens, NavigationTree и viewers; не копирует Shell/Dockview.
После проектирования пользователь поручил production, commit и push. Ниже — реализованная структура; макет сохранён как история решения, не второй production path.

**Одна вкладка «Запрос Q…»** из чата, Inspector или журнала. Видимый scope:
документ/проект → чат → запуск → попытка. Первый срез — singleton request view;
смена чата не подменяет открытый запрос. Если host больше не даёт доступ к его
источнику, показывается недоступность. Несколько живых запросов требуют отдельного
scoping. Правая панель Inspector сохраняет роль рабочего контекста чата.

Три задачи: **Состав / Ответ / Изменения**. В Составе — локальное оглавление слева
и один reader справа, вместо семи tabs и цепочки вложенных details. Первый выбор —
Обзор: состояние/причина, frozen settings и API usage. Число сообщений видно в оглавлении, сохранённая оценка — в группе/строках. Обзор не читает тело. Полный реестр ресурсов/доказательств доступен узлом
оглавления, конкретные связи — у сообщения/ответа через существующие readers.
«Исходник запроса» доступен при наличии точного capture. В обычном режиме (P6a)
сохранён manifest, raw bytes не сохраняются. Обзор явно показывает причину; opt-in
capture временный (до 10 минут в ограниченном буфере), перезапуск/eviction делает
его недоступным. Manifest и реконструкция не обозначаются точным wire.

| Узел / действие | Содержание |
|---|---|
| Разделы сообщений | Только записанные группы RequestComposition: инструкции и каталог, история, вызовы/результаты, ресурсы и прочие присутствующие группы. Число сообщений и ≈ токены |
| Сообщение | Номер в исходном массиве, роль, подсказка с фрагментом после чтения тела, записанная оценка. Тип и признак исторической проекции/результата — в reader. Вся строка выбирается, содержимое сразу появляется в reader |
| Порядок отправки | Другой порядок того же списка с сохранением selection; группировка не выдаётся за порядок wire |
| Параметры и формат | Точные сохранённые поля запроса; frozen settings отдельно в Обзоре. Формат нового ответа независим от истории. Native tools — отдельный узел только при наличии такого поля в запросе |
| Не отправлено | Записанные пропуски и причины; отдельно от messages и суммы отправленного контекста |
| Источники | Кратко «откуда / в каком виде отправлено», затем точные recorded facts и переход к локальному оригиналу/ресурсу. Без достраивания неизвестных связей |

Не более двух уровней: раздел → сообщение. Части составного content выбираются
в reader, не добавляют цепочку раскрытий в дереве. Смешанная инструкция остаётся
одним сообщением, пока compiler не записывает точные границы навыков/правил.
При отсутствии классификации явно показывается порядок отправки и причина.
Заголовки/числа групп доступны из metadata; тело читается при выборе сообщения,
параметров или исходника. Поиск в текстовом viewer ограничен выбранным сообщением. Общий поиск по сообщениям и фильтр роли остаются вне этого среза; группы и страницы доступны без чтения других попыток.

**Форматы выбранного content:**

- Markdown — существующий безопасный renderer полного текста.
- JSON — общий lossless viewer. JSON внутри строки разбирается только по выбору
  пользователя, с подписью «JSON в строке · в запросе string». Это представление,
  не изменение типа и не повторная проверка model protocol.
- Текст — декодированный string без Markdown; это не исходные байты JSON-конверта.
- «Точное сообщение JSON» — сохранённый JSON сообщения с role/content/tool_calls,
  точными типами/escape. Общий исходник запроса остаётся отдельным действием.

Над содержимым всегда видны область и тип, например `messages[4].content · string`;
историческая проекция и результат инструмента подписаны отдельно. Невалидный JSON
в режиме чтения не означает отказ runtime. Неполный текст не рендерится как полный
Markdown; обрезка/скрытие секретов/отсутствие данных видны. Медиа открываются lazy.
Копирование называет область: содержимое, JSON сообщения или весь запрос.

На узкой **группе Dockview**, независимо от окна: список → detail → «К составу»,
с прежними scroll/focus. На широкой — две колонки без нового drag/splitter.
Tree сохраняет общую клавиатуру, формат — selection и bounded presentation state.
Deep link сразу показывает нужное сообщение/поле и страницу.

Ревью макета: «Открыть сообщения» → Markdown/Текст; выбрать результат чтения →
JSON → меню сообщения → «Точное сообщение JSON»; меню запроса → исходник;
переключить порядок; сузить; выбрать неполную запись.
Response/diff представлены краткими синтетическими состояниями, не новым runtime.
Макет не доказывает production routes, async cleanup или performance.

После уточнения пользователя scope кнопок/меню — **вся диагностика и используемые
ею общие компоненты**, не все экраны приложения. Размещение действий:

| Уровень | Действия и место |
|---|---|
| Shell / Dockview | Раздел диагностики в rail; вкладки/закрытие/move/split/maximize принадлежат workspace. В содержимом запроса нет второй копии placement-кнопок |
| Разбор запуска | Выбор запуска, фильтр и follow рядом со списком событий; экспорт/редкие операции в одном меню этого списка |
| Запрос | Scope в шапке; точный исходник/download/refresh/export в её ActionMenu; Состав/Ответ/Изменения — общий EditorTabs, не ряд обычных кнопок |
| Сообщение | Локальный заголовок и меню с полным сообщением/источниками. Markdown/JSON/Текст — единый segmented control; он не выглядит ещё одним уровнем навигации |
| Viewer данных | Поиск/копирование/сворачивание относятся к показанным данным. Одно место для каждого действия; общий viewer сохраняет свой standalone режим |
| Лаборатория | Endpoint/сценарий и явные Запустить/Остановить рядом; скачивание отчёта у действий сценария. Открытие view не запускает сценарий |
| Приложение | Фильтры рядом с журналом; операции обслуживания — у состояния хранилища. Действия изменения данных не смешиваются с навигацией и выбором формата |

В narrow первыми сохраняются выбранный объект, основное действие и переход назад;
редкие действия остаются в том же меню, не копируются в отдельный mobile toolbar.
Popup портальный через ActionMenu: внутри viewport, без обрезки границей Dockview,
Escape возвращает фокус, смена scope/deactivate закрывает меню.

## Общая матрица состояний

При отложенной загрузке истории дерево показывает «Загрузка чатов…»; Настройки
доступны и при раскладке без Chat View. После подтверждения удаления строка чата
показывает «Удаление…» уже во время ожидания очереди. Повторное удаление и выбор
этой строки заблокированы до ответа. Строка исчезает только после ответа native;
при ошибке остаётся, причина записывается в журнал приложения.

Лента, 2026-11-03 (In Review): короткое принятое `reason` видно возле действий;
оно и `message` сохраняются после finish и повторного открытия чата. Сворачиваются
только детали действий. Пустой `message` не создаёт сменяющийся placeholder.
«Оценка модели и источники» объединяет claims и счётчики, изначально закрыта;
отдельной жёлтой карточки unknown/partial и дублирующего предупреждения над вводом
нет. Ошибка/отмена остаются видимыми; совпадающая diagnostic row заменяет второй
баннер. Штатный возврат макроса подписан «Вызов завершён», непроверенный эффект
указан внутри раскрытия и не становится verified change.

Уточнение ленты/очереди: два отдельных отправления одинакового текста после ACK
показывают два ввода. При применении очереди bubble остаётся до exact message ID
в истории; очередная пересекающаяся страница не удаляет его из загруженного окна
(cap 240 сохранён). «Черновик ответа · …» отличает текущий поток от принятого
сообщения; переход live → saved сохраняет идентичность сегмента и принятый текст.

Project/plugin Stop сразу показывает «Останавливаю запрос…». При устаревшем cursor
обновляет этот чат и повторяет отмену один раз, только для прежнего run и view.
Смена запуска, terminal state или уход из view исключают повтор; неподтверждённая
доставка показывает ошибку. «Отмена запрошена…» ещё не означает terminal cancellation.

| Состояние | Что обязан увидеть пользователь | Реальный owner / проверка |
|---|---|---|
| loading / empty | Локальная загрузка или отсутствие объектов, не success | Query owner; проверять cold/warm и пустой каталог отдельно |
| dirty / preparing / saving | Изменения ещё не подтверждены; draft не очищается заранее | Draft/resource/settings owner; reject/late receipt |
| queued / running / waiting | Фактический run/operation и доступные действия | Kernel/conversation events; без искусственных процентов |
| cancellation requested / cancelled | Запрос отмены отличается от подтверждённой остановки | Run/operation owner; не прекращать run при закрытии UI |
| failed / unavailable / unknown | Причина, сохранённый ввод, безопасное следующее действие | Exact scope; не выводить success из transport ok |
| stale / switched / disposed | Старый ответ не меняет другую вкладку | generation/revision/identity; cleanup observers/leases |
| narrow / zoom / keyboard | Доступны ввод, menu, focus и recovery закрытого вида | Browser + позднее реальный WebView2; фото с Windows |

Это source inventory всех основных экранных семейств и их перечисленных режимов,
а не утверждение, что каждый runtime-сценарий воспроизведён. Непроверенные размеры,
focus transitions, performance и host behavior остаются gates Migration Plan.

### Маршруты Browser S3b.3a — In Review

- HTML текущего чата → «Открыть просмотр» → вкладка HTML. Редактор Материалов
  показывает ссылку на просмотр вместо второй iframe-панели.
- Плагин в rail → вкладка его просмотра; выбранный чат и черновик сохраняются.
  «Чат исходников» открывает обычный Conversation view. Переходы по дереву исходных
  чатов не переключают Browser и не создают новую plugin instance.
- Inspector и Browser — отдельные вкладки: можно разместить рядом; переключатель
  инспектора содержит только Контекст/Возможности/Токены/Текущий запуск.
- Перенос/restore/переключение Office–Workspace–Материалы сохраняют iframe document
  в текущем окне. Close закрывает instance/leases; повторное открытие начинает новую
  сессию просмотра, разговор продолжает выполняться независимо.
- После смены текущего HTML source прежний live Browser показывает причину и путь
  обратно к Материалам. После холодного старта выбор источника явный.

Ограничение одного live HTML/plugin относилось к S3b.3a; S3b.3c заменил их
адресными views. Library/VBA размещены в Dockview, но пока сохраняют по одному editor owner.

### Маршруты сохранённых Browser objects S3b.3b — In Review

- Материалы: таблица/дерево/карточка чата → адресная вкладка HTML по chat/document/URI.
  Второй документ/версия открывается рядом; повторный выбор возвращает прежний view.
  Фильтр источника, смена чата и несохранённые правки редактора не подменяют его.
- «Сравнение» saved HTML/plugin release → порционный выбор второй версии → файл →
  existing TextDiff. Сравниваются сохранённые исходники, без preview data/dirty buffers.
  Большой/бинарный файл показывает причину. Ошибка preview не блокирует сравнение;
  кнопка reload по-прежнему повторяет preview. P4a baseline In Review, доработка отложена.
- «Страница / Исходник / Сравнение» переключает presentation; выбор файла и страницы текста не
  пересоздаёт iframe. Сохранённый код не зависит от live editor. Данные — снимок при
  открытии, согласно export policy. Действия редактора доступны явно через material owner.
- Меню версий материала открывает отдельный exact URI. История доступна при наличии
  Library head metadata; отсутствие metadata не выдаётся за пустую историю.
- Плагин → «Версии» → отдельный pinned release, даже для текущей публикации. Это пробная
  копия данных. Workbench/candidate и выбранный чат не переключаются. Меню версии →
  «Восстановить эту версию» с CAS guard. Успех не заменяет открытый сохранённый preview;
  конфликт показывает причину. Редактируемые исходники остаются прежними.
- Pending hide/close освобождает поздний ответ; ready hide сохраняет iframe/input.
  Reload и close/reopen начинают новый просмотр. Ошибка/лимит имеют видимую причину,
  reload и доступ к оригиналу. Метаданные и открытие экранов не запускают модель.

В 420 px / 125% те же Dock tabs и общая панель действий переносятся на строки;
Enter с placeholder вводит в содержимое, меню возвращает фокус по Escape. Результаты
и ограничения: [S3b.3b](UI_MIGRATION_PLAN.md#s3b3b-точные-сохранённые-browser-targets--in-review).


### Уточнения по фото: плагины и материалы — In Review, 2026-11-03

- Rail плагина открывает его собственную вкладку; повторный выбор возвращает её.
  Выделение следует активной Dock-вкладке. Выбор плагина не меняет текущий чат.
- В форме создания/оформления одно поле названия плагина находится сверху, каталог
  иконок раскрыт постоянно. Повторной шапки и разделителей между полями нет.
  Новый выбор иконки начинает с исходных цветов SVG; палитра показывает выбранный
  цвет. «Добавить готовый SVG» раскрывает отдельные «Название SVG» и код;
  «Добавить SVG» сохраняет и выбирает иконку, затем сворачивает ввод.
- Материалы: документ с настоящим названием → чат исходной версии HTML → проекты.
  Остальные материалы находятся в документе; подключение к текущему чату — metadata,
  не отдельная дублирующая ветка. Неизвестный source chat не угадывается.
- Одно меню «…» в строке дерева содержит подключение/исключение и удаление по прежним
  guards. Удаление из документа сохраняет подтверждение; исключение меняет лишь связь.
- «Исходник» открывает readonly CodeMirror с номерами строк и подсветкой; текущий
  редактор вызывается отдельным действием. Код заполняет оставшуюся область без
  внешней рамки/отступа, с общим фоном в обеих темах. Страницы и лимиты сохраняются.

Live HTML scoping закрыт следующим срезом, описанным в начале документа.
Независимые Library/VBA object owners и Windows qualification остаются открытыми.

## Workspace HTML versions — In Review, 2026-11-13

Browser clock → saved entries / working copy / «Состав проекта…». Save remains visible
when definition is missing; the small form takes entry first, then explicit members.
Saved entries are immutable; Apply is plugin-only. Missing files/removed entries show
their own state. No automatic live-tree restore and no chat creation during Save.

## Document checkpoint navigation — 2026-11-13

Browser working project → Save version; clock lists explicit checkpoints. Current
checkpoint has a disabled trash action with a reason. Saved entries open immutable
source; deletion shows Removed without selecting another version. Dirty editor Save
must finish before a checkpoint is created. Technical revisions remain in undo and
explicit comparison, rather than the default checkpoint picker.
