'use strict';

// One isolated Chromium page per worker. Only the captured members
// are served. The production observation and action script runs in a CDP world.
const fs = require('node:fs');
const path = require('node:path');
const readline = require('node:readline');
const { chromium } = require('playwright');
const automation = fs.readFileSync(path.join(__dirname,
  '../../src/RNAssistant.Office/WebView/LocalBrowserAutomation.js'), 'utf8');

async function run() {
  // The parent can close its pipe while a final preview frame is in flight.
  // End the command loop so the browser is disposed through the normal path.
  process.stdout.on('error', error => {
    if (error.code !== 'EPIPE') throw error;
    process.stdin.destroy();
  });
  const browser = await chromium.launch({
    executablePath: process.env.BROWSER_EXECUTABLE || process.env.RNA_BROWSER_EXECUTABLE || undefined,
    args: ['--disable-background-networking', '--host-resolver-rules=MAP * ~NOTFOUND']
  });
  try {
    const context = await browser.newContext({ serviceWorkers: 'block', offline: true });
    const page = await context.newPage();
    context.on('page', popup => { if (popup !== page) popup.close().catch(() => {}); });
    // A page exception is a diagnostic. The same automation as WebView2
    // determines the input effect and checks the requested postcondition.
    let pageError, resourceError;
    page.on('pageerror', e => { pageError = e.message.slice(0, 1024); });
    const cdp = await context.newCDPSession(page);
    let world, point, prepared;
    async function evaluate(expression) {
      const reply = await cdp.send('Runtime.evaluate', { expression, contextId: world, returnByValue: true });
      if (reply.exceptionDetails) throw new Error(reply.exceptionDetails.text);
      return reply.result.value;
    }
    async function invoke(method, ...args) {
      const response = await evaluate('globalThis.__rnaLocalBrowser.invoke(' +
        JSON.stringify(method) + ',' + JSON.stringify(args) + ')');
      if (response.refusal) throw Object.assign(new Error(response.refusal), { refusal: response.refusal });
      return response.value;
    }
    async function command(input) {
      switch (input.method) {
        case 'open': {
          await context.route('**/*', route => {
            const url = route.request().url();
            if (route.request().method() !== 'GET' || !Object.hasOwn(input.members, url)) {
              resourceError = 'Unexpected resource ' + url;
              return route.abort();
            }
            const member = input.members[url];
            return route.fulfill({ headers: member.headers, body: Buffer.from(member.body, 'base64') });
          });
          await page.goto(input.entry, { timeout: 10000 });
          const frame = (await cdp.send('Page.getFrameTree')).frameTree.frame;
          world = (await cdp.send('Page.createIsolatedWorld', { frameId: frame.id, worldName: 'RNAssistantLocal' })).executionContextId;
          return evaluate('globalThis.__rnaViewportChanged=()=>{};\n' + automation);
        }
        case 'resize': return page.setViewportSize({ width: input.width, height: input.height });
        case 'frame': return (await page.screenshot({ type: 'png', timeout: 5000 })).toString('base64');
        case 'pointer':
          if (input.wheel == null) return page.mouse.click(input.x, input.y);
          await page.mouse.move(input.x, input.y);
          return page.mouse.wheel(0, input.wheel);
        case 'read': return invoke('read', input.id, input.region);
        case 'condition': return invoke('condition', input.condition, input.region);
        case 'prepare':
          point = await invoke('prepare', input.observation, input.id, input.request);
          prepared = input.request;
          return true;
        case 'admit': return invoke('admit', input.id);
        case 'act': {
          await invoke('dispatch', input.id);
          if (prepared.action === 'press_key') {
            if (!await invoke('focus', input.id)) throw Error('The prepared Browser element did not receive focus.');
            for (let index = 0; index < prepared.count; index++) await page.keyboard.press(prepared.key);
          } else if (prepared.action === 'click') {
            await page.mouse.move(point.x, point.y);
            await invoke('admit', input.id);
            await page.mouse.down();
            await page.mouse.up();
          } else throw Error('Unsupported prepared action');
          const until = performance.now() + (prepared.expect?.timeoutMs ?? 1000);
          for (;;) {
            const expired = performance.now() >= until;
            const result = await invoke('verify', input.id, expired);
            if (result.code !== 'browser_condition_pending') return result;
            await new Promise(resolve => setTimeout(resolve, 25));
          }
        }
        default: throw new Error('Unsupported renderer command');
      }
    }
    for await (const line of readline.createInterface({ input: process.stdin })) {
      try {
        const value = await command(JSON.parse(line));
        if (resourceError) throw new Error(resourceError);
        process.stdout.write(JSON.stringify({ value, pageError }) + '\n');
      } catch (error) {
        process.stdout.write(JSON.stringify({ error: error.message, refusal: error.refusal, pageError }) + '\n');
      } finally {
        pageError = undefined;
      }
    }
  } finally {
    await browser.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
