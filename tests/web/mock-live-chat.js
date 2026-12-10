'use strict';
const { chromium } = require('playwright');
const { spawn } = require('node:child_process');
const net = require('node:net');
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { startRecording } = require('./mock-recording');

async function freePort() {
  const listener = net.createServer();
  await new Promise((resolve, reject) => listener.once('error', reject).listen(0, '127.0.0.1', resolve));
  const port = listener.address().port;
  await new Promise(resolve => listener.close(resolve));
  return port;
}

async function enableTeam(page, participants) {
  await page.locator('.section-rail .rail-settings').click();
  await page.locator('#settingsPageSelect:visible, #settingsNavTree:visible').first().waitFor();
  if (await page.locator('#settingsPageSelect').isVisible())
    await page.locator('#settingsPageSelect').selectOption('agent');
  else
    await page.locator('#settingsNavTree [data-tree-key="settings:agent"] .navigation-tree-label').click();
  await page.locator('#maxCollaborationAgentsInput').fill(String(participants));
  await page.locator('#saveSettingsButton').click();
  await page.waitForFunction(count => !settingsSaveInProgress && !settingsDirty &&
    (state.settings.MaxCollaborationAgents ?? state.settings.maxCollaborationAgents) === count, participants);
  await page.reload();
  await page.waitForFunction(() => window.RNAssistantProjectChats?.snapshot()?.state);
}

async function runWorkspace(page, panel, root, fixture, submit, finish) {
  const { task, files, participants = 1, expectedOutcome = 'completed', expectBrowserClosed } = JSON.parse(fs.readFileSync(path.join(fixture, 'task.json'), 'utf8'));
  const workspace = path.join(root, 'workspace');
  for (const name of files)
    fs.copyFileSync(path.join(fixture, 'workspace', name), path.join(workspace, name));
  await page.waitForFunction(() => window.RNAssistantProjectChats?.snapshot()?.state);
  if (participants > 1) await enableTeam(page, participants);
  await panel.locator('[data-chat-node=chatInput]').fill(task);
  await submit();
  const terminal = await page.waitForFunction(() => {
    const chat = window.RNAssistantProjectChats.snapshot();
    if (!chat) return false;
    if (chat.pendingId) throw Error('Unexpected manual confirmation for ' + chat.pendingTool);
    const view = chat.state.runViewState;
    if (!view || !['completed', 'failed', 'cancelled'].includes(String(view.Lifecycle).toLowerCase())) return false;
    const answer = chat.messages.filter(item => item.Role === 'assistant' && item.Content).at(-1);
    return { session: chat.sessionId, run: view.RunId, outcome: view.ModelOutcome, answer: answer?.Content,
      reason: view.Reason, acceptance: chat.state.acceptance };
  }, null, { timeout: participants > 1 ? 300000 : 120000, polling: 150 });
  const result = await terminal.jsonValue();
  await finish();
  fs.writeFileSync(path.join(root, 'outcome.json'), JSON.stringify(result, null, 2));
  assert.equal(result.reason, 'model_finish');
  assert.equal(result.outcome, expectedOutcome);
  assert(result.answer, 'Missing final answer in the project chat');
  const browserTabs = page.locator('[data-tab-panel-id^="browser:"]');
  if (expectBrowserClosed) await browserTabs.waitFor({ state: 'detached', timeout: 5000 });
  await page.reload();
  await page.waitForFunction(expected => {
    const chat = window.RNAssistantProjectChats?.snapshot();
    const view = chat?.state?.runViewState;
    return chat?.sessionId === expected.session && view?.RunId === expected.run && view.ModelOutcome === expected.outcome &&
      chat.messages.some(item => item.Role === 'assistant' && item.Content === expected.answer);
  }, result);
  await panel.locator('[data-chat-node=messages]').getByText(task, { exact: true }).waitFor();
  if (expectBrowserClosed) {
    assert.equal(await browserTabs.count(), 0, 'Closed Browser tab restored');
    console.log('PASS Browser tab removed before reload and absent after restore');
  }
  console.log('PASS Workspace chat through MockDemo and reload');
}

async function withMockDemo(root, flags, env, exercise, headless = true) {
  const port = await freePort();
  const server = spawn('dotnet', ['demo/RNAssistant.MockDemo/bin/Debug/net8.0/RNAssistant.MockDemo.dll',
    ...flags, '--port', String(port), '--data-root', root], { env, stdio: ['ignore', 'pipe', 'inherit'] });
  let browser;
  try {
    await new Promise((resolve, reject) => {
      const timeout = setTimeout(() => reject(Error('MockDemo startup timed out')), 15000);
      timeout.unref();
      server.once('error', reject);
      server.once('exit', code => reject(Error('MockDemo exited ' + code)));
      server.stdout.on('data', data => {
        if (String(data).includes('URL:')) {
          clearTimeout(timeout);
          resolve();
        }
      });
    });
    browser = await chromium.launch({ headless, executablePath: process.env.BROWSER_EXECUTABLE || undefined });
    await exercise(browser, 'http://127.0.0.1:' + port + '/');
  } finally {
    try { if (browser) await browser.close(); }
    finally { server.kill('SIGINT'); }
  }
}

async function run() {
  const fixture = process.argv[3];
  await withMockDemo(process.argv[2], [fixture ? '--live-workspace' : '--live'], process.env, async (browser, url) => {
    const record = process.env.RNA_RECORD_VIDEO === '1';
    const page = await browser.newPage(record ? {
      viewport: { width: 1536, height: 864 }, deviceScaleFactor: 1.25
    } : {});
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.setDefaultTimeout(15000);
    await page.goto(url);
    const panel = page.locator('.conversation-panel:visible');
    let stopRecording;
    async function submit() {
      if (record) stopRecording = await startRecording(page, process.argv[2]);
      await panel.locator('[data-chat-node=sendButton]').click();
    }
    const finish = () => stopRecording?.();
    try {
      if (fixture) {
        await runWorkspace(page, panel, process.argv[2], fixture, submit, finish);
        assert.deepEqual(errors, []);
        return;
      }
      await panel.locator('[data-chat-node=chatInput]').fill('Вычисли 173 + 246. Ответь только числом.');
      await submit();
      const answer = panel.locator('[data-chat-node=messages]').getByText('419', { exact: true });
      await answer.waitFor({ timeout: 35000 });
      // Reload only after the terminal run has reached the composer and its
      // separate follow-up request has finished.
      await panel.locator('[data-chat-node=chatFollowUpText]').waitFor({ timeout: 20000 });
      await finish();
      await page.reload();
      await answer.waitFor();
      assert.deepEqual(errors, []);
      const log = fs.readFileSync(path.join(process.argv[2], 'logs', 'rnassistant.log'), 'utf8');
      assert.doesNotMatch(log, /\[ERROR\]/);
    } catch (error) {
      console.error(errors, (await page.locator('body').innerText()).slice(0, 1200));
      throw error;
    } finally {
      await finish();
    }
    console.log('PASS Office chat through MockDemo and reload');
  });
}

module.exports = { withMockDemo, enableTeam };
if (require.main === module) run().catch(error => { console.error(error); process.exitCode = 1; });
