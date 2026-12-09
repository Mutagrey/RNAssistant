"use strict";
const assert = require("node:assert/strict");
const { withPreviewPage } = require("./preview-session");

withPreviewPage(async ({ page, errors, chatNode }) => {
  await page.waitForFunction(() => state.activeChatId === "preview-chat" && !state.initializePromise);
  await page.evaluate(() => {
    const chatId = "preview-chat", original = send;
    window.stops = [];
    window.publishInbox = (stopId, revision) => {
      window.currentInbox = { chatId, stopId, revision, epoch: "test", running: true, activeRun: true, items: [] };
      applyChatInbox({ ...currentInbox });
    };
    window.send = (type, payload, ...args) => {
      if (type === "stopChatInbox") return new Promise((resolve, reject) => stops.push({ payload, resolve, reject }));
      if (type === "getChatInbox") return Promise.resolve(currentInbox);
      if (type === "getChatState") return Promise.resolve({ activeChatId: chatId, inbox: currentInbox, messages: [] });
      return original(type, payload, ...args);
    };
    publishInbox("first", 1);
  });
  const stop = chatNode("stopButton");
  await stop.click();
  assert.deepEqual(await page.evaluate(() => stops[0].payload), { chatId: "preview-chat", stopId: "first" });
  await page.evaluate(() => publishInbox("first", 2));
  assert.equal(await stop.isDisabled(), true, "polling the same invocation keeps Stop pending");
  await page.evaluate(() => publishInbox("second", 3));
  assert.equal(await stop.isEnabled(), true, "replacement can be stopped immediately");
  await stop.click();
  await page.evaluate(() => stops[0].reject(Error("old failure")));
  assert.equal(await stop.isDisabled(), true, "old failure cannot unlock the current Stop");
  assert.doesNotMatch(await chatNode("inboxStatus").textContent(), /old failure/);
  await page.evaluate(() => {
    publishInbox("third", 4);
    stops[1].resolve({ ...currentInbox, epoch: "old", stopId: "second", running: false });
  });
  assert.equal(await page.evaluate(() => chatInbox("preview-chat").stopId), "third");
  assert.equal(await stop.isEnabled(), true);
  await stop.click();
  await page.evaluate(() => stops[2].reject(Error("current failure")));
  assert.match(await chatNode("inboxStatus").textContent(), /current failure/);
  assert.equal(await stop.isEnabled(), true, "current refusal allows an explicit retry");
  assert.deepEqual(errors, []);
  console.log("PASS Office Stop follows the exact invocation across polling, replacement and late replies");
}).catch(error => { console.error(error); process.exitCode = 1; });
