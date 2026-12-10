'use strict';
const { chromium } = require('playwright');
const { spawn } = require('node:child_process');
const net = require('node:net');
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

async function freePort() {
  const listener = net.createServer();
  await new Promise((resolve, reject) => listener.once('error', reject).listen(0, '127.0.0.1', resolve));
  const port = listener.address().port;
  await new Promise(resolve => listener.close(resolve));
  return port;
}

async function runWorkspace(page, panel, root, fixture) {
  const { task, files, writable } = JSON.parse(fs.readFileSync(path.join(fixture, 'task.json'), 'utf8'));
  const workspace = path.join(root, 'workspace');
  for (const name of files)
    fs.copyFileSync(path.join(fixture, 'workspace', name), path.join(workspace, name));
  await page.waitForFunction(() => window.RNAssistantProjectChats?.snapshot()?.state);
  await panel.locator('[data-chat-node=chatInput]').fill(task);
  await panel.locator('[data-chat-node=sendButton]').click();
  let lastApproval = null;
  let result;
  for (;;) {
    const change = await page.waitForFunction(previous => {
      const chat = window.RNAssistantProjectChats.snapshot();
      if (!chat) return false;
      if (chat.pendingId && chat.pendingId !== previous)
        return { id: chat.pendingId, tool: chat.pendingTool, args: chat.pendingArguments };
      const view = chat.state.runViewState;
      if (!view || !['completed', 'failed', 'cancelled'].includes(String(view.Lifecycle).toLowerCase())) return false;
      const answer = chat.messages.filter(item => item.Role === 'assistant' && item.Content).at(-1);
      return { session: chat.sessionId, run: view.RunId, outcome: view.ModelOutcome, answer: answer?.Content,
        reason: view.Reason, acceptance: chat.state.acceptance };
    }, lastApproval, { timeout: 120000, polling: 150 });
    result = await change.jsonValue();
    if (!result.id) break;
    const args = JSON.parse(result.args);
    const targets = result.tool === 'core.patch' ? args.targets.map(item => item.target) : [args.target];
    const html = writable.includes('index.html');
    // The live Workspace renderer only mounts the isolated local project.
    const browserAction = result.tool === 'web.verify' && args.entryPath === 'index.html' ||
      result.tool === 'html.project.register' && args.entryPath === 'index.html' &&
        Array.isArray(args.members) && args.members.every(member => writable.includes(member)) ||
      ['browser.open', 'browser.click', 'browser.reload'].includes(result.tool);
    const fileAction = ['core.patch', 'core.write', 'core.replace'].includes(result.tool) &&
      targets.every(target => writable.includes(target)) ||
      result.tool === 'resources.copy' && args.target === 'source.txt' && writable.includes(args.destination);
    assert(fileAction || html && browserAction, 'Unexpected fixture confirmation: ' + result.tool);
    lastApproval = result.id;
    await panel.getByRole('button', { name: 'Подтвердить', exact: true }).click();
  }
  fs.writeFileSync(path.join(root, 'outcome.json'), JSON.stringify(result, null, 2));
  assert.equal(result.reason, 'model_finish');
  assert.equal(result.outcome, 'completed');
  assert(result.answer, 'Missing final answer in the project chat');
  await page.reload();
  await page.waitForFunction(expected => {
    const chat = window.RNAssistantProjectChats?.snapshot();
    const view = chat?.state?.runViewState;
    return chat?.sessionId === expected.session && view?.RunId === expected.run && view.ModelOutcome === expected.outcome &&
      chat.messages.some(item => item.Role === 'assistant' && item.Content === expected.answer);
  }, result);
  await panel.locator('[data-chat-node=messages]').getByText(task, { exact: true }).waitFor();
  console.log('PASS Workspace chat through MockDemo and reload');
}

async function run() {
  const port = await freePort();
  const fixture = process.argv[3];
  const server = spawn('dotnet', ['demo/RNAssistant.MockDemo/bin/Debug/net8.0/RNAssistant.MockDemo.dll',
    fixture ? '--live-workspace' : '--live', '--port', String(port), '--data-root', process.argv[2]], { stdio: ['ignore', 'pipe', 'inherit'] });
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
    browser = await chromium.launch({ executablePath: process.env.BROWSER_EXECUTABLE || undefined });
    const page = await browser.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.setDefaultTimeout(15000);
    await page.goto('http://127.0.0.1:' + port + '/');
    const panel = page.locator('.conversation-panel:visible');
    try {
      if (fixture) {
        await runWorkspace(page, panel, process.argv[2], fixture);
        assert.deepEqual(errors, []);
        return;
      }
      await panel.locator('[data-chat-node=chatInput]').fill('Вычисли 173 + 246. Ответь только числом.');
      await panel.locator('[data-chat-node=sendButton]').click();
      const answer = panel.locator('[data-chat-node=messages]').getByText('419', { exact: true });
      await answer.waitFor({ timeout: 35000 });
      // Reload only after the terminal run has reached the composer and its
      // separate follow-up request has finished.
      await panel.locator('[data-chat-node=chatFollowUpText]').waitFor({ timeout: 20000 });
      await page.reload();
      await answer.waitFor();
      assert.deepEqual(errors, []);
      const log = fs.readFileSync(path.join(process.argv[2], 'logs', 'rnassistant.log'), 'utf8');
      assert.doesNotMatch(log, /\[ERROR\]/);
    } catch (error) {
      console.error(errors, (await page.locator('body').innerText()).slice(0, 1200));
      throw error;
    }
    console.log('PASS Office chat through MockDemo and reload');
  } finally {
    server.kill();
    if (browser) await browser.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
