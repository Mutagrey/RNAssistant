"use strict";
const assert = require("node:assert/strict");
const path = require("node:path");
const { spawn } = require("node:child_process");
const { chromium } = require("playwright");
const root = path.resolve(__dirname, "../..");

(async () => {
  const server = spawn("python3", ["-B", "prototypes/serve_ui.py", "--port", "0"], { cwd: root });
  const address = await new Promise((resolve, reject) => {
    server.stdout.on("data", chunk => {
      const match = /RNAssistant design: (http:\/\/127\.0\.0\.1:\d+\/)/.exec(String(chunk));
      if (match) resolve(match[1]);
    });
    server.once("exit", code => reject(Error("Preview server exited: " + code)));
  });
  const browser = await chromium.launch({ headless: true,
    ...(process.env.BROWSER_EXECUTABLE ? { executablePath: process.env.BROWSER_EXECUTABLE } : {}) });
  try {
    const page = await browser.newPage({ viewport: { width: 1100, height: 900 } }), errors = [];
    page.on("pageerror", error => errors.push(error.message));
    await page.goto(address + "preview/web/?scenario=ready");
    await page.waitForFunction(() => state.activeChatId === "preview-chat" && !state.initializePromise);
    const reply = page.locator('.conversation-panel:visible [data-chat-node="focusReplyButton"]');
    assert.equal(await reply.isVisible(), false, "ordinary chats hide the reply prompt");
    await page.evaluate(() => {
      const original = send;
      window.questionTest = { calls: [], failNext: true, pending: true, generation: 1,
        set: { questionSetId: "set", questions: [
          { id: "format", header: "Формат", prompt: "В каком формате подготовить отчёт?", selection: "single", allowFreeText: false,
            options: [{ id: "md", label: "Markdown", description: "Удобно читать и редактировать", recommended: true },
              { id: "html", label: "HTML", description: "Открыть в браузере" }] },
          { id: "sections", header: "Разделы", prompt: "Что включить в отчёт?", selection: "multiple", allowFreeText: true,
            options: [{ id: "steps", label: "Шаги", description: "План действий" }, { id: "risks", label: "Риски", description: "Что требует внимания" }] }
        ] } };
      questionTest.open = async () => {
        await RNAssistantProjectChats.open("preview-data-workspace", "preview-project-review");
        await RNAssistantConversationPanel.find({source:"workspace", workspaceId:"preview-data-workspace",sessionId:"preview-project-review"}).refresh();
      };
      window.send = async function (type, payload) {
        let answerInput = null, omitReceipt = false, wrongChat = false;
        if (type === "submitProjectChat" && payload.input.answers) {
          questionTest.calls.push(payload);
          if (questionTest.failNext) { questionTest.failNext = false; throw new Error("Проверка: соединение прервано"); }
          if (questionTest.holdSubmit) await new Promise(resolve => { questionTest.releaseSubmit = resolve; });
          answerInput = payload.input;
          omitReceipt = !!questionTest.omitReceiptOnce;
          questionTest.omitReceiptOnce = false;
          wrongChat = !!questionTest.wrongChatOnce;
          questionTest.wrongChatOnce = false;
          questionTest.pending = omitReceipt || !!questionTest.keepPending;
          type = "getProjectChat";
        }
        const result = await original(type, payload);
        if (answerInput && !omitReceipt) result.inputReceipt = { SessionId: payload.sessionId,
          RequestId: answerInput.requestId, InputId: "answer-" + answerInput.requestId,
          RunId: "run-answer-" + answerInput.requestId, AcceptedCursor: "cursor-answer",
          AcceptedSequence: 1, DeliveryRecorded: true };
        if (answerInput && wrongChat) result.project.workspaceId = "wrong-workspace";
        if ((type === "getProjectChat" || type === "getPluginChat") && result.project && questionTest.pending)
          result.state.userInput = { runId: "run-" + questionTest.generation, questionSet: questionTest.set };
        return result;
      };
      return questionTest.open();
    });
    const form = page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"] .plan-question-cards');
    await form.waitFor();
    await reply.click();
    assert.equal(await page.evaluate(() => document.activeElement.value), "md", "Reply focuses the current question");
    assert.equal(await form.locator(".question-card:visible").count(), 1, "only one question is shown");
    assert.equal(await form.locator(".question-counter").textContent(), "1 / 2");
    assert.equal(await form.locator(".question-previous").isDisabled(), true);
    assert.equal(await form.locator("input:checked").count(), 0, "recommendations never submit themselves");
    assert.equal(await form.locator("textarea").count(), 1, "free text respects the question contract");
    await form.locator('button[type="submit"]').click();
    await form.locator(".question-status.is-error").waitFor();
    assert.equal(await page.evaluate(() => questionTest.calls.length), 0, "blank form is not silently submitted");
    await form.locator('input[value="md"]').check();
    assert.equal(await form.locator(".question-counter").textContent(), "2 / 2", "single choice advances immediately");
    assert.equal(await page.evaluate(() => questionTest.calls.length), 0, "intermediate answers stay local");
    await form.locator(".question-previous").click();
    assert.equal(await form.locator('input[value="md"]').isChecked(), true, "back retains the selected answer");
    await form.locator('input[value="md"]').focus();
    await page.keyboard.press("ArrowRight");
    assert.equal(await form.locator(".question-counter").textContent(), "1 / 2", "radio keyboard navigation does not leave the question");
    await form.locator('input[value="md"]').click();
    await form.locator('input[value="steps"]').check();
    await form.locator('input[value="risks"]').check();
    assert.equal(await page.evaluate(() => questionTest.calls.length), 0, "multiple choice waits for Done");
    await form.locator("textarea").fill("С примерами");
    await page.evaluate(() => questionTest.open());
    assert.equal(await form.locator('input[value="md"]').isChecked(), true);
    assert.equal(await form.locator("textarea").inputValue(), "С примерами", "poll/reopen keeps the form draft");
    assert.equal(await form.locator(".question-counter").textContent(), "2 / 2", "redraw keeps the active page");
    await form.locator('button[type="submit"]').click();
    await form.getByText("Проверка: соединение прервано", { exact: true }).waitFor();
    assert.equal(await form.locator("textarea").inputValue(), "С примерами");
    assert.equal(await form.locator('button[type="submit"]').isDisabled(), false);
    await form.locator("textarea").press("Control+Enter");
    await page.waitForFunction(() => questionTest.calls.length === 2);
    const calls = await page.evaluate(() => questionTest.calls);
    assert.equal(calls[0].input.requestId, calls[1].input.requestId, "uncertain retries keep one operation identity");
    assert.deepEqual(calls[1].input.answers, { runId: "run-1", questionSetId: "set", answers: [
      { questionId: "format", optionIds: ["md"], freeText: "" },
      { questionId: "sections", optionIds: ["steps", "risks"], freeText: "С примерами" }
    ] });
    await page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]').waitFor({ state: "hidden" });

    await page.evaluate(() => { questionTest.pending = true; questionTest.generation++;
      return questionTest.open(); });
    await form.waitFor();
    await form.locator(".question-skip").first().click();
    await form.locator("textarea").fill("Только выводы");
    await form.locator('button[type="submit"]').click();
    await page.waitForFunction(() => questionTest.calls.length === 3);
    assert.deepEqual(await page.evaluate(() => questionTest.calls[2].input.answers.answers), [
      { questionId: "format", optionIds: [], freeText: "", skipped: true },
      { questionId: "sections", optionIds: [], freeText: "Только выводы" }
    ]);
    await page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]').waitFor({ state: "hidden" });

    // A single choice with free text waits for explicit submission and acknowledgement.
    await page.evaluate(() => {
      questionTest.pending = true; questionTest.generation++;
      questionTest.set.questions[1].selection = "single";
      questionTest.holdSubmit = true; questionTest.keepPending = true;
      return questionTest.open();
    });
    await form.locator(".question-next").click();
    await form.locator('input[value="steps"]').click();
    assert.equal(await form.locator(".question-counter").textContent(), "2 / 2");
    assert.equal(await page.evaluate(() => questionTest.calls.length), 3, "a choice alone leaves room for a free-text answer");
    await form.locator('button[type="submit"]').click();
    assert.equal(await form.locator(".question-counter").textContent(), "1 / 2", "final submit returns to an unanswered question");
    await form.locator(".question-status.is-error").waitFor();
    assert.equal(await page.evaluate(() => questionTest.calls.length), 3);
    await form.locator('input[value="html"]').click();
    await form.locator('input[value="steps"]').click();
    await form.locator("textarea:visible").fill("Добавьте примеры");
    await form.locator('button[type="submit"]').click();
    await page.waitForFunction(() => questionTest.calls.length === 4);
    assert.deepEqual(await page.evaluate(() => questionTest.calls[3].input.answers.answers[1]), {
      questionId: "sections", optionIds: ["steps"], freeText: "Добавьте примеры"
    });
    assert.equal(await form.isVisible(), true, "unacknowledged submission keeps the card visible");
    assert.equal(await form.locator('button[type="submit"]').isDisabled(), true);
    await page.evaluate(() => questionTest.releaseSubmit());
    await page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]').waitFor({ state: "hidden" });
    await page.evaluate(() => questionTest.open());
    assert.equal(await form.isVisible(), false, "stale pending snapshots cannot reopen an accepted card");

    await page.evaluate(() => { questionTest.pending = true; questionTest.generation++;
      questionTest.holdSubmit = false; questionTest.keepPending = false;
      questionTest.set.questions[1].selection = "multiple";
      return send("getPluginChat", { pluginId: "data-templates" }).then(snapshot => {
        const target = {source:"workspace", workspaceId:snapshot.project.workspaceId, sessionId:snapshot.sessionId};
        RNAssistantConversationPanel.open(target); RNAssistantConversationPanel.find(target).accept(snapshot);
      }); });
    await form.waitFor();
    assert.equal(await form.locator("input:checked").count(), 0, "another owner never adopts the project answer");
    assert.equal(await form.locator("textarea").inputValue(), "");
    await form.getByRole("button", { name: "Пропустить всё", exact: true }).click();
    await page.waitForFunction(() => questionTest.calls.length === 5);
    assert.equal(await page.evaluate(() => questionTest.calls[4].workspaceId), "preview-plugin-workspace");
    assert.ok((await page.evaluate(() => questionTest.calls[4].input.answers.answers)).every(a => a.skipped && !a.optionIds.length && !a.freeText));

    await page.evaluate(async () => {
      RNAssistantProjectChats.setScope("projects");
      questionTest.pending = true; questionTest.generation++; questionTest.omitReceiptOnce = true;
      await questionTest.open();
    });
    await form.waitFor();
    await form.getByRole("button", { name: "Пропустить всё", exact: true }).click();
    await form.getByText("Доставка сообщения не подтверждена. Черновик сохранён.", { exact: true }).waitFor();
    assert.equal(await form.isVisible(), true, "a successful transport reply without receipt keeps question answers");
    await form.getByRole("button", { name: "Пропустить всё", exact: true }).click();
    await page.waitForFunction(() => questionTest.calls.length === 7);
    const answerRetry = await page.evaluate(() => questionTest.calls.slice(-2));
    assert.equal(answerRetry[0].input.requestId, answerRetry[1].input.requestId,
      "missing answer receipt retries with the same operation ID");
    await page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]').waitFor({ state: "hidden" });

    await page.evaluate(async () => {
      questionTest.pending = true; questionTest.generation++; questionTest.wrongChatOnce = true;
      await questionTest.open();
    });
    await form.waitFor();
    await form.getByRole("button", { name: "Пропустить всё", exact: true }).click();
    await form.getByText("Состояние получено для другого чата. Повторите загрузку.", { exact: true }).waitFor();
    assert.equal(await page.evaluate(() => RNAssistantProjectChats.snapshot().sessionId), "preview-project-review",
      "wrong-chat response cannot replace the selected conversation");
    await form.getByRole("button", { name: "Пропустить всё", exact: true }).click();
    await page.waitForFunction(() => questionTest.calls.length === 9);
    const addressedRetry = await page.evaluate(() => questionTest.calls.slice(-2));
    assert.equal(addressedRetry[0].input.requestId, addressedRetry[1].input.requestId,
      "wrong-chat response preserves the answer operation ID");
    await page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]').waitFor({ state: "hidden" });

    // Use the actual Office transcript and inbox, including the render during intake.
    await page.evaluate(() => RNAssistantConversationPanel.open({source:"office",sessionId:"preview-chat"}));
    await page.evaluate(() => {
      window.questionTest.officeCalls = [];
      questionTest.officeReads = [];
      const original = send;
      window.send = async function (type, payload) {
        if (type === "getToolResultPresentation") {
          questionTest.officeReads.push(payload);
          throw new Error("A question must render from the waiting snapshot.");
        }
        if (type === "getChatState" && questionTest.officeRecovery) return questionTest.officeRecovery;
        if (type === "getRunChanges") return { chatId: payload.chatId, runId: payload.runId, complete: true, items: [] };
        if (type === "submitChatInput" && payload.answers) {
          questionTest.officeCalls.push(payload);
          await new Promise(resolve => setTimeout(resolve, 100));
          return { chatId: payload.chatId, epoch: "question-test", revision: 1, running: false, items: [],
            acceptedInput: { Id: "answer", OperationId: payload.operationId, Status: "Applied", Revision: 1, Text: "Ответ принят" } };
        }
        return original(type, payload);
      };
      const panel = RNAssistantConversationPanel.office("preview-chat");
      const request = { Id: "request", Role: "user", Content: "Подготовь отчёт по продажам за сентябрь." };
      const set = structuredClone(questionTest.set);
      set.questions[1].prompt += " <b>Детали</b> " + "Контекст. ".repeat(850);
      questionTest.officeState = { activeChatId:"preview-chat", sessionRevision:panel.snapshot().sessionRevision + 1,
        messages: [request,
          { Id: "read", Role: "assistant", RunId: "office-run", Content: "", Activity: { RunId: "office-run",
            ToolId: "excel.inspect", ToolCallId: "read", Kind: "tool", Status: "completed", Title: "Проверка книги" } },
          { Id: "question", Role: "assistant", RunId: "office-run", Content: "", Activity: { RunId: "office-run",
            ToolId: "core.ask", ToolCallId: "ask", Kind: "tool", Status: "waiting", ExecutionStatus: "awaiting_user", Title: "Уточнение задачи" } }],
        userInput: { runId: "office-run", questionSet: set },
        runViewState: { RunId: "office-run", TurnId: "turn", Lifecycle: "awaiting_user", ExecutionHealth: "clean", GoalVerification: "not_assessed",
          SuccessfulReads: 1, VerifiedWrites: 0, NoChangeWrites: 0, UnverifiedWrites: 0, FailedCalls: 0, UnknownEffects: 0, Reason: "awaiting_user" } };
      RNAssistantMockBridge.emit({ type: "chatState", scope: "full", payload: questionTest.officeState });
    });
    const office = page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"] .plan-question-cards');
    await office.waitFor();
    assert.match(await page.locator('.conversation-panel:visible [data-chat-node="messages"]').textContent(), /Жду ответа/);
    assert.equal(await page.evaluate(() => questionTest.officeReads.length), 0, "the live waiting push shows the form without a second bridge request");
    assert.ok((await office.locator(".question-prompt").nth(1).textContent()).length > 8192, "the full saved question reaches the form");
    assert.equal(await office.locator(".question-prompt b").count(), 0, "question text stays inert");
    await page.evaluate(() => {
      const original = questionTest.officeState;
      RNAssistantMockBridge.emit({ type: "chatState", scope: "full", payload: { ...original,
        sessionRevision: original.sessionRevision + 1, messages: original.messages.slice(0, 1), messageStartIndex: 0, messageTotalCount: 241 } });
    });
    assert.equal(await office.isVisible(), true, "the form stays visible when the question is off the current history page");
    await page.locator('.conversation-panel:visible [data-chat-node="chatInput"]').fill("Черновик следующего сообщения");
    await office.locator('input[value="html"]').check();
    await office.locator("textarea:visible").fill("С примерами и краткими выводами");
    await page.evaluate(() => {
      const panel = RNAssistantConversationPanel.office("preview-chat");
      panel.composer.dispatch("messageAction", { name: "edit", message: panel.snapshot().messages[0], index: 0 });
      panel.composer.dispatch("cancelEdit");
      panel.render();
    });
    await office.waitFor();
    assert.equal(await office.locator('input[value="html"]').isChecked(), true, "Office redraw retains the selected answer");
    assert.equal(await office.locator("textarea:visible").inputValue(), "С примерами и краткими выводами");
    assert.equal(await page.evaluate(() => questionTest.officeReads.length), 0, "composer changes keep the existing question form and its binding");
    await office.locator(".question-previous").click();
    const colors = [];
    for (const theme of ["light", "dark"]) {
      await page.evaluate(value => applyUiTheme({ UiTheme: value }, false), theme);
      const metrics = await office.locator(".question-option:visible").first().evaluate(node => {
        const css = getComputedStyle(node), radio = node.querySelector("input").getBoundingClientRect();
        const panel = node.closest(".plan-question-cards");
        return { background: getComputedStyle(panel).backgroundColor, panelHeight: panel.getBoundingClientRect().height,
          radius: getComputedStyle(panel).borderRadius, expectedRadius: getComputedStyle(panel).getPropertyValue("--radius-lg").trim(),
          rowHeight: node.getBoundingClientRect().height, display: css.display, width: radio.width, height: radio.height };
      });
      assert.notEqual(metrics.background, "rgba(0, 0, 0, 0)");
      assert.equal(metrics.display, "flex"); assert.equal(metrics.width, 18); assert.equal(metrics.height, 18);
      assert.equal(metrics.radius, metrics.expectedRadius, "outer rounding uses the demo token");
      assert.ok(metrics.rowHeight <= 56 && metrics.panelHeight <= 360, "one compact rounded card");
      colors.push(metrics.background);
      if (process.env.QUESTION_SCREENSHOTS) await page.locator(".conversation-panel:visible").screenshot({ animations: "disabled", path: path.join(process.env.QUESTION_SCREENSHOTS, "questions-" + theme + ".png") });
    }
    assert.notEqual(colors[0], colors[1], "cards use the active theme");
    await page.setViewportSize({ width: 390, height: 844 });
    await page.evaluate(() => { document.documentElement.style.zoom = "1.25"; });
    await page.waitForFunction(() => {
      const panel = document.querySelector('.conversation-panel [data-chat-node="chatQuestions"] .plan-question-cards');
      const rect = panel.getBoundingClientRect();
      return rect.width > 0 && rect.right <= 391;
    });
    assert.ok(await office.evaluate(node => node.scrollWidth <= node.clientWidth + 1 &&
      node.querySelector(".question-close").getBoundingClientRect().right <= node.getBoundingClientRect().right), "question form fits a narrow chat at 125%");
    assert.ok(await office.evaluate(node => node.querySelector(".question-actions").getBoundingClientRect().bottom <=
      node.parentElement.getBoundingClientRect().bottom + 1), "answer actions stay available while the question scrolls");
    if (process.env.QUESTION_SCREENSHOTS) await page.locator(".conversation-panel:visible").screenshot({ animations: "disabled",
      path: path.join(process.env.QUESTION_SCREENSHOTS, "questions-narrow.png") });
    await office.locator(".question-next").click();
    await office.locator("textarea:visible").fill("<img src=x onerror=alert(1)> Свой ответ");
    await office.locator('button[type="submit"]').click();
    await page.waitForFunction(() => questionTest.officeCalls.length === 1);
    await page.waitForFunction(() => !RNAssistantConversationInput.isPending("office", { chatId: "preview-chat" }) &&
      chatInputEchoes("preview-chat").some(item => item.Id === "answer" && item.Status === "Applied"));
    await page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]').waitFor({ state: "hidden" });
    assert.equal(await reply.isVisible(), false, "the reply prompt closes with the accepted form");
    assert.equal(await page.locator('.conversation-panel:visible [data-chat-node="chatInput"]').inputValue(), "Черновик следующего сообщения");
    assert.deepEqual(await page.evaluate(() => questionTest.officeCalls[0].answers.answers), [
      { questionId: "format", optionIds: ["html"], freeText: "" },
      { questionId: "sections", optionIds: [], freeText: "<img src=x onerror=alert(1)> Свой ответ" }
    ]);
    assert.equal(await office.locator("img").count(), 0);
    await page.evaluate(() => {
      const original = questionTest.officeState, runId = "restored-office-run";
      const waiting = { ...original, sessionRevision: RNAssistantConversationPanel.office("preview-chat").snapshot().sessionRevision + 1,
        runViewState: { ...original.runViewState, RunId: runId } };
      questionTest.officeRecovery = { ...waiting, userInput: { ...original.userInput, runId } };
      RNAssistantMockBridge.emit({ type: "chatState", scope: "full", payload: waiting });
    });
    const questionSlot = page.locator('.conversation-panel:visible [data-chat-node="chatQuestions"]');
    await questionSlot.getByText("Сохранённые вопросы недоступны.").waitFor();
    await questionSlot.getByRole("button", { name: "Повторить загрузку" }).click();
    await office.waitFor();
    assert.deepEqual(errors, []);
    console.log("PASS questions: pagination, auto advance, confirmed close, retries, skips, owner isolation, Office intake, drafts, themes and narrow layout");
  } finally { await browser.close(); server.kill(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
