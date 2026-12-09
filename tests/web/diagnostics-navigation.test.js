"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { spawn } = require("node:child_process");
const { chromium } = require("playwright");
(async () => {
  const server = spawn("python3", ["-B", "prototypes/serve_ui.py", "--port", "0"], { cwd: path.resolve(__dirname, "../..") });
  server.stderr.resume(); // Drain the preview access log; an unread pipe can stall asset delivery.
  let browser;
  try {
    const address = await new Promise((resolve, reject) => {
      server.once("error", reject); server.once("exit", code => reject(new Error("preview exited " + code)));
      server.stdout.on("data", data => { const match = /RNAssistant design: (http:\/\/127\.0\.0\.1:\d+\/)/.exec(String(data)); if (match) resolve(match[1]); });
    });
    browser = await chromium.launch({ headless: true, ...(process.env.BROWSER_EXECUTABLE ? { executablePath: process.env.BROWSER_EXECUTABLE } : {}) });
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    page.setDefaultTimeout(10000);
    const errors = []; page.on("pageerror", error => errors.push(error.message));
    await page.goto(address + "preview/web/?scenario=ready");
    await page.waitForFunction(() => state.activeChatId === "preview-chat" && !state.initializePromise);
    assert.equal(await page.locator("#modelContextBody").evaluate(node => getComputedStyle(node).overflowY), "auto", "request stylesheet loaded");
    await page.evaluate(() => {
      const original = send, originalDownload = RNAssistantResourceDownload.read;
      window.diagnosticCalls = []; window.holdRequest = null;
      state.activeRunViewState = { runId: "preview-run", lifecycle: "failed" };
      const settings = { ResponseFormat: "json_object", ToolResultRole: "tool", InstructionRole: "developer", MaxOutputTokens: 2048, Temperature: 0, TopP: 1, RequestTimeoutSeconds: 1800 };
      const make = (id, sequence, type, trace = {}) => ({ eventId: id, sequence, type, alias: "Q" + sequence, createdUtc: "2026-10-30T10:00:00Z", hasPayload: true,
        trace: { RunId: "preview-run", StepId: "preview-step", ModelAttemptId: "attempt", RequestId: id, Model: "synthetic-" + "long-model-name-".repeat(12), Streaming: false, MessageCount: 3, RequestComposition: { Version: 1, Method: "base_text_media_v1", HasMedia: false, TotalEstimatedTokens: 60, Items: [{ Group: "InstructionsAndCatalog", MessageIndex: 0, EstimatedTokens: 10 }, { Group: "Conversation", MessageIndex: 1, EstimatedTokens: 20 }, { Group: "Conversation", MessageIndex: 2, EstimatedTokens: 30 }] }, ResponseFormat: "json_object", Settings: settings, ...trace } });
      const requests = [make("q1", 1, "llm.request"), make("q2", 4, "llm.request", { StepId: "retry-step" })];
      const rejection = "invalid_tool_call: tool_calls[0].arguments must be an object; received string.";
      window.diagnosticBodies = {
        q1: JSON.stringify({ model: "synthetic", messages: [{ role: "developer", content: "Rules" }, { role: "user", content: "Тест " + "long name ".repeat(70) },
          { role: "assistant", content: '{"action":"execute","message":"historical","tool_calls":[]}' }] }),
        q2: JSON.stringify({ model: "synthetic", messages: [{ role: "developer", content: "Rules" }, { role: "user", content: "Тест" }, { role: "developer", content: rejection }] }),
        reject: '{"action":"execute","reason":"read","tool_calls":[{"name":"core.read","arguments":"{\\\"target\\\":\\\"file\\\"}"}],"message":""}',
        response: '{"choices":[{"message":{"content":"{\\\"action\\\":\\\"finish\\\",\\\"message\\\":\\\"done\\\"}"}}]}'
      };
      send = function (type, payload) {
        diagnosticCalls.push({ type, payload });
        if (type === "getModelContext" && payload.requestEventId === window.holdRequest) {
          const pending = new Promise(resolve => window.releaseDiagnostic = resolve); pending.requestId = "held"; return pending;
        }
        if (type === "getModelContext") {
          if (window.diagnosticsError) return Promise.reject(new Error("Synthetic read failure"));
          const request = requests.find(item => item.eventId === payload.requestEventId);
          if (window.diagnosticsEmpty) return Promise.resolve({ chatId: payload.chatId, workspaceId: payload.workspaceId, revision: 99, events: [] });
          const rejected = request && request.eventId === "q1";
          return Promise.resolve({ chatId: payload.chatId, workspaceId: payload.workspaceId, revision: 99,
            events: request ? [request, rejected ? make("reject", 2, "agent.response.rejected", { Error: rejection }) : make("response", 5, "llm.response", { Completed: false, CaptureTruncated: true })] : requests.slice().reverse(),
            summary: request ? { parser: rejected ? "Rejected" : "Accepted", runtime: "NotRecorded", reason: rejected ? rejection : null,
              previousRequestEventId: rejected ? null : "q1", requestBytes: 512, captureTruncated: !rejected, responseComplete: false } : null,
            resources: [], evidenceReport: payload.includeEvidence ? { hasContextTrace: true, tools: [{ callId: "call", operationAlias: "T1", evidenceAlias: "E1", toolName: "core.patch", outcome: "Unknown", eligibility: "Eligible", delivery: "Excluded", messageIndices: [], runId: "preview-run", stepId: "preview-step" }], finishes: [] } : null,
            comparison: payload.compareRequestEventId ? { beforeEventId: "q1", afterEventId: "q2", available: true,
              reason: "Сохранённые запросы", beforeBytes: 512, afterBytes: 600, beforeMessages: 2, afterMessages: 3,
              unchangedPrefix: 2, unchangedSuffix: 0, changes: [{ kind: "added", afterIndex: 2, afterRole: "developer", fields: ["content"] }], settingsChanged: [] } : null });
        }
        if (type === "getModelContextPayload") return Promise.resolve({ chatId: payload.chatId, workspaceId: payload.workspaceId, eventId: payload.eventId,
          data: { leaseId: payload.eventId, payload: { contentType: "application/json" } } });
        if (type === "resourceDataClose") return Promise.resolve({});
        if (type === "getChatEventPayload" && diagnosticBodies[payload.eventId]) {
          const text = diagnosticBodies[payload.eventId], bytes = new TextEncoder().encode(text).length, sha256 = "a".repeat(64);
          return Promise.resolve({ chatId: payload.chatId, workspaceId: payload.workspaceId, eventId: payload.eventId,
            sha256, byteLength: bytes, returnedCharacters: text.length, textTruncated: false, contentType: "application/json",
            data: { leaseId: payload.eventId, payload: { contentType: "text/plain; charset=utf-8", byteLength: bytes, sha256 } } });
        }
        if (type === "getChatTrajectory" && window.holdTrajectory) {
          const pending = new Promise(resolve => window.releaseTrajectory = resolve); pending.requestId = "held-journal"; return pending;
        }
        if (type === "getChatTrajectory") return Promise.resolve({ chatId: payload.chatId, workspaceId: payload.workspaceId, view: "run-causal", rows: [
          { id: "request-row", kind: "model.request.prepared", runId: "preview-run", stepId: "preview-step", modelAttemptId: "attempt", title: "Запрос модели", status: "prepared", firstSequence: 1, lastSequence: 1, sourceEventIds: ["q1"], sourceEventSeqs: [1], dataJson: "{}" },
          { id: "reject-row", kind: "model.attempt.rejected", runId: "preview-run", stepId: "preview-step", modelAttemptId: "attempt", title: rejection, status: "rejected", firstSequence: 2, lastSequence: 2, sourceEventIds: ["reject"], sourceEventSeqs: [2], dataJson: JSON.stringify({ payload: { eventId: "reject" } }) },
          { id: "retry-row", kind: "model.request.prepared", runId: "preview-run", stepId: "preview-step", modelAttemptId: "retry-attempt", title: "Повторный запрос", status: "prepared", firstSequence: 4, lastSequence: 4, sourceEventIds: ["q2"], sourceEventSeqs: [4], dataJson: "{}",
            requestCause: { Kind: "FormatRepair", SourceModelAttemptId: "attempt", Feedback: rejection } }
        ], hasMore: false, totalRows: 3, totalMatches: 3 });
        return original(type, payload);
      };
      RNAssistantResourceDownload.read = (data, options) => diagnosticBodies[data.leaseId] ? Promise.resolve(new TextEncoder().encode(diagnosticBodies[data.leaseId])) : originalDownload(data, options);
      cancelBridgeRequest = async id => { diagnosticCalls.push({ type: "cancelRequest", id }); };
    });
    const screenshot = async name => {
      if (!process.env.DIAGNOSTICS_SCREENSHOTS) return;
      fs.mkdirSync(process.env.DIAGNOSTICS_SCREENSHOTS, { recursive: true });
      await page.mouse.move(0, 0); await page.screenshot({ path: path.join(process.env.DIAGNOSTICS_SCREENSHOTS, name + ".png"), animations: "disabled" });
    };
    const contextMeter = page.getByRole("button", { name: /^Контекстное окно/ });
    await contextMeter.focus(); await page.keyboard.press("Enter");
    assert.equal(await page.locator("#chatInspectorViewTitle").textContent(), "Токены и прогноз");
    assert.equal(await page.locator("#chatInspectorScopeMode").textContent(), "Закреплённый чат · текущее состояние");
    assert.doesNotMatch(await page.locator("#chatInspectorScope").textContent(), /undefined/);
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === "inspectPromptContext").length), 0, "estimate stays lazy");
    await page.locator('[data-inspector-key="estimate"] > summary').click();
    await page.getByText(/Окно:.*резерв ответа/).waitFor();
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === "inspectPromptContext").length), 1);
    await page.locator("#chatInspector").press("Escape");
    assert.equal(await contextMeter.evaluate(node => node === document.activeElement), true);
    assert.equal(await contextMeter.getAttribute("aria-expanded"), "false");
    await page.locator('.rail-button[data-tab="diagnostics"]').click();
    await page.locator("#trajectoryEvents .rn-run-journal-tree").waitFor();
    assert.equal(await page.evaluate(() => diagnosticCalls.find(call => call.type === "getChatTrajectory").payload.runId), "preview-run", "current run takes precedence over older messages");
    assert.equal(await page.locator('[data-settings-page="service"]').count(), 0);
    assert.equal(await page.locator("#promptContextInspector").count(), 0);
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => /runModel|testModel/.test(call.type)).length), 0);
    await screenshot("run-wide-light");
    await page.locator("#trajectoryEvents .rn-run-journal-tree").getByText("Запрос 2 · Исправление формата ответа", { exact: true }).click();
    assert.match(await page.locator("#trajectoryEvents .rn-run-journal-detail").innerText(), /tool_calls\[0\]\.arguments/);
    await page.getByRole("button", { name: "Ответ модели, вызвавший повтор", exact: true }).click();
    await page.locator("#trajectoryEvents .rn-run-journal-payload .rn-json-viewer").waitFor();
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === "getChatEventPayload").at(-1).payload.eventId), "reject");
    await screenshot("retry-cause-wide");
    await page.setViewportSize({ width: 480, height: 900 });
    await screenshot("retry-cause-narrow");
    assert.equal(await page.locator("#trajectoryEvents .rn-run-journal-detail").evaluate(node => node.scrollWidth <= node.clientWidth + 1), true);
    await page.setViewportSize({ width: 1440, height: 900 });
    const pinnedSource = await page.locator('#diagnosticsScope').textContent();
    assert.match(pinnedSource, /Продажи.*Что изменилось за сентябрь/);
    await page.evaluate(() => selectChat('preview-summary'));
    await page.waitForFunction(() => state.activeChatId === 'preview-summary' && !state.chatNavigationPending);
    const beforePinnedReturn = await page.evaluate(() => diagnosticCalls.filter(call => call.type === 'getChatTrajectory').length);
    await page.locator('[data-tab-panel-id="diagnostics"]').click();
    assert.equal(await page.locator('#diagnosticsScope').textContent(), pinnedSource, 'Dock return keeps the source visible and pinned');
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === 'getChatTrajectory').length), beforePinnedReturn);
    await page.locator('#refreshTrajectoryButton').click();
    await page.waitForFunction(() => !document.getElementById('refreshTrajectoryButton').disabled);
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === 'getChatTrajectory').at(-1).payload.chatId), 'preview-chat', 'pinned reader refreshes its own chat');
    await page.locator('#diagnosticsScope').click();
    await page.waitForFunction(() => state.activeChatId === 'preview-chat' && !state.chatNavigationPending);
    assert.equal(await page.evaluate(() => RNAssistantDockWorkspace.isVisible('conversation')), true, 'source link opens the exact chat');
    const anotherChat = page.locator('#chatSessionList [data-tree-key="chat:preview-summary"]');
    if (!await anotherChat.isVisible()) await page.locator('.rail-button[data-tab="chat"]').click();
    await anotherChat.hover();
    await anotherChat.getByRole('button', { name: 'Другие действия чата «Сводка по регионам»', exact: true }).click();
    await page.getByRole('menuitem', { name: 'Диагностика чата', exact: true }).click();
    await page.waitForFunction(() => !document.getElementById('refreshTrajectoryButton').disabled);
    assert.match(await page.locator('#diagnosticsScope').textContent(), /Сводка по регионам/);
    assert.equal(await page.evaluate(() => state.activeChatId), 'preview-chat', 'opening another chat journal does not change the composer owner');
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === 'getChatTrajectory').at(-1).payload.chatId), 'preview-summary');
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === 'getChatTrajectory').at(-1).payload.runId), undefined, 'another chat cannot inherit the active run');
    await page.evaluate(() => { state.activeRunViewState = { runId: 'preview-run', lifecycle: 'failed' }; });
    await page.locator('#workspaceDiagnostics').click();
    await page.waitForFunction(() => !document.getElementById('refreshTrajectoryButton').disabled);
    assert.equal(await page.locator('#diagnosticsScope').textContent(), pinnedSource, 'status bar opens the current chat');
    await page.evaluate(() => { state.activeRunViewState = { runId: 'next-run', lifecycle: 'running' }; });
    await page.locator('.rail-button[data-tab="diagnostics"]').click();
    await page.waitForFunction(() => !document.getElementById('refreshTrajectoryButton').disabled);
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === 'getChatTrajectory').at(-1).payload.runId), 'next-run', 'activity bar explicitly selects the latest run');
    await page.evaluate(() => { state.activeRunViewState = { runId: 'preview-run', lifecycle: 'failed' }; });
    await page.locator('.rail-button[data-tab="diagnostics"]').click();
    await page.waitForFunction(() => !document.getElementById('refreshTrajectoryButton').disabled);
    await page.evaluate(() => {
      window.savedJournal = document.getElementById("trajectoryEvents").firstElementChild;
      RNAssistantModelContext.open({ runId: "preview-run", stepId: "preview-step", requestEventId: "q1" });
    });
    await page.getByRole("heading", { name: "Ответ модели отклонён", exact: true }).waitFor();
    assert.match(await page.locator("#modelContextBody").innerText(), /tool_calls\[0\]\.arguments/);
    await screenshot("before-settings");
    await page.getByText("Настройки этого запроса", { exact: true }).click();
    assert.match(await page.locator("#modelContextBody").innerText(), /Native tool history/);
    assert.match(await page.locator("#modelContextBody").innerText(), /1800 с/);
    await page.getByText("Настройки этого запроса", { exact: true }).click();
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === "getModelContextPayload").length), 0, "summary is metadata only");
    await screenshot("rejected-wide-light");
    await page.locator("#modelContextResponseTab").click();
    await page.getByText("Точный отклонённый ответ", { exact: true }).click();
    await page.locator("#modelContextBody .rn-json-viewer").waitFor();
    assert.match(await page.locator("#modelContextBody").innerText(), /string/);
    await page.locator("#modelContextStructureTab").click();
    await page.locator('#modelContextTree [data-tree-select="group:Conversation"]').click();
    await page.locator('#modelContextTree [data-tree-select="message:2"]').click();
    await page.getByText(/Историческая проекция · это сообщение/).waitFor();
    await page.locator('[data-request-format="json"]').click();
    assert.match(await page.locator("#modelContextMessagePath").innerText(), /string.*разбор строки/);
    await page.locator("#modelContextBody .rn-json-viewer").waitFor();
    await page.evaluate(() => window.savedMessageNode = document.querySelector('#modelContextBody .rn-json-viewer'));
    await page.locator("#modelContextActions").click();
    await page.getByRole("menuitem", { name: "Точный запрос JSON", exact: true }).click();
    await page.locator('#modelContextTree [data-tree-select="message:2"]').click();
    assert.equal(await page.locator("#modelContextBody .rn-json-viewer").evaluate(node => node === window.savedMessageNode), true, "preserves viewer DOM and selected message");
    await screenshot("request-json-wide");
    async function openLayout() {
      if (await page.locator('#workspaceLayout').isVisible()) await page.locator('#workspaceLayout').click();
      else { await page.locator('#hostWindowMenu').click(); await page.getByRole('menuitem',{name:'Расположение панелей…',exact:true}).click(); }
    }
    // Placement preserves the singleton reader, exact owner and selected message.
    await page.locator('.dv-groupview').filter({has:page.locator('[data-tab-panel-id="request"]')}).getByRole('button',{name:'Открыть экран справа',exact:true}).click();
    await page.locator('.dock-screen-chooser input').fill('Запрос модели');
    await page.locator('.dock-screen-chooser').getByRole('button', { name: 'Запрос модели', exact: true }).click();
    assert.equal(await page.locator('[data-tab-panel-id="request"]').count(), 1);
    assert.equal(await page.locator("#modelContextBody .rn-json-viewer").evaluate(node => node === window.savedMessageNode), true);
    await openLayout();
    await page.getByRole('menuitem', { name: 'Сохранить раскладку', exact: true }).click();
    await openLayout();
    await page.getByRole('menuitem', { name: 'Одна группа вкладок', exact: true }).click();
    await openLayout();
    await page.getByRole('menuitem', { name: 'Вернуть сохранённую', exact: true }).click();
    assert.equal(await page.locator("#modelContextBody .rn-json-viewer").evaluate(node => node === window.savedMessageNode), true, 'restore keeps reader DOM');
    await openLayout();
    await page.getByRole('menuitem', { name: 'Одна группа вкладок', exact: true }).click();
    await page.locator("#closeModelContextButton").click();
    assert.equal(await page.evaluate(() => savedJournal === document.getElementById("trajectoryEvents").firstElementChild), true, "return preserves journal");
    await page.evaluate(() => RNAssistantModelContext.open({ runId: "preview-run", stepId: "retry-step", requestEventId: "q2" }));
    await page.getByRole("heading", { name: "Форма ответа принята", exact: true }).waitFor();
    await page.locator("#modelContextCompareTab").click();
    await page.getByRole("heading", { name: "Предыдущий → выбранный запрос" }).waitFor();
    await page.getByRole("button", { name: "Открыть предыдущий запрос", exact: true }).click();
    await page.getByRole("heading", { name: "Ответ модели отклонён", exact: true }).waitFor();
    await page.locator("#modelContextAttempt").selectOption("q2");
    await page.getByRole("heading", { name: "Форма ответа принята", exact: true }).waitFor();
    await page.locator("#modelContextCompareTab").click();
    await page.getByRole("button", { name: /Добавлено · сообщение/ }).click();
    await page.waitForFunction(() => document.getElementById("modelContextMessagePath").textContent.includes("messages[2]"));
    await page.locator('#modelContextTree [data-tree-select="evidence"]').click();
    await page.locator('#modelContextBody [data-evidence-call="call"] > summary').click();
    await page.getByText("E исключён из этого запроса.", { exact: true }).waitFor();
    assert.match(await page.locator("#modelContextBody").innerText(), /Unknown|неизвест|не подтвержд/i);
    await page.evaluate(() => window.savedEvidence = document.querySelector('[data-evidence-call="call"]'));
    await page.getByRole("button", { name: "Ход выполнения", exact: true }).click();
    await page.locator("#trajectoryEvents .rn-run-journal-tree").waitFor();
    await page.locator('[data-tab-panel-id="request"]').click();
    assert.equal(await page.locator('[data-evidence-call="call"]').evaluate(node => node === savedEvidence && node.open), true, "return from linked events preserves the request");
    for (const theme of ["light", "dark"]) {
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
      for (const width of [320, 420, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
        await page.locator("#modelContextStructureTab").click();
        if (await page.locator("#modelContextBackToList").isVisible()) await page.locator("#modelContextBackToList").click();
        await page.locator('#modelContextTree [data-tree-select="summary"]').click();
        await screenshot("partial-" + width + "-" + theme);
        assert.equal(await page.locator("#modelContextDialog").evaluate(node => node.scrollWidth > node.clientWidth + 1), false, "no horizontal overflow " + width + " " + JSON.stringify(await page.locator("#modelContextDialog").evaluate(node => ({ width: node.clientWidth, scroll: node.scrollWidth, title: document.title, over: Array.from(node.querySelectorAll("*")).filter(n => n.getBoundingClientRect().right > node.getBoundingClientRect().right + 1).slice(0, 6).map(n => [n.id, n.className, n.getBoundingClientRect().width]) }))));
        assert.equal(await page.locator("#modelContextBody").evaluate(node => node.scrollWidth > node.clientWidth + 1), false, "request content fits " + width);
        await screenshot("partial-" + width + "-" + theme);
        if (width === 320) {
          await page.locator("#modelContextBackToList").click();
          await page.locator("#modelContextOrder").selectOption("wire");
          await page.locator('#modelContextTree [data-tree-select="message:2"]').click();
          await page.locator('[data-request-format="text"]').click();
          await page.locator('#modelContextBody .rn-text-viewer').waitFor();
          await page.locator('[data-request-format="json"]').click();
          await page.locator("#modelContextMessageActions").click();
          const bounds = await page.getByRole("menu").boundingBox(); assert.ok(bounds.x >= 0 && bounds.x + bounds.width <= width, "menu fits narrow pane");
          await screenshot("request-menu-320-" + theme);
          await page.keyboard.press("Escape"); assert.equal(await page.evaluate(() => document.activeElement.id), "modelContextMessageActions");
        }
      }
    }
    await page.evaluate(() => document.documentElement.style.zoom = "1.5");
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    assert.equal(await page.locator("#modelContextDialog").evaluate(node => node.scrollWidth > node.clientWidth + 1), false, "request fits at 150% zoom");
    await screenshot("request-zoom-150");
    await page.evaluate(() => document.documentElement.style.zoom = "1");
    await page.locator("#modelContextStructureTab").focus(); await page.keyboard.press("ArrowRight");
    assert.equal(await page.locator("#modelContextResponseTab").getAttribute("aria-current"), "page");
    const bodyReads = await page.evaluate(() => diagnosticCalls.filter(call => call.type === "getModelContextPayload").length);
    await page.evaluate(() => RNAssistantDiagnostics.open("application"));
    await page.locator('[data-diagnostics-application="log"]').waitFor();
    await screenshot("application-log-wide");
    await page.locator("#diagnosticsAppView").selectOption("health");
    await page.getByRole("heading", { name: "Задержки текущей панели" }).waitFor();
    await page.setViewportSize({ width: 320, height: 900 });
    assert.equal(await page.locator("#tab-diagnostics").evaluate(node => node.scrollWidth > node.clientWidth + 1), false);
    await screenshot("application-health-narrow");
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => call.type === "getModelContextPayload").length), bodyReads);
    assert.equal(await page.evaluate(() => diagnosticCalls.filter(call => /runModel|testModel|auditCas|collectCas/.test(call.type)).length), 0, "opening application screens runs no checks");
    await page.locator('[data-diagnostics-tab="runs"]').click();
    await page.locator("#trajectoryEvents .rn-run-journal-tree").waitFor();
    await page.evaluate(() => { holdTrajectory = true; });
    await page.locator("#refreshTrajectoryButton").click();
    await page.waitForFunction(() => !!window.releaseTrajectory);
    await page.locator('[data-diagnostics-tab="application"]').click();
    assert.ok(await page.evaluate(() => diagnosticCalls.some(call => call.id === "held-journal")), "hidden journal query is cancelled");
    await page.evaluate(() => { holdTrajectory = false; });
    await page.locator('[data-diagnostics-tab="runs"]').click();
    await page.locator("#trajectoryEvents .rn-run-journal-tree").waitFor();
    await page.evaluate(() => releaseTrajectory({ chatId: "preview-chat", rows: [], hasMore: false, totalRows: 0 }));
    assert.equal(await page.locator("#trajectoryEvents .rn-run-journal-tree").count(), 1, "late cancelled journal cannot replace resumed data");
    await page.evaluate(() => RNAssistantModelContext.open({ requestEventId: "q2" }));
    await page.locator("#modelContextStructureTab").click();
    await page.getByRole("heading", { name: "Форма ответа принята", exact: true }).waitFor();
    await page.evaluate(() => { state.activeChatId = "other-chat"; RNAssistantModelContext.sync(); });
    assert.equal(await page.locator("#modelContextDialog").isVisible(), true, "saved request remains pinned when active chat changes");
    assert.match(await page.locator("#modelContextScope").innerText(), /preview-run/);
    await page.evaluate(() => { state.activeChatId = "preview-chat"; holdRequest = "q1"; RNAssistantModelContext.open({ requestEventId: "q1" }); });
    await page.waitForFunction(() => !!window.releaseDiagnostic);
    await page.evaluate(() => { RNAssistantDockWorkspace.close("request"); releaseDiagnostic({ chatId: "preview-chat", events: [] }); });
    assert.equal(await page.locator("#modelContextDialog").isVisible(), false, "late response cannot reopen a closed view");
    assert.ok(await page.evaluate(() => diagnosticCalls.some(call => call.type === "cancelRequest" && call.id === "held")), "close cancels pending bridge request");
    await page.evaluate(() => { state.activeChatId = "preview-chat"; holdRequest = null; diagnosticsEmpty = true; RNAssistantModelContext.open(); });
    await page.locator("#modelContextStructureTab").click();
    await page.getByRole("heading", { name: "Нет сохранённых запросов", exact: true }).waitFor();
    await screenshot("empty");
    await page.evaluate(() => { RNAssistantModelContext.close(false); diagnosticsEmpty = false; diagnosticsError = true; RNAssistantModelContext.open(); });
    await page.locator("#modelContextStructureTab").click();
    await page.getByRole("heading", { name: "Не удалось загрузить историю", exact: true }).waitFor();
    await screenshot("error");
    assert.deepEqual(errors, []);
    console.log("diagnostics navigation: rejection, retry, comparison, types, lazy bodies, state, scope, cancellation, empty/error, keyboard and themes passed");
  } finally { if (browser) await browser.close(); server.kill(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
