"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const root = path.join(__dirname, "../..");
const requests = [];
const context = vm.createContext({ Promise, console });
context.window = context;
vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-composer.js"), "utf8"), context);
context.state = {
  activeChatId: "chat-b",
  activeSends: {},
  chatRuns: {},
  messages: [],
  failedSend: null
};
context.$ = () => ({ value: "" });
context.attachmentId = item => item && (item.Id || item.id) || item;
context.messageContent = message => message && (message.Content || message.content) || "";
context.send = (type, payload) => {
  assert.equal(type, "submitChatInput");
  let resolve;
  let reject;
  const promise = new Promise((accept, decline) => { resolve = accept; reject = decline; });
  promise.requestId = "request-" + (requests.length + 1);
  requests.push({ payload, resolve, reject });
  return promise;
};
context.setChatInputText = () => {};
context.clearSendError = () => {};
context.readOfficeDraft = () => null;
context.captureChatDraft = () => null;
context.acceptOfficeDraft = () => null;
context.window.RNAssistantChatDrafts = { flushOffice: async () => {} };
context.logToolResults = () => {};
context.renderSendControls = () => {};
context.updateComposerInputState = () => {};
context.renderChatSessions = () => {};
context.renderMessages = () => {};
context.renderModelControls = () => {};
context.resetLiveReasoning = () => {};
context.log = () => {};
context.chatComposer().register("office", { target: () => context.officeComposerTarget() });

vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-run.js"), "utf8"), context,
  { filename: "app-chat-run.js" });

vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-conversation-input.js"), "utf8"), context);
vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-chat-inbox.js"), "utf8"), context);

(async function () {
  const first = context.submitInboxMessage("Первый", [], "chat-a", "Steer");
  const second = context.submitInboxMessage("Второй", [], "chat-b", "Steer");
  await new Promise(resolve => setImmediate(resolve));

  assert.deepEqual(requests.map(item => item.payload.chatId), ["chat-a", "chat-b"],
    "each intake keeps its captured chat id");
  assert.notEqual(requests[0].payload.operationId, requests[1].payload.operationId);
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-a" }), true);
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-b" }), true,
    "both chats own independent intake requests");

  requests[0].resolve({ chatId: "chat-a", epoch: "a", revision: 1, items: [],
    acceptedInput: { Id: "input-a", OperationId: requests[0].payload.operationId, Text: "Первый", Revision: 3, Status: "Applied" } });
  assert.equal(await first, true);
  assert.equal(context.chatInputEchoes("chat-a")[0].Id, "input-a", "background receipt belongs to its own chat");
  assert.equal(context.chatInputEchoes("chat-b")[0].localStatus, "submitting");
  assert.equal(context.state.activeChatId, "chat-b");
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-b" }), true,
    "the second intake remains pending");

  requests[1].resolve({ chatId: "chat-b", epoch: "b", revision: 1, items: [],
    acceptedInput: { Id: "input-b", OperationId: requests[1].payload.operationId, Text: "Второй", Revision: 3, Status: "Applied" } });
  assert.equal(await second, true);
  assert.equal(context.chatInputEchoes("chat-b")[0].Id, "input-b");
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-a" }), false);
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-b" }), false);
  console.log("PASS multi-chat: input requests and receipts stay addressed per chat");

  const release = context.RNAssistantConversationInput.begin("office", { chatId: "chat-a" });
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-a" }), true);
  assert.equal(context.RNAssistantConversationInput.isPending("office", { chatId: "chat-b" }), false);
  assert.equal(context.RNAssistantConversationInput.isPending("workspace",
    { workspaceId: "workspace", sessionId: "chat-a" }), false,
  "Office and Workspace requests cannot lock each other");
  release();
  console.log("PASS multi-chat: submit barriers are scoped by owner and address");

  // Mounted composers stay usable during native navigation: parallel-chat-navigation.test.js.
  const index = fs.readFileSync(path.join(root, "web/index.html"), "utf8");
  assert.match(index, /src="js\/app-chat-run\.js\?v=[^"]+"/);
  console.log("OK 3/3");
}()).catch(error => {
  console.error(error.stack || error);
  process.exitCode = 1;
});
