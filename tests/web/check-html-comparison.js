'use strict';

// Check only visible behavior of the frozen HTML, with no provider or Workspace access.
const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { chromium } = require('playwright');
const { documentBytes } = require('./html-comparison');

const wells = [[60, 30], [40, 70], [20, 50]];
const origin = 'https://comparison.invalid/';

function expected(mask, limit) {
  let oil = 0, water = 0;
  wells.forEach(([o, w], index) => {
    if (mask & (1 << index)) { oil += o; water += w; }
  });
  const scale = limit && water > 90 ? 90 / water : 1;
  return [oil * scale, water * scale];
}

function totals(text) {
  const match = text.replace(/\s+/g, ' ').match(
    /нефть\s*[:=]?\s*(\d+(?:[.,]\d+)?)\s*т\s*\/\s*сут\.?\s*[·•|,;—-]\s*вода\s*[:=]?\s*(\d+(?:[.,]\d+)?)\s*м[³3]\s*\/\s*сут/iu);
  return match ? match.slice(1) : null;
}

async function check(browser, dir) {
  const second = path.basename(dir) === 'turn-2';
  const result = JSON.parse(fs.readFileSync(path.join(dir, 'result.json')));
  const bytes = fs.readFileSync(path.join(dir, 'index.html'));
  const original = fs.readFileSync(path.join(dir, 'original.txt'));
  if (!documentBytes(original, path.basename(path.dirname(dir)) === 'plain').equals(bytes) ||
      createHash('sha256').update(bytes).digest('hex') !== result.sha256)
    throw Error('Revision mismatch in ' + dir);

  const report = { sha256: result.sha256, blocked: [], errors: [], checks: [] };
  const context = await browser.newContext({
    viewport: { width: 1440, height: 900 }, locale: 'ru-RU', serviceWorkers: 'block', acceptDownloads: false
  });
  try {
    await context.route('**/*', route => {
      if (route.request().url() === origin && route.request().resourceType() === 'document')
        return route.fulfill({ contentType: 'text/html; charset=utf-8', body: bytes });
      report.blocked.push(route.request().url());
      return route.abort();
    });
    await context.routeWebSocket(/.*/, socket => { report.blocked.push(socket.url()); socket.close(); });
    const page = await context.newPage();
    page.setDefaultTimeout(2500);
    page.on('pageerror', error => report.errors.push(error.message));
    await page.goto(origin);
    const visible = () => page.locator('body').innerText();
    async function click(label) {
      // A clickable well on the diagram may repeat the label of its control.
      const exact = page.getByRole('button', { name: label, exact: true });
      if (await exact.count() === 1) return exact.click();
      const text = new RegExp(label, 'i');
      const buttons = page.locator('button:visible').filter({ hasText: text });
      if (await buttons.count()) return buttons.click();
      return page.locator('[role=button]:visible').filter({ hasText: text }).click();
    }
    async function inspect(action, mask, limit) {
      const wanted = expected(mask, limit).map(n => Number(n.toFixed(1)));
      const shown = totals(await visible());
      const ok = !!shown && shown.every((n, i) => Number(n.replace(',', '.')) === wanted[i]);
      const decimals = !second || (!!shown && shown.every(n => /[.,]\d$/.test(n)));
      report.checks.push({ action, mask, limit, wanted, shown, ok, decimals });
    }
    report.initial = await visible();
    report.fits = await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth &&
      document.documentElement.scrollHeight <= innerHeight);
    await page.screenshot({ path: path.join(dir, 'initial.png'), fullPage: true });
    await inspect('open', 7, second);
    for (const limit of second ? [true, false] : [false]) {
      await click('Сброс');
      if (second && !limit) await click('Лимит');
      // Gray code visits every state by one click, including restarting each well.
      let previous = 7;
      for (const mask of [7, 3, 1, 5, 4, 0, 2, 6, 7]) {
        if (previous !== mask) await click(String(101 + Math.log2(previous ^ mask)));
        await inspect('switch', mask, limit);
        if (second && limit && mask === 3) {
          report.without103 = await visible();
          await page.screenshot({ path: path.join(dir, 'without-103.png'), fullPage: true });
        }
        previous = mask;
      }
    }
    await click('102');
    await click('Сброс');
    await inspect('reset', 7, second);
    if (second) {
      await click('Лимит');
      await click('Лимит');
      await inspect('restore limit', 7, true);
    }
    report.complete = true;
  } catch (error) {
    report.errors.push(error.message);
  } finally {
    await context.close();
    fs.writeFileSync(path.join(dir, 'checks.json'), JSON.stringify(report, null, 2) + '\n');
  }
  const passed = report.checks.filter(item => item.ok && item.decimals).length;
  console.log(dir, passed + '/' + report.checks.length, 'fits', report.fits, report.errors[0]?.slice(0, 120) || '');
  return report.complete && !report.errors.length && !report.blocked.length && passed === report.checks.length;
}

async function main(dirs) {
  if (!dirs.length) throw Error('Pass one or more turn directories');
  const browser = await chromium.launch({ executablePath: process.env.BROWSER_EXECUTABLE || undefined });
  try {
    for (const dir of dirs) if (!await check(browser, path.resolve(dir))) process.exitCode = 1;
  } finally { await browser.close(); }
}

main(process.argv.slice(2)).catch(error => { console.error(error); process.exitCode = 1; });
