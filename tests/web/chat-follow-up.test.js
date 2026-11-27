"use strict";

const assert = require("node:assert/strict");
const path = require("node:path");
const { spawn } = require("node:child_process");
const { chromium } = require("playwright");

(async () => {
  const server = spawn("python3", ["-B", "prototypes/serve_ui.py", "--port", "0"], { cwd: path.resolve(__dirname, "../..") });
  let browser;
  try {
    const address = await new Promise((resolve, reject) => {
      server.once("error", reject);
      server.once("exit", () => reject(new Error("Preview server stopped")));
      server.stdout.on("data", data => {
        const match = /RNAssistant design: (http:\/\/127\.0\.0\.1:\d+\/)/.exec(String(data));
        if (match) resolve(match[1]);
      });
    });
    browser = await chromium.launch({ headless: true,
      ...(process.env.BROWSER_EXECUTABLE ? { executablePath: process.env.BROWSER_EXECUTABLE } : {}) });
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    page.setDefaultTimeout(7000);
    await page.goto(address + "preview/web/?scenario=ready");
    await page.waitForFunction(() => RNAssistantConversationPanel.office("preview-chat")?.hasSnapshot);
    await page.evaluate(() => {
      window.followUpRequests = [];
      window.submissions = 0;
      const post = chrome.webview.postMessage;
      chrome.webview.postMessage = request => {
        if (request.type === "getChatFollowUp") { followUpRequests.push(request); return; }
        if (request.type === "submitChatInput" || request.type === "submitProjectChat") submissions++;
        post(request);
      };
      window.replyToFollowUp = (index, text) => {
        const request = followUpRequests[index];
        RNAssistantMockBridge.emit({ id: request.id, ok: true, payload: { ...request.payload, text } });
      };
    });
    const chat = (source, id) => page.locator(`.conversation-panel[data-conversation*='"source":"${source}"'][data-conversation*='"sessionId":"${id}"']`);
    const office = chat("office", "preview-chat");
    const input = view => view.locator('[data-chat-node="chatInput"]');
    const button = view => view.getByRole("button", { name: "Вставить подсказку", exact: true });
    const submit = async (view, text) => { await input(view).fill(text); await input(view).press("Enter"); };
    const waitForRequest = count => page.waitForFunction(count => followUpRequests.length === count, count);
    const reply = (index, text) => page.evaluate(([index, text]) => replyToFollowUp(index, text), [index, text]);
    const suggestion = "Покажи, как проверить итоговые суммы по каждому листу, где находятся исходные данные и что нужно сделать с расхождениями после сверки.";

    await page.evaluate(() => RNAssistantConversationPanel.office("preview-chat").refresh());
    assert.equal(await page.evaluate(() => followUpRequests.length), 0, "opening saved history does not request a suggestion");
    await submit(office, "Проверь итоговые суммы отчёта.");
    await waitForRequest(1);
    const officeRequest = await page.evaluate(() => followUpRequests[0].payload);
    assert.equal(officeRequest.chatId, "preview-chat");
    assert.equal(officeRequest.workspaceId, undefined);
    assert.ok(officeRequest.runId && officeRequest.turnId && officeRequest.sessionRevision > 0);

    await page.setViewportSize({ width: 420, height: 740 });
    await page.evaluate(() => { document.documentElement.style.zoom = "1.25"; });
    const emptyHeight = await input(office).evaluate(element => element.clientHeight);
    await reply(0, suggestion);
    await button(office).waitFor();
    assert.equal(await input(office).inputValue(), "");
    assert.equal(await input(office).evaluate(element => element.clientHeight), emptyHeight, "preview preserves the two-line empty field");
    assert.equal(await office.locator('[data-chat-node="sendButton"]').isDisabled(), true);
    assert.equal(await input(office).evaluate(element => {
      const box = element.getBoundingClientRect();
      const preview = document.getElementById(element.getAttribute("aria-describedby"));
      const button = element.parentElement.querySelector('[data-chat-node="acceptChatFollowUpButton"]');
      return preview.getBoundingClientRect().right < button.getBoundingClientRect().left &&
        button.getBoundingClientRect().right <= box.right && getComputedStyle(preview).webkitLineClamp === "2";
    }), true, "preview and action fit at 420 px and 125% zoom");
    if (process.env.CHAT_FOLLOW_UP_REVIEW) await page.screenshot({ path: process.env.CHAT_FOLLOW_UP_REVIEW });
    assert.equal(await input(office).evaluate(element => element.dispatchEvent(new KeyboardEvent("keydown", {
      key: "Tab", cancelable: true, isComposing: true, bubbles: true
    }))), true, "IME retains Tab");
    await input(office).focus();
    await page.keyboard.press("Shift+Tab");
    assert.equal(await input(office).inputValue(), "");
    await input(office).press("Tab");
    assert.equal(await input(office).inputValue(), suggestion);
    assert.equal(await input(office).evaluate(element => document.activeElement === element && element.selectionStart === element.value.length), true);
    assert.equal(await page.evaluate(() => RNAssistantConversationPanel.office("preview-chat").draft().text), suggestion);
    await input(office).press("ControlOrMeta+z");
    assert.equal(await input(office).inputValue(), "", "native Undo removes the inserted suggestion");
    assert.equal(await page.evaluate(() => RNAssistantConversationPanel.office("preview-chat").draft()?.text || ""), "");
    await input(office).press("ControlOrMeta+Shift+z");
    assert.equal(await input(office).inputValue(), suggestion, "Redo restores the draft");
    await input(office).press("Tab");
    assert.equal(await input(office).evaluate(element => document.activeElement === element), false, "Tab navigates normally after insertion");
    assert.equal(await page.evaluate(() => submissions), 1, "insertion does not submit");

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.evaluate(() => {
      document.documentElement.style.zoom = "1";
      window.projectTarget = { source: "workspace", workspaceId: "preview-data-workspace", sessionId: "preview-project-review" };
      RNAssistantConversationPanel.open(projectTarget, { direction: "right" });
    });
    const workspace = chat("workspace", "preview-project-review");
    await submit(workspace, "Подготовь проверку для проекта.");
    await waitForRequest(2);
    assert.equal(await page.evaluate(() => followUpRequests[1].payload.workspaceId), "preview-data-workspace");
    await reply(1, "Покажи результаты проекта.");
    await button(workspace).click();
    assert.equal(await input(workspace).inputValue(), "Покажи результаты проекта.");
    assert.equal(await input(office).inputValue(), suggestion, "neighbors keep separate drafts and suggestions");
    const repeatedReads = await input(workspace).evaluate(input => {
      const runView = window.RNAssistantRunViewState;
      let normalizations = 0;
      window.RNAssistantRunViewState = { ...runView, normalize(source) {
        normalizations++;
        return runView.normalize(source);
      } };
      try {
        for (let i = 0; i < 10; i++) {
          input.value += "а";
          input.dispatchEvent(new Event("input", { bubbles: true }));
        }
        return normalizations;
      } finally { window.RNAssistantRunViewState = runView; }
    });
    assert.equal(repeatedReads, 0, "typing reuses the accepted Workspace run view");

    await submit(office, "Запрос с поздней подсказкой.");
    await waitForRequest(3);
    await input(office).fill("Мой следующий черновик");
    await reply(2, "Ответ опоздал.");
    assert.equal(await input(office).inputValue(), "Мой следующий черновик");
    await input(office).fill("");
    await page.evaluate(() => RNAssistantConversationPanel.office("preview-chat").refresh());
    assert.equal(await button(office).isVisible(), false);
    assert.equal(await page.evaluate(() => followUpRequests.length), 3, "repeated snapshots never request the discarded suggestion");

    const pluginId = await page.evaluate(async () => {
      const snapshot = await send("getPluginChat", { pluginId: "data-templates" });
      window.pluginTarget = { source: "workspace", workspaceId: snapshot.project.workspaceId, sessionId: snapshot.sessionId };
      RNAssistantConversationPanel.open(pluginTarget);
      return snapshot.sessionId;
    });
    const plugin = chat("workspace", pluginId);
    await submit(plugin, "Обсуди исходники плагина.");
    await waitForRequest(4);
    assert.equal(await page.evaluate(() => followUpRequests[3].payload.workspaceId), "preview-plugin-workspace");
    await page.evaluate(() => RNAssistantDockWorkspace.close(RNAssistantConversationPanel.key(pluginTarget)));
    await page.waitForFunction(() => !RNAssistantConversationPanel.find(pluginTarget));
    await page.evaluate(() => RNAssistantConversationPanel.open(pluginTarget));
    await page.waitForFunction(() => RNAssistantConversationPanel.find(pluginTarget)?.hasSnapshot);
    await reply(3, "Эта вкладка уже была закрыта.");
    assert.equal(await button(plugin).isVisible(), false);
    assert.equal(await input(plugin).inputValue(), "");

    await page.locator(".section-rail .rail-settings").click();
    await page.locator('#settingsNavTree [data-tree-key="settings:interface"] .navigation-tree-label').click();
    const setting = page.getByLabel("Подсказки следующего сообщения");
    assert.equal(await setting.isChecked(), true);
    await setting.uncheck();
    await page.locator("#saveSettingsButton").click();
    await page.waitForFunction(() => state.settings.ChatFollowUpSuggestions === false);
    await page.evaluate(() => RNAssistantConversationPanel.open({ source: "office", sessionId: "preview-chat" }));
    await submit(office, "Подсказки отключены.");
    await page.waitForFunction(() => RNAssistantConversationPanel.office("preview-chat").snapshot().activeRunViewState?.lifecycle === "completed" &&
      RNAssistantConversationPanel.office("preview-chat").snapshot().activeRunViewState?.runId !== followUpRequests[2].payload.runId);
    assert.equal(await page.evaluate(() => followUpRequests.length), 4);
    assert.equal(await button(office).isVisible(), false);
    assert.deepEqual(errors, []);
    console.log("chat-follow-up: addressed Office, Workspace and plugin UI, draft insertion, stale replies and settings passed");
  } finally {
    if (browser) await browser.close();
    server.kill();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
