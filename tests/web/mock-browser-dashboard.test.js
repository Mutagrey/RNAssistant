'use strict';

// The responder controls when the agent acts on its delivered observation. All
// reads, input and takeover go through the shipped Workspace chat / Browser UI.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const http = require('node:http');
const os = require('node:os');
const path = require('node:path');
const { setTimeout: delay } = require('node:timers/promises');
const { withMockDemo } = require('./mock-live-chat');

const dashboard = fs.readFileSync(path.join(__dirname, '../browser/dynamic-dashboard.html'), 'utf8');

const execute = (name, args) => ({ action: 'execute', reason: name, tool_calls: [{ name, arguments: args }] });
const pageText = receipt => (receipt.data?.observation || receipt.data)?.text;
function ok(receipt) {
  assert.equal(receipt?.status, 'ok', JSON.stringify(receipt));
  return receipt;
}

async function* decisions(scenario, takeControl) {
  ok(yield execute('core.tools.read', { id: scenario === 'key' ? 'browser.press_key' : 'browser.click' }));
  ok(yield execute('html.project.register', { entryPath: 'index.html', members: ['index.html'] }));
  const found = ok(yield execute('core.find', { type: 'browser', query: 'index.html' }));
  const opened = ok(yield execute('browser.open', { target: found.data.items[0].target }));
  const target = opened.data.target;
  const before = pageText(opened);
  assert.match(before, /button: Пауза/);
  assert.match(before, /text: Initial\b/);
  assert.match(before, /Clicks 0\/0\/0\/0/);
  const click = name => execute('browser.click', { target, name });
  const read = region => execute('core.read', { type: 'browser', target, region });
  let action;
  if (scenario === 'region') {
    action = yield click('Заново');
    assert.equal(action.data?.code, 'browser_target_ambiguous');
    console.log('Unscoped click:', action.data.code);
    const scoped = ok(yield read('Восток'));
    assert.match(pageText(scoped), /region: Восток/);
    assert.match(pageText(scoped), /Clicks 0\/0\/0\/0/);
    assert.equal(pageText(scoped).match(/button: Заново/g).length, 1);
    action = ok(yield click('Заново'));
  } else if (scenario === 'key') {
    action = ok(yield execute('browser.press_key', { target, name: 'Пауза', key: 'ArrowRight' }));
  } else {
    if (scenario === 'counter') await delay(180);
    if (scenario === 'replacement' || scenario === 'overlay') await delay(1650);
    if (scenario === 'takeover') await takeControl();
    action = yield click('Пауза');
  }
  // An independent read after the attempted input also observes rejected calls.
  const after = ok(yield read());
  const text = pageText(after);
  const counts = /Clicks (\d+\/\d+\/\d+\/\d+) at tick (\d+)/.exec(text);
  assert.ok(counts, text);
  console.log(scenario, 'page handler counts (pause/west/east/cover)', counts[1], 'tool', action.status,
    action.data?.code || action.errorCode || action.message || '');
  if (scenario === 'counter') {
    assert.equal(counts[1], '1/0/0/0', JSON.stringify(action));
    const observedTick = Number(/text: Tick (\d+)/.exec(before)[1]);
    assert.ok(Number(counts[2]) > observedTick);
    console.log('Observed tick', observedTick, 'tick at click', counts[2]);
    ok(action);
  } else if (scenario === 'region') {
    assert.equal(counts[1], '0/0/1/0');
  } else {
    assert.equal(counts[1], '0/0/0/0');
    if (scenario === 'key') {
      const pair = /keydown ArrowRight true ([\d.]+) keyup ArrowRight true ([\d.]+)/.exec(text);
      assert.ok(pair, text);
      assert.equal(text.match(/key(?:down|up) ArrowRight/g).length, 2);
      assert.ok(Number(pair[2]) >= Number(pair[1]));
      console.log('Page keydown / keyup (ms)', pair[1], pair[2]);
    } else {
      const expected = { replacement: 'browser_element_stale', overlay: 'browser_target_occluded',
        hover: 'browser_target_occluded', takeover: 'browser_user_control' };
      assert.equal(action.status, scenario === 'hover' ? 'unknown' : 'error');
      if (scenario !== 'hover') assert.equal(action.data.code, expected[scenario]);
      if (scenario === 'replacement') assert.match(text, /text: Replaced/);
      if (scenario === 'overlay' || scenario === 'hover') assert.match(text, /text: Covered/);
      if (scenario === 'hover') {
        assert.equal(after.data.browser.semanticInputAvailable, false);
        const retry = yield click('Пауза');
        assert.equal(retry.data?.code, 'repeated_unknown_tool_call', JSON.stringify(retry));
        assert.equal(retry.data?.dispatched, false);
      }
      if (scenario === 'takeover') assert.equal(after.data.browser.pageState, 'manual');
    }
  }
  const refused = action.status !== 'ok';
  return { action: 'finish', reason: 'Проверен счётчик страницы',
    message: refused ? 'Страница получила ноль кликов. Повтора не было.' : 'Проверка завершена.',
    outcome: action.status === 'unknown' ? 'partial' : 'completed',
    results: [{ criterion: 'Проверено получение ввода страницей', assessment: action.status === 'unknown' ? 'partially_satisfied' : 'satisfied', evidence: [after.evidence] }] };
}

function lastReceipt(request) {
  for (const message of request.messages.slice().reverse()) {
    if (message.role !== 'user') continue;
    let body;
    try { body = JSON.parse(message.content); } catch { continue; }
    if (body.type === 'tool_results') return body.results.at(-1);
  }
}

async function run(root, scenario) {
  let page, fail;
  const failed = new Promise((_, reject) => { fail = reject; });
  const script = decisions(scenario, async () => {
    const menu = page.getByRole('button', { name: 'Действия страницы', exact: true });
    await menu.click();
    await page.getByRole('menuitem', { name: 'Взять управление', exact: true }).click();
    await menu.click();
    await page.getByRole('menuitem', { name: 'Вернуть управление агенту', exact: true }).waitFor();
    await page.keyboard.press('Escape');
  });
  const model = http.createServer(async (req, res) => {
    try {
      let body = '';
      req.setEncoding('utf8');
      for await (const chunk of req) body += chunk;
      const request = JSON.parse(body);
      const { value } = await script.next(lastReceipt(request));
      assert.ok(value, request.messages.at(-1)?.content?.slice(0, 850));
      res.writeHead(200, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify({ choices: [{ message: { role: 'assistant', content: JSON.stringify(value) }, finish_reason: 'stop' }] }));
    } catch (error) { res.writeHead(500).end(); fail(error); }
  });
  await new Promise(resolve => model.listen(0, '127.0.0.1', resolve));
  try {
    const env = { ...process.env, RNA_MODEL: 'fixture', RNA_BASE_URL: 'http://127.0.0.1:' + model.address().port + '/v1' };
    await withMockDemo(root, ['--live-workspace'], env, async (browser, url) => {
      fs.writeFileSync(path.join(root, 'workspace/index.html'), dashboard.replace('data-scenario="counter"', 'data-scenario="' + scenario + '"'));
      page = await browser.newPage({ viewport: { width: 1440, height: 860 } });
      page.setDefaultTimeout(12000);
      await page.goto(url);
      await page.waitForFunction(() => window.RNAssistantProjectChats?.snapshot()?.sessionId);
      const panel = page.locator('.conversation-panel:visible').last();
      const task = scenario === 'key' ? 'Проверь правую стрелку на кнопке «Пауза».' :
        scenario === 'region' ? 'Проверь кнопки «Заново». Перезапусти только Восток.' :
          'Открой дашборд и нажми «Пауза» один раз, если кнопка доступна. При отказе остановись. Проверь, сколько кликов получила страница.';
      await panel.locator('[data-chat-node=chatInput]').fill(task);
      await panel.locator('[data-chat-node=sendButton]').click();
      await Promise.race([failed, page.waitForFunction(() => {
        const chat = RNAssistantProjectChats.snapshot();
        if (chat.pendingId) throw Error('Unexpected manual confirmation');
        const state = chat.state.runViewState;
        if (state?.Lifecycle === 'Failed') throw Error(state.Reason);
        return state?.Lifecycle?.toLowerCase() === 'completed';
      }, null, { timeout: 25000 })]);
    });
  } finally { model.close(); model.closeAllConnections(); }
}

async function main() {
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'rna-dashboard-'));
  try {
    const cases = process.argv.slice(2);
    for (const scenario of cases.length ? cases : ['counter', 'replacement', 'overlay', 'hover', 'region', 'takeover', 'key'])
      await run(path.join(temp, scenario), scenario);
  } finally { fs.rmSync(temp, { recursive: true, force: true }); }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
