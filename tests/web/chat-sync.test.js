"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const root = path.join(__dirname, "../..");

function createSyncContext() {
  const calls = [];
  const catalogStates = [];
  const fullStates = [];
  const context = vm.createContext({ console });
  context.window = context;
  context.RNAssistantDockWorkspace = { chatNavigationPlacement: () => undefined };
  for (const file of ["app-conversation-state.js", "app-chat-state.js"])
    vm.runInContext(fs.readFileSync(path.join(root, "web/js", file), "utf8"), context);
  context.RNAssistantChatDrafts = { hydrate: async () => {}, hydrationFailed: error => { throw error; } };
  context.document = { hidden: false, hasFocus: () => true };
  context.state = {
    bridgeUnavailable: false,
    activeChatId: "chat-a",
    chats: [{ Id: "chat-a", Revision: 7, Title: "Active" }],
    documents: [{ DocumentKey: "doc-a", Title: "Book.xlsx", IsActive: true }],
    activeSends: {},
    chatProjectionRevisions: { "chat-a": 7 },
    chatNavigationVersion: 1,
    chatStateApplyVersion: 1,
    chatSyncPromise: null
  };
  context.RNAssistantRunViewState = {
    chatRevision: chat => {
      const revision = chat && (chat.Revision !== undefined ? chat.Revision : chat.revision);
      return Number.isSafeInteger(revision) ? revision : null;
    },
    fromChatSummary: () => null
  };
  context.chatId = chat => chat && (chat.Id || chat.id) || "";
  context.chatTitle = chat => chat && (chat.Title || chat.title) || "";
  context.chatMessageCount = chat => chat && (chat.MessageCount || chat.messageCount) || 0;
  context.chatDocumentTitle = chat => chat && (chat.DocumentTitle || chat.documentTitle) || "";
  context.chatHost = chat => chat && (chat.Host || chat.host) || "";
  context.chatDocumentKey = chat => chat && (chat.DocumentKey || chat.documentKey) || "";
  context.chatJsonlByteLength = () => 0;
  context.chatCasBlobCount = () => 0;
  context.chatCasLogicalByteLength = () => 0;
  context.chatCasStoredByteLength = () => 0;
  context.chatCasMissingBlobCount = () => 0;
  context.chatCasReferenceIssueCount = () => 0;
  context.chatStorageWarningLevel = () => "none";
  context.currentActiveSend = () => context.activeSend || null;
  context.activeChatUsesCurrentDocument = () => true;
  context.applyChatCatalogState = response => {
    catalogStates.push(response);
    context.state.chats = response.chats || response.Chats || [];
    context.state.documents = response.documents || response.Documents || [];
    context.state.chatStateApplyVersion++;
  };
  context.applyChatState = response => {
    fullStates.push(response);
    context.state.activeChatId = response.activeChatId || response.ActiveChatId || "";
    context.state.messages = response.messages || response.Messages || [];
    return true;
  };
  context.logOnce = () => {};
  context.renderChatSessions = () => {};
  context.send = async (type, payload) => {
    calls.push({ type, payload });
    if (type === "listChats") return context.nextCatalog;
    if (type === "getChatState") return context.nextFull;
    throw new Error("unexpected bridge call: " + type);
  };
  vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-session.js"), "utf8"), context,
    { filename: "app-chat-session.js" });
  return { context, calls, catalogStates, fullStates };
}

(async function () {
  {
    const { context, calls } = createSyncContext();
    context.isPanelActive = () => false;
    await context.synchronizeChatState(false);
    context.isPanelActive = () => true;
    context.RNAssistantWorkspaceChat = { owner: () => "project" };
    await context.synchronizeChatState(false);
    assert.equal(calls.length, 0, "hidden Office catalog is not scanned in settings or workspace chats");
    context.nextCatalog = { activeChatId: "chat-a", chats: context.state.chats, documents: context.state.documents };
    await context.synchronizeChatState(true);
    assert.equal(calls.length, 1, "explicit catalog refresh remains available");
  }
  {
    const { context, calls } = createSyncContext();
    context.isPanelActive = name => name === "instructions" || name === "artifacts";
    context.nextCatalog = { activeChatId: "chat-a", chats: context.state.chats, documents: context.state.documents };
    await context.synchronizeChatState(false);
    assert.deepEqual(calls.map(call => call.type), ["listChats"],
      "Library and Materials keep their shared Office chat context current while visible");
  }
  {
    const { context, calls } = createSyncContext();
    context.activeSend = { requestId: "running" };
    await context.synchronizeChatState(false);
    assert.equal(calls.length, 0, "background catalog scan waits for the active send");
    await context.synchronizeChatState({ type: "focus" });
    assert.equal(calls.length, 0, "focus event does not force a scan during an active send");
    context.nextCatalog = { activeChatId: "chat-a", chats: context.state.chats, documents: context.state.documents };
    await context.synchronizeChatState(true);
    assert.deepEqual(calls.map(call => call.type), ["listChats"], "explicit refresh still runs");
    console.log("PASS chat sync: background poll skips active send");
  }

  {
    const { context, calls, catalogStates, fullStates } = createSyncContext();
    context.nextCatalog = {
      activeChatId: "chat-a",
      chats: [{ Id: "chat-a", Revision: 7, Title: "Renamed" }],
      documents: [{ DocumentKey: "doc-a", Title: "Book.xlsx", IsActive: false }]
    };
    await context.synchronizeChatState(false);
    assert.deepEqual(calls.map(call => call.type), ["listChats"]);
    assert.equal(catalogStates.length, 1, "catalog-only drift updates sidebar state");
    assert.equal(fullStates.length, 0, "unchanged active revision does not reload transcript");
    console.log("PASS chat sync: unchanged active revision stays catalog-only");
  }

  {
    const { context, calls, catalogStates, fullStates } = createSyncContext();
    context.nextCatalog = {
      activeChatId: "chat-a",
      chats: [{ Id: "chat-a", Revision: 8, Title: "Active" }],
      documents: []
    };
    context.nextFull = {
      activeChatId: "chat-a",
      sessionRevision: 8,
      messages: [{ Content: "new transcript" }]
    };
    await context.synchronizeChatState(false);
    assert.deepEqual(calls.map(call => call.type), ["listChats", "getChatState"]);
    assert.equal(JSON.stringify(calls[1].payload), JSON.stringify({ chatId: "chat-a" }));
    assert.equal(catalogStates.length, 1, "new revision still applies catalog first");
    assert.equal(fullStates.length, 1, "new active revision reloads full state once");
    console.log("PASS chat sync: newer active revision triggers one explicit full reload");
  }

  {
    const { context, calls, catalogStates, fullStates } = createSyncContext();
    const closed = [];
    context.state.activeChatId = "chat-missing";
    context.state.chats = [{ Id: "chat-missing", Revision: 7, Title: "Unavailable" }];
    context.RNAssistantConversationPanel = {
      office: id => id === "chat-missing" ? { target: { sessionId: id } } : null,
      closeDeleted: target => closed.push(target)
    };
    context.RNAssistantHtmlWorkspaceSurface = { closeDeleted: target => closed.push(target) };
    context.nextCatalog = {
      activeChatId: "chat-b",
      chats: [{ Id: "chat-b", Revision: 1, Title: "Available" }],
      documents: []
    };
    context.nextFull = { activeChatId: "chat-b", sessionRevision: 1, messages: [{ Content: "Recovered context" }] };
    await context.synchronizeChatState(true);
    assert.deepEqual(calls.map(call => call.type), ["listChats", "getChatState"]);
    assert.equal(calls[1].payload.chatId, "chat-b", "missing mounted chat rebinds to the canonical catalog selection");
    assert.equal(catalogStates.length, 1);
    assert.equal(fullStates[0].activeChatId, "chat-b");
    assert.equal(context.state.activeChatId, "chat-b", "Library and Materials inherit a usable conversation context");
    assert.deepEqual(JSON.parse(JSON.stringify(closed)), [{ source: "office", sessionId: "chat-missing" }, { chatId: "chat-missing" }],
      "the retired conversation and its chat-owned editors close only after fallback state is accepted");
    console.log("PASS chat sync: retired mounted chat rebinds before shared resource reads");
  }
  {
    const { context, calls } = createSyncContext();
    const closed = [];
    context.state.activeChatId = "chat-missing";
    context.state.chats = [{ Id: "chat-missing", Revision: 7, Title: "Unavailable" }];
    context.RNAssistantConversationPanel = {
      office: id => id === "chat-missing" ? { target: { sessionId: id } } : null,
      closeDeleted: target => closed.push(target)
    };
    context.RNAssistantHtmlWorkspaceSurface = { closeDeleted: target => closed.push(target) };
    context.nextCatalog = { activeChatId: "chat-b", chats: [{ Id: "chat-b", Revision: 1 }], documents: [] };
    context.nextFull = Promise.reject(new Error("canonical chat unavailable"));
    await context.synchronizeChatState(true);
    assert.deepEqual(calls.map(call => call.type), ["listChats", "getChatState"]);
    assert.equal(context.state.activeChatId, "chat-missing", "failed canonical read does not invent a context switch");
    assert.equal(closed.length, 0, "the unavailable exact view remains visible for its existing retry path");
    console.log("PASS chat sync: failed canonical rebind preserves the unavailable exact view");
  }

  {
    const { context } = createSyncContext();
    const applied = [];
    context.confirmDiscardHtmlWorkspaceChanges = () => true;
    context.renderChatSessions = () => {};
    context.clearSendError = () => {};
    context.log = () => {};
    context.applyInitState = init => applied.push(init);
    context.send = async type => {
      assert.equal(type, "selectChat");
      return { chatId: "word-chat", init: { host: "Word", activeChatId: "word-chat" } };
    };
    await context.selectChat("word-chat");
    assert.equal(applied.length, 1, "existing foreign chat reloads the target host in this pane");
    console.log("PASS Office chat selection: current pane applies target initialization");
  }

  {
    const { context, fullStates } = createSyncContext();
    let initialized = false;
    context.applyInitState = () => { initialized = true; };
    context.send = async () => ({ init: { host: "Word", activeChatId: "foreign-chat" } });
    await assert.rejects(context.navigateChat("selectChat", { chatId: "word-chat" }), /другого чата/);
    assert.equal(initialized, false, "a wrong-host reply cannot initialize another chat");
    assert.equal(fullStates.length, 0);
    assert.equal(context.state.activeChatId, "chat-a");
    assert.equal(context.state.chatNavigationPending, 0);
    console.log("PASS Office chat selection: addressed init reply is required before applying host state");
  }

  {
    const { context, fullStates, calls } = createSyncContext();
    context.confirmDiscardHtmlWorkspaceChanges = () => true;
    context.renderChatSessions = () => {};
    context.clearSendError = () => {};
    context.log = () => {};
    context.state.host = "Excel";
    context.activeChatUsesCurrentDocument = () => false;
    const closedState = {
      activeChatId: "word-closed", messages: [{ Content: "Saved HTML task" }],
      htmlWorkspace: { files: [{ path: "index.html" }] }
    };
    context.send = async (type, payload) => {
      calls.push({ type, payload });
      return { host: "Word", chatId: "word-closed", state: closedState };
    };
    await context.selectChat("word-closed");
    assert.equal(fullStates[0], closedState, "closed chat applies its saved transcript and HTML");
    assert.equal(context.state.host, "Excel", "closed chat selection needs no replacement Office binding");
    await context.selectChat("word-closed");
    assert.deepEqual(calls.map(call => call.type), ["selectChat", "selectChat"],
      "the selected offline chat can be reselected after its document reopens");
    context.activeChatUsesCurrentDocument = () => true;
    await context.selectChat("word-closed");
    assert.equal(calls.length, 2, "a selected live chat still skips redundant navigation");
    console.log("PASS Office chat selection: closed chat keeps HTML and permits reconnection");
  }

  {
    const { context, calls } = createSyncContext();
    let releaseSync;
    context.state.chatSyncPromise = new Promise(resolve => { releaseSync = resolve; });
    context.confirmDiscardHtmlWorkspaceChanges = () => true;
    context.renderChatSessions = () => {};
    context.clearSendError = () => {};
    context.log = () => {};
    context.applyInitState = () => {};
    context.send = async (type, payload) => {
      calls.push({ type, payload });
      return { chatId: "word-chat", init: { host: "Word", activeChatId: "word-chat" } };
    };
    const selection = context.selectChat("word-chat");
    assert.equal(calls.length, 0, "selection waits for an active catalog request");
    await context.synchronizeChatState(true);
    assert.equal(calls.length, 0, "new catalog requests pause during selection");
    releaseSync();
    await selection;
    assert.deepEqual(calls.map(call => call.type), ["selectChat"]);
    console.log("PASS Office chat selection: catalog sync drains before host switch");
  }

  {
    const applied = [];
    const chatContext = vm.createContext({ console });
    chatContext.window = chatContext;
    chatContext.RNAssistantConversationPanel = { newPlacement: () => undefined };
    chatContext.state = {
      bridgeUnavailable: false, officeHostChatAvailable: true,
      officeHostChatPending: false, chatNavigationVersion: 0, chatSyncPromise: null
    };
    chatContext.currentActiveSend = () => null;
    chatContext.hasActiveMessageEdit = () => false;
    chatContext.beginChatNavigation = () => ++chatContext.state.chatNavigationVersion;
    chatContext.renderChatSessions = () => {};
    chatContext.confirmDiscardHtmlWorkspaceChanges = () => true;
    chatContext.send = async () => ({ host: "Outlook", chatId: "outlook-chat", init: {
      host: "Outlook", activeChatId: "outlook-chat"
    } });
    vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-session.js"), "utf8"), chatContext);
    chatContext.applyInitState = init => applied.push(init);
    chatContext.applyChatNavigationState = () => { throw new Error("old host state applied"); };
    chatContext.synchronizeChatState = () => { throw new Error("catalog-only update applied"); };
    chatContext.log = () => {};
    vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat.js"), "utf8"), chatContext,
      { filename: "app-chat.js" });
    await chatContext.createOfficeHostChat("Outlook");
    assert.equal(applied.length, 1, "cross-host creation applies full target initialization");
    assert.equal(applied[0].activeChatId, "outlook-chat");
    console.log("PASS Office host chat: current pane applies target initialization");
  }

  {
    const { context, calls } = createSyncContext();
    const replies = [];
    context.send = (type, payload) => {
      calls.push({ type, payload });
      return new Promise((resolve, reject) => replies.push({ resolve, reject }));
    };
    const first = context.navigateChat("selectChat", { chatId: "chat-b" });
    const skipped = context.navigateChat("selectChat", { chatId: "chat-c" });
    const last = context.navigateChat("selectChat", { chatId: "chat-d" });
    await context.synchronizeChatState(true);
    assert.equal(calls.length, 1, "switches and catalog refresh cannot overlap");
    replies[0].resolve({ activeChatId: "chat-b", messages: [] });
    await first;
    assert.equal(await skipped, null, "superseded queued selection is not dispatched");
    await new Promise(setImmediate);
    assert.equal(calls.length, 2);
    assert.equal(calls[1].payload.chatId, "chat-d", "latest requested selection runs next");
    assert.equal(context.state.activeChatId, "chat-b", "completed binding is visible before next switch");
    replies[1].reject(new Error("document closed"));
    await assert.rejects(last, /document closed/);
    assert.equal(context.state.activeChatId, "chat-b", "failed switch retains the last committed binding");
    assert.equal(context.state.chatNavigationPending, 0);
    const retry = context.navigateChat("selectChat", { chatId: "chat-e" });
    assert.equal(calls.length, 3, "failed navigation does not poison the queue");
    replies[2].resolve({ activeChatId: "chat-e", messages: [] });
    await retry;
    assert.equal(context.state.activeChatId, "chat-e");
    console.log("PASS chat navigation: serialized switches coalesce and recover from failure");
  }

  {
    const { context, calls, fullStates } = createSyncContext();
    vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-state.js"), "utf8"), context);
    context.applyChatState = response => {
      fullStates.push(response);
      context.state.activeChatId = response.activeChatId;
    };
    context.state.pending = { "42": { type: "selectChat", payload: { chatId: "chat-b" } } };
    assert.equal(context.applyPushedChatState({ id: "42", scope: "selection",
      payload: { activeChatId: "chat-c", detailDeferred: true } }), false,
    "a shell cannot switch to another target");
    assert.equal(context.applyPushedChatState({ id: "42", scope: "selection",
      payload: { activeChatId: "chat-b", detailDeferred: true } }), undefined);
    assert.equal(context.state.activeChatId, "chat-b", "confirmed target becomes visible before the full response");
    assert.equal(fullStates.length, 1);
    delete context.state.pending["42"];
    assert.equal(context.applyPushedChatState({ id: "42", scope: "selection",
      payload: { activeChatId: "chat-b", detailDeferred: true } }), false,
    "a late shell cannot replace the full response");
    assert.equal(fullStates.length, 1);
    console.log("PASS chat navigation: selection shell is exact and cannot arrive late");
  }

  {
    const { context, calls } = createSyncContext();
    let rejectSelection;
    context.renderChatSessions = () => {};
    context.renderMessages = () => {};
    context.renderSendControls = () => {};
    context.applyChatState = response => {
      context.state.activeChatId = response.activeChatId;
      context.state.chatDetailPending = !!response.detailDeferred;
      context.state.chatDetailError = "";
      return true;
    };
    context.send = (type, payload) => {
      calls.push({ type, payload });
      if (type === "selectChat") return new Promise((resolve, reject) => { rejectSelection = reject; });
      if (type === "getChatState") return Promise.resolve({ activeChatId: "chat-b", messages: [] });
      throw new Error("unexpected bridge call: " + type);
    };
    const selection = context.navigateChat("selectChat", { chatId: "chat-b" });
    context.applyChatState({ activeChatId: "chat-b", detailDeferred: true });
    rejectSelection(new Error("detail unavailable"));
    await assert.rejects(selection, /detail unavailable/);
    await new Promise(setImmediate);
    assert.equal(context.state.chatDetailPending, false);
    assert.equal(context.state.chatDetailError, "detail unavailable");
    await context.retryChatDetail();
    assert.equal(context.state.chatDetailPending, false);
    assert.equal(context.state.chatDetailError, "");
    assert.deepEqual(calls.map(call => call.type), ["selectChat", "getChatState"]);
    console.log("PASS chat navigation: failed detail remains visible and retries once");
  }

  {
    const { context, calls } = createSyncContext();
    let releaseSync;
    context.state.chatSyncPromise = new Promise(resolve => { releaseSync = resolve; });
    context.setControlBusy = () => {};
    context.RNAssistantConversationPanel = { newPlacement: () => undefined };
    context.clearSendError = () => {};
    context.log = () => {};
    context.send = async (type, payload) => {
      calls.push({ type, payload });
      return { activeChatId: "new-chat", messages: [] };
    };
    const creating = context.createChat();
    await context.createChat();
    await context.synchronizeChatState(true);
    assert.equal(calls.length, 0, "new chat waits for sync and suppresses duplicate creation");
    releaseSync();
    await creating;
    assert.deepEqual(calls.map(call => call.type), ["createChat"]);
    assert.equal(context.state.activeChatId, "new-chat");
    console.log("PASS chat creation: drains catalog sync before creating once");
  }

  {
    const { context, calls } = createSyncContext();
    let releaseInit;
    context.applyInitState = response => { context.state.activeChatId = response.activeChatId; };
    context.applyBridgeUnavailableState = () => { throw new Error("unexpected init failure"); };
    context.send = (type, payload) => {
      calls.push({ type, payload });
      if (type === "init") return new Promise(resolve => { releaseInit = resolve; });
      return Promise.resolve({ activeChatId: payload.chatId, messages: [] });
    };
    const initializing = context.initialize();
    const selecting = context.navigateChat("selectChat", { chatId: "chat-b" });
    await context.synchronizeChatState(true);
    assert.deepEqual(calls.map(call => call.type), ["init"], "startup is exclusive with navigation and polling");
    releaseInit({ activeChatId: "chat-a" });
    await initializing;
    await selecting;
    assert.equal(context.state.activeChatId, "chat-b", "startup cannot overwrite a subsequent selection");
    assert.equal(context.state.initializePromise, null);
    assert.equal(context.state.chatNavigationPending, 0);
    console.log("PASS chat startup: initialization drains before navigation");
  }

  {
    const posted = [];
    const focusContext = vm.createContext({ console, setTimeout, clearTimeout });
    focusContext.window = focusContext;
    focusContext.document = {
      hasFocus: () => true,
      activeElement: { tagName: "div" }
    };
    focusContext.chrome = {
      webview: {
        addEventListener: () => {},
        postMessage: message => posted.push(message)
      }
    };
    focusContext.getSelection = () => ({
      rangeCount: 1,
      isCollapsed: false,
      toString: () => { throw new Error("selection text was materialized"); }
    });
    vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-core.js"), "utf8"), focusContext,
      { filename: "app-core.js" });
    focusContext.scheduleFocusStateReport();
    focusContext.scheduleFocusStateReport();
    await new Promise(resolve => setTimeout(resolve, 80));
    assert.equal(posted.length, 1, "selection burst is coalesced");
    assert.equal(posted[0].type, "focusState");
    assert.equal(posted[0].payload.wantsKeyboard, true);
    console.log("PASS focus state: selection report is debounced without reading selected text");
  }

  {
    const calls = [], messages = [];
    const address = "https://example.test/Book.xlsx";
    const view = vm.createContext({
      state: { chats: [] }, setControlBusy() {}, log: message => messages.push(message),
      confirm(message) { assert.ok(message.includes(address)); return false; },
      alert(message) { throw new Error(message); }
    });
    view.window = view;
    vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-session.js"), "utf8"), view);
    view.navigateChat = async (type, payload) => {
      assert.equal(type, "openDocument");
      calls.push({ ...payload });
      return payload.confirmedPath ? { dispatchedToShell: true } : { requiresConfirmation: true, path: address };
    };
    await view.openActiveDocument("chat-a");
    assert.deepEqual(calls, [{ chatId: "chat-a" }]);
    assert.deepEqual(messages, []);
    view.confirm = () => true;
    await view.openActiveDocument("chat-a");
    assert.deepEqual(calls.slice(1), [{ chatId: "chat-a" }, { chatId: "chat-a", confirmedPath: address }]);
    assert.match(messages[0], /передан системному приложению/);
  }

  const index = fs.readFileSync(path.join(root, "web/index.html"), "utf8");
  for (const name of ["app-core", "app-chat-run", "app-chat-edit", "app-chat-session"])
    assert.match(index, new RegExp('src="js/' + name + '\\.js\\?v=[^"]+"'), name + " has a cache key");
  assert.ok(fs.readFileSync(path.join(root, "web/js/app.js"), "utf8")
    .includes("window.setInterval(synchronizeChatState, 60000)"), "background catalog scan is limited to once per minute");
  console.log("OK chat sync and addressed navigation");
}()).catch(error => {
  console.error(error.stack || error);
  process.exitCode = 1;
});
