// Typed, disposable UI blocks. Content/effect projection belongs to runtime services.
(function () {
  "use strict";
  var watching = new Map();
  new MutationObserver(function () {
    watching.forEach(function (entry, slot) {
      if (!entry.current()) entry.dispose();
    });
  }).observe(document.documentElement, { childList: true, subtree: true });
  window.addEventListener("pagehide", function () { watching.forEach(function (entry) { entry.dispose(); }); });
  function node(tag, cls, text) {
    var result = document.createElement(tag); result.className = cls || "";
    if (text != null) result.textContent = text;
    return result;
  }
  function sourceLabel(source, includeExcerpt) {
    var coverage = source.coverage || {}, location = "";
    if (source.line != null) location = "строка " + source.line + (source.column != null ? ", столбец " + source.column : "");
    else if (coverage.kind === "line-range" && coverage.start != null && coverage.end > coverage.start)
      location = coverage.end === coverage.start + 1 ? "строка " + coverage.start : "строки " + coverage.start + "–" + (coverage.end - 1);
    else if (coverage.kind === "character-range" && coverage.start != null && coverage.end != null)
      location = (Number.isInteger(source.pageIndex) && source.pageIndex >= 0 ? "страница " + (source.pageIndex + 1) + ", " :
        coverage.address ? coverage.address + ", " : "") + "символы [" + coverage.start + ", " + coverage.end + ")";
    else if (coverage.kind === "page-range" && coverage.start != null && coverage.end != null)
      location = coverage.end === coverage.start + 1 ? "страница " + coverage.end : "страницы " + (coverage.start + 1) + "–" + coverage.end;
    else if (coverage.address) location = coverage.address;
    else if (coverage.path != null) location = "путь " + JSON.stringify(coverage.path);
    else if (coverage.kind === "record-range") location = "записи [" + coverage.start + ", " + coverage.end + ")";
    var views = { text: "текст", source: "исходник", metadata: "метаданные", structure: "структура",
      table: "таблица", tree: "дерево", media: "медиа", formulas: "формулы",
      bindings: "привязки", dependencies: "зависимости", status: "состояние" };
    var text = (source.reference ? source.reference + " — " : "") + (source.target || "Источник");
    if (location) text += ", " + location;
    else if (source.view) text += " · " + (views[source.view] || source.view);
    if (includeExcerpt !== false && source.excerpt != null && source.excerpt !== "")
      text += ": «" + source.excerpt + (source.excerptTruncated ? "…" : "") + "»";
    return text;
  }
  function rows(body, block) {
    var table = block.kind === "table", items = table ? block.rows : block.items;
    var target = body, shown = 0;
    if (table) {
      var grid = node("table"), head = node("thead"), header = node("tr");
      block.columns.forEach(function (label) { header.appendChild(node("th", "", label)); });
      head.appendChild(header); grid.appendChild(head); target = node("tbody"); grid.appendChild(target); body.appendChild(grid);
    }
    var more = node("button", "agent-action-button secondary"); more.type = "button";
    function page() {
      var end = Math.min(shown + 20, items.length);
      for (; shown < end; shown++) {
        var item = items[shown];
        if (table) {
          var tr = node("tr"); item.forEach(function (value) { tr.appendChild(node("td", "", value)); }); target.appendChild(tr);
        } else {
          var entry = node(item.detail ? "details" : "div", "tool-result-item");
          var label = node("span", item.source ? "tool-source-caption" : "", item.source ? sourceLabel(item.source) : item.title);
          if (item.detail) {
            var summary = node("summary");
            appendChatDisclosureCaret(summary);
            summary.appendChild(label);
            entry.appendChild(summary);
            entry.appendChild(node("pre", "", item.detail));
          } else entry.appendChild(label);
          target.appendChild(entry);
        }
      }
      more.textContent = "Показать ещё · " + Math.min(20, items.length - shown);
      more.hidden = shown >= items.length;
    }
    more.addEventListener("click", page); page(); body.appendChild(more);
    if (!items.length) body.appendChild(node("p", "tool-result-note", "Нет записей."));
  }
  // Add a renderer for a new block kind here; no tool names or payload guessing.
  var renderers = {
    text: function (body, block) {
      if (block.format === "markdown" && typeof window.markdown === "function") {
        var content = node("div", "tool-result-markdown markdown");
        content.innerHTML = window.markdown(block.text || "");
        body.appendChild(content);
      } else body.appendChild(node("pre", block.format === "json" ? "tool-result-schema" : "", block.text));
    },
    list: rows,
    table: rows,
    text_changes: function (body, block) {
      if (!block.changes.items.length && block.changes.complete && block.changes.evidenceFound)
        body.appendChild(node("p", "tool-result-note", "Изменений нет."));
      else window.RNAssistantRunChanges.renderInline(body, block.changes);
    }
  };
  function renderCompact(parent, blocks) {
    parent.textContent = "";
    (blocks || []).forEach(function (block) {
      var renderer = renderers[block.kind];
      if (typeof renderer !== "function" || !Object.prototype.hasOwnProperty.call(renderers, block.kind)) {
        parent.appendChild(node("p", "tool-result-note", "Этот вид представления недоступен. Откройте JSON результата."));
        return;
      }
      var card = node("section", "tool-result-preview" + (block.source ? " has-source" : ""));
      if (block.source) {
        card.appendChild(node("div", "tool-source-caption", sourceLabel(block.source, false)));
      } else if ((blocks || []).length > 1 && block.title && block.title !== "Содержимое") {
        card.appendChild(node("div", "tool-result-block-title", block.title));
      }
      if (block.note) card.appendChild(node("p", "tool-result-note", block.note));
      if (!block.complete && block.kind !== "text_changes")
        card.appendChild(node("p", "tool-result-note", "Показана доступная часть результата. Полные данные — во вкладке JSON, если они сохранены."));
      var body = node("div", "tool-result-preview-body");
      card.appendChild(body);
      renderer(body, block);
      parent.appendChild(card);
    });
  }
  window.RNAssistantToolResultPresentation = { renderCompact: renderCompact, sourceLabel: sourceLabel };
  window.appendToolResultPreview = function (parent, activity, context, disclosure, renderResponse) {
    if (typeof renderResponse !== "function") throw new Error("A tool result renderer is required.");
    var presentation = context && context.presentation;
    if (!presentation || !presentation.isCurrent()) return false;
    var target = presentation.target, view = presentation.view;
    var workspace = target.source === "workspace", chatId = target.sessionId, workspaceId = target.workspaceId;
    var runId = activityValue(activity, "RunId", "runId", "") || (context && context.message ? messageRunId(context.message) : "");
    var toolCallId = activityToolCallId(activity);
    if (!chatId || workspace && !workspaceId || !runId || !toolCallId) return false;
    var slot = node("div", "tool-result-slot"); parent.appendChild(slot);
    var requestId = null, revision = null;
    function currentRevision() {
      var owner = view.projection(), snapshot = owner && owner.snapshot();
      return snapshot && (workspace ? snapshot.state && snapshot.state.revision : snapshot.sessionRevision) || 0;
    }
    function cancel() {
      if (requestId && typeof cancelBridgeRequest === "function") cancelBridgeRequest(requestId).catch(function () {});
      requestId = null;
    }
    function current() { return presentation.isCurrent() && view.contains(slot); }
    function failed() {
      requestId = null; slot.textContent = "";
      var retry = node("button", "agent-action-button secondary", "Не удалось загрузить представление · Повторить");
      retry.type = "button"; retry.addEventListener("click", load); slot.appendChild(retry);
    }
    var observer = view.observe({
      current: function () { return current() && (!disclosure || disclosure.open) ? target : null; },
      read: function () {
        revision = currentRevision(); slot.textContent = "Загрузка представления…";
        var request = workspace
          ? send("getProjectToolResultPresentation", { workspaceId: workspaceId, sessionId: chatId,
            runId: runId, toolCallId: toolCallId })
          : send("getToolResultPresentation", { chatId: chatId, runId: runId, toolCallId: toolCallId });
        requestId = request.requestId;
        return request;
      }, changed: function (response) {
        requestId = null;
        if (revision !== currentRevision()) { load(); return; }
        if (!response || response.chatId !== chatId || response.runId !== runId || response.toolCallId !== toolCallId ||
            workspace && response.workspaceId !== workspaceId)
          throw new Error("Mismatched presentation source.");
        renderResponse(slot, response);
      }, failed: failed, cancel: cancel
    });
    function load() { return observer.refresh(); }
    watching.set(slot, { current: current, dispose: function () { observer.dispose(); watching.delete(slot); } });
    if (disclosure) disclosure.addEventListener("toggle", function () {
      if (disclosure.open) load(); else { observer.stop(); slot.textContent = ""; }
    });
    // Interactions load on attachment; ordinary closed details remain lazy.
    setTimeout(function () {
      if (!current()) return;
      if ((!disclosure || disclosure.open) && revision === null) load();
    }, 0);
    return true;
  };
}());
