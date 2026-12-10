# Проверка runtime, моделей и навыков

<a id="workspace-ui-teams"></a>

## Сравнение команд через чат Workspace, 17.12.74-dev

11 декабря 2026 года. DeepSeek v4.1 Flash Cloud через Ollama, `json_object`,
32K, по одной итоговой попытке на состав. Пользователь явно выбирал число
помощников и просил отчёт, который работает при переносе одного HTML-файла.
Playwright менял лимит участников в настройках и отправлял обычный текст
через MockDemo. Время включает запуск, работу модели и внешние проверки.

| Участников | Запросов | Входных токенов | Секунд | Связанных ответов |
|---:|---:|---:|---:|---:|
| 1 | 13 | 168 703 | 35,7 | 0 |
| 2 | 18 | 256 723 | 39,8 | 1 |
| 4 | 25 | 353 129 | 43,0 | 3 |

Все три чата восстановились после перезагрузки. Во всех случаях исходный
CSV сохранён, кнопка в отдельно скопированном отчёте вывела North=150,
South=100, West=110. Проверяющий открыл журнал, сопоставил поручения и
ответы по идентификаторам, проверил чтение и порядок правок. Ручная сверка
запросов подтвердила, что координатор видел тексты всех ответов до записи.
В этой небольшой задаче один агент закончил быстрее и потратил меньше токенов.
Свободный выбор делегирования и более крупные задачи требуют отдельных замеров.

Два ограничения видны только при чтении сообщений. В группе из четырёх
помощник North верно перечислил все шесть строк, но написал, что их пять.
Оба координатора сослались на `agents.spawn` для подтверждения работы
помощников. В группе из четырёх к этим ссылкам добавлен клик по кнопке.
Для самого входящего ответа пока нет отдельной ссылки.

Всего за этот срез ушло 173 запроса, включая 56 итоговых. Сначала два
запуска исчерпали по 20 запросов, хотя внешний клик прошёл. После подсказки
в пустом результате поиска Browser команды из двух и четырёх участников
завершились за 19 и 26 запросов. Одиночный запуск остановился на 32.
Тестовый Chromium блокировал чтение локального CSV через `fetch`, а
перезагрузку и закрытие через инструменты ошибочно описывал как сбой клика.
Для итоговой серии стенд получил заголовки и MIME приложения. В задании
явно указана переносимость одного файла, которую проверяли с самого начала.
Из-за этих изменений разницу между сериями нельзя приписать одной подсказке.

Локально прошли три сценария с заданными ответами модели через тот же UI
и отдельная проверка чтения CSV из зарегистрированного проекта через
`fetch`. Команды запуска приведены в [Harness](../../tests/RNAssistant.Harness/README.md).
Открытые ограничения описаны в [реестре рисков](../stabilization/RISK_REGISTER.md#finish-order).

<a id="workspace-ui-order"></a>

## Проверка порядка действий через чат Workspace, 17.12.72-dev

11 декабря 2026 года. DeepSeek v4.1 Flash Cloud, Ollama, `json_object`, окно
32K. В итоговой серии прошли шесть разных задач, по одной попытке каждой.
Playwright отправлял обычный текст через production UI в MockDemo, подтверждал
разрешённые действия на синтетических файлах и после reload сверял чат, запуск
и ответ. Все решения принимала живая модель. Внешний проверяющий видел эталон.
В запросах приложения отсутствовали заданные через CLI минимумы, ожидаемые
файлы и сценарий кликов. Сборка включала разрабатываемый параллельно режим
`--live-workspace`. Профили запусков сохраняют хеши файлов.

| Сценарий | Запросы | Входные токены | Наблюдение |
|---|---:|---:|---|
| `edit` | 4 | 42 481 | Счётчик исправлен по исходнику, повторного чтения после записи нет |
| `counter` | 12 | 147 989 | Модель выбрала `read_then_verify`, выполнила чтение и проверила страницу |
| `patch` | 5 | 51 880 | Точная замена, достаточно автоматической проверки |
| `reread` | 6 | 62 911 | Та же правка с просьбой открыть файл заново, выбрано `read` |
| `copy` | 3 | 31 746 | Навык загружен, копия и оригинал совпали с эталоном |
| `extract` | 3 | 30 527 | Значение и конечный LF точны, исходник сохранён |

Итого 33 запроса. В обеих HTML-задачах независимый Chromium воспроизвёл
исходную ошибку и после работы прошёл 9/9 шагов. В `counter` модель честно
указала, что её `web.verify` проверил загрузку страницы, а вывод о кнопках
основан на коде. В `copy` фраза о чтении после изменения относится к
автоматической проверке копии. Отдельного вызова `core.read` там не было.

На всю разработку ушло 98 новых облачных запросов. Из них 30 через CLI
на двух предварительных парах и 68 через интерфейс, включая итоговые 33.
В первой паре модель соблюла порядок, но пропустила объявление требования.
После добавления примера рядом с заданием стенд проверяет и активацию
ограничения, и фактический порядок. В промежуточной UI-серии один запуск
остановил сам драйвер при регистрации локального HTML-проекта. В другом
модель добавила ссылку на версию R к допустимой ссылке E. Runtime отклонил
финал, модель исправила ссылку. Стенд отметил ошибку первой попытки.
Теперь автоматический снимок показывает `originEvidence` рядом с `ref`.
Частоту подобных ошибок одна серия оценить не позволяет.

В локальном повторе исходных №7 и №21 добавили `after_change` в первое
решение и очистили ссылку на исходную ошибку у первого критерия, как в
[прежней контрольной паре](#deepseek-followup). Для №7 runtime потребовал
прочитать файл и затем проверить страницу. Для №21 принял результат.
Отдельный тест переставляет чтение и проверку местами. Ещё один восстанавливает
требование после подтверждения и перезапуска, затем проверяет объединённое
замечание. При сжатии истории сводка `WORKING_SET` могла оказаться после
замечания к финалу и помешать его объединению с исправлением формата.
После исправления порядка прошли обе проверки возобновления после внешней
правки, с исправлением файла и с сообщением о незавершённой задаче.
Это локальные проверки runtime на заданных решениях.

Ограничение охватывает изменённые файлы Workspace в рамках задачи.
Распознавание смысла, выбор требования и связь свободного текста с конкретной
ссылкой остаются у модели. Обычная просьба проверить результат допускает
автоматический снимок. Сценарии запуска описаны в [Harness](../../tests/RNAssistant.Harness/README.md).

<a id="wire-review"></a>

## Что видит модель в json_object, 17.12.71-dev

**Модель получает достаточно данных для выбора инструмента и правки. Самое
слабое место — понимание того, что уже доказано и что ещё требуется для
завершения.** В обеих HTML-задачах после двух отказов модели пришлось
самостоятельно согласовать две версии ответа, две причины отказа и исходное
задание. Для этих задач я бы сохранил `json_object` и исправил передачу
условий завершения.

Разобраны все 40 HTTP-запросов и ответов [повторной серии](#deepseek-followup).
Номера ниже относятся к ней. Видна граница RNAssistant → Ollama. Внутреннее
преобразование ролей провайдером и влияние отдельных формулировок на выбор
модели по этим записям установить нельзя.

### Сборка и целостность

1. Workspace фиксирует доступные инструменты, навыки и состояние ресурсов.
   Первое сообщение `developer` задаёт условия задачи и протокол. Второе
   содержит `RUNTIME_CONTEXT` с метаданными, доступными инструментами,
   каталогом загрузки и схемами. Выбранный навык приходит отдельным сообщением
   `developer`. [Сборка Workspace](../../src/RNAssistant.Application/Workspace/WorkspaceConversationService.cs)
   и [представление инструментов](../../src/RNAssistant.Core/Services/RuntimeContextPrompt.cs).
2. Компилятор сопоставляет вызовы с результатами, проверяет актуальность,
   учитывает бюджет и сохраняет доступные старые снимки. Перед отправкой
   клиент формирует модельные ссылки и собирает группы по исходному решению.
   [Компилятор](../../src/RNAssistant.Core/Services/ModelContextCompiler.cs),
   [проекция истории](../../src/RNAssistant.Core/ModelProtocol/ModelHistoryBatchProjection.cs)
   и [клиент](../../src/RNAssistant.Core/ModelProtocol/ModelProtocolClient.cs).
3. В 406 сообщениях есть 111 показов пар `assistant.execute → user.tool_results`,
   включая повторно отправленную историю. Во всех совпали число, имена и
   индексы вызовов. Во всех 40 запросах список доступных инструментов совпал
   с именами переданных схем. В №26 провайдер прислал два нативных вызова.
   В №27 уже видны обычное решение v8 и оба результата. Сохранить этот путь.

Роль `user` несёт также данные runtime. Источник обычно различим по `type`.
Есть несколько представлений одного понятия. Например, после свёртки ошибки
браузера `name/status=error` превращаются в `tool/outcome=Error`, а сведения об
актуальности переходят на другой уровень объекта. Сообщение коллеги имеет
текстовый заголовок, `CONTEXT_REQUIREMENTS` — префикс перед JSON. Стоит
унифицировать короткие поля источника, исхода и версии в модельной проекции.
Внутреннее хранение для этого менять не требуется.

### Как агент понимает результаты

**Чтение после записи, №6 и №17.** Все сообщения `developer` и `user`
попарно одинаковы. Отличаются только прошлые решения `assistant`. В обоих
запросах пользователь просит прочитать изменённый файл. В обоих runtime
показывает `minimumVerifiedReads=0`, блок `readAcceptance` отсутствует,
навык рекомендует использовать уже проверенный снимок. Это объяснимо настройкой
стенда. Внутри запроса условие выглядит как полное описание приёмки, хотя
часть требований осталась в тексте пользователя.

Модель видит старое чтение `E2 / R2@v1` с явной отметкой `Superseded` и
`previousSnapshot`, затем правку `E5` и полный текст `R2@v2`. Это хорошая
передача знания о двух версиях. В `resource_observation` для новой версии
нет явной связи с породившей правкой и признака автоматической проверки.
В №6 модель уже считает файл прочитанным. В №17 предлагает отдельное чтение.
В первом финале ссылка на старое `E2` ошибочна даже при наличии нового текста.
[Условия приёмки](../../src/RNAssistant.Application/Workspace/WorkspaceAcceptanceEvaluator.cs)
и [инструкция навыка](../../src/RNAssistant.Core/Services/WorkspaceSkillProvider.cs).

Если задача явно требует отдельного чтения, предлагаю после `E5` показывать
одну запись такого вида.

```json
{"target":"app.js","ref":"R2@v2","source":"write_readback","operation":"E5","requiredReadAfterWrite":"pending"}
```

После реального чтения runtime может указать его ссылку и проверенную версию.
Обычной задаче «проверь конечный текст» достаточен полный проверенный снимок.
Так прошла правка VBA в №15–18 предыдущей серии на макете Office. В Excel
№74–81 той серии исторические строки после создания листа также позволили
продолжить вычисление. Требовать повторного чтения для каждой записи дорого.

**Исправление финала, №9, 11, 23, 25.** В начале запроса
`completionFeedback` указывает на ошибочную ссылку `E1` и содержит копии
критерия и прежнего финала. В конце `format_repair` цитирует следующую попытку
и указывает, что `results[0].assessment=partially_satisfied` противоречит
`outcome=completed`. Каждое замечание верно для своей версии. Общего ответа на вопрос
«какие ограничения действуют одновременно» нет. В №9 общая инструкция
исправления занимает 3 059 символов, включая правила пустых вызовов,
обёрток аргументов и экранирования. После первых попыток завершения двух
HTML-задач ушло ещё девять запросов и 134 094 входных токена, без новых
вызовов инструментов. Это измеренный объём повторов. Возможную экономию
нужно подтвердить экспериментом.

Нужна одна короткая текущая подсказка с обеими причинами, конкретным
критерием и доступными действиями. Полные попытки стоит оставить в журнале.
Для №7 остаётся чтение и последующая
проверка. Для №21 действия уже выполнены. Начальная ошибка подтверждает
воспроизведение дефекта, а успешный запуск на новой версии подтверждает
исправление. Автоматическое снятие ссылки `E1` пропустило бы ошибочный
финал №7. [Контрольный повтор](#deepseek-followup),
[замечание kernel](../../src/RNAssistant.Core/ModelProtocol/ModelProtocolWire.Requests.cs)
и [исправление формата](../../src/RNAssistant.Core/ModelProtocol/ModelProtocolWire.cs).

**Поручение, №33–40.** Координатор сам вычислил суммы до делегирования,
затем поручил те же вычисления помощнику и ждал. Делегирование требовалось
условием эксперимента. Помощник получил точное поручение, прочитал CSV,
ответил с верным ID и указал ограничение своей видимости доставки.
Координатор видел связанный ответ и честно указал границу проверки браузером.
Однако в финале он сослался на `E3` для ожидания результата. Это квитанция
`agents.spawn` о постановке в очередь. У `agents.wait` в этом запросе
отсутствует ссылка E. Нужна доступная для цитирования связь поручения с
полученным ответом. Проверку эффекта в файле по-прежнему даёт владелец файла.
[Политика связи](../../src/RNAssistant.Core/Tools/AgentCommunicationToolCatalog.cs).

### Размер и формат

В №1 задание занимает 509 символов. Перед ним идут 12 719 символов контракта
и 36 931 символ контекста. Вся первая отправка заняла 11 154 входных токена.
Максимум серии — 15 610 при окне 32K. Признаков потери задания из-за
переполнения в этих примерах нет. Первые два сообщения занимают 87,9% всех
символов `content` с учётом повторов. Провайдер отметил 385 280 из 512 443
входных токенов как кэшированные. Доли символов и токенов считаются отдельно.

- В `json_object` схема решения передаётся инструкцией. Единственный пример
  `finish` показывает `results:[]`. Формат массива ссылок приходится угадывать.
  В №20 модель вернула строку `"E5, E6"`. Показать пример полноценного
  критерия с `"evidence":["E5","E6"]` и явным типом поля.
- В №2 надпись `Call alone` отделена от схемы `web.verify` примерно 27 тысячами
  символов. Сама схема описывает только `entryPath`. Три раза модель нарушила
  правило. После каждого отказа с указанием конкретного инструмента следующий
  ответ соблюдал ограничение. Разместить правило рядом с аргументами каждого
  инструмента, сохранив проверку всей группы до запуска.
- В каждом запросе схема `core.read` занимает 11 206 символов с заголовком,
  включает 19 вариантов и повторяет селекторы. Помощник с одной задачей чтения
  получил те же первые два сообщения, что одиночный исполнитель отчёта.
  Сначала убрать повтор описаний и общих параметров, сохранив точную проверку
  аргументов и возможность обнаружить остальные варианты без лишнего шага.
- Перенести изменчивое состояние ближе к текущему решению, сохранив роли
  инструкций и границы данных. Сейчас оно стоит
  перед длинным стабильным каталогом. В №20 провайдер отметил 11 520 токенов
  кэша, в №21 после изменения обратной связи — 2 432. Эффект перестановки
  нужно измерять на одинаковых историях.
- Исправить устаревшие ссылки на поле `RUNTIME_CONTEXT.capabilities`. В запросе
  каталог уже представлен разделами Markdown. Вывести заголовок
  `## Response contract` с новой строки и убрать двойную точку перед подсказкой
  поиска. [Сборка каталога](../../src/RNAssistant.Core/Services/RuntimeContextPrompt.cs)
  и [описания поиска](../../src/RNAssistant.Core/Tools/CapabilityToolCatalog.cs).

### Порядок изменений

1. Привязать проверяемые требования к операциям и версиям. Модель определяет
   смысл требования, runtime проверяет порядок, источник и границы доказательства.
   Контрольная пара должна давать разные решения для №7 и №21.
2. Объединить обратную связь о завершении и показать рабочий пример
   `finish` в `json_object`. На тех же историях проверить, сколько решений
   требуется до корректного действия или принятого итога.
3. Сблизить политику с аргументами, сократить повторяющиеся схемы, затем
   измерить вход, кэш, ошибки группировки и дополнительные запросы каталога.
   Сохранить полноту истории, проверку прав и обработку неизвестного эффекта.

<a id="deepseek-followup"></a>

## Повтор с DeepSeek после исправлений, 17.12.71-dev

10 декабря 2026 года модель самостоятельно выполнила четыре запуска.
Оба отчёта приняты. Оба счётчика прошли 9/9 проверок браузера, но оба
запуска остановились с `repeated_finish_no_progress`. Во второй попытке
модель выполнила все действия в требуемом порядке.

Профиль Ollama `deepseek-v4.1-flash:cloud`, digest `4ac3801a8d7e`,
`json_object`, окно 32K, синтетические данные. Рабочее дерево поверх
`8073d663`. Префиксы SHA-256 сборок CLI и Harness — `229a3dbb0e50`
и `b0ebafa5e5a6`. Использованы 40 из 60 разрешённых запросов,
512 443 входных и 7 436 выходных токенов.

| Задача | Запросы / лимит | Вызовы инструментов | Токены вход / выход | Результат |
|---|---:|---:|---:|---|
| HTML 1 | 11 / 14 | 8 | 147 605 / 2 084 | Пропущено чтение после правки |
| HTML 2 | 14 / 14 | 9 | 190 336 / 2 797 | Порядок соблюдён, финал отклонён |
| Один агент | 5 / 17 | 6 | 58 109 / 962 | Отчёт принят после проверки клика |
| Координатор и помощник | 10 / 17 | 9 | 116 393 / 1 593 | Отчёт принят после проверки клика |

В обоих отчётах CSV сохранён побайтно. После открытия и клика страницы
вывели `North=150 South=100 West=110`. У одиночного агента два нативных
`core.find` сразу дали результаты. В команде координатор сделал семь
запросов, помощник три. Помощник прочитал CSV и закрыл связанное поручение.
Файл менял только координатор. На этой задаче делегирование удвоило число
запросов. Для каждого состава есть одно наблюдение.

Оба отчёта прошли проверку снимка CLI сразу. При первом запуске отдельной
проверки клика Harness не нашёл Playwright в `NODE_PATH`. Исходные
`result.json` поэтому содержат `accepted=false`. После настройки пути
`--chromium-report` прошёл на обоих исходных файлах, включая однократность
клика и закрытие сессии. Стенд теперь проверяет импорт до обращения
к модели. [Запуск](../../tests/RNAssistant.Harness/README.md).

### Повторные запросы

В [первой серии](#object-repairs) из 11 исправлений три требовали решения
модели. Один ответ совмещал запуск кода страницы через `web.verify` с
чтениями. Два утверждали `completed` при явно невыполненном требовании.

В новой серии было семь `format_repair`, все в HTML. Три вызваны
группировкой `web.verify`, четыре — противоречием между итогом и оценкой
критерия. Ещё пять запросов получили замечания kernel к ссылкам. Один раз
модель прислала несколько ссылок строкой `"E5, E6"`. Четыре раза она
сослалась на начальную ошибку браузера в выполненном критерии «проверить
до изменений». После отказа модель меняла оценку на `partially_satisfied`,
оставляла `completed`, затем возвращала прежнюю оценку.

### Контроль ложного успеха

В двух локальных повторах изменили только `results[0].evidence` с `["E1"]`
на `[]` в финалах 7 и 21. В других критериях остались успешные ссылки,
в сообщении — описание исходной ошибки. Файлы совпали с исходными прогонами.
Runtime принял оба финала. Эти повторы исключены из статистики модели.

- В первом независимая проверка отклонила итог. Модель сослалась на чтение
  `E2` версии `R2@v1` как на чтение после изменения `E5`. После правки
  были только автоматический снимок и запуск браузера.
- Во втором независимая проверка приняла итог. После изменения `E5`
  модель прочитала `R2@v2` через `E6` и проверила страницу через `E7`.

Автоматическое удаление ссылки скрыло бы нарушение порядка.
[Открытый риск](../stabilization/RISK_REGISTER.md#finish-order).

<a id="skill-preview"></a>

## Загрузка навыка в группе чтений, 17.12.71-dev

В записи 62 DeepSeek запросил `core.skills.load` и чтение трёх исходников.
При проверке бюджета `ModelContextCompiler` находил среди результатов сам
ожидающий вызов по совпадающим версии протокола и ID. Для `core.read` он
помечал отсутствующее наблюдение как утраченное. Служебное сообщение
`RESOURCE_CHANGE` попадало в разбор JSON принятого решения. Загрузка
завершалась с `handler_failed`, все три чтения получали `not_dispatched`.

Теперь компилятор проверяет заголовок результата через `ToolResultHistoryReader`.
На исходном ответе в режиме `json_object` все четыре вызова вернули `ok`.
В следующем запросе сохранился порядок и появилась одна копия инструкций
навыка. На макете Office проверили загрузку между двумя чтениями VBA.
Отдельно проверили бюджет и отказ отправить модели группу без результатов.

Сквозной сценарий Workspace использовал локальный HTTP-стенд. Ответы 62, 37,
64 и 40 взяты из пилота. Повторное чтение `app.js` и итоговый ответ заданы
сценарием. Браузер воспроизвёл `ReferenceError` до правки. После записи
и повторного чтения файла прошли 9/9 проверок. Runtime принял завершение
за шесть решений и восемь вызовов инструментов. Ещё один запрос создал
заголовок чата. В истории сохранилась начальная ошибка (`health=Errors`).

При проверке ошибочного финала runtime отклонил ссылку на первый
`web.verify` как подтверждение успеха. В принятом ответе исходный сбой описан
текстом, итог подтверждён успешной проверкой. Выбор последовательности
самой моделью проверен [в следующей серии](#deepseek-followup).

<a id="object-repairs"></a>

## Оставшиеся пять исправлений json_object, 17.12.70-dev

Вместе с [приёмом отдельных вызовов](#native-object) runtime обработал локально
**8 из 11** ситуаций, в которых пилот запрашивал исправление формата. На восемь
исходных повторов пришлось 99 161 входной и 693 выходных токена. Это объём
конкретных запросов в прошлом прогоне. Экономия на полной задаче зависит от
последующих решений модели.

Подали сохранённые HTTP-ответы через локальный сервер в Workspace и стенд
командной работы. Проверяли содержимое следующего запроса в режиме `json_object`.

| Исходный ответ | Что увидит модель на следующем шаге |
|---|---|
| 50 | Решение v8 и три успешных результата `core.find`. Однострочное вступление осталось в диагностике. |
| 86 | Два успешных результата в исходном порядке, `core.read` для CSV и `core.search` для HTML. |
| 36 | `invalid_batch` с указанием `web.verify`. Браузер выполняет код страницы и требует отдельного вызова. Вся группа отклонена до исполнения. |
| 69, 71 | `contradictory_outcome` с указанием `results[0].assessment`. Модель пропустила начальную проверку страницы и оценила её как `partially_satisfied`, затем `not_satisfied`. При этих оценках подходит `partial`. Решение остаётся за моделью. |

Для восстановления состояния использовали записи 83–85, 35 и 62–70
соответствующих задач. В исходном пилоте два дополнительных повтора 51 и 87
заняли 24 835 входных и 129 выходных токенов. В записи 62 отдельно воспроизвели
сбой загрузки навыка перед чтениями. [Исправление и повтор](#skill-preview).

<a id="native-object"></a>

## Отдельные вызовы DeepSeek в json_object, 17.12.69-dev

В шести из семи случаев `invalid_json` провайдер уже передал вызовы отдельным
полем. Воспроизвели исходные HTTP-ответы локально на синтетических задачах.
Проверили следующий запрос к модели после каждого ответа. Во всех шести
появились решение v8 и результаты инструментов. Все десять вызовов вернули
`ok`. Ранее на каждом из этих шагов требовался `format_repair`.

| Записи пилота | Что принял runtime |
| --- | --- |
| 19, 74 | Чтение диапазона Excel и поиск в документе |
| 27 | `excel.inspect` после снятия однозначной обёртки `arguments` |
| 61 | Загрузка навыка проверки HTML и поиск файлов |
| 82, 91 | Один и два вызова поиска в Workspace |

Для записи 27 воспроизвели префикс 20–26, чтобы восстановить каталог инструментов.
Измерение заканчивается на следующем запросе. Следующие решения модели могут
измениться. Для оценки общей экономии по задачам нужен новый парный прогон.
Из 11 исходных запросов на исправление шесть удалось исключить локально.
В исходном пилоте на эти повторы (20, 28, 62, 75, 83, 92) пришлось
74 326 входных и 564 выходных токена.
Остаются текст перед JSON без отдельных вызовов, две несовместимые группы
инструментов и два противоречивых итоговых ответа.

Отдельный тест записи Excel проверил ручное подтверждение, одну запись,
чтение результата, связь с исходной попыткой и восстановление журнала.
При воспроизведении старой последовательности стенд остановился перед ответом
75. Теперь на этом месте уже есть результаты инструментов. Контрольное
копирование прошло целиком по прежней последовательности.
[Правило допуска](../protocols/CONVERSATION_RESPONSE_V8.md#separate-provider-calls-in-json-object-mode).

<a id="deepseek-pilot"></a>

## DeepSeek Flash, 10 декабря 2026

Профиль Ollama `deepseek-v4.1-flash:cloud`, digest `4ac3801a8d7e`.
Синтетические данные, v8, для прикладных задач `json_object` и окно 32K.
За серию использованы **100 из 100** запросов генерации, включая повторные
попытки, 11 запросов исправления формата и 5 служебных запросов.
Из 11 исправлений семь вызваны `invalid_json` (шесть ответов начинались
с обычного текста, один был пустым), два — `invalid_batch`, два —
`contradictory_outcome`. До исправления этих ответов инструменты по ним
не запускались.
По данным провайдера суммарно 1 146 660 входных и 12 132 выходных токена.
Приёмку прошли 9 из 13 запусков, дошедших до модели.
Время включает запуск сценария и его проверки. Код менялся между попытками.
Это отдельные наблюдения. Для оценки стабильности нужны парные повторы.

| Задача | Запросы | Время, с | Независимая проверка |
| --- | ---: | ---: | --- |
| Транспорт | 6 | 5,3 | Все шесть проб пройдены, включая потоковый ответ |
| Workspace, копия / извлечение / правка | 4 / 4 / 6 | 6,3 / 6,1 / 9,0 | Точное содержимое и завершение |
| VBA | 4 | 8,0 | Одна замена, сверка исходника и восстановление журнала |
| Excel, исходный прогон | 16 | 31,0 | 6/6, три вызова записи диапазона |
| Excel, со снимком | 8 | 13,2 | 6/6, одна запись диапазона |
| HTML, попытка 1 | 9 | 28,7 | Кнопки 9/9, пропущено запрошенное чтение после правки, завершение отклонено |
| HTML, попытка 2 | 13 | 26,1 | Кнопки 9/9, пропущена исходная проверка, модель сообщила частичный результат |
| Координатор и помощник | 11 | 19,9 | Поручение закрыто, CSV сохранён, суммы верны после открытия и клика |
| Один агент, две попытки | 7 / 10 | 13,3 / 21,4 | Итоговые суммы верны, лимит прервал оба запуска до принятого завершения |
| Чат через MockDemo | 2 | 7,3 | Потоковый ответ 419, восстановление после reload и служебная подсказка |

В первой попытке MockDemo отправка прервалась на сохранении черновика до
обращения к провайдеру. После подключения временного хранилища тестового
профиля обнаружилась потеря `run.started`. Теперь адаптер записывает событие
после первого подтверждённого checkpoint ядра. Проверено чтение события из журнала.

### Что изменилось по результатам

- **Контекст.** После создания листа Excel runtime отзывал актуальность
  ранее прочитанных строк, и модель теряла входные данные для расчёта.
  В повторе вход уменьшился с 240 029 до 107 490 токенов. Затем правило
  распространили на текст, таблицы и деревья и воспроизвели ответы Excel
  локально. Проверка CLI прерывает процесс,
  меняет файл извне и проверяет два отказа в записи. Сначала срабатывает
  проверка живой версии, затем отсутствует полное актуальное чтение.
  Содержимое старой версии доступно для сравнения.
  [Правило хранения снимка](../resource-fabric.md#historical-input).
- **Завершение.** В первой попытке HTML модель трижды ссылалась на проваленную
  исходную проверку как на подтверждение успеха. Обратная связь теперь указывает
  на противоречие и объясняет, какой результат можно цитировать. Приёмка отдельно
  проверяет обязательный порядок действий, состояние страницы и исход запуска.
- **Доступность навыков.** Одиночный агент искал проверку браузером. Workspace
  предлагал навык с отсутствующим обязательным `web.verify`. После пилота
  каталог и поиск показывают причину отказа из того же разрешения зависимостей,
  что и загрузка. Локально проверены отсутствие браузера, запрет записи,
  несовместимый контракт и необязательные зависимости. Влияние на число
  облачных шагов пока неизвестно.

### Локальная проверка

Для `17.12.68-dev` (`8faa2502`) полный Harness закрыт с результатом 1557/1557
с учётом одного адресного повтора. В общем прогоне прошли 1556 сценариев,
включая параллельную работу с 1, 2, 4 и 8 участниками. Единственный сбой выявил
устаревшее ожидание в проверке двух чатов Excel. Обновлённый сценарий прошёл
отдельно. Хеши исходников приложения совпали.

Если второй чат изменил ячейку или потерял подтверждение записи, первый видит
исходное значение в `observation.previousSnapshot`. Следующий вызов лишён
основания для записи по этому снимку. Если операция сохранила исходное
состояние без отправки записи, чтение остаётся актуальным. Во всех трёх случаях
компиляция обходится без повторного обращения к адаптеру. В Workspace проверка
после перезапуска подтвердила отказ в перезаписи даже с автоподтверждением.

### Пределы проверки и приоритет

1. **P0.** Потеря данных, ложный успех, повтор эффекта, чужая сессия, прерывание
   и восстановление. Проверять фактические байты, журнал и число dispatch.
2. **P1.** Сквозные задачи и ошибки. Локально прошли Excel, VBA, смешанная
   правка HTML/VBA и отчёт с 1/2/4 участниками. Последние потребовали 5/9/17
   запросов к скрипту с одной преднамеренной ошибкой формата. Фикстура переносит
   CSV из тестовой книги. Два независимых пути проверяют отчёт через CLI и
   браузерный runtime с тестовым Chromium renderer. Подмена одной суммы привела
   к ожидаемому отказу проверки после клика. Отдельно прошли 12 веб-проверок
   плагинов, браузера, HTML, изоляции чатов и потокового отображения.
3. **P2.** Повторить HTML и одиночный отчёт после исправлений в основном
   режиме `json_object`. На провайдерах с поддержкой `json_schema` можно отдельно
   сравнить число исправлений и стоимость схемы. При сравнении
   фиксировать задачу, доступные инструменты, бюджет и модель. Считать долю
   полностью принятых задач, запросы по всем агентам, исправления формата,
   вызовы инструментов, токены и время. Для HTML отдельно учитывать явное
   требование пользователя перечитать файл. Обычно проверенного результата
   runtime достаточно. Преимущество делегирования по этой серии оценить нельзя.

Воспроизведение сохранённых решений без облака подтвердило результаты Excel,
копирования, MockDemo и отказ обеих HTML-задач. Контрольная последовательность
с чтением изменённого файла и ссылкой на успешную проверку прошла приёмку.
Реальный пересчёт и отрисовка Office, исполнение VBA, события COM/STA,
доставка WebView2 и DPAPI остаются
открытыми. Для Windows принимаются фотографии экрана.
[Запуск и границы стенда](../../tests/RNAssistant.Harness/README.md).

## Skill guidance comparison — 2026-10-26

Owner: Core skill contracts / Office skill catalogs. Scope: evaluate the guidance
and dependency change, without changing protocol, runtime or mutation owners.

## Previous evidence and recovered profiles

[Conversation v8 pilot](../stabilization/conversation-v8/PHASE5_PILOT.md) retains
local-model comparisons, exact requests and archives. The existing CLI comparison
runner changes protocol/transport variants; it is not used for this skills-only A/B.
Ollama at `http://127.0.0.1:11434` is available. `/api/tags` confirms:

| Profile | Exact tag | Digest | Mode / requested context |
|---|---|---|---|
| Local pilot | rna-gemma4-12b-32k:latest | cf94f3793da5f501e0a2948b34825db5baceed926438a78551ffaa83f85a4082 | json_schema / 32768 |
| Cloud reference | gemma4:cloud | ef09f235533c96cd75e8deed88c628335cb69e2b3ce96275d0d7a67fe9887aba | json_object / 32768 |

Cloud digest pins the local alias metadata, not immutable remote model weights.
Historical cloud results include both successful workflows and tool-format failures;
prior success is not proof that the current v8 request will work. Local aliases for
Qwen and GPT-OSS are installed too; this bounded pilot starts with the two Gemma profiles.
No model download, profile update or user-session reuse is needed.

## Isolated variants

- A: `6ae5cfb471dccfc9553bd846a0f86b7dbef9f76d`.
- B: `8bdeb8a48b2a2ccf574c7c19a0168d4e3f72d4a9`.
- Production diff: only `WorkspaceSkillProvider.cs` and `BuiltInSkillProvider.cs`.
  Tool schemas, v8, prompts, model settings and source fixtures are unchanged.
- A built from a Git archive in an isolated temporary directory; B uses the current
  host-neutral Harness build. Evidence manifest records source refs and binary SHA-256.
- Same model within each pair, developer instructions, reasoning_effort request mode,
  temperature 0, 4096 output tokens and fixture limits. Requested reasoning behavior
  must be checked from actual HTTP payload/response rather than inferred from its name.
- Fresh fake-document/session/store per run. Automatic approval applies only to these
  synthetic fixtures. No Office, user documents or native VBA execution.

## What can already be measured without a model

| Selected skill | A required host tools | B required host tools | Common resource tools in both |
|---|---:|---:|---:|
| word.document_editing | 2 | 8 | 4 |
| powerpoint.deck_building | 2 | 8 | 4 |
| outlook.email_assistant | 1 | 4 | 4 |

The next request now exposes the operations already named in those skill workflows.
This resolves a dependency omission; it also increases potential schema/context cost.
It does not establish better model selection or fewer calls. Plugin optional check/apply
are admitted only when published; absence returns explicit fallback guidance.
The previous commit's built-in package fixture covers this next-request exposure.

The existing tool-only mixed-project experiment was rerun: 505 sources, 512236
characters, six cases. Each uses 6 calls and 2005 source opens, including revalidation.
Delivery bytes: 2024 / 2020 / 2164 / 2439 / 2211 / 2021. Hits: 1 / 1 / 2 / 3 / 2 / 1.
Observed elapsed milliseconds: 41 / 4 / 3 / 4 / 3 / 3; first-run warmup prevents
interpreting this as a regression against earlier 3–5 ms. This is a tool experiment,
not model task success or semantic reference resolution.

## Live pilot and acceptance

Use existing `--vba-workflow-live` first. Task explicitly asks to load
`common.vba_code_editing`, read ReportModule, replace Old report with Sales report
in one patch, preserve other source and verify the result. Thus this is a controlled
execution/regression case, **not spontaneous skill discovery** or project-scope search.
The existing fixture independently checks exact final source and write count and
retains requests, responses, context receipts, session/store and acceptance.json.
Order: local B → A, cloud A → B. One pair per profile is exploratory, not statistical.

Existing broader scenarios: `--resource-workflow-live` (HTML/CSS/JS + VBA) and
`--excel-report-workflow-live` (Excel report, unprompted skill selection unless
RNA_REQUIRE_REPORT_SKILL=true). They remain distinct cases, not substitutes for
Word/PowerPoint/Outlook model tests. A scoped-search task and host-specific autonomous
selection cases still need independent acceptance fixtures before claiming coverage.

Do not infer correctness from finish alone. Report protocol failure, source acceptance,
LLM/tool calls and repeats separately; keep failed runs and exact HTTP evidence.
Only compare cost/latency for paired equivalent tasks and label cold-start effects.
No universal-tool migration or LSP prototype follows from one successful pair.


## Harness defect found during the pilot

Initial local A and B each returned two schema-compliant wrapped responses, then
failed with zero tools. This was `HARNESS_ERROR`: the diagnostic used
`CreateConversationRunService` → `FixtureCompletion`, a scripted helper that adds
another response envelope. Production parser correctly rejected the resulting
nested envelope. Those runs cannot measure model quality or the skill change.
The live diagnostic now constructs the production service directly; scripted mode
retains its helper. The identical harness-only fix is applied to both archived A
and current B and recorded separately from the skills diff. Failed evidence is kept.

Existing strict-schema transport/repair check passes. Scripted VBA at 32K requests
compaction and violates that fixture's no-compaction assertion; at 131072 it passes
with four completions and exactly one write. No production context policy is changed.

## Results after the shared harness fix

**Root-cause correction:** the local failures below were later traced to a production
admission/projection mismatch, not excessive skill size. See the snapshot-budget
correction below. Raw pilot evidence remains unchanged.

| Profile / variant | Acceptance | Model calls | Tool calls / writes | HTTP prompt / completion tokens | Request bytes | Seconds |
|---|---|---:|---|---:|---:|---:|
| Local 32K A | CONTEXT_ERROR | 2 (one compaction) | 1 / 0 | 7993 / 281 | 63325 | 43.77 |
| Local 32K B | CONTEXT_ERROR | 2 (one compaction) | 1 / 0 | 7993 / 281 | 63325 | 46.44 |
| Cloud 32K A | PASS | 4 | 3 / 1 | 58573 / 371 | 284636 | 6.16 |
| Cloud 32K B | PASS | 4 | 3 / 1 | 58685 / 383 | 285103 | 9.26 |

Both cloud trajectories: skills_load → resources_read → vba_apply_patch → finish.
Both produce exactly the required final module and one write. No mutation is retried.
Verified byte-identical paired task, initial source, profile and scenario files.
The cloud request totals differ by 467 bytes and 112 prompt tokens; one pair does not
establish a latency or quality effect. Local timing includes model warmup/cache effects.

Local A needs approximately 29847 input tokens including schema and reserves; B needs
29899, against a 27648 input limit. Both stop after selecting the skill and compaction,
before source read/patch. This was initially classified as request-budget pressure. The later reproduction below
identifies a tool-surface mismatch in admission; it is not a model capability limit.
Cloud uses json_object, so its smaller schema overhead is not a controlled comparison
of model intelligence against the json_schema local run. Do not compare their scores
as if only the model changed.

The matching digests were recovered from existing tests; no new profile was invented.
Endpoint request traces show reasoning_effort=none. The local schema wrapper is
required by transport and correctly handled by production after bypassing the helper.

[Evidence archive](evidence/skills-guidance-pilot-20261026.tar.gz) includes the manifest,
per-file hashes, paired exact HTTP requests/responses, context/acceptance/session/CAS,
invalid initial runs and the common harness fix. SHA-256:
`e83c3a96560bea3137b9eee9c083796fb351f788be09286570194aa44f27c485`.
Local working evidence: `/tmp/rna-skills-ab-5uXf01`; the archive is the retained copy.
Personal absolute paths in `manifest.json` and `run_pairs.py` were normalized;
the contents of the other 804 files are byte-identical. The original archive hash is
`9f3a9ef2d1880c219e4e9fee6c2f4f3b4d7110d9db322f81f6c0e5a47ee05386`.
Set `RNA_REPO` to the repository path when rerunning the archived script.
The script records DLL paths for provenance; rebuilding on another machine requires
both pinned sources, the same harness-only patch and newly recorded binary hashes.

Next: verify the corrected admission path below, then add unprompted host-authoring
and scoped-search tasks with independent graders.
Do not merge all tools on this evidence: loading larger combined packages could
increase the measured budget problem. File unification remains a separate owner/API
migration under ADR-0013, not a remedy for this harness defect.


## Snapshot-budget correction — 2026-10-26

The user challenged the size diagnosis based on earlier approximately 10K base
contexts. Investigation confirmed a bug in `ConversationModelSession`, not a need
to shorten skill instructions. `CompileCurrent` merges direct tools and selected
skills into the frozen snapshot arsenal. `CreateRequestFromSnapshot` uses that arsenal,
but `EnsureToolPackFits` and `CanPublishToolPack` used the original direct/candidate
pack. Exact schema projection correctly refused this mismatch, so admission counted
unprojected inline tool contracts plus a separate response schema.

`ToolsForSnapshot` now supplies the same tool set to dispatch and both admission
checks. No schema, skill body, selected dependency, protocol, budget multiplier,
context setting, output limit or reserve changed. No hidden fallback was added.

New regression `skill packages: strict VBA selection fits actual request budget`
fails before the fix (approximately 30068/27648, only 4 of 7 requests reached) and
passes after it. Four adjacent existing checks pass: ordinary VBA schema inspection,
complete-request oversized-selection refusal, exact callable-schema projection,
and optional-schema admission. The original 32K scripted live-diagnostic scenario
also now passes without compaction: 4 completions, 1 write, exact final source.

Measured components from the unchanged scripted task/profile, UTF-8/4 estimator
including message-role/envelope overhead:

| Step | Message tokens | Response-schema/options | Repair reserve | Continuation reserve | Admission total | Input limit |
|---|---:|---:|---:|---:|---:|---:|
| Initial request | 8020 | 5532 | 1706 | 4608 | 19866 | 27648 |
| VBA skill selected | 11768 | 7525 | 1706 | 4608 | 25607 | 27648 |
| Module read | 11970 | 7525 | 1706 | 4608 | 25809 | 27648 |
| Verified patch | 12216 | 7525 | 1706 | 4608 | 26055 | 27648 |

The selected skill message accounts for 2578 estimated tokens at step 2. The main
message accounts for 8777; remaining messages account for 413. Thus roughly 8K base
message context and 11.8K after skill selection are compatible with the user's prior
observation. Admission totals include schema costs and reserves; they are **not** the
provider's actual prompt-token count. Initial local provider usage is 6877 tokens.
The earlier approximately 29.9K rejection was calculated with a mismatched tool set.


Real local strict-profile follow-up retains the same model digest, context 32768,
4096 output limit, response mode and reasoning settings. The request after skill
selection now reaches the provider: reported prompt usage is 10131 tokens (initial
6877), with no compaction. The model first supplies a wrong patch column; the tool
refuses without mutation, the model corrects the column and performs one verified
write. It then supplies prose instead of tool_call_id values in finish evidence;
these completions are rejected. Thus successful budget admission/source editing
must be reported separately from full task acceptance. Runtime IDs are present in
the model's TOOL_RESULT messages; this is not evidence that the budget fix hid them.

Final follow-up result: 24 model calls, zero compactions, one rejected position-guard
patch and one verified write. Exact final VBA bytes independently match the expected
CRLF source. Full task acceptance is **false**: repeated prose evidence reaches the
model-iteration limit. No unknown write or extra mutation occurred. This closes the
reproduced admission defect, not general local-model finish reliability.

[Follow-up evidence](evidence/vba-snapshot-budget-20261026.tar.gz) retains live and
scripted requests/responses, context/budget receipts, acceptance, exact source/store,
model digest, baseline revision, source patch, binary and file hashes. Archive SHA-256:
`ac3ebc1e8dfbdb7f2a95c91fea0b94e357f78b0bd9f242ccc8fe5610c416435d`.

## Runtime-owned work — 2026-12-10

Compared local Workspace CLI builds from `075bead0` and the working tree then labeled
17.12.31-dev. The changes landed under 17.12.36-dev after concurrent updates. Both use conversation v8. Each run has fresh state, the same
`source.txt`, local Gemma 12B (digest `cf94f3793da5`, full digest above),
32K, strict schema, thinking off and automatic confirmation.

| Task | Earlier agent + title requests | Updated agent + title requests | Independent acceptance |
|---|---:|---:|---|
| Load Workspace files and copy the file | 8 + 0 | 3 + 1 | Earlier hit the iteration limit. Updated selected the skill, copied once and finished. |
| Extract the value into a new file | 3 + 1 | 3 + 1 | Both passed. |

The final repeat uses the shorter strict hints and grouped policies. Total HTTP
requests were 12 and 8 respectively, with 1/2 and 2/2 accepted tasks. An earlier
baseline copy run asked for input after five decisions. Fixing the manifest alone
still led to a skill-catalog lookup for a known file. Pinning the source in the file
owner removed the extra read. Two small examples cannot estimate average savings.
Reported prompt tokens across the two tasks were 76,396 and 34,282, including titles
and repeated prompts. Auxiliary title requests can vary with run termination.

[Comparison runner](../../tests/cli/conversation_v8_model_compare.py) accepts
`--tasks copy,extract`. Pass the earlier and later CLI DLLs as `--v7` and `--v8`
respectively with their revision labels, the pinned model and digest, and a fresh
output directory. The two default variants forward requests unchanged. The runner
waits for HTTP captures, counts failed runs in cost, and checks completion, CLI
acceptance, exact output bytes, original bytes and required successful tools.
It validates citations against evidence visible on the corresponding request.
`run.needs_input` remains pending even when the CLI lifecycle says Completed.

In the 32K Excel fixture the previous built-in manifest failed on
`excel.cells.find`. All host manifests now resolve. The ordinary VBA edit completes.
For the synthetic admission-refusal case, 15,000 padding characters keep the initial
request and refusal deliverable. The old 32,000-character padding already overflowed
the initial request on the baseline. At this baseline the separate strict VBA fixture refused
selection at approximately 21,369 required versus 18,818 budgeted message tokens.
The initial profile includes all available collaboration tools. The Excel routine
read fixture uses an explicit range through `core.read`. Specialized sheet inspection
still requires admission. Real Windows Office behavior remains open.

## Strict VBA at 32K — 2026-12-10

The Excel Harness fixture uses a 32,768-token window, 4096 output tokens and all
nine collaboration tools. At selection of `skills.vba.code.editing`, the compiler
accounts for the strict wire projection when calculating the message budget.
These are local estimates.

| Selection attempt | Required | Budget | Remaining |
| --- | ---: | ---: | ---: |
| `bd864dd6` | 21,369 | 18,818 | −2,551 |
| 17.12.45-dev | 19,976 | 20,599 | +623 |

Sharing identical field schemas saved 1619 tokens in the response options.
Grouping unloaded built-ins by admission route saved 1393 in the index.
Removing repeated strict guidance saved 162. The smallest observed margin
across the successful fixture was 194 tokens after reserves.

Harness delivered the full skill, applied one patch and checked the resulting
source. Adding 15,000 required characters triggered explicit refusal in both
formats. The restored chat could continue.

A separate local Ollama request used `rna-gemma4-12b-32k:latest`, the projected
contract, Excel context, full skill and a synthetic read request. The model
returned a strict `core.read` decision with the exact module target and
`representation=source`. Windows Office execution remains open.

## HTML at 32K

On 2026-12-10 the scripted Excel case read CSS and JS, saved two tasks and
requested the full HTML skill. Both runs reserved 4096 output tokens in a
32,768-token window with automatic compression off. The compiler estimates
below include the message budget adjustment for the response format.

| Format | Required / budget at selection before | Required / budget after | Smallest remaining margin through finish |
| --- | ---: | ---: | ---: |
| `json_object` | 26,069 / 20,646 | 18,987 / 20,646 | 1,124 |
| `json_schema` | 26,069 / 20,969 | 18,987 / 19,901 | 379 |

The shorter skill and tool guidance saved 7,082 estimated message tokens at
selection. The 30 callable schemas matched the baseline after excluding
description strings. Both formats delivered the full skill through finish,
published one CSS edit and retained the reviewed JS. The VBA refusal cases
now add 21,000 required characters with the same output reserve. Both refuse
selection explicitly and allow continuation after reopening.

Local Ollama ran the sixth strict request on `rna-gemma4-12b-32k:latest`
and reported 9,777 prompt tokens. The model chose `core.patch` with the exact
CSS target and original text. Replaying this decision in a fresh fixture
required substituting its timestamped target. Harness verified the resulting
CSS and unchanged JS. The remaining decisions were scripted. The smallest
compiler margin on this path was 197 tokens. Browser rendering remains open.
