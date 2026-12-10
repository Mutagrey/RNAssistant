'use strict';

// Only the model boundary is scripted. Both windows use the shipped chat,
// durable Workspace, Browser tools and isolated Chromium worker.
const assert = require('node:assert/strict');
const { once } = require('node:events');
const fs = require('node:fs');
const http = require('node:http');
const os = require('node:os');
const path = require('node:path');
const { withMockDemo } = require('./mock-live-chat');

const html = `<!doctype html><button style="width:100%;height:140px">Stop one</button><p></p>
<script>
  const output = document.querySelector('p');
  const ready = fetch('count.csv').then(response => response.text()).then(value => { output.textContent = value.trim(); });
  document.querySelector('button').onclick = async () => { await ready; output.textContent--; };
</script>`;
const register = { entryPath: 'index.html', members: ['index.html', 'count.csv'] };
const call = (name, args) => ({ name, arguments: args });
const execute = (message, ...calls) => ({ action: 'execute', reason: message, message, tool_calls: calls });
const first = execute('Writing the counter', call('core.write', { target: 'index.html', content: html }));

function next(step, request) {
  const receipt = request.messages.flatMap(message => {
    if (message.role !== 'user') return [];
    let body;
    try { body = JSON.parse(message.content); } catch { return []; }
    return body.type === 'tool_results' ? body.results : [];
  }).at(-1);
  assert.equal(receipt?.status, 'ok', JSON.stringify(receipt)?.slice(0, 350));
  switch (step) {
    case 2: return execute('Reading tools', ...['html.project.register', 'browser.open', 'browser.click']
      .map(id => call('core.tools.read', { id })));
    case 3: return execute('Registering', call('html.project.register', register));
    case 4:
      assert.equal(receipt.data.changed, true);
      return execute('Checking idempotence', call('html.project.register', register));
    case 5:
      assert.equal(receipt.data.changed, false);
      return execute('Finding the page', call('core.find', { type: 'browser', query: 'index.html' }));
    case 6: return execute('Opening', call('browser.open', { target: receipt.data.items[0].target }));
    case 7: return execute('Testing', call('browser.click', {
      target: receipt.data.target, name: 'Stop one', expect: { kind: 'text', value: '5' }
    }));
    case 8:
      assert.equal(receipt.data.code, 'browser_verified');
      return { action: 'finish', reason: 'Checked the counter', message: 'Five remain', outcome: 'completed',
        results: [{ criterion: 'Counter changed', assessment: 'satisfied', evidence: [receipt.evidence] }] };
    default: throw Error('Unexpected request ' + step);
  }
}

const panel = page => page.locator('.conversation-panel:visible').last();
async function open(browser, url) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 860 } });
  page.setDefaultTimeout(12000);
  await page.goto(url);
  await page.waitForFunction(() => window.RNAssistantProjectChats?.snapshot()?.sessionId);
  return page;
}

async function send(page, task) {
  await panel(page).locator('[data-chat-node=chatInput]').fill(task);
  await panel(page).locator('[data-chat-node=sendButton]').click();
}

async function terminal(page, lifecycle) {
  await page.waitForFunction(expected => {
    const view = window.RNAssistantProjectChats?.snapshot()?.state?.runViewState;
    return view?.Lifecycle?.toLowerCase() === expected;
  }, lifecycle);
}

async function run(root, manual) {
  let step = 0, resume, cancel, failure;
  const held = new Promise(resolve => { resume = resolve; });
  const cancelling = new Promise(resolve => { cancel = resolve; });
  const model = http.createServer(async (req, res) => {
    try {
      let body = '';
      req.setEncoding('utf8');
      for await (const chunk of req) body += chunk;
      const number = ++step;
      if (number === 2) {
        model.emit('holding');
        await held;
      }
      if (number === 9) {
        await cancelling;
        res.destroy();
        return;
      }
      const reply = number === 1 ? first : next(number, JSON.parse(body));
      res.writeHead(200, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify({ choices: [{ message: { role: 'assistant', content: JSON.stringify(reply) }, finish_reason: 'stop' }] }));
    } catch (error) {
      failure = error;
      res.writeHead(500).end();
    }
  });
  await new Promise(resolve => model.listen(0, '127.0.0.1', resolve));
  const env = { ...process.env, RNA_MODEL: 'fixture', RNA_BASE_URL: 'http://127.0.0.1:' + model.address().port + '/v1' };
  const flags = ['--live-workspace'];
  if (manual) flags.push('--manual-confirm');
  try {
    await withMockDemo(root, flags, env, async (browser, url) => {
      fs.writeFileSync(path.join(root, 'workspace', 'count.csv'), '6\n');
      const page = await open(browser, url);
      const other = manual ? null : await open(browser, url);
      try {
        const instance = await page.locator('script[data-instance]').getAttribute('data-instance');
        const gap = await page.request.get(url + 'events/' + instance + '?after=999999');
        assert.match(await gap.text(), /event: resync/);
        const denied = await page.request.post(url + 'bridge', { data: {}, headers: { 'X-Mock-Instance': 'wrong' } });
        assert.equal(denied.status(), 403);
        const holding = manual ? null : once(model, 'holding', { signal: AbortSignal.timeout(12000) });
        await send(page, 'Create an HTML counter and verify one click.');
        if (manual) {
          await panel(page).getByRole('button', { name: 'Подтвердить', exact: true }).waitFor();
          assert.equal(step, 1);
          assert(!fs.existsSync(path.join(root, 'workspace/index.html')));
          return;
        }
        await holding;
        const progress = window => panel(window).getByText('Writing the counter', { exact: true });
        await progress(page).waitFor();
        await progress(other).waitFor();
        await page.reload();
        await progress(page).waitFor();
        assert.equal(await progress(page).count(), 1);
        resume();
        await terminal(page, 'completed');
        await terminal(other, 'completed');
        for (const window of [page, other]) {
          await panel(window).getByText('Five remain', { exact: true }).waitFor();
          assert.equal(await progress(window).count(), 1);
        }
        const original = await other.evaluate(() => RNAssistantProjectChats.snapshot().sessionId);
        const create = other.getByTitle('Новый чат в «workspace»');
        await other.locator('.navigation-tree-row').filter({ has: create }).hover();
        await create.click();
        await other.waitForFunction(id => {
          const chat = RNAssistantProjectChats.snapshot();
          return chat?.sessionId && chat.sessionId !== id;
        }, original);
        const canvas = page.locator('canvas[aria-label="Страница Chromium"]');
        await canvas.waitFor();
        const frame = await page.waitForRequest(url + 'preview');
        const stale = await page.request.post(url + 'preview', {
          headers: { 'X-Mock-Instance': instance },
          data: { ...frame.postDataJSON(), sessionId: 'different-session', x: 65, y: 60 }
        });
        assert.equal(stale.ok(), false);
        assert.match(await stale.text(), /Stale preview/);
        const before = await canvas.evaluate(node => node.toDataURL());
        await canvas.click({ position: { x: 65, y: 60 } });
        await page.waitForFunction(previous => document.querySelector('canvas[aria-label="Страница Chromium"]')?.toDataURL() !== previous, before);
        await page.reload();
        await terminal(page, 'completed');
        await panel(page).getByText('Five remain', { exact: true }).waitFor();
        const waiting = once(model, 'request', { signal: AbortSignal.timeout(12000) });
        await send(page, 'Wait for cancellation.');
        await waiting;
        await panel(page).locator('[data-chat-node=stopButton]').click();
        await terminal(page, 'cancelled');
        model.close();
        model.closeAllConnections();
        await send(page, 'The model is offline.');
        await terminal(page, 'failed');
        const isolated = await other.evaluate(() => {
          const chat = RNAssistantProjectChats.snapshot();
          return { id: chat.sessionId, messages: chat.messages.map(item => item.Content) };
        });
        assert.notEqual(isolated.id, original);
        assert.deepEqual(isolated.messages, []);
      } catch (error) {
        console.error((await page.locator('body').innerText()).slice(-1100));
        throw failure || error;
      }
    });
  } finally {
    resume();
    cancel();
    model.close();
    model.closeAllConnections();
  }
}

async function main() {
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'rna-workspace-'));
  try {
    await run(path.join(temp, 'auto'), false);
    await run(path.join(temp, 'manual'), true);
    console.log('PASS Workspace streaming, reload, chat isolation, registration, Chromium, cancellation, offline and manual confirmation');
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
