// Temporary selected source adapter. Hidden Office and the mounted Workspace must
// not replace each other's data; per-view factories will remove this selection.
var selectedOfficeProjection = null;
function createOfficeChatSnapshot(chatId) {
  return { activeChatId: chatId, sessionRevision: null, messages: [], messageStartIndex: 0, messageTotalCount: 0,
    activeChatModel: "", activeChatMode: "agent", activeChatReasoning: false,
    activeRunViewState: null, liveRun: null,
    context: {}, contextUsage: {}, artifacts: [], artifactLibrary: { sessionRevision: 0, heads: [] },
    activeContextCheckpointId: "", activeHtmlArtifactId: "", activeTaskListArtifactId: "", activePlanDocumentArtifactId: "" };
}
var emptyOfficeChatSnapshot = Object.freeze(createOfficeChatSnapshot(""));
// Decode only this source's presentation fields; catalogs, navigation and editors have other owners.
function mergeOfficeChatSnapshot(current, response, options) {
  var incomingRevision = window.RNAssistantRunViewState.sessionRevision(response);
  var previousRevision = current ? current.sessionRevision : null;
  if (options && Number.isSafeInteger(options.knownRevision) &&
      (previousRevision === null || options.knownRevision > previousRevision)) previousRevision = options.knownRevision;
  if (previousRevision !== null && (incomingRevision === null || incomingRevision < previousRevision)) return current;
  var next = Object.assign({}, current || createOfficeChatSnapshot(response.activeChatId || response.ActiveChatId));
  var detailDeferred = !!(response.detailDeferred || response.DetailDeferred);
  if (response.chatReadOnly !== undefined) next.chatReadOnly = !!response.chatReadOnly;
  next.sessionRevision = incomingRevision;
  if (detailDeferred) {
    next.messages = [];
    next.messageStartIndex = 0;
    next.messageTotalCount = response.messageTotalCount || response.MessageTotalCount || 0;
    next.context = {}; next.contextUsage = {}; next.artifacts = [];
    next.artifactLibrary = { sessionRevision: incomingRevision || 0, heads: [] };
  }
  next.activeRunViewState = window.RNAssistantRunViewState.normalize(
    response.runViewState !== undefined ? response.runViewState : response.RunViewState);
  next.userInput = response.userInput || null;
  if (response.activeChatModel !== undefined || response.ActiveChatModel !== undefined)
    next.activeChatModel = response.activeChatModel || response.ActiveChatModel || "";
  if (response.activeChatMode !== undefined || response.ActiveChatMode !== undefined)
    next.activeChatMode = response.activeChatMode || response.ActiveChatMode || "agent";
  if (response.activeChatReasoning !== undefined || response.ActiveChatReasoning !== undefined)
    next.activeChatReasoning = !!(response.activeChatReasoning || response.ActiveChatReasoning);
  if (response.context || response.Context) next.context = response.context || response.Context;
  if (response.contextUsage || response.ContextUsage) next.contextUsage = response.contextUsage || response.ContextUsage;
  if (response.messages || response.Messages) {
    var incomingMessages = response.messages || response.Messages;
    var windowed = window.RNAssistantConversationState.messageWindow(next, {
      messages: incomingMessages,
      messageStartIndex: response.messageStartIndex !== undefined ? response.messageStartIndex : (response.MessageStartIndex || 0),
      messageTotalCount: response.messageTotalCount !== undefined ? response.messageTotalCount :
        response.MessageTotalCount !== undefined ? response.MessageTotalCount : incomingMessages.length
    }, Number.isSafeInteger(previousRevision) && previousRevision === incomingRevision,
      !!(options && options.latestMessages) || detailDeferred);
    next.messages = windowed.messages;
    next.messageStartIndex = windowed.messageStartIndex;
    next.messageTotalCount = windowed.messageTotalCount;
  }
  if (response.artifacts !== undefined || response.Artifacts !== undefined)
    next.artifacts = response.artifacts || response.Artifacts || [];
  if (response.artifactLibrary !== undefined || response.ArtifactLibrary !== undefined)
    next.artifactLibrary = response.artifactLibrary || response.ArtifactLibrary || { sessionRevision: incomingRevision || 0, heads: [] };
  if (response.activeContextCheckpointId !== undefined || response.ActiveContextCheckpointId !== undefined)
    next.activeContextCheckpointId = response.activeContextCheckpointId || response.ActiveContextCheckpointId || "";
  if (response.activeHtmlArtifactId !== undefined || response.ActiveHtmlArtifactId !== undefined)
    next.activeHtmlArtifactId = response.activeHtmlArtifactId || response.ActiveHtmlArtifactId || "";
  if (response.activeTaskListArtifactId !== undefined || response.ActiveTaskListArtifactId !== undefined)
    next.activeTaskListArtifactId = response.activeTaskListArtifactId || response.ActiveTaskListArtifactId || "";
  if (response.activePlanDocumentArtifactId !== undefined || response.ActivePlanDocumentArtifactId !== undefined)
    next.activePlanDocumentArtifactId = response.activePlanDocumentArtifactId || response.ActivePlanDocumentArtifactId || "";
  var preview = response.modelProgress || response.ModelProgress;
  if (preview) {
    var runId = preview.runId || preview.RunId;
    RNAssistantConversationState.retainUnsavedAttempt(next, runId, preview.unsavedAttempt || preview.UnsavedAttempt, preview.stepId || preview.StepId);
    if (next.activeRunViewState && next.activeRunViewState.runId === runId && next.activeRunViewState.lifecycle === "running" &&
        typeof trackChatProgressRun === "function") {
      var run = trackChatProgressRun(next.activeChatId, runId);
      applyOfficeModelProgress(run, preview);
      next.liveRun = run;
    }
  }
  return RNAssistantConversationState.preserveUnsavedAttempts(current, next);
}
function createOfficeChatProjection(chatId) {
  var owner = window.RNAssistantConversationState.createSnapshotOwner(officeChatSource(chatId), mergeOfficeChatSnapshot);
  owner.accept(createOfficeChatSnapshot(chatId));
  return owner;
}
function officeChatProjection() { return selectedOfficeProjection; }
function officeChatSnapshot() {
  return selectedOfficeProjection && selectedOfficeProjection.snapshot() || emptyOfficeChatSnapshot;
}
function officeChatLiveRun() { return officeChatSnapshot().liveRun; }
function publishOfficeChatRun(chatId, run) {
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(chatId);
  if (component) {
    component.snapshot().liveRun = run || null;
    component.stream(false);
  }
  var projection = officeChatProjection();
  if (!projection || !projection.isCurrent() || projection.target.sessionId !== chatId) return false;
  projection.snapshot().liveRun = run || null;
  return true;
}
function setOfficeChatSnapshotField(name, value) {
  if (!selectedOfficeProjection || !selectedOfficeProjection.isCurrent())
    throw new Error("Нет представления Office-чата для обновления.");
  selectedOfficeProjection.snapshot()[name] = value;
}
function clearOfficeChatProjection() {
  var component = selectedOfficeProjection && window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(selectedOfficeProjection.target.sessionId);
  if (selectedOfficeProjection && !component) selectedOfficeProjection.dispose();
  selectedOfficeProjection = null;
}
function selectOfficeChatProjection(chatId, placement) {
  if (selectedOfficeProjection && selectedOfficeProjection.isCurrent() &&
      selectedOfficeProjection.target.sessionId === chatId && !placement) return selectedOfficeProjection;
  clearOfficeChatProjection();
  if (!chatId) return null;
  if (window.RNAssistantConversationPanel) {
    RNAssistantConversationPanel.open({ source: "office", sessionId: chatId }, placement);
    var component = RNAssistantConversationPanel.office(chatId);
    if (component) { selectedOfficeProjection = component.projection(); return selectedOfficeProjection; }
    return null;
  }
  selectedOfficeProjection = createOfficeChatProjection(chatId);
  return selectedOfficeProjection;
}

function sortedChatSessions(chats) {
  return (chats || []).slice().sort(function (left, right) {
    var leftTime = Date.parse(left.LastActivityUtc || left.lastActivityUtc) || 0;
    var rightTime = Date.parse(right.LastActivityUtc || right.lastActivityUtc) || 0;
    if (leftTime !== rightTime) return rightTime - leftTime;
    var leftId = chatId(left);
    var rightId = chatId(right);
    return leftId < rightId ? -1 : (leftId > rightId ? 1 : 0);
  });
}

function renderChatSessions(options) {
  if (typeof isPanelActive === "function" && !isPanelActive("chat")) return;
  if (!$("chatSessionList")) return;
  renderChatSessionList(sortedChatSessions(state.chats));

  if (window.RNAssistantDockWorkspace) RNAssistantDockWorkspace.updateContext();
  if (options && options.navigationOnly) return;
  if (window.RNAssistantConversationPanel) RNAssistantConversationPanel.each(function (component) { component.controls(); });
  if (window.RNAssistantChatInspector) window.RNAssistantChatInspector.render();
}

function renderOfficeChatHeader(component) {
  var node = component.node, snapshot = component.snapshot(), id = component.target.sessionId;
  var chat = (state.chats || []).find(function (value) { return chatId(value) === id; });
  var current = !chat || chatIsCurrentDocument(chat);
  node("documentNotice").classList.toggle("hidden", current);
  node("openDocumentButton").hidden = current || !chatDocumentPath(chat);
  var compactable = (snapshot.messages || []).filter(function (message) { return !messageActivity(message); }).length;
  node("compactContextButton").hidden = !id || compactable < 3;
  node("compactContextButton").disabled = component.composer.preferences().disabled || compactable < 3;
}

function activeChatSummary() {
  return (state.chats || []).filter(function (chat) {
    return chatId(chat) === state.activeChatId;
  })[0] || null;
}

function chatSummaryRunViewState(chat) {
  return window.RNAssistantRunViewState.fromChatSummary(chat);
}

function formatChatMessageCount(count) {
  count = Math.max(0, Number(count) || 0);
  var mod100 = count % 100;
  var mod10 = count % 10;
  var noun = mod100 >= 11 && mod100 <= 14
    ? "сообщений"
    : (mod10 === 1 ? "сообщение" : (mod10 >= 2 && mod10 <= 4 ? "сообщения" : "сообщений"));
  return count + " " + noun;
}

function activeChatUsesCurrentDocument() {
  var active = activeChatSummary();
  return !active || chatIsCurrentDocument(active);
}

function chatDraftStore() {
  state.chatDrafts = state.chatDrafts || {};
  return state.chatDrafts;
}

var chatDraftVersion = 0;
var workspacePendingInputs = Object.create(null);
var draftWrites = Object.create(null);
var draftStoreReady = false;
var draftStoreLoadError = null;
var draftStoreGeneration = 0;
var draftDebounceMs = 250;
var draftMaxWaitMs = 1000;
function persistentDraft(key) {
  var saved = chatDraftStore()[key];
  if (key.indexOf("office:") === 0) {
    var chatIdValue = key.slice(7), officePending = (state.inboxSubmissions || {})[chatIdValue];
    return { Owner: "office", ChatId: chatIdValue, Text: saved ? saved.text : "",
      ResourceDraftIds: saved ? (saved.attachments || []).map(officeDraftAttachmentId) : [],
      NextAnnotationNumber: saved ? saved.nextAnnotationNumber || 1 : 1,
      PendingVisualAnnotation: saved ? saved.pendingVisualAnnotation || null : null,
      PendingOfficeInput: officePending && !officePending.Answers ? { OperationId: officePending.OperationId,
        Text: officePending.Text, ResourceDraftIds: officePending.Attachments.map(officeDraftAttachmentId),
        Delivery: officePending.Delivery, SteerRunId: officePending.SteerRunId || null,
        SteerPendingId: officePending.SteerPendingId || null,
        MatchesDraftVersion: !!saved && saved.version === officePending.draftVersion } : null };
  }
  var pair = JSON.parse(key.slice(10)), entry = workspacePendingInputs[key], pending = entry && entry.input;
  return { Owner: "workspace", WorkspaceId: pair[0], SessionId: pair[1],
    Text: saved ? saved.text : "", Mode: saved ? saved.mode : "agent", Reasoning: saved ? saved.reasoning : false,
    ResourceDraftIds: saved ? (saved.attachments || []).map(officeDraftAttachmentId) : [],
    NextAnnotationNumber: saved ? saved.nextAnnotationNumber || 1 : 1,
    PendingVisualAnnotation: saved ? saved.pendingVisualAnnotation || null : null,
    PendingInput: pending ? { RequestId: pending.requestId, Message: pending.message, SteerRunId: pending.SteerRunId || null, Enqueue: !!pending.Enqueue,
      MatchesDraftVersion: !!saved && saved.version === entry.draftVersion,
      ResourceDraftIds: pending.ResourceDraftIds || [], Mode: pending.Mode, Reasoning: pending.ReasoningEnabled,
      EditMessageId: pending.EditMessageId || null, ExpectedRevision: pending.ExpectedRevision } : null };
}
function persistDraft(key, immediate, pendingChanged) {
  if (!key || !draftStoreReady) return Promise.resolve();
  var entry = draftWrites[key] || (draftWrites[key] = {
    revision: 0, saved: 0, running: null, timer: null, start: null, started: false, startedAt: 0 });
  if (immediate && !pendingChanged && !entry.running && entry.saved === entry.revision) return Promise.resolve();
  ++entry.revision;

  function schedule() {
    if (entry.timer) window.clearTimeout(entry.timer);
    var remaining = draftMaxWaitMs - (Date.now() - entry.startedAt);
    if (immediate) { entry.start(); return; }
    entry.timer = window.setTimeout(function () { entry.start(); },
      Math.max(0, Math.min(draftDebounceMs, remaining)));
  }

  if (!entry.running) {
    entry.startedAt = Date.now();
    entry.running = new Promise(function (resolve, reject) {
      entry.start = function () {
        if (entry.timer) window.clearTimeout(entry.timer);
        entry.timer = null;
        entry.start = null;
        entry.started = true;
        var generation = draftStoreGeneration;
        (async function () {
          while (entry.saved !== entry.revision && generation === draftStoreGeneration) {
            var revision = entry.revision, snapshot = persistentDraft(key);
            var result = await send("saveChatDraft", snapshot);
            if (!result || result.saved !== true) throw new Error("Черновик не был сохранён.");
            entry.saved = revision;
          }
        })().then(resolve, reject);
      };
      schedule();
    });
    entry.running.then(function () {
      entry.running = null; entry.started = false; entry.startedAt = 0;
    }, function (error) {
      entry.running = null; entry.started = false; entry.startedAt = 0;
      log("Черновик не сохранён: " + (error.detail || error.message), "error");
    });
  } else if (!entry.started) {
    schedule();
  }
  return entry.running;
}
function requirePersistedDraft(key, pendingChanged) {
  if (!draftStoreReady) return Promise.reject(draftStoreLoadError || new Error("Черновики ещё не восстановлены."));
  return persistDraft(key, true, pendingChanged);
}
function flushWorkspaceDraft(target) { return requirePersistedDraft(workspaceDraftKey(target)); }
function flushOfficeDraft(chatIdValue, pendingChanged) { return requirePersistedDraft(officeDraftKey(chatIdValue), pendingChanged); }
async function hydrateChatDrafts() {
  if (draftStoreReady) return;
  var response = await send("getChatDrafts", {});
  (response.drafts || []).forEach(function (view) {
    var item = view.draft || {}, key = item.Owner === "office" ? officeDraftKey(item.ChatId) :
      workspaceDraftKey({ workspaceId: item.WorkspaceId, sessionId: item.SessionId });
    if (!key || chatDraftStore()[key]) return;
    if (item.Owner === "office") {
      var restoredAttachments = (item.ResourceDraftIds || []).map(function (id) {
        return (view.attachments || []).find(function (attachment) { return officeDraftAttachmentId(attachment) === id; }) ||
          { Id: id, FileName: "Недоступное вложение", Kind: "file", Size: 0,
            ExtractionWarning: "Подготовленный файл недоступен. Проверьте историю отправки или удалите вложение.", unavailable: true };
      });
      chatDraftStore()[key] = { text: item.Text || "", attachments: restoredAttachments,
        nextAnnotationNumber: item.NextAnnotationNumber || 1,
        pendingVisualAnnotation: item.PendingVisualAnnotation || null, version: ++chatDraftVersion };
      var officePending = item.PendingOfficeInput;
      if (officePending) {
        var attachmentIds = officePending.ResourceDraftIds || [];
        var pendingAttachments = attachmentIds.map(function (id) {
          return restoredAttachments.find(function (attachment) { return officeDraftAttachmentId(attachment) === id; }) ||
            { Id: id, unavailable: true };
        });
        var fingerprint = officeInputFingerprint(item.ChatId, officePending.Text, attachmentIds, officePending.Delivery,
          null, officePending.SteerRunId, officePending.SteerPendingId);
        var submission = { fingerprint: fingerprint, OperationId: officePending.OperationId,
          Text: officePending.Text, Attachments: pendingAttachments, Delivery: officePending.Delivery,
          SteerRunId: officePending.SteerRunId, SteerPendingId: officePending.SteerPendingId,
          draftVersion: officePending.MatchesDraftVersion ? chatDraftStore()[key].version : null,
          Answers: null, localStatus: "unconfirmed" };
        state.inboxSubmissions = state.inboxSubmissions || {};
        state.inboxSubmissions[item.ChatId] = submission;
        if (typeof chatInputEchoes === "function") chatInputEchoes(item.ChatId).push(submission);
      }
      if (view.attachmentError) {
        if (typeof setAttachmentStatus === "function") setAttachmentStatus(item.ChatId, view.attachmentError, "warning");
        else log(view.attachmentError, "warning");
      }
    } else if (item.Owner === "workspace") {
      chatDraftStore()[key] = { text: item.Text || "", mode: item.Mode || "agent",
        reasoning: !!item.Reasoning, attachments: (item.ResourceDraftIds || []).map(function (id) {
          return (view.attachments || []).find(function (attachment) { return officeDraftAttachmentId(attachment) === id; }) ||
            { Id: id, FileName: "Недоступная аннотация", unavailable: true };
        }), nextAnnotationNumber: item.NextAnnotationNumber || 1,
        pendingVisualAnnotation: item.PendingVisualAnnotation || null, version: ++chatDraftVersion };
      var pending = item.PendingInput;
      if (pending) workspacePendingInputs[key] = {
        draftVersion: pending.MatchesDraftVersion === true ? chatDraftStore()[key].version : null,
        input: { sessionId: item.SessionId, requestId: pending.RequestId,
        message: pending.Message, SteerRunId: pending.SteerRunId || null, Enqueue: !!pending.Enqueue, ResourceDraftIds: pending.ResourceDraftIds || [],
        Mode: pending.Mode, ReasoningEnabled: !!pending.Reasoning,
        EditMessageId: pending.EditMessageId || null, ExpectedRevision: pending.ExpectedRevision == null ? null : pending.ExpectedRevision } };
      if (view.attachmentError) log(view.attachmentError, "warning");
    }
  });
  draftStoreReady = true;
  draftStoreLoadError = null;
  if (window.RNAssistantConversationPanel) RNAssistantConversationPanel.each(function (component) {
    component.restoreDraft();
    if (component.target.source === "workspace" && pendingWorkspaceInput(component.target)) component.refresh();
    else if (component.target.source === "office" && state.inboxSubmissions && state.inboxSubmissions[component.target.sessionId]) component.pollInbox();
  });
  else if (state.activeChatId) restoreChatDraft(state.activeChatId);
}
function resetChatDrafts() {
  ++draftStoreGeneration;
  state.chatDrafts = {};
  state.inboxSubmissions = {};
  state.chatInputEchoes = {};
  workspacePendingInputs = Object.create(null);
  draftWrites = Object.create(null);
  draftStoreReady = true;
  draftStoreLoadError = null;
}
function failChatDraftHydration(error) { draftStoreLoadError = error; }
function flushAllChatDrafts() {
  return Promise.all(Object.keys(draftWrites).map(function (key) { return persistDraft(key, true); }));
}
function forgetOfficeDraft(chatIdValue) {
  var key = officeDraftKey(chatIdValue);
  if (key) { delete chatDraftStore()[key]; persistDraft(key).catch(function () {}); }
}
function workspaceDraftKey(target) {
  return target && target.workspaceId && target.sessionId
    ? "workspace:" + JSON.stringify([target.workspaceId, target.sessionId]) : null;
}
function readWorkspaceDraft(target) {
  var key = workspaceDraftKey(target);
  return key ? chatDraftStore()[key] || null : null;
}
function saveWorkspaceDraft(target, draft) {
  var key = workspaceDraftKey(target);
  if (!key) return null;
  var prior = chatDraftStore()[key] || {};
  var saved = { text: draft.text || "", mode: draft.mode === "plan" ? "plan" : "agent",
    reasoning: !!draft.reasoning,
    attachments: draft.attachments === undefined ? prior.attachments || [] : draft.attachments,
    nextAnnotationNumber: draft.nextAnnotationNumber === undefined ? prior.nextAnnotationNumber || 1 : draft.nextAnnotationNumber,
    pendingVisualAnnotation: draft.pendingVisualAnnotation === undefined ? prior.pendingVisualAnnotation || null : draft.pendingVisualAnnotation,
    version: ++chatDraftVersion };
  chatDraftStore()[key] = saved;
  persistDraft(key).catch(function () {});
  return saved;
}
function updateWorkspaceDraft(target, changes) {
  var saved = readWorkspaceDraft(target) || { text: "", mode: "agent", reasoning: false };
  return saveWorkspaceDraft(target, Object.assign({}, saved, changes));
}
function reserveWorkspaceAnnotationNumber(target) {
  var saved = readWorkspaceDraft(target) || { nextAnnotationNumber: 1 };
  var number = saved.nextAnnotationNumber || 1;
  updateWorkspaceDraft(target, { nextAnnotationNumber: number + 1 });
  return number;
}
function acceptWorkspaceDraft(target, text, version) {
  var saved = readWorkspaceDraft(target);
  if (!saved || saved.version !== version || saved.text.trim() !== text) return null;
  return saveWorkspaceDraft(target, { text: "", mode: saved.mode, reasoning: saved.reasoning,
    attachments: [], pendingVisualAnnotation: null, nextAnnotationNumber: saved.nextAnnotationNumber });
}
function forgetWorkspaceDraft(target) {
  var key = workspaceDraftKey(target);
  if (key) { delete chatDraftStore()[key]; delete workspacePendingInputs[key]; persistDraft(key).catch(function () {}); }
}
function prepareWorkspaceInput(target, text, options) {
  var key = workspaceDraftKey(target), entry = workspacePendingInputs[key], pending = entry && entry.input;
  var ids = options.EditMessageId ? [] : ((readWorkspaceDraft(target) || {}).attachments || []).map(officeDraftAttachmentId);
  if (!pending || pending.message !== text || pending.Mode !== options.Mode ||
      (pending.SteerRunId || null) !== (options.SteerRunId || null) ||
      pending.ReasoningEnabled !== options.ReasoningEnabled ||
      (pending.EditMessageId || null) !== (options.EditMessageId || null) ||
      (pending.ExpectedRevision == null ? null : pending.ExpectedRevision) !==
        (options.ExpectedRevision == null ? null : options.ExpectedRevision) ||
      JSON.stringify(pending.ResourceDraftIds || []) !== JSON.stringify(ids) || !!pending.Enqueue !== !!options.Enqueue)
    pending = { sessionId: target.sessionId, requestId: crypto.randomUUID(),
      message: text, SteerRunId: options.SteerRunId || null, Enqueue: !!options.Enqueue, ResourceDraftIds: ids, Mode: options.Mode, ReasoningEnabled: options.ReasoningEnabled,
      EditMessageId: options.EditMessageId || null, ExpectedRevision: options.ExpectedRevision === undefined ? null : options.ExpectedRevision };
  workspacePendingInputs[key] = { input: pending,
    draftVersion: options.EditMessageId ? null : (readWorkspaceDraft(target) || {}).version };
  persistDraft(key).catch(function () {});
  return pending;
}
function acknowledgeWorkspaceInput(target, input) {
  var key = workspaceDraftKey(target);
  if (workspacePendingInputs[key] && workspacePendingInputs[key].input === input) {
    delete workspacePendingInputs[key]; persistDraft(key).catch(function () {});
  }
}
function acceptWorkspaceInput(target, input, text, version) {
  var key = workspaceDraftKey(target), entry = workspacePendingInputs[key];
  var matched = entry && entry.input === input;
  if (matched) delete workspacePendingInputs[key];
  // Persist acknowledgement and clearing together. A crash between two saves
  // must not leave the submitted text without its retry/receipt identity.
  var cleared = acceptWorkspaceDraft(target, text, version);
  if (!cleared && matched) persistDraft(key).catch(function () {});
  return cleared;
}
function pendingWorkspaceInput(target) { return workspacePendingInputs[workspaceDraftKey(target)] || null; }
window.RNAssistantChatDrafts = { readWorkspace: readWorkspaceDraft, saveWorkspace: saveWorkspaceDraft,
  updateWorkspace: updateWorkspaceDraft, reserveWorkspaceAnnotationNumber: reserveWorkspaceAnnotationNumber,
  acceptWorkspace: acceptWorkspaceDraft, forgetWorkspace: forgetWorkspaceDraft,
  prepareWorkspaceInput: prepareWorkspaceInput, acknowledgeWorkspaceInput: acknowledgeWorkspaceInput,
  acceptWorkspaceInput: acceptWorkspaceInput,
  pendingWorkspaceInput: pendingWorkspaceInput,
  flushWorkspace: flushWorkspaceDraft, flushOffice: flushOfficeDraft,
  flushAll: flushAllChatDrafts, hydrate: hydrateChatDrafts, hydrationFailed: failChatDraftHydration,
  reset: resetChatDrafts };

function officeDraftKey(chatIdValue) { return chatIdValue ? "office:" + chatIdValue : null; }
function readOfficeDraft(chatIdValue) {
  var key = officeDraftKey(chatIdValue);
  return key ? chatDraftStore()[key] || null : null;
}

function officeChatDraftText() {
  if (!window.RNAssistantWorkspaceChat || window.RNAssistantWorkspaceChat.owner() === "office")
    return $("chatInput") ? $("chatInput").value : "";
  var draft = readOfficeDraft(state.activeChatId);
  return draft ? draft.text : "";
}

function officeDraftAttachmentId(item) { return item && (item.Id || item.id) || ""; }

function retainUnsentInputAttachments(drafts, sent) {
  return (drafts || []).filter(function (item) {
    var submitted = (sent || []).some(function (attachment) {
      return officeDraftAttachmentId(attachment) === officeDraftAttachmentId(item);
    });
    if (submitted && item.previewUrl) URL.revokeObjectURL(item.previewUrl);
    return !submitted;
  });
}

function saveOfficeDraft(chatIdValue, text, attachments, changed, nextAnnotationNumber, pendingVisualAnnotation) {
  var key = officeDraftKey(chatIdValue);
  if (!key) return null;
  var drafts = chatDraftStore();
  var previous = drafts[key];
  attachments = (attachments || []).slice();
  nextAnnotationNumber = nextAnnotationNumber || previous && previous.nextAnnotationNumber || 1;
  if (pendingVisualAnnotation === undefined)
    pendingVisualAnnotation = previous && previous.pendingVisualAnnotation || null;
  if (!text && !attachments.length && nextAnnotationNumber === 1 && !pendingVisualAnnotation) {
    delete drafts[key];
    persistDraft(key).catch(function () {});
    return null;
  }
  if (!changed && previous && previous.text === text &&
      (previous.attachments || []).length === attachments.length &&
      (previous.attachments || []).every(function (item, index) {
        return officeDraftAttachmentId(item) === officeDraftAttachmentId(attachments[index]);
      })) return previous;
  drafts[key] = { text: text, attachments: attachments,
    nextAnnotationNumber: nextAnnotationNumber,
    pendingVisualAnnotation: pendingVisualAnnotation, version: ++chatDraftVersion };
  persistDraft(key).catch(function () {});
  return drafts[key];
}

function acceptOfficeDraft(chatIdValue, text, version, sentAttachments) {
  var draft = readOfficeDraft(chatIdValue);
  if (!draft) return null;
  var remaining = retainUnsentInputAttachments(draft.attachments, sentAttachments);
  return saveOfficeDraft(chatIdValue, draft.version === version && draft.text.trim() === text ? "" : draft.text,
    remaining, false, remaining.length || draft.pendingVisualAnnotation ? draft.nextAnnotationNumber : 1,
    draft.pendingVisualAnnotation || null);
}

function setPendingOfficeAnnotation(chatIdValue, pending) {
  var draft = readOfficeDraft(chatIdValue);
  return saveOfficeDraft(chatIdValue, draft ? draft.text : "", draft ? draft.attachments : [],
    true, draft ? draft.nextAnnotationNumber : 1, pending || null);
}

function reserveOfficeAnnotationNumber(chatIdValue) {
  var draft = readOfficeDraft(chatIdValue);
  var next = draft && draft.nextAnnotationNumber || 1;
  if (next > 1000000) throw new Error("Лимит номеров аннотаций достигнут.");
  saveOfficeDraft(chatIdValue, draft ? draft.text : "", draft ? draft.attachments : [], true, next + 1);
  return next;
}

window.RNAssistantChatDrafts.readOffice = readOfficeDraft;
window.RNAssistantChatDrafts.saveOffice = saveOfficeDraft;
window.RNAssistantChatDrafts.acceptOffice = acceptOfficeDraft;
window.RNAssistantChatDrafts.reserveOfficeAnnotationNumber = reserveOfficeAnnotationNumber;
window.RNAssistantChatDrafts.setPendingOfficeAnnotation = setPendingOfficeAnnotation;
window.RNAssistantChatDrafts.forgetOffice = forgetOfficeDraft;

function captureChatDraft(chatIdValue, changed) {
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(chatIdValue);
  if (component) return component.captureDraft(changed);
  if (!chatIdValue) return null;
  var target = officeComposerTarget(chatIdValue);
  if (!chatComposer().current(target)) return readOfficeDraft(chatIdValue);
  var attachments = (state.draftAttachments || []).slice();
  return chatComposer().captureDraft(target, function (text) { return saveOfficeDraft(chatIdValue, text, attachments, changed); });
}

function restoreChatDraft(chatIdValue) {
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(chatIdValue);
  if (component) { state.draftAttachments = (readOfficeDraft(chatIdValue) && readOfficeDraft(chatIdValue).attachments || []).slice(); component.restoreDraft(); return; }
  var draft = readOfficeDraft(chatIdValue);
  state.draftAttachments = draft && draft.attachments ? draft.attachments.slice() : [];
  if (typeof renderAttachmentDrafts === "function") {
    renderAttachmentDrafts();
  }
  if (chatComposer().restoreDraft(officeComposerTarget(chatIdValue), draft)) {
    updateComposerInputState();
    chatComposer().defer(resizeChatInput);
  }
}

function officeChatSource(chatId) {
  return window.RNAssistantConversationState.createSnapshotSource({ source: "office", sessionId: chatId }, function (response) {
    return { source: "office", sessionId: response.activeChatId || response.ActiveChatId || "" };
  });
}

function applyChatStateForChat(response, expectedChatId) {
  if (!expectedChatId) return false;
  officeChatSource(expectedChatId).accept(response);
  if (window.RNAssistantConversationPanel) {
    var component = RNAssistantConversationPanel.office(expectedChatId);
    if (component) return component.accept(response);
    applyChatCatalogState(response);
    return false;
  }
  if (state.activeChatId === expectedChatId) {
    return applyChatState(response);
  }
  applyChatCatalogState(response);
  return false;
}

function applyChatPreferenceStateForChat(response, expectedChatId) {
  response = response || {};
  var responseChatId = response.chatId || response.ChatId || "";
  if (!expectedChatId || responseChatId !== expectedChatId || state.activeChatId !== expectedChatId) return false;
  var revision = window.RNAssistantRunViewState.sessionRevision(response);
  if (!window.RNAssistantRunViewState.accept(state.chatProjectionRevisions, responseChatId, revision)) return false;
  state.activeChatModel = response.model || response.Model || "";
  state.activeChatMode = response.mode || response.Mode || "agent";
  state.mutationPolicy = response.mutationPolicy || "Ask";
  state.chatReadOnly = response.chatReadOnly === true;
  state.activeChatReasoning = !!(response.reasoningEnabled || response.ReasoningEnabled);
  if (response.contextUsage || response.ContextUsage) {
    state.contextUsage = response.contextUsage || response.ContextUsage;
    syncTokenEstimateCalibrationFromUsage();
  }
  renderChatSessions();
  renderContextMeter();
  renderModelControls();
  if (typeof renderSendControls === "function") renderSendControls();
  return true;
}

function applyPushedChatState(message) {
  message = message || {};
  var response = message.payload || message.Payload || {};
  var scope = String(message.scope || message.Scope || "catalog").toLowerCase();
  if (scope === "selection") {
    var requestId = message.id || message.Id || "";
    var pending = (state.pending || {})[requestId];
    var selectedView = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(pending && pending.payload && pending.payload.chatId);
    if (window.RNAssistantConversationPanel && (!selectedView || RNAssistantConversationPanel.selected() !== selectedView ||
        state.chatNavigationTargetId !== pending.payload.chatId)) return false;
    if (pending && pending.type === "selectChat" && pending.payload && pending.payload.chatId &&
        officeChatSource(pending.payload.chatId).matches(response) && (response.detailDeferred || response.DetailDeferred)) {
      // A native selection preview must not blank an already loaded view while
      // waiting for the same selection's full response.
      if (selectedView && !selectedView.loading && selectedView.snapshot().sessionRevision !== null) {
        applyChatCatalogState(response); return false;
      }
      return applyChatState(response);
    }
    return false;
  }
  var addressed = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(response.activeChatId || response.ActiveChatId);
  if (scope === "full" && addressed) return addressed.accept(response);
  var projection = officeChatProjection();
  if (!window.RNAssistantConversationPanel && scope === "full" && projection && projection.isCurrent() &&
      projection.target.sessionId === state.activeChatId && officeChatSource(projection.target.sessionId).matches(response)) {
    return applyChatState(response);
  }
  applyChatCatalogState(response);
  return false;
}

function applyLibraryCatalogState(response) {
  var changed = false;
  response = response || {};
  if (response.tools !== undefined) {
    var selectedTool = state.tools[state.selectedToolIndex];
    var selectedToolId = selectedTool && selectedTool.Id || "";
    var responseTools = toolLibraryItemsFromContract(response.tools);
    if (state.toolLibraryDirty && typeof reconcileToolLibraryCatalog === "function") {
      reconcileToolLibraryCatalog(responseTools);
    } else {
      state.tools = responseTools;
      if (typeof acceptToolLibraryState === "function") acceptToolLibraryState();
    }
    if (selectedToolId) {
      state.selectedToolIndex = state.tools.findIndex(function (tool) {
        return String(tool && tool.Id || "").toLowerCase() === String(selectedToolId).toLowerCase();
      });
    }
    state.toolLibraryLoaded = true;
    changed = true;
  }
  if (response.skills !== undefined) {
    var selectedSkill = state.skills[state.selectedSkillIndex];
    var selectedSkillId = selectedSkill && selectedSkill.Id || "";
    var responseSkills = skillLibraryItemsFromContract(response.skills);
    if (state.skillLibraryDirty && typeof reconcileSkillLibraryCatalog === "function") {
      reconcileSkillLibraryCatalog(responseSkills);
    } else {
      state.skills = typeof preserveSkillSourceState === "function"
        ? preserveSkillSourceState(responseSkills)
        : responseSkills;
      if (typeof acceptSkillLibraryState === "function") acceptSkillLibraryState();
    }
    if (selectedSkillId) {
      state.selectedSkillIndex = state.skills.findIndex(function (skill) {
        return String(skill && skill.Id || "").toLowerCase() === String(selectedSkillId).toLowerCase();
      });
    }
    state.skillLibraryLoaded = true;
    changed = true;
  }
  return changed;
}

function prepareOfficeChatSelection(nextChatId, skipDraftCapture) {
  if (state.activeChatId === nextChatId) return;
    if (!skipDraftCapture) captureChatDraft(state.activeChatId);
    if (typeof cancelVbaModuleRead === "function") cancelVbaModuleRead();
    if (typeof cancelVbaModuleWrite === "function") cancelVbaModuleWrite();
    if (typeof cancelSkillSourceRead === "function") cancelSkillSourceRead();
    if (typeof cancelSkillSourceWrite === "function") cancelSkillSourceWrite();
    if (typeof cancelToolLibraryWrite === "function") cancelToolLibraryWrite();
    if (typeof cancelToolSourceRead === "function") cancelToolSourceRead();
    if (typeof cancelToolDocumentationRead === "function") cancelToolDocumentationRead();
    if (typeof releasePromptEditorContext === "function") releasePromptEditorContext();
    if (typeof window.closeArtifactViewerResources === "function") window.closeArtifactViewerResources();
    state.artifactViewerPages = {};
    state.artifactViewerThumbnails = { items: {}, order: [], queue: [], pending: 0 };
    state.artifactImageGalleryContext = null;
}

function applyChatState(response, skipDraftCapture, options) {
  response = response || {};
  var detailDeferred = !!(response.detailDeferred || response.DetailDeferred);
  var previousChatId = state.activeChatId || "";
  var hasResponseChatId = response.activeChatId !== undefined || response.ActiveChatId !== undefined;
  var nextChatId = hasResponseChatId
    ? (response.activeChatId || response.ActiveChatId || "")
    : previousChatId;
  var incomingRevision = window.RNAssistantRunViewState.sessionRevision(response);
  var previousRevision = Object.prototype.hasOwnProperty.call(state.chatProjectionRevisions || {}, nextChatId)
    ? state.chatProjectionRevisions[nextChatId] : null;
  if (!window.RNAssistantRunViewState.accept(state.chatProjectionRevisions, nextChatId, incomingRevision)) {
    applyRevisionedChatSummaryState(response);
    return false;
  }
  if (response.inbox && typeof applyChatInbox === "function") applyChatInbox(response.inbox, true);
  state.chatStateApplyVersion = (state.chatStateApplyVersion || 0) + 1;
  var chatChanged = previousChatId !== nextChatId;
  prepareOfficeChatSelection(nextChatId, skipDraftCapture);
  var projection = selectOfficeChatProjection(nextChatId, options && options.placement);
  if (projection) projection.accept(hasResponseChatId ? response :
    Object.assign({ activeChatId: nextChatId }, response), Object.assign({}, options, { knownRevision: previousRevision }));
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(nextChatId);
  if (component) {
    component.loading = detailDeferred; component.loadError = "";
    if (!detailDeferred) component.hasSnapshot = true;
  }
  state.activeChatId = nextChatId;
  state.chatDetailPending = detailDeferred;
  state.chatDetailError = "";
  if (detailDeferred) {
    state.htmlWorkspace = { files: [], dataSources: [], history: [], redoHistory: [], redoBranches: [],
      recovery: { status: "empty", canMutate: false } };
  }
  if (response.activeChatMode !== undefined || response.ActiveChatMode !== undefined) {
    state.mutationPolicy = response.mutationPolicy || "Ask";
    state.chatReadOnly = response.chatReadOnly === true;
  }
  if (response.chats !== undefined || response.Chats !== undefined) {
    state.chats = window.RNAssistantRunViewState.mergeCatalog(
      state.chats, response.chats || response.Chats || [], state.chatProjectionRevisions);
  }
  if (response.catalogChanges || response.CatalogChanges) {
    state.chats = window.RNAssistantRunViewState.applyCatalogChanges(
      state.chats, response.catalogChanges || response.CatalogChanges, state.chatProjectionRevisions);
  }
  if (typeof reconcileTerminalChatRuns === "function") reconcileTerminalChatRuns();
  RNAssistantChatGroups.accept(response.groupScopes);
  if (response.documents !== undefined || response.Documents !== undefined) {
    state.documents = response.documents || response.Documents || [];
  }
  var libraryChanged = applyLibraryCatalogState(response);
  if ((response.messages || response.Messages) && typeof reconcileChatInputEchoes === "function")
    reconcileChatInputEchoes(nextChatId, officeChatSnapshot().messages);
  if (nextChatId && (response.contextUsage || response.ContextUsage)) syncTokenEstimateCalibrationFromUsage();
  if ((response.htmlWorkspace || response.HtmlWorkspace) ) {
    var nextWorkspace = response.htmlWorkspace || response.HtmlWorkspace;
    state.htmlWorkspace = nextWorkspace;
  }
  if (chatChanged) {
    restoreChatDraft(state.activeChatId);
    if (typeof clearSendError === "function") clearSendError();
  }
  if (typeof restoreActiveChatRun === "function") restoreActiveChatRun(false);
  renderChatSessions();
  if (libraryChanged && typeof renderInstructions === "function") renderInstructions();
  renderMessages();
  renderContext();
  renderContextMeter();
  renderModelControls();
  if (typeof renderSendControls === "function") renderSendControls();
  if (typeof renderHtmlWorkspace === "function") {
    renderHtmlWorkspace();
  }
  if (window.RNAssistantModelContext) {
    RNAssistantModelContext.sync();
  }
  return true;
}

function applyRevisionedChatSummaryState(response) {
  response = response || {};
  var groupVersion = RNAssistantChatGroups.version();
  RNAssistantChatGroups.accept(response.groupScopes);
  if (groupVersion !== RNAssistantChatGroups.version()) renderChatSessions({ navigationOnly: true });
  if (response.chats === undefined && response.Chats === undefined) return;
  state.chatStateApplyVersion = (state.chatStateApplyVersion || 0) + 1;
  state.chats = window.RNAssistantRunViewState.mergeCatalog(
    state.chats, response.chats || response.Chats || [], state.chatProjectionRevisions, true);
  renderChatSessions();
}

function applyChatCatalogState(response) {
  state.chatStateApplyVersion = (state.chatStateApplyVersion || 0) + 1;
  response = response || {};
  if (response.inbox && typeof applyChatInbox === "function") applyChatInbox(response.inbox, true);
  if (response.chats !== undefined || response.Chats !== undefined) {
    state.chats = window.RNAssistantRunViewState.mergeCatalog(
      state.chats, response.chats || response.Chats || [], state.chatProjectionRevisions, true);
  }
  if (response.catalogChanges || response.CatalogChanges) {
    state.chats = window.RNAssistantRunViewState.applyCatalogChanges(
      state.chats, response.catalogChanges || response.CatalogChanges, state.chatProjectionRevisions);
  }
  if (typeof reconcileTerminalChatRuns === "function") reconcileTerminalChatRuns();
  RNAssistantChatGroups.accept(response.groupScopes);
  if (response.documents !== undefined || response.Documents !== undefined) {
    state.documents = response.documents || response.Documents || [];
  }
  var libraryChanged = applyLibraryCatalogState(response);
  renderChatSessions();
  if (libraryChanged && typeof renderInstructions === "function") renderInstructions();
}

function chatSessionListKey(chats) {
  // Only navigation presentation belongs in this key: never messages or tokens.
  return JSON.stringify([state.bridgeUnavailable, state.chatSearch, state.host,
    state.officeHostChatAvailable, state.officeHostChatPending, state.officeHostChatTarget,
    state.officeHostChatError, officeHostChatUnavailableReason(),
    !chats.length && [state.chatDetailPending, state.chatDetailError],
    state.documents, state.collapsedChatDocuments, RNAssistantChatGroups.version(),
    chats.map(function (chat) {
      var activity = chatTreeActivity(chat);
      return [chatId(chat), !!(state.chatDeletions && state.chatDeletions[chatId(chat)]), chatTitle(chat), chatHost(chat), chatDocumentKey(chat),
        chatDocumentTitle(chat), chatDocumentPath(chat), chatIsCurrentDocument(chat), chat.CreatorChatId || chat.creatorChatId,
        chatJsonlByteLength(chat), chatCasBlobCount(chat), chatCasLogicalByteLength(chat),
        chatCasStoredByteLength(chat), chatCasMissingBlobCount(chat), chatCasReferenceIssueCount(chat),
        chatStorageWarningLevel(chat), activity.run && activity.run.runId, activity.active,
        activity.presence.status, activity.label];
    })]);
}

function renderChatSessionList(chats) {
  var list = $("chatSessionList");
  if (!list) {
    return;
  }
  var renderKey = chatSessionListKey(chats);
  var navigation = window.RNAssistantWorkspaceNavigation;
  navigation.notice("office", state.officeHostChatPending ? "Создаю документ " + state.officeHostChatTarget + "…" :
    state.officeHostChatError || "", null, !!state.officeHostChatError);
  if (list.chatRenderKey === renderKey) {
    navigation.select({ source: "office", sessionId: state.activeChatId }, false);
    return false;
  }
  var selectionChanged = list.dataset.selectedChatId !== (state.activeChatId || "");
  list.dataset.selectedChatId = state.activeChatId || "";
  var query = (state.chatSearch || "").trim().toLowerCase();
  var documents = {};
  chats.forEach(function (chat) {
    if (query && [chatTitle(chat), chatDocumentTitle(chat), chatHost(chat)].join(" ").toLowerCase().indexOf(query) < 0 &&
        !RNAssistantChatGroups.matches({ host: chatHost(chat), documentKey: chatDocumentKey(chat) }, chatId(chat), query)) {
      return;
    }
    var key = chatHost(chat) + "|" + chatDocumentKey(chat);
    if (!documents[key]) {
      documents[key] = { key: key, documentKey: chatDocumentKey(chat), title: chatDocumentTitle(chat), host: chatHost(chat), chats: [], current: false, open: false, path: "" };
    }
    documents[key].chats.push(chat);
    documents[key].current = documents[key].current || chatIsCurrentDocument(chat);
    documents[key].open = documents[key].open || chatIsCurrentDocument(chat);
    documents[key].path = documents[key].path || chatDocumentPath(chat);
  });

  (state.documents || []).forEach(function (item) {
    var host = item.host || item.Host || state.host || "";
    var documentKey = item.documentKey || item.DocumentKey || "";
    var key = host + "|" + documentKey;
    if (query && !documents[key] && [item.title || item.Title || "", host].join(" ").toLowerCase().indexOf(query) < 0) return;
    if (!documents[key]) {
      documents[key] = {
        key: key,
        documentKey: documentKey,
        title: item.title || item.Title || "Документ",
        host: host,
        chats: [],
        current: !!(item.isActive || item.IsActive),
        open: true,
        path: item.path || item.Path || ""
      };
    } else {
      documents[key].documentKey = documentKey;
      documents[key].title = item.title || item.Title || documents[key].title;
      documents[key].current = !!(item.isActive || item.IsActive);
      documents[key].open = true;
      documents[key].path = item.path || item.Path || documents[key].path;
    }
  });

  var currentDocumentKey = "";
  Object.keys(documents).some(function (key) {
    if (!documents[key].current) {
      return false;
    }
    currentDocumentKey = key;
    return true;
  });
  if (currentDocumentKey && currentDocumentKey !== state.currentChatDocumentKey) {
    if (state.currentChatDocumentKey) {
      state.collapsedChatDocuments[state.currentChatDocumentKey] = true;
    }
    delete state.collapsedChatDocuments[currentDocumentKey];
    state.currentChatDocumentKey = currentDocumentKey;
  }
  Object.keys(documents).forEach(function (key) {
    if (state.initializedChatDocuments[key]) {
      return;
    }
    state.initializedChatDocuments[key] = true;
    if (!documents[key].current) {
      state.collapsedChatDocuments[key] = true;
    }
  });
  if (selectionChanged && state.activeChatId) {
    Object.keys(documents).forEach(function (key) {
      if (documents[key].chats.some(function (chat) { return chatId(chat) === state.activeChatId; })) {
        delete state.collapsedChatDocuments[key];
      }
    });
  }

  var nodes = Object.keys(documents).sort(function (left, right) {
    var a = documents[left];
    var b = documents[right];
    if (a.current !== b.current) {
      return a.current ? -1 : 1;
    }
    if (a.open !== b.open) {
      return a.open ? -1 : 1;
    }
    return a.title.localeCompare(b.title);
  }).map(function (key) { return chatDocumentTreeNode(documents[key], query); });
  navigation.update("office", nodes, {
    emptyText: state.bridgeUnavailable ? "Панель недоступна." : state.chatDetailPending ? "Загрузка чатов…" :
      state.chatDetailError || (query ? "Ничего не найдено" : "Документов пока нет"),
    onToggle: function (node, expanded) { if (node.chatGroupBranch) RNAssistantChatGroups.toggle(node, expanded);
      else state.collapsedChatDocuments[node.documentKey] = !expanded; },
    onSelect: function (node) { RNAssistantChatGroups.select(node); if (node.chatId && !state.bridgeUnavailable) selectChat(node.chatId); }
  });
  // Document expansion is initialized during rendering; retain its final state.
  list.chatRenderKey = chatSessionListKey(chats);
  return true;
}

function chatDocumentTreeNode(documentItem, query) {
  var tree = window.RNAssistantNavigationTree;
  var collapsed = !query && !!state.collapsedChatDocuments[documentItem.key];
  var status = documentItem.current ? "Активен" : documentItem.open ? "Открыт" : "Закрыт";
  var groupScope = { host: documentItem.host, documentKey: documentItem.documentKey,
    sessionId: documentItem.chats.length ? chatId(documentItem.chats[0]) : null, disabled: !!state.bridgeUnavailable };
  var children = RNAssistantChatGroups.decorate(documentItem.chats.map(chatTreeNode), documentItem.chats, groupScope, query);
  if (!children.length) children.push({
    key: "chat:empty:" + documentItem.key, kind: "leaf", title: "Нет чатов", disabled: true
  });
  return {
    key: "document:" + documentItem.key, kind: "parent", title: documentItem.title, alignChildLabels: true,
    documentKey: documentItem.key, expanded: !collapsed, iconHtml: documentHostIcon(documentItem.host),
    ariaLabel: documentItem.title + " · " + status,
    tooltip: [documentItem.title, documentItem.path, status].filter(Boolean).join(" · "),
    className: documentHostClass(documentItem.host).trim(),
    children: children,
    actions: [
      { title: "Новый чат", iconHtml: tree.icon("plus"), onClick: function () { createDocumentChat(documentItem); } },
      { title: documentItem.open ? "Активировать документ" : "Открыть документ", iconHtml: tree.icon("open"),
        hidden: !documentItem.open && !documentItem.path,
        onClick: function () {
          if (documentItem.open) activateDocument(documentItem.documentKey);
          else if (documentItem.chats.length) openActiveDocument(chatId(documentItem.chats[0]));
        } },
      { title: "Удалить историю документа", iconHtml: tree.icon("trash"),
        hidden: !documentItem.chats.length, danger: true,
        confirmTitle: "Подтвердить удаление истории документа", confirmIconHtml: tree.icon("check"),
        onClick: function () { deleteDocument(documentItem.host, documentItem.documentKey); } },
      RNAssistantActionMenu.treeActions("Другие действия документа «" + documentItem.title + "»", [
        { title: "Открыть папку документа", iconHtml: tree.icon("folder"), disabled: !!state.bridgeUnavailable,
          onClick: function () {
            return openContainingFolder(documentItem.chats.length ? { chatId: chatId(documentItem.chats[0]) } :
              { documentKey: documentItem.documentKey });
          } },
        RNAssistantChatGroups.createAction(groupScope)
      ])[0]
    ]
  };
}

function chatTreeActivity(chat) {
  var id = chatId(chat);
  var persistedRun = chatSummaryRunViewState(chat);
  var component = window.RNAssistantConversationPanel && RNAssistantConversationPanel.office(id);
  var selectedRun = component ? component.snapshot().activeRunViewState : id === state.activeChatId ? state.activeRunViewState : null;
  if (selectedRun && (!persistedRun || selectedRun.runId === persistedRun.runId))
    persistedRun = selectedRun;
  var inbox = (state.chatInboxes || {})[id];
  var terminalRun = persistedRun && persistedRun.lifecycle !== "running";
  var queuedWork = !!(inbox && inbox.running && (!terminalRun || (inbox.items || []).length));
  var run = state.chatRuns[id];
  var hasActiveRun = !!state.activeSends[id] || !!(run && !chatRunTerminalView(id, run.runId)) ||
    !!(persistedRun && persistedRun.lifecycle === "running") || !!(inbox && inbox.running);
  var presence = window.RNAssistantConversationState.status(
    queuedWork && !state.bridgeUnavailable,
    !!(persistedRun && persistedRun.lifecycle === "running"), false);
  return { run: persistedRun, active: hasActiveRun, presence: presence,
    label: presence.status === "running" && state.activeSends[id] && state.activeSends[id].canceling
      ? "Запрос останавливается" : terminalRun && queuedWork ? "Запускается следующая задача" : presence.label };
}

function chatTreeNode(chat) {
  var id = chatId(chat), activity = chatTreeActivity(chat);
  var deleting = !!(state.chatDeletions && state.chatDeletions[id]);
  var warning = chatStorageWarningLevel(chat);
  var badgeLevel = chatCasMissingBlobCount(chat) || chatCasReferenceIssueCount(chat) ? "critical" : warning;
  var storageTooltip = badgeLevel !== "none" ? buildChatStorageTooltip(chat, badgeLevel) : "";
  return {
    key: "chat:" + id, kind: "leaf", title: (deleting ? "Удаление… · " : "") + chatTitle(chat), chatId: id,
    selected: id === state.activeChatId, disabled: !!state.bridgeUnavailable || deleting,
    tooltip: chatTitle(chat),
    badge: badgeLevel !== "none" ? "!" : "", badgeKind: badgeLevel, badgeTitle: storageTooltip,
    status: deleting ? "running" : activity.presence.status,
    statusLabel: deleting ? "Удаление чата…" : activity.label,
    actions: [
      { title: "Открыть папку документа", iconHtml: window.RNAssistantNavigationTree.icon("folder"),
        disabled: !!state.bridgeUnavailable, onClick: function () { return openContainingFolder({ chatId: id }); } },
      { title: "Диагностика чата", iconHtml: window.RNAssistantNavigationTree.icon("diagnostics"),
        onClick: function () { window.openRunJournal({ owner: "office", chatId: id, label: chatTitle(chat),
          document: chatDocumentTitle(chat), runId: activity.run && activity.run.runId }); } },
      { title: "Переименовать чат", iconHtml: window.RNAssistantNavigationTree.icon("edit"), disabled: deleting,
        onClick: function () { renameChat(id); } },
      { title: deleting ? "Удаление…" : activity.active ? "Сначала остановите запрос" : "Удалить чат",
        iconHtml: window.RNAssistantNavigationTree.icon("trash"), danger: true, disabled: activity.active || deleting,
        confirmTitle: "Подтвердить удаление чата", confirmIconHtml: window.RNAssistantNavigationTree.icon("check"),
        onClick: function () { deleteChat(id); } }
    ]
  };
}

function documentHostClass(host) {
  var values = { Excel: " is-host-excel", Word: " is-host-word", PowerPoint: " is-host-powerpoint", Outlook: " is-host-outlook" };
  return values[host] || " is-host-generic";
}

function documentHostIcon(host) {
  var letters = { Excel: "X", Word: "W", PowerPoint: "P", Outlook: "O" };
  if (letters[host]) {
    return "<span class=\"office-app-mark is-" + host.toLowerCase() + "\" aria-hidden=\"true\">" +
      "<span class=\"office-app-page\"></span>" +
      "<span class=\"office-app-tile\">" + letters[host] + "</span>" +
      "</span>";
  }
  return window.RNAssistantIcons.render("document", "office-generic-document");
}

function formatChatStorageBytes(value) {
  var bytes = Math.max(0, Number(value || 0));
  if (bytes < 1024) return Math.round(bytes) + " Б";
  var units = ["КБ", "МБ", "ГБ", "ТБ"];
  var scaled = bytes;
  var unit = units[0];
  for (var index = 0; index < units.length; index += 1) {
    scaled /= 1024;
    unit = units[index];
    if (scaled < 1024 || index === units.length - 1) break;
  }
  var digits = scaled < 10 ? 1 : 0;
  return scaled.toFixed(digits).replace(".", ",") + " " + unit;
}

function buildChatStorageTooltip(chat, warningLevel) {
  var lines = [];
  if (warningLevel === "critical") {
    lines.push("Хранилище чата требует внимания.");
  } else if (warningLevel === "warning") {
    lines.push("Размер истории чата приближается к порогу.");
  }
  lines.push("JSONL: " + formatChatStorageBytes(chatJsonlByteLength(chat)) + ".");
  lines.push("CAS: " + formatChatStorageBytes(chatCasStoredByteLength(chat)) + " на диске, " +
    formatChatStorageBytes(chatCasLogicalByteLength(chat)) + " логически, blobs: " +
    Math.round(chatCasBlobCount(chat)) + ".");
  if (chatCasMissingBlobCount(chat) > 0) {
    lines.push("Отсутствуют CAS blobs: " + Math.round(chatCasMissingBlobCount(chat)) + ".");
  }
  if (chatCasReferenceIssueCount(chat) > 0) {
    lines.push("Некорректные или конфликтующие CAS-ссылки: " + Math.round(chatCasReferenceIssueCount(chat)) + ".");
  }
  lines.push("Общие CAS blobs учитываются в каждом ссылающемся чате.");
  lines.push("Автоматическое удаление истории отключено.");
  return lines.join("\n");
}

function logToolResult(prefix, toolId, result) {
  var ok = result && (result.Success === true || result.success === true);
  var message = result ? (result.Message || result.message || "") : "";
  log(prefix + " " + (ok ? "OK" : "FAIL") + ": " + toolId + (message ? " - " + message : ""), ok ? "success" : "error");
}

function logToolResults(results) {
  (results || []).forEach(function (result, index) {
    logToolResult("Tool " + (index + 1), result.toolId || result.ToolId || "tool", result);
  });
}

function modelUsageFromContext(base) {
  base = base || {};
  var basePrompt = base.lastPromptTokens !== undefined ? base.lastPromptTokens : base.LastPromptTokens;
  var baseCompletion = base.lastCompletionTokens !== undefined ? base.lastCompletionTokens : base.LastCompletionTokens;
  var baseTotal = base.lastTotalTokens !== undefined ? base.lastTotalTokens : base.LastTotalTokens;
  if (basePrompt !== null && basePrompt !== undefined ||
      baseCompletion !== null && baseCompletion !== undefined || baseTotal !== null && baseTotal !== undefined)
    return { prompt: basePrompt == null ? null : basePrompt,
      completion: baseCompletion == null ? null : baseCompletion, total: baseTotal == null ? null : baseTotal };
  return null;
}

function lastModelUsage() {
  var request = currentModelContextRequest();
  if (request) return modelUsageFromContext({ lastPromptTokens: request.promptTokens,
    lastCompletionTokens: request.completionTokens, lastTotalTokens: request.totalTokens });
  return modelUsageFromContext(state.contextUsage);
}

function currentModelContextRequest() {
  var run = state.chatRuns && state.chatRuns[state.activeChatId];
  return run && run.requestContext || null;
}

function applyModelContextDiagnostics(update) {
  if (!update || ["chat", "agent", "plan"].indexOf(update.purpose) < 0) return;
  var run = state.chatRuns && state.chatRuns[update.chatId];
  if (!run || !update.runId || run.runId !== update.runId ||
      typeof chatRunTerminalView === "function" && chatRunTerminalView(update.chatId, update.runId)) return;
  // Only a request start can replace another request. A delayed terminal frame
  // must not overwrite a newer repair/continuation estimate.
  var previous = run.requestContext;
  if (previous && previous.requestId && previous.requestId !== update.requestId && update.phase !== "preparing") return;
  run.requestContext = update;
  if (typeof updateChatModelStage === "function") updateChatModelStage(update.chatId);
  if (update.chatId !== state.activeChatId) return;
  renderContextMeter();
  if (typeof renderPromptContextUsage === "function") renderPromptContextUsage(lastModelUsage(), "");
}

function renderContextMeter(component) {
  var $ = component ? component.node : window.$;
  if (!component && typeof isPanelActive === "function" && !isPanelActive("chat")) return;
  var summary = $("contextMeterSummary");
  var meter = $("contextMeter");
  if (!summary || !meter) {
    return;
  }
  var data = component ? component.snapshot() : state;
  if (component && component.target.source === "workspace") data = data.state || data.State || {};
  var usage = data.contextUsage || data.ContextUsage || {};
  var request = component ? data.liveRun && data.liveRun.requestContext : currentModelContextRequest();
  var last = component ? request ? modelUsageFromContext({ lastPromptTokens: request.promptTokens,
    lastCompletionTokens: request.completionTokens, lastTotalTokens: request.totalTokens }) : modelUsageFromContext(usage) : lastModelUsage();
  var windowTokens = Number(request ? request.contextWindowTokens : usage.contextWindowTokens || usage.ContextWindowTokens || 0);
  var estimated = !!request && request.promptTokens == null && request.estimatedPromptTokens != null;
  var used = estimated ? Number(request.estimatedPromptTokens) : last && last.prompt !== null ? Number(last.prompt) : null;
  var knownInput = used !== null && isFinite(used) && used >= 0;
  var knownWindow = isFinite(windowTokens) && windowTokens > 0;
  var percent = knownInput && knownWindow ? Math.min(100, used * 100 / windowTokens) : null;
  if ($("contextMeterWrap")) $("contextMeterWrap").hidden = false;
  var prefix = request ? "Текущий запрос" : (usage.scope || usage.Scope) === "last_response"
    ? "Последний принятый ответ" : "Последний ответ API";
  var count = (estimated ? "≈ " : "") + formatNumber(used);
  summary.textContent = !knownInput ? request && (request.phase === "preparing" || request.phase === "preparing_context")
    ? "Готовлю контекст запроса…" : "API ещё не сообщил число входных токенов"
    : !knownWindow ? prefix + ": вход " + count + " токенов · размер окна неизвестен"
    : prefix + ": вход " + count + " / " + formatNumber(windowTokens) +
      " токенов · заполнено " + (estimated ? "≈ " : "") + Math.round(percent) + "%";
  if (knownInput && knownWindow) summary.textContent += ". Размер окна — лимит RNAssistant; вход включает историю, инструкции и результаты действий.";
  if (request && request.outputLimitTokens != null)
    summary.textContent += " Лимит ответа: " + formatNumber(request.outputLimitTokens) + " токенов (не заполнение).";
  if (last && last.completion != null) summary.textContent += " Ответ API: " + formatNumber(last.completion) + " токенов.";
  if (estimated) summary.textContent += " Оценка отправленного входа; точное число появится с ответом API.";
  meter.dataset.level = percent === null ? "unknown" : percent >= 95 ? "danger" : percent >= 80 ? "warn" : "ok";
  meter.style.setProperty("--context-meter-offset", percent === null ? "100" : String(100 - percent));
  meter.setAttribute("aria-label", "Контекстное окно. " + summary.textContent + ". Открыть подробное использование");
}

function syncTokenEstimateCalibrationFromUsage() {
  var usage = state.contextUsage || {};
  var settings = state.settings || {};
  var model = String(usage.estimateModel || usage.EstimateModel || "").trim();
  var samples = Number(usage.calibrationSamples || usage.CalibrationSamples || 0);
  var relative = Number(usage.calibrationMultiplier || usage.CalibrationMultiplier || 0);
  if (!model || samples <= 0 || !isFinite(relative) || relative <= 0) return;

  var calibrations = settings.TokenEstimateCalibrations || settings.tokenEstimateCalibrations || {};
  var lowerModel = model.toLowerCase();
  var key = Object.keys(calibrations).filter(function (item) {
    return String(item || "").toLowerCase() === lowerModel;
  })[0] || model;
  var profile = usage.calibrationProfile || usage.CalibrationProfile;
  calibrations[key] = profile || {
    Multiplier: relative,
    InterceptTokens: Number(usage.calibrationInterceptTokens || usage.CalibrationInterceptTokens || 0),
    SampleCount: samples,
    LastEstimatedPromptTokens: Number(usage.calibrationLastEstimatedPromptTokens || usage.CalibrationLastEstimatedPromptTokens || 0),
    LastActualPromptTokens: Number(usage.calibrationLastActualPromptTokens || usage.CalibrationLastActualPromptTokens || 0),
    UpdatedUtc: usage.calibrationUpdatedUtc || usage.CalibrationUpdatedUtc || null
  };
  settings.TokenEstimateCalibrations = calibrations;
}

function showSendError(error, text) {
  state.failedSend = { text: text || "", error: error || "Unknown error" };
  if (typeof renderChatRunNotice === "function") renderChatRunNotice();
}

function clearSendError() {
  state.failedSend = null;
  if (typeof renderChatRunNotice === "function") renderChatRunNotice();
}

function markLocalMessage(text, values) {
  for (var i = state.messages.length - 1; i >= 0; i -= 1) {
    if (state.messages[i] && state.messages[i].Local && messageContent(state.messages[i]) === text) {
      Object.keys(values).forEach(function (key) {
        state.messages[i][key] = values[key];
      });
      return true;
    }
  }
  return false;
}
