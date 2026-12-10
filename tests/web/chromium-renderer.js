'use strict';

// One isolated Chromium page per Harness process. Only the captured members
// are served. The production observation and action script runs in a CDP world.
const fs = require('node:fs');
const path = require('node:path');
const readline = require('node:readline');
const { chromium } = require('playwright');
const automation = fs.readFileSync(path.join(__dirname,
  '../../src/RNAssistant.Office/WebView/LocalBrowserAutomation.js'), 'utf8');

async function run() {
  const browser = await chromium.launch({
    executablePath: process.env.BROWSER_EXECUTABLE || undefined,
    args: ['--disable-background-networking', '--host-resolver-rules=MAP * ~NOTFOUND']
  });
  try {
    const context = await browser.newContext({ serviceWorkers: 'block', offline: true });
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    const cdp = await context.newCDPSession(page);
    let world, point;
    async function evaluate(expression) {
      const reply = await cdp.send('Runtime.evaluate', { expression, contextId: world, returnByValue: true });
      if (reply.exceptionDetails) throw new Error(reply.exceptionDetails.text);
      return reply.result.value;
    }
    async function invoke(method, ...args) {
      const response = await evaluate('globalThis.__rnaLocalBrowser.invoke(' +
        JSON.stringify(method) + ',' + JSON.stringify(args) + ')');
      if (response.refusal) throw new Error(response.refusal);
      return response.value;
    }
    async function command(input) {
      switch (input.method) {
        case 'open': {
          await context.route('**/*', route => {
            const url = route.request().url();
            if (!Object.hasOwn(input.members, url)) {
              errors.push('Unexpected resource ' + url);
              return route.abort();
            }
            const mime = url.endsWith('.js') ? 'text/javascript' : url.endsWith('.css') ? 'text/css' : 'text/html';
            return route.fulfill({ contentType: mime + '; charset=utf-8',
              headers: { 'Content-Security-Policy': "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; base-uri 'none'; form-action 'none'" },
              body: Buffer.from(input.members[url], 'base64') });
          });
          await page.goto(input.entry, { timeout: 10000 });
          const frame = (await cdp.send('Page.getFrameTree')).frameTree.frame;
          world = (await cdp.send('Page.createIsolatedWorld', { frameId: frame.id, worldName: 'RNAssistantLocal' })).executionContextId;
          return evaluate('globalThis.__rnaViewportChanged=()=>{};\n' + automation);
        }
        case 'read': return invoke('read', input.id, null);
        case 'prepare':
          point = await invoke('prepare', input.observation, input.id, input.request);
          return true;
        case 'admit': return invoke('admit', input.id);
        case 'click':
          await invoke('dispatch', input.id);
          await page.mouse.click(point.x, point.y);
          return invoke('verify', input.id, true);
        default: throw new Error('Unsupported renderer command');
      }
    }
    for await (const line of readline.createInterface({ input: process.stdin })) {
      try {
        const value = await command(JSON.parse(line));
        if (errors.length) throw new Error(errors.join('\n'));
        process.stdout.write(JSON.stringify({ value }) + '\n');
      } catch (error) {
        process.stdout.write(JSON.stringify({ error: error.message }) + '\n');
      }
    }
  } finally {
    await browser.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
