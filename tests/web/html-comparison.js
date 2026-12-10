'use strict';

const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { setTimeout: delay } = require('node:timers/promises');
const { withMockDemo, enableTeam } = require('./mock-live-chat');
const { startRecording } = require('./mock-recording');

const viewport = { viewport: { width: 1536, height: 864 }, deviceScaleFactor: 1.25, locale: 'ru-RU' };
const save = (file, value) => fs.writeFileSync(file, JSON.stringify(value, null, 2) + '\n');
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const turnTimeout = Number(process.env.RNA_TURN_SECONDS) * 1000;

function documentBytes(bytes, plain) {
  const source = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(bytes);
  const fence = plain && source.match(/^\s*```html[ \t]*\r?\n([\s\S]*?)\r?\n```\s*$/i);
  const html = fence ? fence[1] : source;
  if (!/^\s*<!doctype\s+html\s*>[\s\S]*<\/html\s*>\s*$/i.test(html) ||
      (html.match(/<!doctype\s+html\s*>/gi) || []).length !== 1 ||
      (html.match(/<\/html\s*>/gi) || []).length !== 1 || /^\s*```/m.test(html))
    throw Error('Expected one complete HTML document');
  return Buffer.from(html);
}

async function openChat(browser, url) {
  const page = await browser.newPage(viewport);
  page.setDefaultTimeout(15000);
  await page.goto(url);
  await page.waitForFunction(() => window.RNAssistantProjectChats?.snapshot()?.sessionId);
  return page;
}

async function snapshot(page) {
  return page.evaluate(() => {
    const chat = RNAssistantProjectChats.snapshot();
    const state = chat.state;
    const view = state.runViewState;
    return { session: chat.sessionId, workspace: chat.project.workspaceId, id: state.RunId || view?.RunId,
      status: view?.Lifecycle || state.Status, outcome: view?.ModelOutcome, reason: view?.Reason,
      messages: chat.messages.map(m => ({ role: m.Role, content: m.Content })) };
  });
}

async function observeTeam(browser, url, page, root, folder) {
  const observers = new Map();
  const failures = [];
  let stopped = false;
  async function attach(id, dir) {
    const child = await openChat(browser, url);
    await child.evaluate(({ workspace, id }) => RNAssistantProjectChats.open(workspace, id),
      { workspace: root.workspace, id });
    await child.waitForFunction(id => RNAssistantProjectChats.snapshot()?.sessionId === id, id);
    const finish = await startRecording(child, dir);
    return { child, finish, dir };
  }
  async function scan() {
    const catalog = await page.evaluate(() => RNAssistantProjectChats.refreshCatalog());
    const chats = catalog.projects.find(p => p.workspaceId === root.workspace).chats;
    for (const chat of chats) {
      if (chat.Id === root.session || observers.has(chat.Id)) continue;
      const dir = path.join(folder, 'participant-' + (observers.size + 1));
      fs.mkdirSync(dir);
      save(path.join(dir, 'discovery.json'), { id: chat.Id, time: Date.now() });
      observers.set(chat.Id, attach(chat.Id, dir).catch(error => { failures.push(error.message); }));
    }
  }
  const polling = (async () => {
    while (!stopped) { await scan(); await delay(450); }
  })().catch(error => { failures.push(error.message); });
  return {
    async checkpoint(turn, deadline) {
      await scan();
      for (const observer of observers.values()) {
        const view = await observer;
        if (!view) continue;
        await view.child.waitForFunction(() => {
          const state = RNAssistantProjectChats.snapshot().state;
          return ['completed', 'failed', 'cancelled'].includes(
            String(state.runViewState?.Lifecycle || state.Status).toLowerCase());
        }, null, { timeout: Math.max(1, deadline - Date.now()) });
        const state = await snapshot(view.child);
        save(path.join(view.dir, 'turn-' + turn + '.json'), state);
      }
      if (failures.length) throw Error(failures.join('\n'));
    },
    async stop() {
      stopped = true;
      await polling;
      const videos = await Promise.allSettled([...observers.values()].map(async observer => (await observer)?.finish()));
      for (const video of videos) if (video.status === 'rejected') failures.push(video.reason.message);
      save(path.join(folder, 'participants.json'), { observed: [...observers.keys()], failures });
      if (failures.length) throw Error(failures.join('\n'));
    }
  };
}

async function preview(page, bytes, turn) {
  const opened = await page.evaluate(({ html, turn }) => {
    const chat = RNAssistantProjectChats.snapshot();
    const referencePanel = RNAssistantConversationPanel.key({
      source: 'workspace', workspaceId: chat.project.workspaceId, sessionId: chat.sessionId
    });
    return RNAssistantBrowser.openHtmlPreview(html, { title: 'Результат · версия ' + turn, referencePanel });
  }, { html: bytes.toString(), turn });
  if (!opened) throw Error('Browser rejected the captured document');
  await page.locator('canvas[aria-label="Страница Chromium"]:visible').last().waitFor();
  await delay(800);
}

async function compare(folder, manual) {
  const mode = path.basename(folder);
  const plain = mode === 'plain';
  const profile = path.join(folder, 'profile');
  const prompts = JSON.parse(fs.readFileSync(path.join(folder, 'prompts.json')));
  const phase = path.join(folder, 'phase');
  const errors = [];
  const results = [];
  let blocked;
  await withMockDemo(profile, [plain ? '--plain-chat' : '--live-workspace'], process.env, async (browser, url) => {
    const page = await openChat(browser, url);
    page.on('pageerror', error => errors.push(error.message));
    if (mode === 'team') await enableTeam(page, 4);
    const settings = JSON.parse(fs.readFileSync(path.join(profile, 'settings.json'), 'utf8').replace(/^\uFEFF/, ''));
    const model = settings.ModelCapabilities?.[settings.Model];
    const context = Math.min(settings.ContextWindowOverrideTokens, model?.MaxContextTokens || Infinity);
    const output = Math.min(settings.MaxTokens, model?.MaxOutputTokens || Infinity);
    if (context !== Number(process.env.RNA_CONTEXT_TOKENS) || output !== Number(process.env.RNA_MAX_OUTPUT_TOKENS) ||
        !settings.AutoConfirmToolActions)
      throw Error('Comparison settings changed after loading the model catalog');
    save(path.join(folder, 'settings-used.json'), { context, output, autoConfirm: true });
    const { limit, concurrent } = await page.evaluate(() => ({
      limit: state.settings.MaxCollaborationAgents ?? state.settings.maxCollaborationAgents,
      concurrent: state.settings.MaxConcurrentAgentSteps ?? state.settings.maxConcurrentAgentSteps ?? null
    }));
    if (limit !== (mode === 'team' ? 4 : 0)) throw Error('Unexpected collaboration setting ' + limit);
    const root = await snapshot(page);
    const panel = page.locator('.conversation-panel:visible').last();
    const team = mode === 'team' ? await observeTeam(browser, url, page, root, folder) : null;
    let finish;
    try {
      for (const [index, prompt] of prompts.entries()) {
        const turn = index + 1;
        const dir = path.join(folder, 'turn-' + turn);
        fs.mkdirSync(dir);
        const previous = (await snapshot(page)).id;
        if (manual) await panel.evaluate(node => {
          window.comparisonSubmitTime = null;
          window.comparisonListener = new AbortController();
          const options = { capture: true, signal: window.comparisonListener.signal };
          node.addEventListener('click', event => {
            if (event.target.closest('[data-chat-node=sendButton]')) window.comparisonSubmitTime = Date.now();
          }, options);
          node.addEventListener('keydown', event => {
            if (event.key === 'Enter' && !event.shiftKey) window.comparisonSubmitTime = Date.now();
          }, options);
        });
        await panel.locator('[data-chat-node=chatInput]').fill(prompt);
        if (!finish) finish = await startRecording(page, folder);
        await page.screenshot({ path: path.join(dir, 'prompt.png') });
        fs.writeFileSync(phase, String(turn), { flag: 'wx' });
        if (!manual) await delay(1200);
        let started = Date.now();
        if (manual) console.log('Отправьте подготовленное сообщение ' + turn + ' в открытом окне.');
        else await panel.locator('[data-chat-node=sendButton]').click();
        await page.waitForFunction(({ previous, session }) => {
          const chat = window.RNAssistantProjectChats?.snapshot();
          if (!chat || chat.sessionId !== session) return false;
          if (chat.pendingId) throw Error('Unexpected confirmation');
          const state = chat.state, id = state.RunId || state.runViewState?.RunId;
          return id && id !== previous && ['completed', 'failed', 'cancelled'].includes(
            String(state.runViewState?.Lifecycle || state.Status).toLowerCase());
        }, { previous, session: root.session }, { timeout: turnTimeout });
        if (manual) started = await page.evaluate(() => {
          window.comparisonListener.abort();
          if (!window.comparisonSubmitTime) throw Error('Manual submission time unavailable');
          return window.comparisonSubmitTime;
        });
        if (team) await team.checkpoint(turn, started + turnTimeout);
        fs.unlinkSync(phase);
        const state = await snapshot(page);
        save(path.join(dir, 'chat.json'), state);
        if (!state.messages.some(item => item.role === 'user' && item.content === prompt))
          throw Error('The submitted prompt differs from the planned input');
        const result = { turn, started, ended: Date.now(), status: state.status, outcome: state.outcome, limit, concurrent };
        await page.screenshot({ path: path.join(dir, 'answer.png') });
        try {
          const file = plain ? path.join(profile, 'plain', String(turn), 'assistant.txt') : path.join(profile, 'workspace/index.html');
          if (fs.lstatSync(file).isSymbolicLink() || !fs.statSync(file).isFile() || fs.statSync(file).size > 200000)
            throw Error('Expected a local HTML file up to 200000 bytes');
          const raw = fs.readFileSync(file);
          fs.writeFileSync(path.join(dir, 'original.txt'), raw, { flag: 'wx' });
          if (plain && (state.status !== 'completed' ||
              fs.readFileSync(path.join(profile, 'plain', String(turn), 'termination.txt'), 'utf8') !== 'Completed'))
            throw Error('Incomplete model response');
          const bytes = documentBytes(raw, plain);
          fs.writeFileSync(path.join(dir, 'index.html'), bytes, { flag: 'wx' });
          result.sha256 = hash(bytes);
          await preview(page, bytes, turn);
          await page.screenshot({ path: path.join(dir, 'result.png') });
          await delay(3400);
        } catch (error) {
          result.error = error.message;
        }
        save(path.join(dir, 'result.json'), result);
        results.push(result);
        console.log(mode, result);
        if (turn === 1) {
          const spent = fs.readdirSync(process.env.RNA_COMPARISON_LEDGER).filter(name => /^request-\d+$/.test(name)).length;
          if (spent >= Number(process.env.RNA_COMPARISON_LIMIT)) blocked = 'Series request limit';
          else if (String(state.status).toLowerCase() === 'cancelled') blocked = 'Cancelled';
          else if (plain && !fs.existsSync(path.join(dir, 'original.txt'))) blocked = 'Missing first reply';
          if (blocked) break;
        }
      }
    } finally {
      fs.rmSync(phase, { force: true });
      save(path.join(folder, 'page-errors.json'), errors);
      const videos = await Promise.allSettled([finish?.(), team?.stop()]);
      for (const video of videos) if (video.status === 'rejected') throw video.reason;
    }
    const complete = !errors.length && results.length === 2 && results.every(result =>
      !result.error && String(result.status).toLowerCase() === 'completed' && (plain || result.outcome === 'completed'));
    save(path.join(folder, 'capture-result.json'), { complete, blocked });
  }, !manual);
}

module.exports = { documentBytes };
if (require.main === module) compare(process.argv[2], process.argv[3] === 'manual')
  .catch(error => { console.error(error); process.exitCode = 1; });
