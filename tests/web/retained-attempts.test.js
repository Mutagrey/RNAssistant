'use strict';

const assert = require('node:assert/strict');
const {withPreviewPage} = require('./preview-session');

function attempt(runId, id, protocol, runtime, transport, body, explanation) {
  return {Id: 'attempt_' + id, Role: 'assistant', RunId: runId, ExcludeFromModelContext: true,
    RetainedAttempt: {Protocol: protocol, Runtime: runtime, Explanation: explanation,
      Body: {AttemptId: id, TransportOutcome: transport, TransportEnded: true, ...body}},
    Activity: {Kind: 'model_attempt', StepId: 'step-' + id, RunId: runId, ModelAttemptId: id, Status: 'retained'}};
}

function runView(runId, lifecycle, reason, narrative) {
  return {RunId: runId, TurnId: 'turn', Lifecycle: lifecycle, Reason: reason, Narrative: narrative,
    ExecutionHealth: 'clean', SuccessfulReads: 0, VerifiedWrites: 0, NoChangeWrites: 0, UnverifiedWrites: 0,
    FailedCalls: 0, UnknownEffects: 0};
}

function diagnostic(view, code = view.Reason) {
  return {Id: 'terminal-' + view.RunId, Role: 'assistant', RunId: view.RunId, RunViewState: view,
    ExcludeFromModelContext: true, Activity: {Kind: 'diagnostic', RunId: view.RunId, Status: view.Lifecycle,
      ExecutionStatus: code, ResultMessage: view.Narrative}};
}

withPreviewPage(async ({page, errors}) => {
  page.setDefaultTimeout(7000);
  await page.waitForFunction(() => RNAssistantConversationPanel.office('preview-chat')?.hasSnapshot);
  const failed = runView('failed-run', 'failed', 'repeated_finish_no_progress',
    'Запуск остановлен. Для счётчика требуется подтверждённое значение.');
  const attempts = [
    attempt(failed.RunId, 'transport', 0, 0, 3, {}, 'Провайдер не ответил.'),
    attempt(failed.RunId, 'format', 2, 0, 1, {Message: 'Текст отклонённого ответа', Reason: 'Видимая причина',
      Decision: 'Видимое решение', Reasoning: 'Полученное рассуждение', ReasoningTruncated: true}, 'Ожидался объект JSON.'),
    ...[1, 2, 3].map(index => attempt(failed.RunId, 'finish-' + index, 1, 0, 1, {},
      'Для счётчика требуется подтверждённое значение.'))
  ];
  const targets = await page.evaluate(async () => {
    const workspaceId = 'preview-data-workspace', sessionId = 'preview-project-review';
    await RNAssistantProjectChats.open(workspaceId, sessionId);
    const plugin = await send('getPluginChat', {pluginId: 'data-templates'});
    window.setAttemptSnapshot = (target, messages, view) => {
      const panel = RNAssistantConversationPanel.find(target), snapshot = panel.snapshot();
      const next = {...snapshot, messages, messageStartIndex: 0, messageTotalCount: messages.length};
      if (target.source === 'office') {
        next.sessionRevision = (snapshot.sessionRevision || 0) + 10;
        next.runViewState = view;
      } else {
        next.state = {...snapshot.state, revision: (snapshot.state.revision || 0) + 10,
          status: view.Lifecycle, runId: view.RunId, runViewState: view};
      }
      panel.accept(next);
    };
    return [{source: 'office', sessionId: 'preview-chat'}, {source: 'workspace', workspaceId, sessionId},
      {source: 'workspace', workspaceId: plugin.project.workspaceId, sessionId: plugin.sessionId}];
  });

  for (const target of targets) {
    await page.evaluate(target => RNAssistantConversationPanel.open(target), target);
    await page.waitForFunction(target => RNAssistantConversationPanel.find(target)?.hasSnapshot, target);
    await page.evaluate(({target, messages, failed}) => setAttemptSnapshot(target, messages, failed),
      {target, messages: [...attempts, diagnostic(failed)], failed});
    const panel = page.locator(`.conversation-panel[data-conversation*='"sessionId":"${target.sessionId}"']`);
    const feed = panel.locator('[data-chat-node=messages]');
    const overview = feed.locator('.agent-run-overview');
    const summary = overview.locator(':scope > summary');
    assert.match(await summary.getAttribute('aria-label'), /Ход работы\. 5 попыток/);
    assert.match(await feed.innerText(), /Для счётчика требуется подтверждённое значение/);
    assert.equal(await feed.locator('.kind-diagnostic, .agent-run-notice').count(), 1);
    assert.equal(await panel.locator('[data-chat-node=chatRunNotice]').isVisible(), false);
    assert.equal(await feed.locator('.kind-model_attempt').count(), 0, 'closed work summary builds no attempt rows');
    await summary.press('Enter');
    await overview.locator('.kind-model_attempt').first().waitFor();
    assert.equal(await overview.locator('.kind-model_attempt').count(), 5);
    assert.match(await overview.innerText(), /Сбой запроса/);
    assert.match(await overview.innerText(), /Решение отклонено при проверке/);
    const format = overview.locator('.kind-model_attempt details').filter({hasText: 'Ответ отклонён протоколом'});
    assert.equal(await format.locator('.agent-activity-detail-body').count(), 0);
    await format.locator('summary').click();
    await format.getByText('Текст отклонённого ответа', {exact: true}).waitFor();
    assert.match(await format.innerText(), /Видимая причина/);
    assert.match(await format.innerText(), /Полученное рассуждение/);
    assert.match(await format.innerText(), /Сохранённый текст усечён/);
    if (target.workspaceId === 'preview-data-workspace') {
      await page.setViewportSize({width: 420, height: 740});
      await feed.evaluate(node => { node.style.zoom = '1.25'; });
      assert.ok(await feed.evaluate(node => node.scrollWidth <= node.clientWidth + 1), 'details fit the narrow zoomed panel');
      await format.locator('summary').focus();
      await page.evaluate(({target, messages, failed}) => setAttemptSnapshot(target, messages, failed),
        {target, messages: [...attempts, diagnostic({...failed, Narrative: 'Обновлена диагностика остановки.'})], failed});
      assert.equal(await format.locator('summary').evaluate(node => document.activeElement === node), true);
      await feed.evaluate(node => { node.style.zoom = ''; });
      await page.setViewportSize({width: 1280, height: 720});
    }
    await summary.press('Enter');
    await overview.locator('.kind-model_attempt').first().waitFor({state: 'detached'});
  }

  const target = targets[0];
  const office = page.locator('.conversation-panel[data-conversation*=\'"sessionId":"preview-chat"\']');
  const feed = office.locator('[data-chat-node=messages]');
  await page.evaluate(target => RNAssistantConversationPanel.open(target), target);
  const completed = runView('completed-run', 'completed', 'model_finish', 'Ответ принят.');
  const recovered = attempt(completed.RunId, 'recovered-format', 2, 0, 1, {}, 'Формат исправлен.');
  const final = {Id: 'final', Role: 'assistant', RunId: completed.RunId, Content: 'Ответ принят.', RunViewState: completed};
  await page.evaluate(({target, completed, messages}) => setAttemptSnapshot(target, messages, completed),
    {target, completed, messages: [recovered, final]});
  assert.match(await feed.innerText(), /Ответ принят\./);
  assert.equal(await feed.locator('.kind-diagnostic, .agent-run-notice, .kind-model_attempt').count(), 0);
  const recoveredSummary = feed.locator('.agent-run-overview > summary');
  assert.match(await recoveredSummary.getAttribute('aria-label'), /Ход работы\. 1 попытка/);

  const cancelled = runView('cancelled-run', 'cancelled', 'cancelled', 'Выполнение отменено.');
  const stopped = attempt(cancelled.RunId, 'cancelled', 0, 1, 2, {Message: 'Остановленный черновик'}, 'Запрос отменён.');
  stopped.RunViewState = cancelled;
  await page.evaluate(({target, cancelled, messages}) => setAttemptSnapshot(target, messages, cancelled),
    {target, cancelled, messages: [stopped, diagnostic(cancelled)]});
  assert.equal(await feed.locator('.kind-diagnostic, .agent-run-notice').count(), 1, 'a cancelled run has one visible outcome');
  assert.doesNotMatch(await feed.innerText(), /Остановленный черновик/);

  await page.evaluate(({target, recovered}) => {
    const panel = RNAssistantConversationPanel.find(target), snapshot = panel.snapshot();
    const unsaved = {...recovered.RetainedAttempt, Body: {...recovered.RetainedAttempt.Body,
      AttemptId: 'unsaved', Message: 'Не потерять этот текст'}};
    applyOfficeChatProgress({chatId: target.sessionId, runId: 'unsaved-run', phase: 'model_progress',
      modelProgress: {RunId: 'unsaved-run', AttemptId: 'unsaved', UnsavedAttempt: unsaved}}, null, 'inbox:' + target.sessionId);
    panel.accept({...snapshot, messages: snapshot.messages.filter(message => (message.Id || message.id) !== 'attempt_unsaved'),
      sessionRevision: snapshot.sessionRevision + 1});
  }, {target, recovered});
  const unsaved = feed.locator('.agent-run-overview').filter({hasText: 'Не сохранено'});
  await unsaved.locator(':scope > summary').click();
  await unsaved.locator('.kind-model_attempt summary').click();
  await unsaved.getByText('Не потерять этот текст', {exact: true}).waitFor();

  if (process.env.RNA_RETAINED_REVIEW) await page.screenshot({path: process.env.RNA_RETAINED_REVIEW, fullPage: true});
  assert.deepEqual(errors, []);
  console.log('PASS retained attempts: shared work summary, single terminal reason, cancellation and unsaved refresh');
}).catch(error => { console.error(error); process.exitCode = 1; });
