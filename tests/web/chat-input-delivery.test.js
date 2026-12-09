"use strict";
const assert = require("node:assert/strict");
const { withPreviewPage } = require("./preview-session");

withPreviewPage(async ({ page, errors, chatNode }) => {
    page.setDefaultTimeout(5000);
    await page.setViewportSize({ width: 390, height: 800 });
    await page.waitForFunction(() => state.activeChatId === "preview-chat" && !state.initializePromise);
    await page.evaluate(() => {
      window.panel = RNAssistantConversationPanel.office("preview-chat");
      const original = window.send;
      window.send = (type, payload, ...args) => {
        if (type === "getChatInbox" && window.serverInbox) return Promise.resolve(serverInbox);
        if (type === "getChatState" && window.serverInbox) return Promise.resolve({
          activeChatId: "preview-chat", sessionRevision: serverRevision, inbox: serverInbox,
          messages: serverMessages.slice(serverStart), messageStartIndex: serverStart,
          messageTotalCount: serverMessages.length, activeRunViewState: { runId: "run", lifecycle: "running" }
        });
        if (type !== "submitChatInput") return original(type, payload, ...args);
        window.submitted = payload;
        return new Promise(resolve => { window.acknowledge = resolve; });
      };
    });

    for (const delivery of ["Steer", "Queue"]) {
      await page.evaluate(async delivery => {
        window.serverRevision = (window.serverRevision || 100) + 1;
        window.serverStart = 0;
        state.settings.RunningMessageDelivery = delivery;
        state.chatRuns["preview-chat"] = { runId: "run", activities: [], stream: "Проверяю данные отчёта.\n\n".repeat(60) };
        window.serverMessages = [{ Id: "original", Role: "user", Content: "Проверь отчёт" }];
        window.serverInbox = { chatId: "preview-chat", epoch: delivery, revision: 1, runId: "run", running: true, phase: "executing", items: [] };
        window.acknowledge = null;
        await panel.refresh({ latestMessages: true });
      }, delivery);
      await chatNode("chatInput").fill("Уточнение во время работы: " + delivery);
      await page.evaluate(() => {
        const box = panel.node("messages"); box.dispatchEvent(new WheelEvent("wheel", { deltaY: -500 }));
        box.scrollTop -= 500; box.dispatchEvent(new Event("scroll"));
      });
      if (delivery === "Queue") await chatNode("chatInput").press("Enter");
      else await chatNode("sendButton").click();
      await page.waitForFunction(() => !!window.acknowledge);
      const submitted = await page.evaluate(() => window.submitted);
      assert.equal(submitted.delivery, delivery);
      assert.equal(submitted.steerRunId || null, delivery === "Steer" ? "run" : null,
        "only an exact active run accepts immediate steer");
      const receiptBeforeAck = await page.evaluate(() => {
        const bubble = document.querySelector(".inbox-message").getBoundingClientRect();
        const viewport = panel.node("messages").getBoundingClientRect();
        return { visible: bubble.top >= viewport.top && bubble.bottom <= viewport.bottom + 1,
          text: document.querySelector(".inbox-pending-text").textContent };
      });
      assert.equal(receiptBeforeAck.text, "Уточнение во время работы: " + delivery);
      assert.equal(receiptBeforeAck.visible, true, "clicking Send reveals the new " + delivery + " bubble before acknowledgement");

      const manualTop = await page.evaluate(() => {
        const box = panel.node("messages"); box.dispatchEvent(new WheelEvent("wheel", { deltaY: -250 }));
        box.scrollTop -= 250; box.dispatchEvent(new Event("scroll"));
        if (box.scrollHeight - box.clientHeight - box.scrollTop < 100) throw new Error("Expected a scrolled transcript");
        return box.scrollTop;
      });
      await page.evaluate(() => {
        const acceptedInput = { Id: "input-" + submitted.delivery, OperationId: submitted.operationId, Text: submitted.text,
          Status: "Applied", Delivery: submitted.delivery, AcceptedRunId: submitted.steerRunId,
          Revision: 2, Attachments: [] };
        // Queue consumption is visible before the history page containing the user message.
        window.serverInbox = { ...serverInbox, revision: 2, items: [] };
        acknowledge({ ...serverInbox, acceptedInput });
      });
      await page.waitForFunction(() => !RNAssistantConversationInput.isPending("office", { chatId: "preview-chat" }));
      assert.equal(await chatNode("chatInput").inputValue(), "");
      assert.equal(await page.locator(".inbox-message").count(), 1, "history lag cannot make acknowledged text disappear");
      assert.ok(Math.abs(await chatNode("messages").evaluate(el => el.scrollTop) - manualTop) < 2,
        "late acknowledgement preserves a subsequent manual scroll");
      await page.evaluate(() => {
        state.chatRuns["preview-chat"].stream += "Следующие результаты проверки.\n\n".repeat(5);
        renderStreamingMessages(true);
      });
      assert.ok(Math.abs(await chatNode("messages").evaluate(el => el.scrollTop) - manualTop) < 2,
        "streaming does not restart following after the user scrolls away");

      await page.evaluate(async () => {
        serverRevision++;
        serverMessages = serverMessages.concat({ Id: "input-" + submitted.delivery, Role: "user", RunId: "run", Content: submitted.text },
          { Id: "overlap", Role: "assistant", Content: "Уточнение принято." });
        await pollChatInbox(); // Inbox revision is unchanged; unresolved echoes still trigger history refresh.
      });
      await page.locator(".inbox-message").waitFor({ state: "detached" });
      assert.equal(await page.locator(".inbox-message").count(), 0);
      assert.equal(await page.locator(".message.user .markdown").filter({ hasText: "Уточнение во время работы: " + delivery }).count(), 1,
        "the exact persisted message replaces its echo once");
      await page.evaluate(async () => {
        serverRevision++; serverStart = 2;
        serverMessages.push({ Id: "next-step", Role: "assistant", Content: "Следующий шаг." });
        await panel.refresh();
      });
      await chatNode("messages").getByText("Следующий шаг.", { exact: true }).waitFor();
      assert.equal(await page.locator(".message.user .markdown").filter({ hasText: "Уточнение во время работы: " + delivery }).count(), 1,
        "subsequent tail snapshots cannot erase the consumed queue message");
    }
    await page.evaluate(() => { window.acknowledge = null; });
    await chatNode("chatInput").fill("Тот же текст");
    await chatNode("sendButton").click();
    await page.waitForFunction(() => !!window.acknowledge);
    await chatNode("chatInput").fill("Новый ввод");
    await chatNode("chatInput").fill("Тот же текст");
    await page.evaluate(() => {
      acknowledge({ chatId: "preview-chat", epoch: serverInbox.epoch, revision: 3, items: [], running: true,
        acceptedInput: { Id: "same-text", OperationId: submitted.operationId, Text: submitted.text,
          Status: "Applied", Delivery: submitted.delivery, AcceptedRunId: submitted.steerRunId,
          Revision: 3, Attachments: [] } });
    });
    await page.waitForFunction(() => !RNAssistantConversationInput.isPending("office", { chatId: "preview-chat" }));
    assert.equal(await chatNode("chatInput").inputValue(), "Тот же текст",
      "late acknowledgement keeps a later draft with identical text");
    assert.deepEqual(errors, []);
    console.log("PASS chat input delivery: pre-ack echo, history handoff, manual scroll and versioned Office draft");
}).catch(error => { console.error(error); process.exitCode = 1; });
