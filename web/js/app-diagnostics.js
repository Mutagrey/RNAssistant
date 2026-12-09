function modelDiagnosticValue(source, pascal, camel, fallback) {
  source = source || {};
  return source[pascal] !== undefined ? source[pascal] : (source[camel] !== undefined ? source[camel] : fallback);
}

function formatDiagnosticDuration(value) {
  var milliseconds = Number(value || 0);
  if (milliseconds < 1000) return Math.max(0, Math.round(milliseconds)) + " мс";
  return (milliseconds / 1000).toFixed(milliseconds < 10000 ? 1 : 0) + " с";
}

var performanceDiagnostics = (function () {
  var navigation = [], model = [], bridge = [], hostPosts = [], longTasks = [];
  var nextId = 0;
  function bounded(list, entry, limit) {
    list.unshift(entry);
    if (list.length > limit) list.length = limit;
  }
  function visible() {
    return window.RNAssistantDiagnostics.isVisible() && state.diagnosticsTab === "application" &&
      $("diagnosticsAppView").value === "health";
  }
  function duration(value) { return value !== null && value !== undefined && Number.isFinite(Number(value))
    ? formatDiagnosticDuration(value) : "—"; }
  var bridgeStageLabels = { lease: "доступ к плагинам", workspace: "проект",
    load: "хранилище", state: "состояние", messages: "сообщения",
    selection: "выбор", preview: "предпросмотр", currentDocument: "текущий документ",
    hostSwitch: "смена Office host" };
  function stepSummary(entry) {
    var value = entry.value, work = value.contextPreparation || {}, parts = [];
    var causes = { ProviderRetry: "повтор запроса", FormatRepair: "исправление формата",
      CompletionRejected: "проверка завершения", PartialFinishRecheck: "уточнение результата",
      ReflectionLimit: "лимит размышлений", InputReceived: "получен ввод" };
    var effects = { Unknown: "эффект неизвестен", VerifiedChange: "изменение подтверждено",
      VerifiedNoChange: "подтверждено отсутствие изменений", ObservedAfterInput: "проверено после ввода",
      None: "без эффекта", Unreported: "нет подтверждения" };
    if (value.stepAttempt) parts.push("Попытка " + value.stepAttempt);
    if (value.attemptCause) parts.push(causes[value.attemptCause] || value.attemptCause);
    if (value.previousFailure) parts.push(value.previousFailure);
    if (work.queueMs != null) parts.push("очередь " + duration(work.queueMs));
    if (work.totalMs != null) parts.push("контекст " + duration(work.totalMs));
    if (value.firstChunkMs != null) parts.push("первые данные через " + duration(value.firstChunkMs));
    if (value.lastDataMs != null) {
      var last = entry.updatedAt - Math.max(0, value.elapsedMs - value.lastDataMs);
      parts.push("последние данные в " + new Date(last).toLocaleTimeString("ru"));
    }
    if (work.toolCount) {
      parts.push("вызовов до запроса " + work.toolCount + ", с проверкой " + duration(work.toolMs));
      if (work.readBackMs != null) parts.push("из них на контрольное чтение " + duration(work.readBackMs));
      if (work.lastMutation) parts.push(work.lastMutation + " · " + (effects[work.lastEffect] || "нет подтверждения"));
      parts.push("запись результатов " + duration(work.journalMs));
    }
    return parts.join(" · ");
  }
  function activitySummary(chatId, runId, stepId) {
    if (!chatId || !runId) return "";
    var entry = model.find(function (item) {
      var value = item.value;
      return value.chatId === chatId && value.runId === runId && value.stepId && (!stepId || value.stepId === stepId);
    });
    return entry ? stepSummary(entry) : "";
  }
  function render() {
    if (!visible()) return;
    var root = $("performanceDiagnosticsResults");
    if (!root) return;
    var lines = [];
    navigation.slice(0, 4).forEach(function (entry) {
      var age = duration(Date.now() - entry.startedMs);
      var part = entry.phase === "waiting" ? "ожидание bridge " + age + " (с " + entry.at + ")" :
        entry.phase === "queued" ? "в очереди " + age + " (с " + entry.at + ")" :
        entry.phase === "skipped" ? "заменено новым переключением" :
        entry.phase === "failed" ? "ошибка после " + duration(entry.queueMs + entry.bridgeMs) :
        "очередь " + duration(entry.queueMs) + ", bridge " + duration(entry.bridgeMs) +
          ", рендер " + duration(entry.renderMs) + ", сообщений " + entry.messages;
      lines.push("Чат · " + entry.kind + ": " + part);
    });
    bridge.slice(0, 4).forEach(function (entry) {
      lines.push("Bridge · " + entry.operation + ": работа " + duration(entry.handleMs) +
        ", JSON " + duration(entry.serializeMs) + ", ответ " + Math.round(entry.responseChars / 1024) + " КБ");
      if (Array.isArray(entry.stages) && entry.stages.length) {
        var stages = entry.stages.slice(0, 8).map(function (stage) {
          var name = Object.prototype.hasOwnProperty.call(bridgeStageLabels, stage.name)
            ? bridgeStageLabels[stage.name] : String(stage.name || "этап");
          return name + " " + duration(stage.elapsedMs);
        });
        var covered = entry.stages.reduce(function (sum, stage) {
          var elapsed = Number(stage.elapsedMs);
          return sum + (Number.isFinite(elapsed) && elapsed >= 0 ? elapsed : 0);
        }, 0);
        if (entry.handleMs - covered >= 100) stages.push("прочее " + duration(entry.handleMs - covered));
        lines.push("  Этапы: " + stages.join(", "));
      }
    });
    hostPosts.slice(0, 2).forEach(function (entry) {
      lines.push("Office UI → WebView: " + duration(entry.elapsedMs) +
        ", сообщение " + Math.round(entry.responseChars / 1024) + " КБ");
    });
    model.slice(0, 4).forEach(function (entry) {
      var value = entry.value, phase = String(value.phase || "");
      var stage = phase === "preparing" ? "подготовка HTTP" : phase === "sending" ? "ожидание заголовков" :
        phase === "headers" ? "ожидание данных" : phase === "first_chunk" ? "получение ответа" :
        phase === "persisting" ? "сохранение ответа" :
        phase === "completed" ? "завершён" : phase === "cancelled" ? "отменён" : "ошибка";
      var summary = "подготовка " + duration(value.preparationMs) +
        ", заголовки " + (value.responseHeadersMs == null || value.preparationMs == null ? "—" :
          duration(value.responseHeadersMs - value.preparationMs)) +
        ", первые данные " + (value.firstChunkMs == null || value.responseHeadersMs == null ? "—" :
          duration(value.firstChunkMs - value.responseHeadersMs)) +
        ", всего " + duration(value.totalMs == null ? value.elapsedMs : value.totalMs);
      lines.push("Модель · " + String(value.requestId || "?").slice(0, 12) + ": " + stage +
        " (" + summary + ")" + (value.statusCode == null ? "" : ", HTTP " + value.statusCode) +
        (value.requestBytes == null ? "" : ", запрос " + Math.round(value.requestBytes / 1024) + " КБ") +
        (value.failureKind ? ", " + String(value.failureKind).slice(0, 40) : "") +
        (value.error ? ", " + String(value.error).replace(/[\r\n]+/g, " ").slice(0, 160) : "") +
        (phase === "completed" || phase === "failed" || phase === "cancelled" ? "" :
          ", в этапе " + duration(Date.now() - entry.enteredAt)));
      var details = stepSummary(entry);
      if (details) lines.push("  " + details);
      var context = value.contextPreparation;
      if (context) lines.push("  Формирование запроса: всего " + duration(context.totalMs) +
        ", ресурсы " + duration(context.authorityMs) + ", настройка " + duration(context.setupMs) +
        ", контекст " + duration(context.compileMs) + ", запись " + duration(context.traceMs));
    });
    longTasks.slice(0, 2).forEach(function (entry) {
      lines.push("Интерфейс · долгая задача: " + duration(entry.durationMs) + " (" + entry.at + ")");
    });
    root.textContent = lines.length ? lines.join("\n") : "Пока нет измерений.";
  }
  function beginNavigation(kind) {
    var entry = { id: ++nextId, kind: kind, phase: "queued",
      startedMs: Date.now(), at: new Date().toLocaleTimeString("ru") };
    bounded(navigation, entry, 12); render(); return entry.id;
  }
  function updateNavigation(id, values) {
    var entry = navigation.find(function (item) { return item.id === id; });
    if (!entry) return;
    Object.assign(entry, values); render();
  }
  function recordModel(value) {
    if (!value || !value.requestId) return;
    var index = model.findIndex(function (entry) { return entry.value.requestId === value.requestId; });
    var now = Date.now(), enteredAt = now;
    if (index >= 0) {
      var previous = model[index].value;
      if (previous.phase === value.phase) enteredAt = model[index].enteredAt;
      if (["completed", "cancelled", "failed"].includes(previous.phase) || previous.elapsedMs > value.elapsedMs) return;
      value = Object.assign({}, model.splice(index, 1)[0].value, value);
    }
    bounded(model, { value: value, updatedAt: now, enteredAt: enteredAt }, 12);
    var inspector = window.RNAssistantChatInspector;
    if (inspector && inspector.refreshTiming) inspector.refreshTiming();
    render();
  }
  function recordBridge(value) { if (value) { bounded(bridge, value, 12); render(); } }
  function recordHostPost(value) { if (value) { bounded(hostPosts, value, 8); render(); } }
  function recordLongTask(value) {
    bounded(longTasks, { durationMs: value.duration, at: new Date().toLocaleTimeString("ru") }, 8);
    render();
  }
  function observeLongTasks() {
    if (typeof PerformanceObserver !== "function") return;
    try {
      var observer = new PerformanceObserver(function (list) {
        list.getEntries().forEach(function (entry) { if (entry.duration >= 100) recordLongTask(entry); });
      });
      observer.observe({ entryTypes: ["longtask"] });
    } catch (_) { /* Older WebView2 may not expose long tasks. */ }
  }
  return { beginNavigation: beginNavigation, updateNavigation: updateNavigation,
    activitySummary: activitySummary, recordModel: recordModel, recordBridge: recordBridge, recordHostPost: recordHostPost,
    observeLongTasks: observeLongTasks, render: render };
})();
window.RNAssistantPerformanceDiagnostics = performanceDiagnostics;

function appendDiagnosticMetric(root, label, value) {
  if (value === null || value === undefined || value === "") return;
  var item = document.createElement("div");
  var name = document.createElement("span");
  var metric = document.createElement("strong");
  name.textContent = label;
  metric.textContent = value;
  item.appendChild(name);
  item.appendChild(metric);
  root.appendChild(item);
}

var lastCasHealthReport = null;

function formatStorageBytes(value) {
  var bytes = Number(value || 0);
  if (bytes < 1024) return Math.max(0, Math.round(bytes)) + " B";
  if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + " KB";
  if (bytes < 1024 * 1024 * 1024) return (bytes / (1024 * 1024)).toFixed(1) + " MB";
  return (bytes / (1024 * 1024 * 1024)).toFixed(2) + " GB";
}

function shortCasHash(value) {
  value = String(value || "");
  return value.length > 16 ? value.slice(0, 12) + "…" + value.slice(-4) : value;
}

function renderCasHealthReport(report, actionMessage) {
  var root = $("casHealthResults");
  var collect = $("collectCasButton");
  if (!root) return;
  lastCasHealthReport = report || null;
  root.replaceChildren();

  var complete = !!modelDiagnosticValue(report, "ReachabilityComplete", "reachabilityComplete", false);
  var missing = Number(modelDiagnosticValue(report, "MissingBlobCount", "missingBlobCount", 0) || 0);
  var corrupt = Number(modelDiagnosticValue(report, "CorruptBlobCount", "corruptBlobCount", 0) || 0);
  var orphan = Number(modelDiagnosticValue(report, "OrphanBlobCount", "orphanBlobCount", 0) || 0);
  var summary = document.createElement("div");
  if (!complete) {
    summary.className = "model-compatibility-summary failed";
    summary.textContent = "Проверка ссылок неполна — удаление заблокировано.";
  } else if (missing || corrupt) {
    summary.className = "model-compatibility-summary failed";
    summary.textContent = "Сохранённые данные отсутствуют или повреждены.";
  } else if (orphan) {
    summary.className = "model-compatibility-summary warning";
    summary.textContent = "Найдены безопасные кандидаты на очистку: " + orphan + ".";
  } else {
    summary.className = "model-compatibility-summary passed";
    summary.textContent = "Сохранённые данные и ссылки целы; неиспользуемых файлов нет.";
  }
  if (actionMessage) summary.textContent = actionMessage + " " + summary.textContent;
  root.appendChild(summary);

  var metrics = document.createElement("div");
  metrics.className = "diagnostic-metrics";
  appendDiagnosticMetric(metrics, "Чаты", String(modelDiagnosticValue(report, "ChatStreamCount", "chatStreamCount", 0)));
  appendDiagnosticMetric(metrics, "Журналы VBA", String(modelDiagnosticValue(report, "VbaJournalCount", "vbaJournalCount", 0)));
  appendDiagnosticMetric(metrics, "По ссылкам", String(modelDiagnosticValue(report, "ReferencedBlobCount", "referencedBlobCount", 0)));
  appendDiagnosticMetric(metrics, "CAS", String(modelDiagnosticValue(report, "StoredBlobCount", "storedBlobCount", 0)) + " · " +
    formatStorageBytes(modelDiagnosticValue(report, "StoredByteLength", "storedByteLength", 0)));
  appendDiagnosticMetric(metrics, "Нет / повреждено", missing + " / " + corrupt);
  appendDiagnosticMetric(metrics, "Без ссылок", orphan + " · " +
    formatStorageBytes(modelDiagnosticValue(report, "OrphanStoredByteLength", "orphanStoredByteLength", 0)));
  root.appendChild(metrics);

  var issues = modelDiagnosticValue(report, "Issues", "issues", []) || [];
  var orphans = modelDiagnosticValue(report, "OrphanBlobs", "orphanBlobs", []) || [];
  var lines = issues.slice(0, 12).map(function (issue) {
    var kind = modelDiagnosticValue(issue, "Kind", "kind", "issue");
    var source = modelDiagnosticValue(issue, "SourceId", "sourceId", "");
    var hash = modelDiagnosticValue(issue, "Sha256", "sha256", "");
    var message = modelDiagnosticValue(issue, "Message", "message", "");
    return "[" + kind + "] " + [source, hash ? shortCasHash(hash) : "", message].filter(Boolean).join(" · ");
  });
  if (!issues.length && orphans.length) {
    lines = orphans.slice(0, 12).map(function (item) {
      return "[orphan] " + shortCasHash(modelDiagnosticValue(item, "Sha256", "sha256", "")) + " · " +
        formatStorageBytes(modelDiagnosticValue(item, "StoredByteLength", "storedByteLength", 0));
    });
  }
  if (modelDiagnosticValue(report, "DetailsTruncated", "detailsTruncated", false)) lines.push("…детали ограничены bridge preview");
  if (lines.length) {
    var details = document.createElement("pre");
    details.className = "cas-health-details";
    details.textContent = lines.join("\n");
    root.appendChild(details);
  }
  if (collect) collect.disabled = !modelDiagnosticValue(report, "CanGarbageCollect", "canGarbageCollect", false) || orphan === 0;
}

async function auditCasHealth() {
  var audit = $("auditCasButton");
  var collect = $("collectCasButton");
  var root = $("casHealthResults");
  try {
    audit.disabled = true;
    collect.disabled = true;
    audit.textContent = "Проверяю…";
    if (root) root.textContent = "Проверяю event streams, VBA journals и CAS…";
    renderCasHealthReport(await send("getCasHealth", {}));
  } catch (error) {
    lastCasHealthReport = null;
    if (root) root.textContent = "Проверка CAS не выполнена: " + error.message;
    log(error.message, "error");
  } finally {
    audit.disabled = false;
    audit.textContent = "Проверить CAS";
  }
}

async function collectCasGarbage() {
  var count = Number(modelDiagnosticValue(lastCasHealthReport, "OrphanBlobCount", "orphanBlobCount", 0) || 0);
  var bytes = modelDiagnosticValue(lastCasHealthReport, "OrphanStoredByteLength", "orphanStoredByteLength", 0);
  if (!count || !window.confirm("Удалить " + count + " orphan blobs (" + formatStorageBytes(bytes) + ")? Отмена невозможна.")) return;
  var audit = $("auditCasButton");
  var collect = $("collectCasButton");
  try {
    audit.disabled = true;
    collect.disabled = true;
    collect.textContent = "Удаляю…";
    var result = await send("collectCasGarbage", {});
    var deleted = Number(modelDiagnosticValue(result, "DeletedBlobCount", "deletedBlobCount", 0) || 0);
    var deletedBytes = modelDiagnosticValue(result, "DeletedStoredByteLength", "deletedStoredByteLength", 0);
    renderCasHealthReport(modelDiagnosticValue(result, "Health", "health", {}),
      "Удалено: " + deleted + " (" + formatStorageBytes(deletedBytes) + ").");
    log("CAS GC удалил orphan blobs: " + deleted + ".", "success");
  } catch (error) {
    log(error.message, "error");
    var root = $("casHealthResults");
    if (root) root.textContent = "Очистка CAS не выполнена: " + error.message;
  } finally {
    audit.disabled = false;
    collect.textContent = "Удалить orphan";
    if (lastCasHealthReport) {
      collect.disabled = !modelDiagnosticValue(lastCasHealthReport, "CanGarbageCollect", "canGarbageCollect", false) ||
        !modelDiagnosticValue(lastCasHealthReport, "OrphanBlobCount", "orphanBlobCount", 0);
    }
  }
}

function applicationBackupStatus(value) {
  var lines = [];
  lines.push("Каталог: " + modelDiagnosticValue(value, "Destination", "destination", ""));
  lines.push("Файлов: " + modelDiagnosticValue(value, "FileCount", "fileCount", 0) + " · " +
    formatStorageBytes(modelDiagnosticValue(value, "ByteLength", "byteLength", 0)));
  var roots = modelDiagnosticValue(value, "ExternalWorkspaceRoots", "externalWorkspaceRoots", []) || [];
  if (roots.length) lines.push("Внешние Workspace (в архив не копировались):\n" + roots.join("\n"));
  var missing = modelDiagnosticValue(value, "MissingExternalWorkspaceRoots", "missingExternalWorkspaceRoots", []) || [];
  if (missing.length) lines.push("Не найдены на этой машине:\n" + missing.join("\n"));
  if (modelDiagnosticValue(value, "IndexRebuilt", "indexRebuilt", false)) lines.push("Индекс восстановлен из журналов.");
  if (modelDiagnosticValue(value, "RestartRequired", "restartRequired", false))
    lines.push("Текущий процесс не переключён: используйте восстановленный каталог как data root после перезапуска.");
  return lines.join("\n\n");
}

function createApplicationBackup() {
  RNAssistantDialog.open({
    title: "Создать полную резервную копию",
    message: "Укажите полный путь нового каталога вне текущего data root. Существующий каталог не перезаписывается. Внешние проекты и открытые документы нужно сохранить отдельно.",
    label: "Каталог резервной копии",
    maximumLength: 32767,
    submitLabel: "Создать копию",
    validate: function (value) { return value.trim() ? null : "Укажите путь к новому каталогу."; },
    onSubmit: async function (value) {
      var path = value.trim();
      var root = $("applicationBackupResults");
      if (root) root.textContent = "Проверяю оба поколения истории и целостность CAS…";
      var result = await send("createApplicationBackup", { path: path });
      if (root) root.textContent = applicationBackupStatus(result);
      log("Полная резервная копия создана: " + modelDiagnosticValue(result, "Destination", "destination", path) + ".", "success");
    }
  });
}

function restoreApplicationBackup() {
  RNAssistantDialog.open({
    title: "Восстановить данные приложения",
    message: "Первая строка — существующий каталог резервной копии. Вторая — новый пустой каталог назначения. Проверка, owners, CAS closure и индекс выполняются до публикации; текущий процесс не переключается.",
    label: "Копия и новый каталог назначения",
    multiline: true,
    maximumLength: 65535,
    value: "",
    submitLabel: "Проверить и восстановить",
    validate: function (value) {
      var lines = value.split(/\r?\n/).map(function (line) { return line.trim(); }).filter(Boolean);
      return lines.length === 2 ? null : "Укажите две строки: каталог копии и новый каталог назначения.";
    },
    onSubmit: async function (value) {
      var lines = value.split(/\r?\n/).map(function (line) { return line.trim(); }).filter(Boolean);
      if (lines.length !== 2) throw new Error("Укажите две строки: каталог копии и новый каталог назначения.");
      var root = $("applicationBackupResults");
      if (root) root.textContent = "Проверяю подписи, closure, owners и восстанавливаю индекс…";
      var result = await send("restoreApplicationBackup", { backupPath: lines[0], destinationPath: lines[1] });
      if (root) root.textContent = applicationBackupStatus(result);
      log("Данные восстановлены в отдельный каталог: " + lines[1] + ".", "success");
    }
  });
}

function bindDiagnosticsActions() {
  RNAssistantDiagnostics.bind();
  if (window.RNAssistantLegacyRecovery) RNAssistantLegacyRecovery.bind();
  bindModelDiagnosticsLab();
  performanceDiagnostics.observeLongTasks();
  $("refreshPerformanceDiagnosticsButton").addEventListener("click", performanceDiagnostics.render);
  $("auditCasButton").addEventListener("click", auditCasHealth);
  $("collectCasButton").addEventListener("click", collectCasGarbage);
  $("createApplicationBackupButton").addEventListener("click", createApplicationBackup);
  $("restoreApplicationBackupButton").addEventListener("click", restoreApplicationBackup);
}
