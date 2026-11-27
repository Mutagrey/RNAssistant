(function () {
  "use strict";
  function key(target) {
    return target && target.sessionId ? JSON.stringify([target.source, target.workspaceId || "", target.sessionId]) : "";
  }
  function create(nodes) {
    var sources = Object.create(null), owner = "office", selected = "", generation = 0, bound = false, disposed = false;
    var edits = new Map(), listeners = [], frames = new Set(), preferenceWrites = new Set(), draftBinding = null;
    var clipboardRead = 0, insertingText = false;
    var lastCompletion = null, followUp = null, composing = false;
    function invalidate() {
      ++generation;
      frames.forEach(function (frame) { window.cancelAnimationFrame(frame); }); frames.clear();
      lastCompletion = null;
      dismissFollowUp();
    }
    function context() {
      var adapter = sources[owner], target = adapter && adapter.target ? adapter.target() : null;
      var next = owner + ":" + key(target);
      if (next !== selected) { selected = next; invalidate(); }
      return { owner: owner, target: target && Object.freeze(Object.assign({}, target)), adapter: adapter };
    }
    function capture() {
      var scope = context(), stamp = generation;
      scope.generation = stamp;
      scope.isCurrent = function () { context(); return !disposed && stamp === generation; };
      scope.invoke = function (name, value) {
        if (!scope.isCurrent()) return;
        var handler = scope.adapter && scope.adapter[name];
        if (handler) return handler(value, scope);
      };
      return scope;
    }
    function dispatch(name, value) { return capture().invoke(name, value); }
    function current(target) { return key(target) !== "" && key(context().target) === key(target); }
    function preferenceBusy(target) { return preferenceWrites.has(key(target || context().target)); }
    function inputTarget(target) { return target.source === "office" ? { chatId: target.sessionId } : target; }
    function preferences() {
      var scope = capture(), values = scope.invoke("preferences") || {};
      return Object.assign({}, values, { disabled: !scope.target || !scope.target.sessionId || !scope.isCurrent() ||
        !scope.adapter || !scope.adapter.preferenceService || !!values.disabled || preferenceBusy(scope.target) ||
        window.RNAssistantConversationInput.isPending(scope.target.source, inputTarget(scope.target)) });
    }
    async function setPreference(name, value) {
      var scope = capture(), values = preferences();
      if (values.disabled || ["model", "mode", "reasoning"].indexOf(name) < 0) return false;
      if (values[name === "model" ? "selected" : name] === value) return true;
      var service = scope.adapter.preferenceService(scope), id = key(scope.target);
      var release = window.RNAssistantConversationInput.begin(scope.target.source, inputTarget(scope.target));
      if (!release) return false;
      var change = Object.freeze({ name: name, value: value });
      preferenceWrites.add(id);
      async function reconcile(binding) {
        try {
          var currentService = binding.adapter.preferenceService(binding);
          var response = await currentService.read();
          if (binding.isCurrent()) currentService.apply(response, null);
        }
        catch (error) { binding.invoke("preferenceUnavailable", error); }
      }
      try {
        scope.invoke("preferenceChanged");
        var response = await service.write(change);
        return scope.isCurrent() && service.apply(response, change) !== false;
      } catch (error) {
        if (error.resultUncertain && scope.isCurrent()) await reconcile(scope);
        scope.invoke("preferenceFailed", error);
        return false;
      } finally {
        // A new visit to A must read its current state, not adopt the old A reply.
        if (!scope.isCurrent() && !disposed && current(scope.target)) await reconcile(capture());
        release(); preferenceWrites.delete(id);
        if (!disposed && current(scope.target)) dispatch("preferenceChanged");
      }
    }
    function edit(target) { return edits.get(key(target)) || null; }
    function draftText(draft) { return draft ? draft.text : ""; }
    function restoreDraft(target, draft) {
      if (disposed) return false;
      var actual = context().target;
      if (!target || !actual || target.source !== actual.source || (target.workspaceId || "") !== (actual.workspaceId || "") ||
          (target.sessionId || "") !== (actual.sessionId || "")) return false;
      var id = key(target), editing = edit(target);
      if (draftBinding && draftBinding.key === id && draftBinding.record === draft) return false;
      draftBinding = { key: id, record: draft };
      var text = editing ? editing.text : draftText(draft);
      if (nodes.input.value !== text) nodes.input.value = text;
      return true;
    }
    function captureDraft(target, write) {
      if (disposed || !current(target)) return null;
      var editing = edit(target), draft = write(editing ? editing.draft : nodes.input.value);
      draftBinding = { key: key(target), record: draft };
      return draft;
    }
    function acceptDraft(target, before, after) {
      if (disposed || before === after) return false;
      var editing = edit(target);
      if (editing && editing.draft === draftText(before)) editing.draft = draftText(after);
      if (!current(target) || !draftBinding || draftBinding.key !== key(target) || draftBinding.record !== before) return false;
      draftBinding.record = after;
      if (!editing && nodes.input.value === draftText(before)) nodes.input.value = draftText(after);
      return true;
    }
    function appendDraft(target, store, line) {
      var before = store.read(), text = draftText(before), editing = edit(target);
      if (!disposed && current(target) && draftBinding && draftBinding.key === key(target) && draftBinding.record === before)
        text = editing ? editing.draft : nodes.input.value;
      var saved = store.write(text.trim() ? text.replace(/\s*$/, "") + "\n" + line : line);
      if (editing && !disposed) editing.draft = draftText(saved);
      restoreDraft(target, saved);
      return saved;
    }
    function defer(action) {
      var scope = capture(), frame = window.requestAnimationFrame(function () {
        frames.delete(frame);
        if (scope.isCurrent() && nodes.form && nodes.form.isConnected !== false &&
            (!nodes.form.closest || !nodes.form.closest("[inert]"))) action();
      });
      frames.add(frame);
    }
    function startEdit(target, details) {
      if (!current(target)) return null;
      dismissFollowUp();
      var input = nodes.input, previous = edit(target);
      if (previous) return null;
      invalidate();
      var value = Object.assign({}, details, { draft: input.value, selectionStart: input.selectionStart || 0,
        selectionEnd: input.selectionEnd || 0, scrollTop: input.scrollTop || 0, busy: false });
      edits.set(key(target), value); return value;
    }
    function cancelEdit(target, options) {
      options = options || {};
      var value = edit(target);
      if (!value) return null;
      edits.delete(key(target));
      if (!current(target)) return value;
      invalidate();
      if (options.restore === false) return value;
      nodes.input.value = value.draft;
      dispatch("input");
      defer(function () {
        var length = nodes.input.value.length;
        nodes.input.selectionStart = Math.min(value.selectionStart, length);
        nodes.input.selectionEnd = Math.min(Math.max(value.selectionEnd, nodes.input.selectionStart), length);
        nodes.input.scrollTop = value.scrollTop;
        if (options.focus) nodes.input.focus();
      });
      return value;
    }
    function listen(node, event, action) {
      if (!node) return;
      node.addEventListener(event, action);
      listeners.push(function () { node.removeEventListener(event, action); });
    }
    function inputChanged(immediateResize) {
      dismissFollowUp();
      var value = edit(context().target);
      if (value) value.text = nodes.input.value;
      dispatch("input", immediateResize);
    }
    function insertText(text) {
      // Apply one native undoable edit and resize the draft once, including multiline text.
      var inserted;
      insertingText = true;
      try { inserted = document.execCommand("insertText", false, text); }
      finally { insertingText = false; }
      if (inserted) inputChanged(true);
      return inserted;
    }
    function renderFollowUp(text) {
      if (!nodes.followUpText) return;
      var hidden = !text;
      if (nodes.followUpText.textContent !== text) nodes.followUpText.textContent = text;
      if (nodes.followUpText.hidden === hidden) return;
      nodes.followUpText.hidden = nodes.acceptFollowUp.hidden = hidden;
      if (hidden) nodes.input.removeAttribute("aria-describedby");
      else nodes.input.setAttribute("aria-describedby", nodes.followUpText.id);
    }
    function dismissFollowUp() {
      followUp = null;
      renderFollowUp("");
    }
    function updateFollowUp(view) {
      var run = view.run;
      if (view.observed) {
        var terminal = run && ["completed", "failed", "cancelled"].indexOf(run.lifecycle) >= 0;
        var completion = terminal ? JSON.stringify([run.runId, run.turnId, run.lifecycle]) : "";
        if (completion !== lastCompletion) {
          var observedBefore = lastCompletion !== null;
          lastCompletion = completion;
          followUp = observedBefore && terminal ? { runId: run.runId, turnId: run.turnId,
            sessionRevision: view.sessionRevision, requested: false, text: "" } : null;
        }
      }
      if (!view.enabled || view.blocked || composing || nodes.input.value) dismissFollowUp();
      if (!followUp || view.busy) { renderFollowUp(""); return; }
      if (!followUp.requested) {
        var request = followUp, scope = capture();
        request.requested = true;
        Promise.resolve(scope.invoke("requestFollowUp", request)).then(function (text) {
          if (!scope.isCurrent() || followUp !== request) return;
          request.text = text || "";
          scope.invoke("followUpChanged");
        }, function () {});
      }
      renderFollowUp(followUp.text);
    }
    function acceptFollowUp() {
      var input = nodes.input;
      if (!followUp || !followUp.text || nodes.acceptFollowUp.hidden || composing || input.value ||
          input.disabled || input.readOnly || input.closest("[inert]")) return false;
      var suggestion = followUp;
      input.focus({ preventScroll: true });
      return document.activeElement === input && followUp === suggestion && !input.value && insertText(suggestion.text);
    }
    function openInputMenu(event) {
      var input = nodes.input, scope = capture();
      if (input.disabled) return;
      event.preventDefault();
      var selectedText = input.selectionStart !== input.selectionEnd;
      function canUseInput() {
        return scope.isCurrent() && input.isConnected && !input.closest("[inert]") &&
          !input.disabled && document.activeElement === input;
      }
      function editCommand(command) {
        if (!canUseInput() || command === "cut" && input.readOnly) return;
        scope.invoke("clipboardNotice", document.execCommand(command) ? "" : "Буфер обмена недоступен.");
      }
      async function pasteText() {
        if (!canUseInput() || input.readOnly) return;
        var stamp = ++clipboardRead, value = input.value, start = input.selectionStart, end = input.selectionEnd;
        function canInsert() {
          return stamp === clipboardRead && canUseInput() && !input.readOnly &&
            input.value === value && input.selectionStart === start && input.selectionEnd === end;
        }
        var result;
        try { result = await send("readClipboardText"); }
        catch (error) {
          if (canInsert()) scope.invoke("clipboardNotice", "Не удалось прочитать буфер обмена.");
          return;
        }
        if (!canInsert()) return;
        if (!result.text) {
          scope.invoke("clipboardNotice", "В буфере обмена нет текста.");
          return;
        }
        var inserted = insertText(result.text);
        scope.invoke("clipboardNotice", inserted ? "" : "Не удалось вставить текст.");
      }
      window.RNAssistantActionMenu.open(input, [
        { label: "Вырезать", icon: false, disabled: !selectedText || input.readOnly, onSelect: function () { editCommand("cut"); } },
        { label: "Копировать", icon: false, disabled: !selectedText, onSelect: function () { editCommand("copy"); } },
        { label: "Вставить как текст", icon: false, disabled: input.readOnly, onSelect: pasteText },
        { label: "Выделить всё", icon: false, disabled: !input.value, onSelect: function () { if (canUseInput()) input.select(); } }
      ], { label: "Редактирование сообщения", point: { x: event.clientX, y: event.clientY } });
    }
    function bind() {
      if (bound) return;
      bound = true;
      function submit() { if (!nodes.send.disabled) dispatch("submit"); }
      listen(nodes.form, "submit", function (event) { event.preventDefault(); submit(); });
      listen(nodes.input, "contextmenu", openInputMenu);
      listen(nodes.input, "blur", function () { ++clipboardRead; });
      listen(nodes.input, "compositionstart", function () { composing = true; dismissFollowUp(); });
      listen(nodes.input, "compositionend", function () { composing = false; });
      listen(nodes.input, "input", function (event) {
        if (!insertingText) inputChanged(event.inputType === "insertLineBreak" || /\r|\n/.test(event.data || ""));
      });
      listen(nodes.input, "keydown", function (event) {
        var plain = !event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey;
        if (!event.defaultPrevented && plain && !composing && !event.isComposing && event.key === "Tab" && acceptFollowUp()) {
          event.preventDefault(); return;
        }
        if (event.key === "Escape" && plain) {
          if (edit(context().target) && nodes.cancelEdit && nodes.cancelEdit.disabled) event.preventDefault();
          else if (followUp && !nodes.acceptFollowUp.hidden && !event.isComposing && !composing) {
            dismissFollowUp(); event.preventDefault();
          }
          else dispatch("escape", event);
        }
        if (!event.defaultPrevented && event.key === "Enter" && !event.isComposing && !composing &&
            !event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey) {
          event.preventDefault(); submit();
        }
      });
      listen(nodes.stop, "click", function () { dispatch("stop"); });
      listen(nodes.acceptFollowUp, "click", acceptFollowUp);
      listen(nodes.clear, "click", function () { nodes.input.value = ""; inputChanged(true); nodes.input.focus(); });
      listen(nodes.cancelEdit, "click", function () { dispatch("cancelEdit"); });
    }
    return { register: function (name, adapter) { sources[name] = adapter; },
      activate: function (name) { owner = name; context(); }, owner: function () { return owner; },
      capture: capture, dispatch: dispatch, sync: context, current: current, defer: defer,
      preferences: preferences, setPreference: setPreference, preferenceBusy: preferenceBusy,
      captureDraft: captureDraft, restoreDraft: restoreDraft, acceptDraft: acceptDraft, appendDraft: appendDraft,
      updateFollowUp: updateFollowUp, hideFollowUp: function () { renderFollowUp(""); },
      edit: edit, startEdit: startEdit, cancelEdit: cancelEdit, bind: bind,
      dispose: function () {
        if (disposed) return;
        disposed = true; invalidate(); listeners.forEach(function (remove) { remove(); });
        listeners = []; edits.clear(); preferenceWrites.clear(); draftBinding = null; sources = Object.create(null);
      }
    };
  }
  window.RNAssistantChatComposer = { create: create };
})();

// Selected-surface compatibility only; mounted views always receive their own composer.
var inactiveChatComposer = null;
function chatComposer() {
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.selected();
  if (component) return component.composer;
  return inactiveChatComposer || (inactiveChatComposer = RNAssistantChatComposer.create({}));
}
function officeComposerTarget(id) { return { source: "office", sessionId: id === undefined ? state.activeChatId : id }; }
function workspaceComposerTarget(target) {
  return { source: "workspace", workspaceId: target && target.workspaceId, sessionId: target && target.sessionId };
}

function positionComposerTooltip(tooltip, trigger) {
  tooltip.style.setProperty("--composer-tooltip-shift", "0px");
  var container = trigger.closest(".chat-main");
  var top = container ? Math.max(12, container.getBoundingClientRect().top + 12) : 12;
  tooltip.style.maxHeight = Math.max(0, Math.min(420, trigger.getBoundingClientRect().top - top - 10)) + "px";
  var rect = tooltip.getBoundingClientRect();
  var shift = Math.max(12 - rect.left, Math.min(0, window.innerWidth - 12 - rect.right));
  tooltip.style.setProperty("--composer-tooltip-shift", shift + "px");
}

function bindComposerTooltip(wrap, trigger, tooltip, canShow, signal) {
  var listenerOptions = signal ? { signal: signal } : undefined;
  function hide() { tooltip.hidden = true; }
  function show() {
    if (trigger.disabled || (canShow && !canShow())) return;
    Array.prototype.slice.call(document.querySelectorAll(".composer-tooltip")).forEach(function (other) {
      other.hidden = other !== tooltip;
    });
    positionComposerTooltip(tooltip, trigger);
  }
  wrap.addEventListener("pointerenter", show, listenerOptions);
  wrap.addEventListener("pointerleave", hide, listenerOptions);
  trigger.addEventListener("focus", show, listenerOptions);
  trigger.addEventListener("blur", hide, listenerOptions);
  window.addEventListener("resize", hide, listenerOptions);
  document.addEventListener("pointerdown", function (event) {
    if (!wrap.contains(event.target)) hide();
  }, listenerOptions);
  document.addEventListener("keydown", function (event) {
    if (event.key === "Escape") hide();
  }, listenerOptions);
}

function renderChatModePicker() {
  var button = $("chatPlanButton");
  if (!button) return;
  var selection = chatComposer().preferences(), plan = selection.mode === "plan";
  button.classList.toggle("is-selected", plan);
  button.disabled = selection.disabled;
  button.setAttribute("aria-pressed", String(plan));
}

function renderChatRunNotice(component) {
  var $ = component ? component.node : window.$;
  var state = component ? component.snapshot() : window.state;
  var root = $("chatRunNotice");
  if (!root) return;
  var workspace = component && component.target.source === "workspace";
  var run = workspace ? RNAssistantWorkspaceChat.runView(state.state) : state.activeRunViewState;
  var runNotice = workspace ? RNAssistantWorkspaceChat.runNotice(state) : RNAssistantRunViewState.runNotice(run);
  var retainedFailure = run && run.lifecycle === "failed" && (state.messages || []).some(function (message) {
    var saved = message.RunViewState;
    return saved && saved.RunId === run.runId && saved.Lifecycle === "failed";
  });
  if (retainedFailure) runNotice = null;
  var sendError = !retainedFailure && state.failedSend && state.failedSend.error;
  var title = runNotice ? runNotice.title : "Не удалось выполнить действие";
  var text = runNotice ? runNotice.text : String(sendError || "");
  var signature = JSON.stringify([state.activeChatId, run && run.runId, runNotice, text]);
  if (root.noticeSignature === signature) return;
  root.noticeSignature = signature;
  root.replaceChildren();
  root.hidden = !(runNotice || sendError);
  if (root.hidden) return;
  root.setAttribute("role", "alert");
  var notice = document.createElement("div");
  notice.className = "chat-notice-content" + (runNotice && runNotice.warning ? "" : " is-danger");
  if (window.RNAssistantIcons) notice.innerHTML = window.RNAssistantIcons.render("warning");
  var copy = document.createElement("div");
  copy.className = "chat-notice-copy";
  var heading = document.createElement("strong"); heading.textContent = title; copy.appendChild(heading);
  var description = document.createElement("p"); description.textContent = text; copy.appendChild(description);
  if (run && run.runId && typeof window.openRunJournal === "function") {
    var button = document.createElement("button"); button.type = "button";
    button.className = "agent-details-link"; button.textContent = "Подробности";
    var chatId = state.activeChatId, runId = run.runId;
    button.addEventListener("click", function () {
      if (component ? component.isCurrent() : state.activeChatId === chatId) window.openRunJournal(workspace ? { owner: component.contextOwner || "project", workspaceId: component.target.workspaceId, sessionId: component.target.sessionId, runId: runId, filter: "all" } : { chatId: chatId, runId: runId, filter: "all" });
    });
    copy.appendChild(button);
  }
  notice.appendChild(copy); root.appendChild(notice);
}

// Domain owners supply capabilities and activity; one renderer owns the shared
// composer's labels, editing, reply prompt and stop presentation.
function renderComposerPresentation(view, node) {
  var $ = node || window.$;
  var form = $("chatForm"), input = $("chatInput"), send = $("sendButton"), stop = $("stopButton");
  form.classList.toggle("is-message-editing", !!view.editing);
  form.classList.toggle("is-preparing-attachments", !!view.preparing);
  form.classList.toggle("is-running", !!view.running);
  $("messageEditBar").classList.toggle("hidden", !view.editing);
  $("messageEditBar").setAttribute("aria-hidden", String(!view.editing));
  $("cancelMessageEditButton").disabled = !view.editing || !!view.editBusy || !!view.running;
  $("composerReplyPrompt").hidden = !view.awaitingReply || !!view.editing;
  $("focusReplyButton").disabled = !!view.inputReadOnly;
  send.classList.remove("hidden");
  send.title = view.preparing ? "Подготовка вложения" : view.editing ? "Отправить заново" :
    view.running ? (view.queue ? "В очередь" : "Уточнить текущую задачу") : "Отправить";
  send.setAttribute("aria-label", send.title);
  stop.hidden = !view.running;
  stop.classList.toggle("hidden", !view.running);
  stop.disabled = !!view.canceling;
  stop.title = view.canceling ? "Останавливаю запрос" : "Остановить запрос";
  stop.setAttribute("aria-label", stop.title);
  input.readOnly = !!view.inputReadOnly || !!(view.editing && view.editBusy);
  input.setAttribute("aria-label", "Сообщение в чат");
  input.placeholder = view.readOnly ? "История чата · создайте новый чат…" :
    view.loading ? "Обновляю чат…" : view.loadError ? "Повторите загрузку чата…" :
    view.unavailable ? "Чат недоступен…" : view.noChat ? "Выберите или создайте чат…" :
    view.editing ? "Измените сообщение или отправьте его заново…" :
    view.running || view.awaitingApproval ? "Уточните задачу или добавьте сообщение…" :
    "Напишите сообщение…";
  $("clearInputButton").disabled = !!view.preparing || !!view.editBusy;
}

function renderComposerInputState(hasContent, node, options) {
  var $ = node || window.$;
  $("chatForm").classList.toggle("has-input", !!hasContent);
  $("clearInputButton").hidden = !$("chatInput").value.trim();
  scheduleComposerInputResize($("chatInput"), !!(options && options.immediateResize));
}

function renderSendControls() {
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.selected();
  if (component) component.controls();
}
function updateComposerInputState() { renderSendControls(); }

function resizeChatInput() {
  resizeComposerInput($("chatInput"));
}

function resizeComposerInput(input) {
  if (!input) {
    return;
  }

  input.style.height = "auto";
  var styles = window.getComputedStyle(input);
  var fontSize = parseFloat(styles.fontSize) || 14;
  var lineHeight = parseFloat(styles.lineHeight) || (fontSize * 1.45);
  var verticalChrome =
    (parseFloat(styles.paddingTop) || 0) +
    (parseFloat(styles.paddingBottom) || 0) +
    (parseFloat(styles.borderTopWidth) || 0) +
    (parseFloat(styles.borderBottomWidth) || 0);
  var minHeight = Math.ceil((lineHeight * 2) + verticalChrome);
  var pane = input.closest(".chat-main");
  var availableHeight = pane && pane.clientHeight || window.innerHeight;
  var maxHeight = Math.max(minHeight, Math.min(
    Math.ceil((lineHeight * 6) + verticalChrome), Math.floor(availableHeight * 0.2)));
  var contentHeight = input.value ? Math.max(input.scrollHeight, minHeight) : minHeight;

  input.style.height = Math.min(contentHeight, maxHeight) + "px";
  input.style.overflowY = contentHeight > maxHeight ? "auto" : "hidden";
}

var composerInputResizeStates = new WeakMap();
var composerInputResizeQuietMs = 160;
var composerInputResizeCharacterStep = 8;

function cancelComposerInputResize(input) {
  if (!input) return;
  var state = composerInputResizeStates.get(input);
  if (!state) return;
  if (state.frame) window.cancelAnimationFrame(state.frame);
  if (state.timer) window.clearTimeout(state.timer);
  composerInputResizeStates.delete(input);
}

// Composer autosize normally belongs to the next paint. A synchronous
// scrollHeight read from every keystroke forces the entire Dockview chat to
// reflow. Keep the final value, but coalesce continuous typing to a bounded
// cadence. Layout events invalidate the measurement, and line breaks stay immediate.
function scheduleComposerInputResize(input, immediate) {
  if (!input) return;
  var state = composerInputResizeStates.get(input);
  if (!state) {
    state = { frame: 0, timer: 0, measuredText: null, measuredLineBreaks: 0 };
    composerInputResizeStates.set(input, state);
  }
  function run() {
    var value = String(input.value || "");
    state.frame = 0; state.timer = 0;
    if (value === state.measuredText) return;
    state.measuredText = value;
    state.measuredLineBreaks = (value.match(/\r|\n/g) || []).length;
    if (input.isConnected === false) { composerInputResizeStates.delete(input); return; }
    resizeComposerInput(input);
  }
  var value = String(input.value || "");
  if (value === state.measuredText) return;
  if (immediate) {
    if (state.frame) window.cancelAnimationFrame(state.frame);
    if (state.timer) window.clearTimeout(state.timer);
    state.frame = 0; state.timer = 0;
    run();
    return;
  }
  var lineBreaks = (value.match(/\r|\n/g) || []).length;
  var urgent = Math.abs(value.length - (state.measuredText || "").length) >= composerInputResizeCharacterStep || lineBreaks !== state.measuredLineBreaks;
  if (state.frame) return;
  if (urgent) {
    if (state.timer) window.clearTimeout(state.timer);
    state.timer = 0;
    state.frame = window.requestAnimationFrame(run);
  } else if (!state.timer) {
    state.timer = window.setTimeout(run, composerInputResizeQuietMs);
  }
}

function setChatInputText(text, shouldFocus, saveDraft) {
  if (window.RNAssistantWorkspaceChat && window.RNAssistantWorkspaceChat.owner() !== "office") {
    if (saveDraft !== false && state.activeChatId && !hasActiveMessageEdit())
      saveOfficeDraft(state.activeChatId, text || "", state.draftAttachments || [], true);
    return;
  }
  var input = $("chatInput");
  if (!input) {
    return;
  }

  input.value = text || "";
  var edit = chatComposer().edit(officeComposerTarget());
  if (edit) edit.text = input.value;
  if (saveDraft !== false && !hasActiveMessageEdit()) captureChatDraft(state.activeChatId, true);
  updateComposerInputState();
  window.requestAnimationFrame(resizeChatInput);
  if (shouldFocus) {
    input.focus();
  }
}
