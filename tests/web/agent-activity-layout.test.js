"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { chromium } = require("playwright");
const root = path.resolve(__dirname, "../../web");
const read = file => fs.readFileSync(path.join(root, file), "utf8");
(async () => {
  const browser = await chromium.launch({ headless: true,
    ...(process.env.BROWSER_EXECUTABLE ? { executablePath: process.env.BROWSER_EXECUTABLE } : {}) });
  try {
    const page = await browser.newPage({ viewport: { width: 740, height: 920 } });
    page.setDefaultTimeout(7000);
    const pageErrors = [];
    page.on("pageerror", error => pageErrors.push(error.message));
    const css = [...read("index.html").matchAll(/<link rel="stylesheet" href="([^"?]+)[^"]*">/g)]
      .map(match => read(match[1])).join("\n");
    await page.setContent(`<style>${css}</style><main style="padding:24px;max-width:680px;margin:auto">
      <h3>Действия</h3><div id="actions"></div><button id="contextMeter" style="margin-top:20px">Контекст модели</button></main>`);
    await page.evaluate(() => {
      window.state = { activeChatId: "chat-a", messages: [] };
      window.$ = id => document.getElementById(id);
      window.RNAssistantAgentApproval = { create: () => ({ pendingActivity: () => null }) };
      window.currentActiveSend = () => null;
      window.hasActiveMessageEdit = () => false;
      window.canEditMessage = () => false;
      window.smallIconButton = (title, icon, handler) => {
        const button = document.createElement("button"); button.className = "message-action icon-btn";
        button.title = title; button.textContent = icon === "copy" ? "▣" : icon === "branch" ? "⑂" : "×";
        button.addEventListener("click", handler); return button;
      };
      window.enhanceActivity = () => {};
      window.logOnce = () => {};
      window.appendMessageArtifactCards = () => {};
      window.send = (type, payload) => Promise.resolve(Object.assign({}, payload, { blocks: [], rawJson: "{}" }));
    });
    for (const file of ["vendor/purify.min.js", "vendor/marked.min.js", "vendor/highlight.min.js", "app-utils.js", "app-markdown.js", "app-icons.js", "app-run-view-state.js", "app-agent-model.js", "app-reasoning.js", "app-agent.js", "app-conversation-observer.js", "app-conversation-view.js", "app-messages.js", "app-viewer-registry.js", "app-json-viewer.js", "app-agent-data.js", "app-text-diff.js", "app-run-changes.js", "app-tool-result-preview.js", "app-agent-activity.js"])
      await page.addScriptTag({ content: read("js/" + file) });
    await page.evaluate(() => {
      const fixtures = [
        { ToolId: "core.tools.read", Subtitle: "excel.range.write", ResultMessage: "Loaded catalogRevision=private-id", ResultSummary: { Kind: "capability-read", Representation: "tool-schema", Complete: true } },
        { ToolId: "core.find", Subtitle: "Таблицы с продажами · Документ", ResultSummary: { Kind: "resource-find", ReturnedItems: 4, Complete: true } },
        { ToolId: "core.read", Subtitle: "Продажи!A1:D120 · Таблица", ResultSummary: { Kind: "resource-read", Representation: "table", ReturnedRows: 120, Complete: true } },
        { ToolId: "excel.range.write", Subtitle: "Продажи!B2:D121", ExecutionEvidence: { Dispatch: "MayHaveDispatched", Effect: "VerifiedChange" } },
        { ToolId: "excel.sheet.add", Subtitle: "Отчёт", Status: "failed", ErrorCode: "excel_sheet_already_exists", ExecutionEvidence: { Dispatch: "NotDispatched", Effect: "None" }, ResultMessage: "Sheet already exists: raw error" },
        { ToolId: "office.macro.run", Subtitle: "ОбновитьОтчёт", Status: "failed", ExecutionEvidence: { Dispatch: "MayHaveDispatched", Effect: "Unknown" } },
        { ToolId: "core.find", Subtitle: "Архив отчётов", ResultSummary: { Kind: "resource-find", ReturnedItems: 0, Complete: false, Partial: true } },
        { ToolId: "core.read", Subtitle: "Папка документа / Очень длинное название раздела с аналитикой продаж по регионам / Итоговые данные за последний квартал!A1:F180", Status: "running" },
        { ToolId: "core.read", Subtitle: "Закрытый ресурс", Status: "failed", ErrorCode: "resource_access_denied", ExecutionEvidence: { Dispatch: "NotDispatched", Effect: "None" } }
      ];
      const displays = [
        ["Изучение", "Learn"], ["Поиск ресурсов", "Search"], ["Чтение ресурса", "Read"],
        ["Запись диапазона", "Write"], ["Создание листа", "Write"], ["Выполнение макроса", "Command"],
        ["Поиск ресурсов", "Search"], ["Чтение ресурса", "Read"], ["Чтение ресурса", "Read"]
      ];
      fixtures.forEach((item, i) => { item.Display = { action: displays[i][0], runningAction: displays[i][0], operation: displays[i][1] }; });
      for (const item of fixtures) document.getElementById("actions").appendChild(renderActivityNode(
        Object.assign({ Kind: "tool", Status: "completed", ArgumentsJson: '{"target":"exact model argument"}' }, item), false, false, null));
      ["excel-analysis", "vba-edit", "references/formulas.md"].forEach(function (target, index) {
        document.getElementById("actions").appendChild(renderActivityNode({ Kind: "tool", ToolId: "core.tools.read",
          ToolCallId: "skill-attempt-" + index, Subtitle: target, Status: index === 2 ? "running" : "completed",
          Display: { action: "Чтение описания", runningAction: "Изучаю", operation: "Learn" },
          ResultSummary: index === 2 ? null : { Kind: "capability-read", Representation: "skill", Complete: true } }, false, false, null));
      });
    });
    await page.evaluate(() => {
      const final = { Role: "assistant", Content: "Готово. Отчёт обновлён.", Id: "final", RunId: "r", RunViewState: {
        RunId: "r", TurnId: "r", Lifecycle: "completed", ExecutionHealth: "clean", Narrative: "Готово.",
        SuccessfulReads: 1, VerifiedWrites: 0, NoChangeWrites: 0, UnverifiedWrites: 0, FailedCalls: 0, UnknownEffects: 0 } };
      const item = { message: { Role: "assistant", Id: "call", RunId: "r", Activity: { Kind: "tool", ToolId: "test.any",
        Status: "completed", Subtitle: "Отчёт", Display: { action: "Чтение", operation: "Read" } } }, index: 0 };
      item.activity = item.message.Activity;
      const run = renderAgentRunArticle({ items: [item], finalMessage: { message: final, index: 1 }, live: false });
      run.id = "full-run";
      document.querySelector("main").appendChild(run);
      const action = (id, step) => ({ activity: { Kind: "tool", RunId: "r-layout", StepId: step,
        StepMessage: step, ToolCallId: id, ToolId: "core.read", Status: "completed", Subtitle: id,
        Display: { action: "Чтение", operation: "Read" } }, message: { Id: id, RunId: "r-layout" } });
      const single = renderAgentRunArticle({ live: true, items: [action("only", "one")] });
      single.id = "single-action-run"; document.querySelector("main").appendChild(single);
      const grouped = renderAgentRunArticle({ live: true, items: [action("first", "same"), action("second", "same")] });
      grouped.id = "grouped-actions-run"; document.querySelector("main").appendChild(grouped);
      const steps = renderAgentRunArticle({ live: true, items: [action("step-one", "one"), action("step-two", "two")] });
      steps.id = "separate-steps-run"; document.querySelector("main").appendChild(steps);
      const usageMessages = [
        { Id: "usage-protocol-1", Role: "assistant", ProtocolMessage: true, RunId: "usage-run",
          PromptTokens: 12345, CompletionTokens: 678, TotalTokens: 13023 },
        { Id: "usage-step", Role: "assistant", RunId: "usage-run",
          Activity: { Kind: "step", RunId: "usage-run", StepId: "usage-step", StepMessage: "Читаю данные", Status: "completed" } },
        { Id: "usage-protocol-2", Role: "assistant", ProtocolMessage: true, RunId: "usage-run",
          PromptTokens: 15678, CompletionTokens: 901, TotalTokens: 16579 },
        { Id: "usage-final", Role: "assistant", RunId: "usage-run", Content: "Готово",
          PromptTokens: 15678, CompletionTokens: 901, TotalTokens: 16579, RunViewState: {
            RunId: "usage-run", TurnId: "usage-run", Lifecycle: "completed", ExecutionHealth: "clean" } }
      ];
      forEachChatDisplayEntry(usageMessages, null, projected => {
        const article = renderAgentRunArticle(projected); article.id = "usage-run";
        document.querySelector("main").appendChild(article);
      }, () => {});
      for (const role of ["assistant", "user"]) {
        const node = document.createElement("article"); node.className = "message " + role; node.id = "footer-" + role;
        appendMessageFooter(node, { Role: role, Content: "Сообщение", Local: true, TotalTokens: 1234567 }, 0, null);
        document.querySelector("main").appendChild(node);
      }
    });
    for (const width of [740, 360]) {
      await page.setViewportSize({ width, height: 920 });
      assert.equal(await page.locator("#single-action-run .agent-action-stage").count(), 0,
        "one action is a direct row at width " + width);
      assert.equal(await page.locator("#single-action-run .agent-activity-row").count(), 1);
      assert.equal(await page.locator("#grouped-actions-run .agent-action-stage").count(), 1,
        "two adjacent actions share a disclosure at width " + width);
      assert.equal(await page.locator("#grouped-actions-run .agent-activity-row").count(), 2);
      assert.equal(await page.locator("#separate-steps-run .agent-model-step").count(), 2);
      assert.equal(await page.locator("#separate-steps-run .agent-model-step").evaluateAll(nodes =>
        nodes.map(node => getComputedStyle(node).borderBottomWidth).join(",")), "0px,0px",
        "ordinary steps have no separators");
      const runRhythm = await page.evaluate(() => {
        const separate = document.querySelector("#separate-steps-run");
        const steps = separate.querySelectorAll(".agent-model-step");
        const firstText = steps[0].querySelector(".agent-step-message").getBoundingClientRect();
        const firstTool = steps[0].querySelector(".agent-activity-row").getBoundingClientRect();
        const grouped = document.querySelector("#grouped-actions-run");
        const groupIcon = grouped.querySelector(".agent-stage-symbol").getBoundingClientRect();
        const groupText = grouped.querySelector(".agent-run-history-title").getBoundingClientRect();
        return {
          messageLeft: firstText.left,
          toolIconLeft: steps[0].querySelector(".agent-activity-mark").getBoundingClientRect().left,
          groupIconLeft: groupIcon.left,
          groupTextLeft: groupText.left,
          narrationToAction: firstTool.top - firstText.bottom,
          betweenSteps: steps[1].getBoundingClientRect().top - steps[0].getBoundingClientRect().bottom
        };
      });
      assert.ok(Math.abs(runRhythm.messageLeft - runRhythm.toolIconLeft) < 1 &&
        Math.abs(runRhythm.messageLeft - runRhythm.groupIconLeft) < 1 &&
        Math.abs(runRhythm.groupTextLeft - runRhythm.groupIconLeft - 22) < 1,
        "tool and group icons share the narration edge at width " + width);
      assert.ok(runRhythm.narrationToAction >= 5 && runRhythm.narrationToAction <= 7 &&
        runRhythm.betweenSteps >= 11 && runRhythm.betweenSteps <= 13,
        "narration, actions and successive steps keep a consistent rhythm at width " + width);
      assert.deepEqual(await page.locator("#full-run .agent-run-overview").evaluate(node => {
        const style = getComputedStyle(node);
        return [style.borderBlockStartWidth, style.borderBlockEndWidth];
      }), ["0px", "0px"], "the work summary has no horizontal rules");
      const stage = page.locator("#grouped-actions-run .agent-action-stage");
      const stageCaret = stage.locator("summary > .chat-disclosure-caret svg").first();
      assert.equal(await stageCaret.evaluate(icon => getComputedStyle(icon).transform), "none");
      await stage.evaluate(node => { node.open = true; });
      assert.equal(await stageCaret.evaluate(icon => getComputedStyle(icon).transform), "matrix(0, 1, -1, 0, 0, 0)");
      assert.ok(await stage.evaluate(node => {
        const process = node.querySelector(".agent-run-process");
        const label = node.querySelector(".agent-run-history-title");
        const icon = process.querySelector(".agent-activity-mark");
        return getComputedStyle(process).borderInlineStartWidth === "0px" &&
          Math.abs(icon.getBoundingClientRect().left - label.getBoundingClientRect().left) < 1;
      }), "nested actions start under the stage label without a vertical rule");
      await stage.evaluate(node => { node.open = false; });
      assert.equal(await page.locator("#usage-run .message-usage").textContent(),
        "За запуск: 29\u202f602 токенов · вход 28\u202f023 · ответ 1\u202f579",
        "the run footer sums accepted provider answers once and groups digits");
      assert.equal(await page.locator("#footer-assistant .message-usage").textContent(),
        "1\u202f234\u202f567 токенов", "a standalone answer uses the same number format");
      assert.ok(await page.locator("#usage-run").evaluate(node => node.scrollWidth <= node.clientWidth + 1),
        "usage stays readable without horizontal overflow");
      const bounds = await page.locator("#actions .agent-activity-row").evaluateAll(rows => rows.map(row => ({
        width: row.clientWidth, scroll: row.scrollWidth, text: row.innerText,
        arrowOffset: row.querySelector(".chat-disclosure-caret")?.getBoundingClientRect().top -
          row.querySelector(".agent-activity-copy").getBoundingClientRect().top,
        targetOverflow: getComputedStyle(row.querySelector(".agent-activity-object")).textOverflow,
        colors: [".agent-activity-name", ".agent-activity-mark", ".agent-activity-caption"].map(selector => {
          const element = row.querySelector(selector); return element ? getComputedStyle(element).color : null;
        })
      })));
      assert.ok(bounds.every(row => row.scroll <= row.width + 1), "action rows fit the narrow chat");
      assert.ok(bounds.filter(row => Number.isFinite(row.arrowOffset)).every(row => Math.abs(row.arrowOffset) < 1),
        "disclosure arrows align with the first line even when the result wraps");
      assert.ok(bounds.every(row => row.targetOverflow !== "ellipsis"), "semantic targets remain visible");
      assert.equal(new Set(bounds[0].colors.filter(Boolean)).size, 1, "completed action and icon use one muted color");
      assert.notEqual(bounds[4].colors[2], bounds[4].colors[0], "error remains distinct");
      assert.ok(bounds[4].text.includes("Sheet already exists: raw error"),
        "failed action shows the tool message rather than a generic error label");
      assert.notEqual(bounds[5].colors[2], bounds[5].colors[0], "unknown effect stands out from the muted action");
      assert.equal(bounds[5].colors[2], bounds[4].colors[2], "unknown effect and correctable conflicts use the warning color");
      assert.notEqual(bounds[5].colors[2], bounds[8].colors[2], "unknown effect is distinct from a hard failure");
      assert.equal(bounds[6].colors[2], bounds[5].colors[2], "incomplete reads use the same warning color");
      assert.ok(bounds[0].text.includes("Загружено") && !bounds[0].text.includes("private-id"));
      assert.ok(bounds[2].text.includes("Прочитано") && bounds[2].text.includes("строк: 120"));
      assert.ok(bounds[0].text.includes("excel.range.write"), "capability identity is visible without opening details");
      assert.ok(bounds[3].text.includes("Продажи!B2:D121"), "mutation receipt includes its target beside the verified outcome");
      assert.ok(bounds[9].text.includes("Загружено") && bounds[9].text.includes("excel-analysis"));
      assert.ok(bounds[10].text.includes("vba-edit") && bounds[9].text !== bounds[10].text, "skill calls are distinguishable while collapsed");
      assert.ok(bounds[11].text.includes("Изучаю") && bounds[11].text.includes("references/formulas.md"), "attempt target is visible before a result exists");
      assert.ok(bounds[7].text.includes("квартал!A1:F180"), "running attempt retains the complete semantic target");
      const layout = await page.evaluate(() => {
        const box = selector => document.querySelector(selector).getBoundingClientRect();
        const full = document.getElementById("full-run");
        const footer = full.querySelector(".message-footer");
        const actions = footer.querySelector(".message-actions");
        const meta = footer.querySelector(".message-footer-meta");
        return { assistantLeft: Math.abs(actions.getBoundingClientRect().left - footer.getBoundingClientRect().left),
          metaAfter: meta.getBoundingClientRect().left >= actions.getBoundingClientRect().right,
          userRight: Math.abs(box("#footer-user .message-actions").right - box("#footer-user .message-footer").right),
          plainAssistantLeft: Math.abs(box("#footer-assistant .message-actions").left - box("#footer-assistant .message-footer").left),
          gap: box("#full-run .agent-final-step").top - box("#full-run .agent-run-actions").bottom,
          divider: getComputedStyle(full.querySelector(".agent-run-actions")).borderBottomWidth,
          copyFirst: actions.firstElementChild.title.includes("Копировать"),
          overflow: full.scrollWidth > full.clientWidth + 1 };
      });
      assert.ok(layout.assistantLeft < 1 && layout.plainAssistantLeft < 1 && layout.userRight < 1 && layout.metaAfter);
      assert.ok(layout.copyFirst && !layout.overflow);
      assert.ok(layout.gap >= 8 && layout.gap <= 12 && layout.divider === "0px",
        "the final answer owns the only separator and its spacing");
    }
    // Exercise the shipped Markdown renderer, not an identity-string mock.
    await page.evaluate(() => {
      const content = "создай план: Пример плана\r\nсоздай лист\r\nсгенерируй данные\r\nпострой график\n\n- пункт один\n- пункт два\n\n```text\nстрока 1\nстрока 2\n```\n\n<img src=x onerror=alert(1)>";
      const user = renderMessageArticle({ Role: "user", Content: content, Local: true }, 0);
      user.id = "multiline-user"; document.querySelector("main").appendChild(user);
      const assistant = renderMessageArticle({ Role: "assistant", Content: "Первая строка\nпродолжение абзаца\n\nСледующий абзац", Local: true }, 1);
      assistant.id = "markdown-assistant"; document.querySelector("main").appendChild(assistant);
      const raw = "LLM request timed out after 300 seconds.\nEndpoint: https://example.invalid/" + "x".repeat(400) + "\nModel: test; MaxTokens: 32000";
      const view = { RunId: "failed-run", TurnId: "failed-run", Lifecycle: "failed", ExecutionHealth: "errors",
        Reason: "Provider", SuccessfulReads: 1, VerifiedWrites: 0, NoChangeWrites: 0, UnverifiedWrites: 0, FailedCalls: 1, UnknownEffects: 0 };
      const activities = [
        { Kind: "step", StepId: "s1", StepMessage: "Создаю план и начинаю выполнение.", Status: "completed" },
        { Kind: "tool", ToolId: "custom.read", ToolCallId: "read-1", StepId: "s1", Status: "completed", Subtitle: "Отчёт", Display: { action: "Чтение", operation: "Read" }, ResultMessage: "Первая строка\nВторая строка" },
        { Kind: "tool", ToolId: "custom.read", ToolCallId: "read-2", StepId: "s1", Status: "completed", Subtitle: "Отчёт", Display: { action: "Чтение", operation: "Read" } },
        { Kind: "diagnostic", Status: "failed", ExecutionStatus: "Provider", ResultMessage: raw }
      ];
      const items = activities.map((activity, index) => ({ activity, index, message: {
        Role: "assistant", Id: "failed-" + index, RunId: "failed-run", RunViewState: view,
        Activity: activity, Content: activity.Kind === "diagnostic" ? raw : "" } }));
      const run = renderAgentRunArticle({ items }); run.id = "failed-run";
      document.querySelector("main").appendChild(run);
      const noCalls = renderAgentRunArticle({ items: [items[3]] }); noCalls.id = "failed-no-calls";
      document.querySelector("main").appendChild(noCalls);
      const bodyOnly = renderActivityNode({ Kind: "diagnostic", Status: "failed" }, false, false,
        { message: { Content: "Сохранено только в теле\nВторая строка" } });
      bodyOnly.id = "body-diagnostic"; document.querySelector("main").appendChild(bodyOnly);
      window.failedFixtures = { raw, items };
    });
    for (const width of [740, 360]) {
      await page.setViewportSize({ width, height: 1400 });
      assert.equal(await page.locator("#multiline-user .markdown p").first().locator("br").count(), 3);
      assert.equal(await page.locator("#multiline-user .markdown li").count(), 2);
      assert.equal(await page.locator("#multiline-user pre code").textContent(), "строка 1\nстрока 2\n");
      assert.equal(await page.locator("#multiline-user [onerror]").count(), 0, "Markdown remains sanitized");
      assert.equal(await page.locator("#markdown-assistant .markdown br").count(), 0, "model Markdown keeps normal soft breaks");
      assert.equal(await page.locator("#markdown-assistant .markdown p").count(), 2);
      assert.equal(await page.locator("#failed-run .agent-run-outcome, #failed-run .agent-diagnostic-message").count(), 0);
      assert.equal(await page.locator("#failed-no-calls .agent-run-overview").count(), 0);
      assert.equal(await page.locator("#failed-no-calls .agent-run-notice").count(), 0, "the diagnostic already explains failure without a duplicate notice");
      assert.match(await page.locator("#failed-no-calls").innerText(), /Не удалось получить ответ/);
      assert.equal(await page.locator("#failed-run .agent-step-message:visible").count(), 1,
        "a failed run without a final answer retains its commentary");
      assert.equal(await page.locator("#failed-run .agent-run-overview").count(), 0);
      const visible = await page.locator("#failed-run").innerText();
      assert.ok(!visible.includes("Endpoint:") && !visible.includes("MaxTokens:"), "raw diagnostics stay out of the main transcript");
      assert.equal(await page.locator("#failed-run .kind-tool").count(), 2, "different call ids remain separate even with identical action/target");
      assert.equal(await page.locator("#failed-run .agent-step-message").count(), 1);
      const diagnostic = page.locator("#failed-run .kind-diagnostic details");
      await diagnostic.evaluate(node => { node.open = true; });
      assert.equal(await diagnostic.locator(".agent-activity-result").count(), 1, "same result/body is shown once");
      assert.equal(await diagnostic.locator(".agent-activity-result").textContent(), "Диагностика:\n" + await page.evaluate(() => failedFixtures.raw));
      assert.equal(await diagnostic.locator(".agent-activity-result").evaluate(node => getComputedStyle(node).whiteSpace), "pre-wrap");
      assert.ok(await diagnostic.evaluate(node => node.scrollWidth <= node.clientWidth + 1), "long diagnostic wraps in the narrow chat");
      await diagnostic.evaluate(node => { node.open = false; });
    }
    assert.equal(await page.locator("#body-diagnostic .agent-activity-result").count(), 1, "message-only diagnostic is retained in details");
    assert.deepEqual(await page.evaluate(() => activityDetailTexts({ Kind: "diagnostic", ResultMessage: "Причина" }, { message: { Content: "Пояснение" } })), ["Причина", "Пояснение"]);
    assert.equal(await page.evaluate(() => failedFixtures.items[3].message.Content === failedFixtures.raw && failedFixtures.items[3].activity.ResultMessage === failedFixtures.raw), true, "display never rewrites retained diagnostics");
    assert.match(await page.evaluate(() => RNAssistantRunViewState.failureReasonLabel("PromptBudgetExceeded")), /Контекст/);
    assert.ok(!(await page.evaluate(() => RNAssistantRunViewState.failureReasonLabel("Endpoint: private detail"))).includes("Endpoint:"));
    await page.setViewportSize({ width: 740, height: 920 });
    await page.locator("#full-run").hover();
    if (process.env.LAYOUT_SCREENSHOT) await page.screenshot({ path: process.env.LAYOUT_SCREENSHOT, fullPage: true });
    await page.locator(".agent-activity-row").first().click();
    if (process.env.TOOL_CARD_SCREENSHOT)
      await page.locator("#actions .agent-activity").first().screenshot({ path: process.env.TOOL_CARD_SCREENSHOT });
    assert.equal(await page.getByText("Что войдёт в следующий запрос модели", { exact: true }).count(), 0);
    assert.equal(await page.locator(".agent-activity-context-note").count(), 0);
    assert.equal(await page.locator("#actions .agent-activity-tool-id").count(), 0,
      "the expanded card does not repeat the tool ID");
    assert.match(await page.locator("#actions .agent-tool-card").first().textContent(), /Loaded catalogRevision=private-id/,
      "the retained tool message is immediately visible in the card");
    assert.match(await page.locator("#actions .agent-activity-row").nth(4).textContent(), /Sheet already exists: raw error/);
    await page.evaluate(() => {
      const host = document.createElement("div"); host.id = "previews"; document.querySelector("main").appendChild(host);
      RNAssistantToolResultPresentation.renderCompact(host, [
        { kind: "list", title: "Список", complete: false, items: Array.from({ length: 45 }, (_, i) => ({ title: "Запись " + i, detail: "<img src=x onerror=alert(1)>" })) },
        { kind: "table", title: "Таблица", complete: true, columns: ["Значение"], rows: [["ДлинноеЗначение".repeat(60)]] },
        { kind: "text_changes", title: "Изменения этого шага", complete: true, changes: { toolCallId: "call", complete: true, evidenceFound: true, items: [
          { title: "Module1", before: "old\n", after: "new\n", beforeExists: true, afterExists: true, availability: "available" }
        ] } }
      ]);
    });
    assert.equal(await page.locator("#previews > .tool-result-preview").count(), 3, "typed blocks select independent renderers");
    assert.equal(await page.locator("#previews .tool-result-item").count(), 20);
    await page.locator("#previews button").first().click();
    assert.equal(await page.locator("#previews .tool-result-item").count(), 40);
    await page.locator("#previews .tool-result-item summary").first().click();
    assert.equal(await page.locator("#previews img").count(), 0, "preview strings remain inert");
    assert.match(await page.locator("#previews").innerText(), /Показана доступная часть/);
    await page.locator("#previews .inline-diff-line.add").waitFor();
    assert.equal(await page.locator("#previews .inline-diff-line.add").count(), 1);
    await page.evaluate(() => {
      const host = document.createElement("div"); host.id = "resource-previews"; document.querySelector("main").appendChild(host);
      RNAssistantToolResultPresentation.renderCompact(host, [
        { kind: "text", title: "Содержимое", complete: true, text: "Выручка за квартал: 120 000 ₽.",
          source: { reference: "R5@v1", target: "Отчёт.pdf", view: "text", pageIndex: 1,
            coverage: { kind: "character-range", address: "pdf-page:1", start: 4, end: 32 }, excerpt: "Выручка за квартал" },
          note: "Выбранный фрагмент получен полностью; весь источник не прочитан. Текст извлечён из PDF; это не просмотр изображений и не подтверждение OCR." },
        { kind: "text", title: "Медиа", complete: true, source: { target: "Диаграмма.png", view: "media" },
          text: "Медиа подготовлено для следующего запроса модели. Фактическую отправку показывает диагностика запроса.",
          note: "Бинарное содержимое не включено в эту карточку. Просмотр доступен в ресурсах чата." },
        { kind: "text", title: "Сравнение", complete: true,
          text: "Подтверждено отсутствие изменений. Сохранённое сравнение для этого вызова недоступно." }
      ]);
      host.querySelectorAll("details").forEach(node => { node.open = true; });
    });
    assert.match(await page.locator("#resource-previews .tool-source-caption").first().innerText(), /R5@v1 — Отчёт.pdf, страница 2, символы \[4, 32\)/);
    await page.evaluate(() => {
      const host = document.createElement("article"); host.id = "reflection-preview"; host.className = "message assistant";
      document.querySelector("main").appendChild(host);
      const message = document.createElement("div"); message.className = "agent-step-message markdown";
      message.textContent = "Сначала прочитаю модуль."; host.appendChild(message);
      host.appendChild(renderActivityNode({ Kind: "tool", ToolId: "core.read", Status: "completed",
        Subtitle: "Module1", Display: { Action: "Чтение", Operation: "Read" } }, false, false, null));
      appendAgentReflectionStep(host, "Проверю **модуль**.");
    });
    assert.match(await page.locator("#reflection-preview").innerText(), /Проверю модуль\./,
      "reflection renders as message text without a visible title");
    assert.equal(await page.locator("#reflection-preview .agent-reflection-icon").count(), 1);
    assert.equal(await page.locator("#reflection-preview .agent-reflection-icon svg").count(), 1);
    const alignment = await page.locator("#reflection-preview").evaluate(node => ({
      message: node.querySelector(".agent-step-message").getBoundingClientRect().left,
      tool: node.querySelector(".agent-activity-copy").getBoundingClientRect().left,
      reflection: node.querySelector(".agent-reflection-body").getBoundingClientRect().left,
      toolIcon: node.querySelector(".agent-activity-mark").getBoundingClientRect().left,
      reflectionIcon: node.querySelector(".agent-reflection-icon").getBoundingClientRect().left,
      reflectionIconTop: node.querySelector(".agent-reflection-icon").getBoundingClientRect().top,
      reflectionTop: node.querySelector(".agent-reflection-body").getBoundingClientRect().top,
      toolColor: getComputedStyle(node.querySelector(".agent-activity-name")).color,
      reflectionColor: getComputedStyle(node.querySelector(".agent-reflection-body")).color
    }));
    assert.ok(Math.abs(alignment.message - alignment.toolIcon) < 1 &&
      Math.abs(alignment.message - alignment.reflectionIcon) < 1,
      "tool and reflection icons begin at the assistant message edge");
    assert.ok(Math.abs(alignment.tool - alignment.reflection) < 1 &&
      Math.abs(alignment.tool - alignment.message - 22) < 1,
      "tool and reflection text follow the shared icon column");
    assert.ok(Math.abs(alignment.reflectionIconTop - alignment.reflectionTop - 9) < 1,
      "reflection icon sits beside the first text line");
    assert.equal(alignment.reflectionColor, alignment.toolColor, "reflection uses the muted action color");
    if (process.env.REFLECTION_SCREENSHOT)
      await page.locator("#reflection-preview").screenshot({ path: process.env.REFLECTION_SCREENSHOT });
    assert.equal(await page.locator("#resource-previews").innerText().then(text => text.includes("Показана доступная часть результата")), false,
      "a complete selected PDF slice is not labelled as a truncated UI preview");
    for (const theme of ["light", "dark"]) {
      await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
      await page.setViewportSize({ width: 360, height: 920 });
      assert.ok(await page.locator("#previews").evaluate(el => el.scrollWidth <= el.clientWidth + 1), "previews fit narrow " + theme + " theme");
      assert.ok(await page.locator("#resource-previews").evaluate(el => el.scrollWidth <= el.clientWidth + 1), "PDF/media notes fit narrow " + theme + " theme");
    }
    await page.evaluate(() => {
      const list = document.createElement("div"); list.id = "narrow-feed"; list.className = "messages";
      list.style.cssText = "box-sizing:border-box;width:300px;height:180px";
      const article = document.createElement("article"); article.className = "message assistant";
      const run = document.createElement("div"); run.className = "agent-run-wrap";
      const message = document.createElement("div"); message.className = "agent-step-message markdown";
      message.textContent = "Сообщение"; run.appendChild(message);
      run.appendChild(renderActivityNode({ Kind: "tool", ToolId: "core.read", Status: "completed",
        Subtitle: "Module1", Display: { Action: "Чтение", Operation: "Read" } }, false, false, null));
      appendAgentReflectionStep(run, "Проверю модуль."); article.appendChild(run); list.appendChild(article);
      const following = document.createElement("article"); following.className = "message assistant";
      following.textContent = "Следующее сообщение"; list.appendChild(following);
      document.querySelector("main").appendChild(list);
    });
    const narrow = await page.locator("#narrow-feed").evaluate(node => ({
      edge: node.getBoundingClientRect().left,
      articleLeft: node.querySelector(".message").getBoundingClientRect().left,
      message: node.querySelector(".agent-step-message").getBoundingClientRect().left,
      tool: node.querySelector(".agent-activity-copy").getBoundingClientRect().left,
      reflection: node.querySelector(".agent-reflection-body").getBoundingClientRect().left,
      icon: node.querySelector(".agent-reflection-icon").getBoundingClientRect().left,
      betweenMessages: node.children[1].getBoundingClientRect().top - node.children[0].getBoundingClientRect().bottom
    }));
    assert.ok(narrow.icon >= narrow.edge && Math.abs(narrow.articleLeft - narrow.message) < 1 &&
      Math.abs(narrow.message - narrow.icon) < 1 &&
      Math.abs(narrow.tool - narrow.reflection) < 1 && Math.abs(narrow.tool - narrow.message - 22) < 1,
      "narrow chat keeps the icon column inside the transcript");
    assert.ok(narrow.betweenMessages >= 15 && narrow.betweenMessages <= 17,
      "successive messages use the same compact spacing in a narrow transcript");
    if (process.env.RESULT_DETAILS_SCREENSHOT) await page.locator("#resource-previews").screenshot({ path: process.env.RESULT_DETAILS_SCREENSHOT });
    await page.evaluate(() => {
      const view = { RunId: "sparse", TurnId: "sparse", Lifecycle: "running", ExecutionHealth: "unknown",
        SuccessfulReads: 2, VerifiedWrites: 0, NoChangeWrites: 0, UnverifiedWrites: 1, FailedCalls: 1, UnknownEffects: 1 };
      const states = [
        { Status: "completed" }, { Status: "completed" },
        { Status: "completed", ExecutionEvidence: { Effect: "Unknown" } },
        { Status: "failed" }, { Status: "waiting" }, { Status: "running" }
      ];
      window.sparseItems = states.map((extra, index) => {
        const activity = Object.assign({ Kind: "tool", RunId: "sparse", StepId: "sparse-" + index,
          ToolId: "core.read", ToolCallId: "sparse-call-" + index,
          Subtitle: "Источник " + index, StepMessage: index === 0 ? "Проверю исходные данные перед изменением." : "",
          ArgumentsJson: JSON.stringify({ target: "Источник " + index }),
          Display: { action: "Чтение", running: "Читаю", operation: "Read" } }, extra);
        return { activity, index, message: { Id: "sparse-message-" + index, Role: "assistant",
          RunId: "sparse", RunViewState: view, Activity: activity, Content: "" } };
      });
      const run = renderAgentRunArticle({ live: true, items: sparseItems }); run.id = "sparse-run";
      document.querySelector("main").appendChild(run);
    });
    for (const width of [740, 360]) {
      await page.setViewportSize({ width, height: 920 });
      const group = page.locator("#sparse-run .agent-completed-actions");
      await group.evaluate(node => { node.open = false; });
      assert.equal(await page.locator("#sparse-run .agent-step-message:visible").count(), 1);
      assert.match(await group.locator(":scope > summary").innerText(), /2 чтения/);
      assert.equal(await group.locator(".kind-tool:visible").count(), 0, "completed calls are hidden until expanded");
      assert.equal(await page.locator("#sparse-run .kind-tool:visible").count(), 4, "failures, unknown effects and active calls remain outside the folded stage");
      assert.equal(await page.locator("#sparse-run .is-live-current:visible").count(), 1);
      await group.locator(":scope > summary").focus();
      await page.keyboard.press("Enter");
      assert.equal(await page.locator("#sparse-run .kind-tool:visible").count(), 6, "keyboard expansion reveals every original call");
      const actionSummaries = group.locator(".agent-activity-toggle > summary");
      await actionSummaries.first().click();
      await page.waitForFunction(() => document.querySelectorAll("#sparse-run .agent-action-stage .agent-activity-toggle")[0].open &&
        !document.querySelectorAll("#sparse-run .agent-action-stage .agent-activity-toggle")[1].open);
      await actionSummaries.last().click();
      await page.waitForFunction(() => !document.querySelectorAll("#sparse-run .agent-action-stage .agent-activity-toggle")[0].open &&
        document.querySelectorAll("#sparse-run .agent-action-stage .agent-activity-toggle")[1].open);
      await page.evaluate(() => {
        const previous = document.getElementById("sparse-run");
        const snapshot = messageDisclosureSnapshot(previous);
        // The saved running lifecycle must render the same group after reload.
        const restored = renderAgentRunArticle({ live: false, items: sparseItems }); restored.id = "sparse-run";
        restoreMessageDisclosures(restored, snapshot); previous.replaceWith(restored);
      });
      assert.equal(await page.locator("#sparse-run .kind-tool:visible").count(), 6, "refresh preserves explicit expansion");
      assert.ok(await page.locator("#sparse-run").evaluate(node => node.scrollWidth <= node.clientWidth + 1), "group fits narrow chat");
    }
    assert.equal(await page.locator("#sparse-run .agent-status-shimmer").count(), 0,
      "a single active action uses its own row instead of an animated group label");
    assert.equal(await page.locator("#sparse-run .agent-work-spinner").evaluate(node => getComputedStyle(node).animationName), "agent-work-spin");
    await page.emulateMedia({ reducedMotion: "reduce" });
    for (const selector of [".agent-work-spinner"]) {
      assert.equal(await page.locator("#sparse-run " + selector).evaluate(node => getComputedStyle(node).animationName), "none");
    }
    await page.emulateMedia({ reducedMotion: "no-preference" });
    await page.evaluate(() => {
      const activities = [], think = { Kind: "notice", RunId: "wait-run", Status: "running", Title: "Думаю…" };
      recordActivityTimeline(activities, think);
      recordActivityTimeline(activities, { Kind: "tool", RunId: "wait-run", StepId: "read", ToolCallId: "read-1",
        ToolId: "core.read", Status: "completed", StepMessage: "Читаю модули" });
      recordActivityTimeline(activities, think);
      recordActivityTimeline(activities, { Kind: "step", RunId: "wait-run", StepId: "reflection",
        Status: "completed", Title: "Промежуточное решение", StepMessage: "Нашёл ошибки. Исправляю." });
      recordActivityTimeline(activities, think);
      const node = renderAgentRunArticle({ live: true, items: activities.map(activity => ({ activity, index: -1 })) });
      node.id = "model-wait"; document.querySelector("main").appendChild(node);
    });
    assert.match(await page.locator("#model-wait").innerText(), /Нашёл ошибки\. Исправляю\.[\s\S]*Думаю…/);
    assert.equal(await page.locator("#model-wait .is-live-current:visible").count(), 1,
      "the model wait stays visible after the photographed read/reflection sequence");
    await page.evaluate(() => {
      const items = JSON.parse(JSON.stringify(sparseItems));
      items[items.length - 1].activity.StepMessage = items[0].activity.StepMessage;
      items.forEach(item => { item.activity.Status = "completed"; item.message.RunViewState.Lifecycle = "completed"; });
      const finalMessage = { index: items.length, message: { Id: "sparse-final", Role: "assistant", RunId: "sparse",
        Content: "Проверка завершена.", RunViewState: items[0].message.RunViewState } };
      window.savedCommentRun = { items, finalMessage };
      const previous = document.getElementById("sparse-run");
      const completed = renderAgentRunArticle(savedCommentRun); completed.id = "sparse-run";
      previous.replaceWith(completed);
    });
    for (const width of [740, 360]) {
      await page.setViewportSize({ width, height: 920 });
      const run = page.locator("#sparse-run");
      assert.equal(await run.locator(".agent-step-message:visible").count(), 0,
        "completion folds accepted commentary with the actions");
      assert.equal(await run.locator(".agent-run-final:visible").count(), 1);
      assert.equal(await run.locator(".kind-tool:visible").count(), 0);
      await run.locator(".agent-run-overview > summary").click();
      await run.locator(".agent-run-history-content").waitFor({ state: "visible" });
      await run.locator(".agent-completed-actions").evaluateAll(nodes => nodes.forEach(node => { node.open = true; }));
      assert.equal(await run.locator(".kind-tool:visible").count(), 6);
      assert.equal(await run.locator(".agent-step-message:visible").count(), 2,
        "expanded history retains each original comment with its own step");
      assert.ok(await run.evaluate(node => node.scrollWidth <= node.clientWidth + 1), "saved comments fit narrow chat");
      await page.evaluate(() => {
        const previous = document.getElementById("sparse-run");
        const restored = renderAgentRunArticle(JSON.parse(JSON.stringify(savedCommentRun))); restored.id = "sparse-run";
        previous.replaceWith(restored);
      });
      assert.equal(await run.locator(".agent-step-message:visible").count(), 0, "reload starts with the overview collapsed");
    }
    // Real DOM reconciliation must retain nested expansions and keyboard focus.
    await page.evaluate(() => {
      const host = document.createElement("div"); host.id = "disclosure-refresh";
      document.querySelector("main").appendChild(host);
      savedCommentRun.items[0].activity.ArgumentsJson = '{"target":"sales"}';
      window.refreshDisclosureFixture = signature => reconcileMessageUnits(host, [{ key: "focus-run", signature,
        render: () => renderAgentRunArticle(savedCommentRun) }], false);
      refreshDisclosureFixture("before");
    });
    const refreshed = page.locator("#disclosure-refresh");
    await refreshed.locator(".agent-run-overview > summary").click();
    await refreshed.locator(".agent-run-history-content").waitFor({ state: "visible" });
    await refreshed.locator(".agent-completed-actions > summary").first().click();
    const actionSummary = refreshed.locator(".agent-activity-toggle > summary").first();
    for (const summary of [actionSummary]) {
      assert.ok(await summary.evaluate(node => {
        const caret = node.querySelector('.chat-disclosure-caret');
        return caret && node.getBoundingClientRect().right - caret.getBoundingClientRect().right >= 7;
      }), 'hover area extends beyond the disclosure arrow');
    }
    await actionSummary.click();
    await actionSummary.focus();
    await page.evaluate(() => refreshDisclosureFixture("after"));
    assert.equal(await refreshed.locator(".agent-run-overview").evaluate(node => node.open), true);
    assert.equal(await refreshed.locator(".agent-activity-toggle").first().evaluate(node => node.open), true);
    assert.equal(await refreshed.locator(".agent-activity-toggle > summary").first().evaluate(node => document.activeElement === node), true,
      "stream refresh restores focused action without scrolling");
    await page.evaluate(async () => {
      window.copyTextResult = () => Promise.resolve();
      await copyChatMessage("Ответ");
    });
    assert.equal(await page.locator("#chatCopyFeedback").getAttribute("role"), "status");
    assert.match(await page.locator("#chatCopyFeedback").innerText(), /скопировано/);
    await page.evaluate(async () => {
      window.copyTextResult = () => Promise.reject(new Error("clipboard unavailable"));
      await copyChatMessage("Ответ");
    });
    assert.equal(await page.locator("#chatCopyFeedback").getAttribute("role"), "alert");
    await page.locator("#chatCopyFeedback button").click();
    assert.equal(await page.locator("#chatCopyFeedback").isVisible(), false);
    await page.evaluate(() => {
      const host = document.createElement("div"); host.id = "stable-feed";
      document.querySelector("main").appendChild(host);
      const view = messageView(host);
      window.feedPresentation = { view, capabilities: {}, target: { source: "office", sessionId: "feed-chat" },
        isCurrent: () => true, invoke: () => false, data: { live: { runId: "feed", content: "", reasoning: "", activities: [] } } };
      view.begin(feedPresentation.target);
      window.feedMarker = (id, reason) => ({ Kind: "step", RunId: "feed", StepId: id,
        StepMessage: "", StepReason: reason, Title: "Выполняю действие", Status: "running" });
      window.paintFeed = () => reconcileMessageUnits(host, buildLiveMessageUnits(feedPresentation), false);
      const marker = feedMarker("s1", "Проверю повторный запуск макроса на тех же данных.");
      marker.__reasoningMessage = { ReasoningContent: "Сопоставляю результаты вызовов." };
      feedPresentation.data.live.activities.push(marker);
      paintFeed();
    });
    const feed = page.locator("#stable-feed");
    assert.equal(await feed.locator(".agent-step-reason:visible").count(), 1, "accepted reason is visible before tool dispatch");
    assert.equal(await feed.locator(".reasoning-block").count(), 1, "accepted reasoning does not disappear at the step handoff");
    assert.doesNotMatch(await feed.innerText(), /Выполняю действие/, "silent accepted steps have no flickering placeholder message");
    await page.evaluate(() => {
      feedPresentation.data.live.activities.push({ Kind: "tool", RunId: "feed", StepId: "s1", ToolCallId: "macro1",
        ToolId: "office.macro.run", Status: "failed", StepReason: feedPresentation.data.live.activities[0].StepReason,
        Subtitle: "Module1.RefreshReport", Display: { action: "Выполнение макроса", operation: "Command" },
        ArgumentsJson: '{"macroName":"Module1.RefreshReport"}',
        ExecutionEvidence: { Dispatch: "MayHaveDispatched", Effect: "Unknown", InvocationCompleted: true } });
      paintFeed();
      window.keptFeed = document.querySelector("#stable-feed .agent-run");
      window.keptCall = keptFeed.querySelector(".agent-transcript-entry");
    });
    assert.match(await feed.innerText(), /Вызов завершён/);
    await page.evaluate(() => {
      if (messageHasReasoning({ ReasoningTokens: 0 })) throw new Error("empty zero-token reasoning created a card");
      if (messageHasReasoning({ ReasoningTokens: null })) throw new Error("empty null-token reasoning created a card");
      if (reasoningBlock("", 0, false, false) !== null) throw new Error("empty zero-token reasoning block was rendered");
      if (!messageHasReasoning({ ReasoningContent: "Сохранившийся текст", ReasoningTokens: 0 })) throw new Error("text with zero tokens must remain visible");
      const textBlock = reasoningBlock("Сохранившийся текст", 0, false, false);
      if (!textBlock || !textBlock.textContent.includes("Сохранившийся текст") || !textBlock.textContent.includes("0 токенов"))
        throw new Error("real reasoning text with a zero count was lost");
    });
    assert.equal(await feed.locator(".agent-run-notice, .presentation-unknown").count(), 0,
      "normal macro return has no warning card while unknown effect remains in its evidence");
    const keptSummary = feed.locator(".agent-activity-toggle > summary").first();
    await keptSummary.click(); await keptSummary.focus();
    await feed.locator(".agent-tool-message").first().waitFor({ state: "visible" });
    assert.match(await feed.innerText(), /Его эффект отдельно не проверен/);
    await page.evaluate(() => {
      window.feedDisconnects = 0;
      customElements.define("feed-lifecycle-probe", class extends HTMLElement {
        disconnectedCallback() { window.feedDisconnects++; }
      });
      keptCall.appendChild(document.createElement("feed-lifecycle-probe"));
      window.keptReason = document.querySelector("#stable-feed .agent-step-reason").firstChild;
      const selection = window.getSelection(), range = document.createRange();
      range.setStart(keptReason, 0); range.setEnd(keptReason, 6);
      selection.removeAllRanges(); selection.addRange(range);
    });
    await page.evaluate(() => {
      feedPresentation.data.live.activities.push(feedMarker("s2", "Сравню значения отчёта после выполнения."));
      paintFeed();
    });
    assert.equal(await page.evaluate(() => document.querySelector("#stable-feed .agent-run") === keptFeed &&
      document.querySelector("#stable-feed .agent-transcript-entry") === keptCall), true,
      "a new live step preserves the run and completed call nodes");
    assert.equal(await page.evaluate(() => feedDisconnects), 0,
      "unchanged calls stay connected: no viewer restart or transient empty layout");
    assert.equal(await page.evaluate(() => getSelection().anchorNode === keptReason && getSelection().toString().length === 6), true,
      "new steps preserve text selection in accepted narration");
    assert.equal(await keptSummary.evaluate(node => document.activeElement === node && node.parentElement.open), true,
      "live patch preserves disclosure and keyboard focus");
    await page.evaluate(() => {
      const items = feedPresentation.data.live.activities.map((activity, index) => ({ activity, index,
        message: { Id: "feed-" + index, RunId: "feed", Activity: activity } }));
      const final = { Id: "feed-final", RunId: "feed", Role: "assistant", Content: "Макрос завершил вызов. Для оценки изменений нужно сопоставить данные отчёта.",
        RunViewState: { RunId: "feed", TurnId: "feed", Lifecycle: "completed", ExecutionHealth: "unknown", Reason: "model_finish",
          SuccessfulReads: 0, VerifiedWrites: 0, NoChangeWrites: 0, UnverifiedWrites: 1, FailedCalls: 0, UnknownEffects: 1,
          ModelOutcome: "partial", ModelResults: [{ Summary: "Проверка результата", Evidence: ["E1"], Assessment: "unverified" }] } };
      window.completedFeed = { items, finalMessage: { message: final, index: items.length } };
      const units = [];
      appendSavedRunUnit(units, completedFeed, feedPresentation, "");
      reconcileMessageUnits(document.getElementById("stable-feed"), units, false);
    });
    assert.equal(await page.evaluate(() => document.querySelector("#stable-feed .agent-run") === keptFeed), true,
      "live-to-saved handoff retains the run container");
    const completedSummary = feed.locator(".agent-run-overview > summary");
    assert.equal(await completedSummary.evaluate(node => node === document.activeElement), true,
      "folding a focused action on completion moves focus to its overview");
    assert.equal(await feed.locator(".agent-step-reason:visible").count(), 0);
    await completedSummary.press("Enter");
    await feed.locator(".agent-run-overview-content").waitFor();
    assert.equal(await feed.locator(".agent-model-step > .agent-step-reason:visible").count(), 2,
      "accepted step reasons are readable in the overview");
    assert.equal(await feed.locator(".agent-run-notice").count(), 0, "unknown and partial results do not add warning cards");
    assert.equal(await feed.locator(".agent-model-results").evaluate(node => node.open), false, "assessment and counters start collapsed");
    for (const width of [740, 360]) for (const dark of [false, true]) {
      await page.setViewportSize({ width, height: 920 });
      await page.evaluate(dark => document.documentElement.setAttribute("data-theme", dark ? "dark" : "light"), dark);
      await feed.evaluate(node => { node.style.zoom = "1.25"; });
      assert.ok(await feed.evaluate(node => node.scrollWidth <= node.clientWidth + 1), "reason and final answer fit narrow/zoom in both themes");
    }
    await feed.evaluate(node => { node.style.zoom = ""; });
    await page.setViewportSize({ width: 740, height: 920 });
    await page.evaluate(() => document.documentElement.setAttribute("data-theme", "light"));
    if (process.env.CHAT_FEED_SCREENSHOT) await feed.screenshot({ path: process.env.CHAT_FEED_SCREENSHOT });
    assert.deepEqual(pageErrors, [], "the transcript has no browser errors");
    console.log("PASS activity layout: action/target/result, Markdown, diagnostics, narrow wrapping, stable reasons and live disclosures");
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
