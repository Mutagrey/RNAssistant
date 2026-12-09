'use strict';
const assert = require('node:assert/strict');
const { withPreviewPage } = require('./preview-session');

(async () => {
  for (const owner of ['project', 'plugin']) {
    await withPreviewPage(async ({ page, errors }) => {
      await page.waitForFunction(() => state.activeChatId === 'preview-chat' && !state.initializePromise);
      await page.evaluate(async owner => {
        const target = owner === 'plugin' ? await send('getPluginChat', { pluginId: 'data-templates' }) :
          { project: { workspaceId: 'preview-data-workspace' }, sessionId: 'preview-project-review' };
        await RNAssistantProjectChats.open(target.project.workspaceId, target.sessionId);
      }, owner);
      await page.waitForFunction(owner => RNAssistantConversationPanel.selected()?.contextOwner === owner &&
        !RNAssistantConversationPanel.selected().loading, owner);
      for (const scenario of ['drift', 'requested', 'replaced', 'terminal', 'unknown', 'late-error', 'late-success', 'late-terminal', 'drift-twice', 'leave']) {
        const result = await page.evaluate(async scenario => {
          const panel = RNAssistantConversationPanel.selected();
          const original = send, snapshot = panel.snapshot();
          const target = { workspaceId: snapshot.project.workspaceId, sessionId: snapshot.sessionId };
          const saved = JSON.parse(JSON.stringify(snapshot.state)), calls = [];
          let reads = 0, replacementEnabled;
          const running = { ...saved, revision: (saved.revision ?? saved.Revision ?? 0) + 10, status: 'running',
            runId: 'cancel-run', cursor: 'events1.observed', runViewState: null, modelProgress: null };
          panel.accept({ ...snapshot, state: running });
          const fresh = JSON.parse(JSON.stringify(panel.snapshot()));
          fresh.state = { ...running, revision: running.revision + 1, cursor: 'events1.current' };
          if (scenario === 'replaced') fresh.state.runId = 'new-run';
          if (scenario === 'terminal') fresh.state.status = 'completed';
          function refusal(code) { return Object.assign(Error(code), { code }); }
          send = async function (type, payload) {
            if (type === 'getProjectChat' && payload.workspaceId === target.workspaceId && payload.sessionId === target.sessionId) {
              reads++;
              return JSON.parse(JSON.stringify(fresh));
            }
            if (type !== 'cancelProjectChat') return original(type, payload);
            calls.push({ ...payload });
            if (scenario === 'leave') RNAssistantDockWorkspace.close(RNAssistantConversationPanel.key(panel.target));
            if (scenario.startsWith('late-')) {
              const next = scenario === 'late-terminal' ? { status: 'completed' } : { runId: 'new-run' };
              panel.accept({ ...fresh, state: { ...fresh.state, ...next, revision: fresh.state.revision + 1 } });
              replacementEnabled = !panel.node('stopButton').disabled;
              panel.notice('New status');
              if (scenario === 'late-error') throw refusal('Old run cancellation failed');
              return { ...fresh, cancelStatus: 'Requested' };
            }
            if (scenario === 'unknown') throw refusal('project_chat_cancel_unknown');
            if (scenario === 'requested') return { ...fresh, cancelStatus: 'Requested' };
            if (calls.length === 1 || scenario === 'drift-twice' || scenario === 'leave')
              throw refusal('project_chat_stale');
            return { ...fresh, cancelStatus: 'Requested', state: { ...fresh.state,
              revision: fresh.state.revision + 1, status: 'cancelled' } };
          };
          try {
            const stopping = panel.composer.dispatch('stop');
            const busy = panel.node('stopButton').disabled;
            await stopping;
            const current = panel.isCurrent() && panel.snapshot();
            return { calls, reads, busy, replacementEnabled, status: current && current.state.status,
              buttonDisabled: panel.node('stopButton').disabled,
              notice: panel.node('inboxStatus').textContent };
          } finally {
            send = original;
          }
        }, scenario);
        if (scenario === 'drift') {
          assert.equal(result.calls.length, 2, owner + ': stale cancellation refreshes and retries once');
          assert.deepEqual(result.calls.map(call => [call.runId, call.cursor]),
            [['cancel-run', 'events1.observed'], ['cancel-run', 'events1.current']]);
          assert.equal(result.status, 'cancelled');
          assert.equal(result.busy, true, owner + ': Stop acknowledges the click immediately');
        } else if (scenario === 'drift-twice') {
          assert.equal(result.calls.length, 2, owner + ': no unbounded cancellation retry');
          assert.equal(result.buttonDisabled, false, owner + ': second refusal allows an explicit retry');
        } else {
          assert.equal(result.calls.length, 1, owner + ': ' + scenario + ' must not send another cancellation');
          if (scenario === 'unknown' || scenario === 'leave' || scenario === 'requested') assert.equal(result.reads, 0);
          if (scenario === 'requested') {
            assert.equal(result.status, 'running', owner + ': signal acknowledgement is not terminal evidence');
            assert.equal(result.notice, 'Отмена запрошена…');
          }
          if (scenario === 'replaced') assert.equal(result.status, 'running');
          if (scenario.startsWith('late-')) {
            assert.equal(result.notice, 'New status', owner + ': late Stop must preserve the current notice');
            if (scenario !== 'late-terminal') {
              assert.equal(result.replacementEnabled, true, 'replacement is stoppable before the old reply arrives');
              assert.equal(result.buttonDisabled, false);
            }
          }
          if (scenario === 'terminal') assert.equal(result.status, 'completed');
        }
      }
      assert.deepEqual(errors, [], owner + ': no page errors');
    });
  }
  console.log('PASS workspace and plugin Stop: bounded retry, exact run, terminal, late replies and navigation');
})().catch(error => { console.error(error); process.exitCode = 1; });
