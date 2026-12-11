'use strict';
// Chromium checks the shipped assembly, binding client and isolated semantic adapter.
// Native WebView2 routing / physical takeover remain a separate Windows gate.
const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');
const http = require('node:http');
const { pathToFileURL } = require('node:url');
const { chromium } = require('playwright');
(async () => {
  let browser, temporary, html = '', hits = 0;
  const batch = { resource: { uri: 'rna://test/data', revision: 'r1' }, view: 'table', offset: 0, nextOffset: 1, done: true,
    rows: [{ amount: 42 }], columns: [{ key: 'amount', type: 'number' }], coverage: { kind: 'record-range', start: 0, end: 1, fields: ['amount'] } };
  const server = http.createServer((request, response) => {
    if (request.url.startsWith('/data')) { hits++; response.setHeader('Content-Type', 'application/json'); response.end(JSON.stringify(batch)); }
    else { response.setHeader('Content-Type', 'text/html; charset=utf-8'); response.end(html); }
  });
  try {
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    const origin = 'http://127.0.0.1:' + server.address().port;
    browser = await chromium.launch({ headless: true, ...(process.env.BROWSER_EXECUTABLE ? { executablePath: process.env.BROWSER_EXECUTABLE } : {}) });
    const context = await browser.newContext(); const page = await context.newPage(); page.setDefaultTimeout(6000); await page.goto(origin);
    for (const file of ['app-html-vendor-catalog.js', 'app-html-vendor-runtime.js', 'app-html-resource-export.js', 'app-html-workspace-preview.js'])
      await page.addScriptTag({ path: 'web/js/' + file });
    const built = await page.evaluate(async ({ origin, batch }) => {
      const files = [{ id: 'main', path: 'index.html', kind: 'html', content: '<!doctype html><html><head><title>Локально</title></head><body><label>Имя<input id="name"></label><button id="button">Загрузить</button><button id="editor">Редактор</button><textarea id="scriptInput" hidden placeholder="Введите команды"></textarea><p id="result">Ожидание</p><label>Пароль<input type="password"></label></body></html>' },
        { id: 'js', path: 'main.js', kind: 'js', content: `document.getElementById('button').onclick=async function(event){window.trusted=event.isTrusted;var data=await RN.resources.open('totals');var batch=await data.read({limit:10});document.getElementById('result').textContent=document.getElementById('name').value+': '+batch.rows[0].amount;await data.close();};document.getElementById('editor').onclick=function(){document.getElementById('scriptInput').hidden=false;};RN.resources.subscribe(function(change){window.changed=change.names;});` }];
      const dataSources = [{ name: 'totals' }];
      const source = { generations: { 'document:test': 1 }, bindings: [{ name: 'totals', lease: { leaseId: 'test', url: 'https://rnassistant.local-resource/v1/' + 'a'.repeat(64), descriptor: { reference: batch.resource }, view: 'table', maxBatchItems: 100, maxBatchBytes: 32000 } }] };
      const snapshot = await RNAssistantHtmlResourceExport.capture(source, { fetch: async () => new Response(JSON.stringify(batch)), isCurrent: () => true });
      return { native: RNAssistantHtmlWorkspacePreview.build({ files, activeFileId: 'main', dataSources, hostBridge: true, nativeHost: true }),
        offline: RNAssistantHtmlWorkspacePreview.build({ files, activeFileId: 'main', dataSources, hostBridge: false, resourceSnapshot: snapshot }) };
    }, { origin, batch });
    html = built.native;
    await context.addInitScript(({ origin, batch }) => {
      const callbacks = []; window.hostCalls = [];
      window.chrome = { webview: { addEventListener(type, listener) { if (type === 'message') callbacks.push(listener); },
        postMessage(json) { const request = JSON.parse(json); hostCalls.push(request);
          const value = request.operation === 'open' ? { leaseId: 'test', url: origin + '/data', descriptor: { reference: batch.resource }, view: 'table', maxBatchItems: 100, maxBatchBytes: 32000 } : { closed: true };
          queueMicrotask(() => callbacks.forEach(listener => listener({ data: { type: 'rnassistant-resource-result', requestId: request.requestId, ok: true, value } }))); }
      } };
      window.notifyBinding = () => callbacks.forEach(listener => listener({ data: { type: 'rnassistant-resource-changed', names: ['totals'], generation: 2 } }));
    }, { origin, batch });
    await page.goto(origin);
    const cdp = await context.newCDPSession(page);
    await cdp.send('Page.enable');
    const tree = await cdp.send('Page.getFrameTree');
    const world = await cdp.send('Page.createIsolatedWorld', { frameId: tree.frameTree.frame.id, worldName: 'RNAssistantLocal' });
    async function evaluate(expression) {
      const result = await cdp.send('Runtime.evaluate', { expression, contextId: world.executionContextId, returnByValue: true, awaitPromise: true });
      if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
      return result.result.value;
    }
    await evaluate(await fs.readFile('src/RNAssistant.Office/WebView/LocalBrowserAutomation.js', 'utf8'));
    const closedEditor = await evaluate('__rnaLocalBrowser.read("closed-editor")');
    assert.ok(!closedEditor.nodes.some(node => node.name === 'Введите команды'), 'hidden editor is omitted before opening');
    async function prepare(id, request) {
      await evaluate(`__rnaLocalBrowser.read(${JSON.stringify(id)})`);
      return evaluate(`__rnaLocalBrowser.prepare(${JSON.stringify(id)},${JSON.stringify(id)},${JSON.stringify(request)})`);
    }
    function invoke(method, ...args) {
      return evaluate(`__rnaLocalBrowser.invoke(${JSON.stringify(method)},${JSON.stringify(args)})`);
    }
    async function click(point) {
      await cdp.send('Input.dispatchMouseEvent', { type: 'mousePressed', x: point.x, y: point.y, button: 'left', clickCount: 1 });
      await cdp.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: point.x, y: point.y, button: 'left', clickCount: 1 });
    }
    await prepare('fill', { action: 'fill', name: 'Имя', value: 'Локально' });
    await evaluate('__rnaLocalBrowser.admit("fill")');
    assert.equal(await evaluate('__rnaLocalBrowser.prepareEditor("fill")'), true);
    await cdp.send('Input.insertText', { text: 'Локально' });
    assert.equal((await evaluate('__rnaLocalBrowser.verify("fill")')).effect, 'VerifiedChange');
    const editor = await prepare('editor', { action: 'click', name: 'Редактор', expect: { kind: 'text', value: 'Редактор открыт' } });
    await evaluate('__rnaLocalBrowser.admit("editor")'); await click(editor);
    await page.waitForFunction(() => !document.getElementById('scriptInput').hidden);
    assert.deepEqual((await invoke('verify', 'editor', true)).value,
      { effect: 'ObservedAfterInput', code: 'postcondition_not_met' },
      'a click that opens the editor has an observed result even when the expected text is absent');
    const placeholderRead = (await invoke('read', 'after-editor')).value;
    assert.ok(placeholderRead.nodes.some(node => node.role === 'textbox' && node.name === 'Введите команды'),
      'placeholder names an otherwise unlabeled textbox');
    const scriptFill = await invoke('prepare', 'after-editor', 'script-fill',
      { action: 'fill', name: 'Введите команды', value: 'drawHouse();' });
    assert.ok(Number.isFinite(scriptFill.value?.x), 'the after-click observation authorizes the next input');
    await evaluate('__rnaLocalBrowser.admit("script-fill")');
    assert.equal(await evaluate('__rnaLocalBrowser.prepareEditor("script-fill")'), true);
    await cdp.send('Input.insertText', { text: 'drawHouse();' });
    assert.equal((await evaluate('__rnaLocalBrowser.verify("script-fill")')).effect, 'VerifiedChange',
      'placeholder-named textbox accepts native input');
    const button = await prepare('click', { action: 'click', name: 'Загрузить', expect: { kind: 'text', value: 'Локально: 42' } });
    await evaluate('__rnaLocalBrowser.admit("click")'); await click(button);
    await page.waitForFunction(() => document.getElementById('result').textContent === 'Локально: 42');
    assert.equal((await evaluate('__rnaLocalBrowser.verify("click")')).effect, 'VerifiedChange');
    assert.equal(await page.evaluate(() => trusted), true);
    assert.equal(hits, 1); assert.deepEqual(await page.evaluate(() => hostCalls.map(call => call.operation)), ['open', 'close']);
    await prepare('key', { action: 'press_key', name: 'Имя', key: 'ArrowLeft' });
    await evaluate('__rnaLocalBrowser.admit("key")'); assert.equal(await evaluate('__rnaLocalBrowser.focus("key")'), true);
    await cdp.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'ArrowLeft', code: 'ArrowLeft', windowsVirtualKeyCode: 37 });
    await cdp.send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'ArrowLeft', code: 'ArrowLeft', windowsVirtualKeyCode: 37 });
    assert.equal((await evaluate('__rnaLocalBrowser.verify("key")')).effect, 'ObservedAfterInput', 'key completion does not assert a verified app effect');
    // The native adapter uses these browser-owned entry IDs, never URL matching.
    const historyStart = await cdp.send('Page.getNavigationHistory');
    await page.evaluate(() => { history.pushState({n:1}, '', '?mode=local#one'); history.pushState({n:2}, '', '#two'); });
    const pushed = await cdp.send('Page.getNavigationHistory');
    const one = pushed.entries[pushed.currentIndex-1], two = pushed.entries[pushed.currentIndex];
    await cdp.send('Page.navigateToHistoryEntry', {entryId:one.id});
    await page.waitForFunction(() => location.hash === '#one');
    await page.evaluate(() => history.replaceState({n:3}, '', '#replaced'));
    const replaced = await cdp.send('Page.getNavigationHistory');
    assert.equal(replaced.entries.length, pushed.entries.length, 'replaceState does not append');
    assert.equal(replaced.entries[replaced.currentIndex].id, one.id, 'replaceState preserves native entry identity');
    await cdp.send('Page.navigateToHistoryEntry', {entryId:two.id});
    await page.waitForFunction(() => location.hash === '#two');
    assert.equal(await page.locator('#name').inputValue(), 'Локально', 'native Back/Forward retains form state');
    assert.equal(await page.evaluate(() => location.search), '?mode=local');
    await cdp.send('Page.navigateToHistoryEntry', {entryId:historyStart.entries[historyStart.currentIndex].id});
    await page.waitForFunction(() => location.hash === '');
    await page.evaluate(() => notifyBinding()); assert.deepEqual(await page.evaluate(() => changed), ['totals']);
    await invoke('read', 'private');
    assert.deepEqual(await invoke('prepare', 'private', 'private', { action: 'fill', name: 'Пароль', value: 'secret' }),
      { refusal: 'browser_target_not_observed' }, 'private and absent names have the same refusal');
    await invoke('read', 'stale');
    const prepared = await invoke('prepare', 'stale', 'stale', { action: 'click', name: 'Загрузить' });
    assert.ok(Number.isFinite(prepared.value?.x), 'the exact observed button produces a native input point');
    await page.evaluate(() => document.getElementById('button').textContent = 'Changed');
    assert.deepEqual(await invoke('admit', 'stale'), { refusal: 'browser_element_stale' });
    const masked = await evaluate('__rnaLocalBrowser.privacy()');
    assert.equal(masked.safe, true);
    assert.equal(masked.masks.length, 3, 'editable controls and the password field are masked');
    await page.evaluate(() => {
      document.body.innerHTML = '<form><button type="submit">Применить</button></form>';
    });
    const apply = { action: 'click', name: 'Применить' };
    await invoke('read', 'form');
    // Insert additional semantic nodes *before* the button at every stage.
    const insertCounter = () => page.evaluate(() => {
      const counter = document.createElement('span');
      counter.textContent = 'Счётчик';
      document.body.prepend(counter);
    });
    await insertCounter();
    assert.ok((await invoke('prepare', 'form', 'apply', apply)).value);
    await insertCounter();
    assert.ok((await invoke('admit', 'apply')).value);
    await insertCounter();
    await page.evaluate(() => { document.querySelector('button').style.transform = 'translateX(3px)'; });
    assert.ok((await invoke('dispatch', 'apply')).value);
    await page.evaluate(() => document.querySelector('button').setAttribute('formaction', '/other'));
    assert.equal((await invoke('admit', 'apply')).refusal, 'browser_element_stale', 'same button now submits elsewhere');
    await invoke('read', 'one');
    await page.evaluate(() => document.querySelector('form').append(document.querySelector('button').cloneNode(true)));
    assert.equal((await invoke('prepare', 'one', 'duplicate', apply)).refusal, 'browser_target_ambiguous');
    await invoke('read', 'two');
    await page.evaluate(() => document.querySelector('button:last-child').remove());
    assert.equal((await invoke('prepare', 'two', 'remaining', apply)).refusal, 'browser_target_ambiguous',
      'a formerly ambiguous observation cannot authorize the remaining button');
    await page.evaluate(() => {
      document.body.innerHTML = '<span>Показатель</span>'.repeat(165) + '<section aria-label="Стол"><button>Применить</button></section>';
    });
    assert.ok((await invoke('read', 'partial')).value.truncated);
    assert.equal((await invoke('prepare', 'partial', 'apply', apply)).refusal, 'browser_observation_incomplete');
    assert.equal((await invoke('read', 'scoped', 'Стол')).value.truncated, false);
    assert.ok((await invoke('prepare', 'scoped', 'scoped-click', apply)).value);
    await page.evaluate(() => {
      const region = document.querySelector('section'), replacement = region.cloneNode(false);
      replacement.append(region.firstElementChild);
      region.replaceWith(replacement);
    });
    assert.equal((await invoke('admit', 'scoped-click')).refusal, 'browser_region_stale', 'same button moved to a replacement region');
    // The actual screenshot and native adapter share one CSS viewport revision.
    await page.evaluate(() => { document.body.innerHTML = '<button id="coordinate">По точке</button><p id="effect">До</p>'; document.getElementById('coordinate').onclick = () => document.getElementById('effect').textContent = 'После'; });
    await evaluate('new Promise(resolve=>requestAnimationFrame(resolve))');
    const privacy = await evaluate('__rnaLocalBrowser.privacy()'); assert.equal(privacy.safe, true);
    const pixels = await page.screenshot(); assert.ok(pixels.length > 100);
    assert.equal(await evaluate(`__rnaLocalBrowser.captureMedia("media-1",${privacy.epoch})`), true);
    const box = await page.locator('#coordinate').boundingBox(), coordinate = { x: box.x + box.width / 2, y: box.y + box.height / 2 };
    await evaluate(`__rnaLocalBrowser.prepareMedia("media-1","point-1",${JSON.stringify({ action: 'click', point: coordinate, expect: { kind: 'text', value: 'После' } })})`);
    await evaluate('__rnaLocalBrowser.admit("point-1")'); await click(coordinate);
    assert.equal((await evaluate('__rnaLocalBrowser.verify("point-1")')).effect, 'VerifiedChange');
    await evaluate('new Promise(resolve=>requestAnimationFrame(resolve))');
    const current = await evaluate('__rnaLocalBrowser.privacy()');
    await evaluate(`__rnaLocalBrowser.captureMedia("media-2",${current.epoch})`);
    await page.evaluate(() => document.getElementById('coordinate').style.transform = 'translateX(20px)');
    await assert.rejects(evaluate(`__rnaLocalBrowser.prepareMedia("media-2","stale-point",${JSON.stringify({ action: 'click', point: coordinate })})`), /browser_viewport_stale/);
    await page.evaluate(() => {
      document.body.innerHTML = '<canvas aria-label="Холст" width="120" height="100"></canvas><select aria-label="Цвет"><option selected>Синий</option><option disabled>Серый</option><option>Красный</option></select>';
      const canvas = document.querySelector('canvas');
      const paint = canvas.getContext('2d');
      window.gestureEvents = [];
      for (const event of ['mousedown', 'mousemove', 'mouseup'])
        canvas.addEventListener(event, value => {
          if (event === 'mousemove' && !value.buttons) return;
          gestureEvents.push(event);
          paint.fillRect(value.offsetX, value.offsetY, 4, 4);
        });
    });
    await evaluate('new Promise(resolve=>requestAnimationFrame(resolve))');
    const view = await evaluate('__rnaLocalBrowser.read("canvas-view")');
    assert.deepEqual(view.nodes.find(node => node.name === 'Цвет').options, [
      { label: 'Синий', selected: true, disabled: false }, { label: 'Серый', selected: false, disabled: true },
      { label: 'Красный', selected: false, disabled: false }
    ]);
    const canvas = await evaluate('__rnaLocalBrowser.privacy("Холст")');
    assert.equal(canvas.safe, true);
    assert.equal(canvas.crop.width, 120);
    assert.equal(await evaluate(`__rnaLocalBrowser.captureMedia("canvas-image",${canvas.epoch},"Холст")`), true);
    const stroke = [[12, 14], [42, 53], [72, 23]].map(([x, y]) => [x + canvas.crop.x, y + canvas.crop.y]);
    await evaluate(`__rnaLocalBrowser.prepareMedia("canvas-image","canvas-drag",${JSON.stringify({ action: 'drag', surface: 'Холст', strokes: [stroke] })})`);
    await evaluate('__rnaLocalBrowser.admit("canvas-drag")');
    for (const [index, [x, y]] of stroke.entries()) {
      assert.equal(await evaluate(`__rnaLocalBrowser.gesture("canvas-drag",${x},${y})`), true);
      await cdp.send('Input.dispatchMouseEvent', { type: index === 0 ? 'mousePressed' : 'mouseMoved', x, y, button: 'left', buttons: 1, clickCount: 1 });
    }
    await cdp.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: stroke[2][0], y: stroke[2][1], button: 'left', buttons: 0, clickCount: 1 });
    assert.deepEqual(await page.evaluate(() => gestureEvents), ['mousedown', 'mousemove', 'mousemove', 'mouseup']);
    assert.equal((await evaluate('__rnaLocalBrowser.verify("canvas-drag")')).effect, 'ObservedAfterInput');
    await page.evaluate(() => {
      document.body.innerHTML = '<select aria-label="Варианты"><option hidden>Скрытый вариант</option><option>Первый</option>' +
        '<option disabled>Недоступный</option><option>Второй</option><option data-private>Защищённый вариант</option>' +
        '<optgroup label="Группа" data-sensitive><option>Защищённая группа</option></optgroup><option>Последний</option></select>';
    });
    const options = (await invoke('read', 'select-options')).value.nodes.find(node => node.name === 'Варианты').options;
    assert.deepEqual(options.map(option => option.label), ['Первый', 'Недоступный', 'Второй', 'Последний']);
    assert.equal((await prepare('select-visible', { action: 'select', name: 'Варианты', value: 'Второй' })).option, 1);
    assert.equal((await invoke('prepare', 'select-visible', 'select-private', { action: 'select', name: 'Варианты', value: 'Защищённая группа' })).refusal,
      'browser_option_ambiguous');
    assert.equal((await invoke('prepare', 'select-visible', 'select-last', { action: 'select', name: 'Варианты', value: 'Последний' })).refusal,
      'browser_select_unsupported', 'the native selection path cannot traverse protected options');
    temporary = await fs.mkdtemp(path.join(os.tmpdir(), 'rna-offline-html-'));
    await page.evaluate(() => {
      document.body.innerHTML = '<div id="shadowHost"></div><label>Импорт<input type="file" accept=".txt"></label>';
      const shadow = document.querySelector('#shadowHost').attachShadow({ mode: 'open' });
      shadow.innerHTML = '<button>Кнопка в shadow</button>';
      shadow.querySelector('button').onclick = () => window.shadowClicked = true;
    });
    const shadowButton = await prepare('shadow-click', { action: 'click', name: 'Кнопка в shadow' });
    await evaluate('__rnaLocalBrowser.admit("shadow-click")'); await click(shadowButton);
    assert.equal(await page.evaluate(() => shadowClicked), true);
    const uploadPath = path.join(temporary, 'probe.txt');
    await fs.writeFile(uploadPath, 'one');
    const uploadInput = id => cdp.send('Runtime.evaluate', { expression: `__rnaLocalBrowser.fileInput(${JSON.stringify(id)},[{name:"probe.txt",size:3}])`,
      contextId: world.executionContextId, returnByValue: false });
    await prepare('changed-accept', { action: 'upload', name: 'Импорт' });
    await page.evaluate(() => document.querySelector('input').accept = '.png');
    assert.equal((await uploadInput('changed-accept')).result.subtype, 'null', 'a changed accept rule refuses the prepared file');
    await page.evaluate(() => document.querySelector('input').accept = '.txt');
    await prepare('changed-privacy', { action: 'upload', name: 'Импорт' });
    await page.evaluate(() => document.querySelector('input').parentElement.inert = true);
    assert.ok((await uploadInput('changed-privacy')).exceptionDetails, 'the final lookup refuses a newly protected input');
    await page.evaluate(() => document.querySelector('input').parentElement.inert = false);
    await prepare('upload', { action: 'upload', name: 'Импорт' });
    const fileNode = await uploadInput('upload');
    assert.ok(fileNode.result.objectId && !fileNode.exceptionDetails);
    await cdp.send('DOM.setFileInputFiles', { files: [uploadPath], objectId: fileNode.result.objectId });
    assert.equal((await evaluate('__rnaLocalBrowser.verify("upload")')).effect, 'VerifiedChange');
    assert.equal(await page.evaluate(async () => {
      const input = document.querySelector('input');
      const file = input.files[0];
      input.value = '';
      return file.text();
    }), 'one', 'the original selected File remains readable after replacing the input selection');
    const target = path.join(temporary, 'project.html'); await fs.writeFile(target, built.offline);
    const offline = await browser.newPage(); const network = [];
    offline.on('request', request => { if (/^https?:/.test(request.url())) network.push(request.url()); });
    await offline.goto(pathToFileURL(target).href);
    await offline.getByLabel('Имя', { exact: true }).fill('Экспорт'); await offline.getByRole('button', { name: 'Загрузить' }).click();
    await offline.waitForFunction(() => document.getElementById('result').textContent === 'Экспорт: 42');
    assert.equal(await offline.evaluate(() => trusted), true); assert.deepEqual(network, []);
    assert.equal(hits, 1, 'file:// binding reads use the captured snapshot, never the host');
    console.log('PASS interactive Browser: isolated native input, binding open/read/close/subscribe, stale/private refusal, real file:// snapshot without HTTP');
  } finally { await browser?.close(); await new Promise(resolve => server.close(resolve)); if (temporary) await fs.rm(temporary, { recursive: true, force: true }); }
})().catch(error => { console.error(error); process.exitCode = 1; });
