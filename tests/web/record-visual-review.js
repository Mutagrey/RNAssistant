'use strict';

// Observe the exact model-generated HTML through real, offline Chromium input.
const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { execFileSync } = require('node:child_process');
const { chromium } = require('playwright');
const { documentBytes } = require('./html-comparison');

async function review(turn, out, exercise, options) {
  const revision = JSON.parse(fs.readFileSync(path.join(turn, 'result.json')));
  const bytes = fs.readFileSync(path.join(turn, 'index.html'));
  const original = fs.readFileSync(path.join(turn, 'original.txt'));
  const sha256 = createHash('sha256').update(bytes).digest('hex');
  if (sha256 !== revision.sha256 || !documentBytes(original, path.basename(path.dirname(turn)) === 'plain').equals(bytes))
    throw Error('Revision differs from the captured HTML');
  const second = revision.turn === 2;
  fs.mkdirSync(out);
  const viewport = { width: 1280, height: 800 };
  const browser = await chromium.launch({ executablePath: process.env.BROWSER_EXECUTABLE || undefined });
  const report = { sha256, viewport, actions: [], frames: [], blocked: [], errors: [], consoleMessages: {}, missing: [] };
  try {
    const context = await browser.newContext({ viewport, locale: 'ru-RU', serviceWorkers: 'block',
      acceptDownloads: !!options.downloads, recordVideo: { dir: out, size: viewport } });
    const origin = options.origin;
    await context.route('**/*', route => {
      if (route.request().url() === origin && route.request().isNavigationRequest())
        return route.fulfill({ contentType: 'text/html; charset=utf-8', body: bytes });
      report.blocked.push(route.request().url());
      return route.abort();
    });
    await context.routeWebSocket(/.*/, socket => { report.blocked.push(socket.url()); socket.close(); });
    const page = await context.newPage();
    page.setDefaultTimeout(2500);
    page.on('pageerror', error => report.errors.push(error.message));
    page.on('console', message => {
      if (!['warning', 'error'].includes(message.type())) return;
      const key = message.type() + ' ' + message.text().slice(0, 240);
      if (Object.hasOwn(report.consoleMessages, key) || Object.keys(report.consoleMessages).length < 20)
        report.consoleMessages[key] = (report.consoleMessages[key] || 0) + 1;
    });
    const video = page.video();
    const started = performance.now();
    const stamp = () => Math.round(performance.now() - started);
    async function frame(name) {
      const text = await page.locator('body').innerText();
      const at = stamp();
      await page.screenshot({ path: path.join(out, name + '.png') });
      report.frames.push({ name, ms: at, text });
    }
    async function click(label, pattern) {
      const options = page.getByRole('button', { name: pattern });
      for (const button of await options.all()) {
        if (!await button.isVisible() || !await button.isEnabled()) continue;
        try { await button.click({ trial: true, timeout: 550 }); } catch { continue; }
        const caption = await button.innerText();
        await button.click();
        report.actions.push({ ms: stamp(), action: label, caption });
        return true;
      }
      return false;
    }
    try {
      await page.goto(origin);
      await exercise({ page, report, frame, click, stamp, out, second, turn });
    } catch (error) {
      report.observationError = error.message;
    } finally {
      await context.close();
      const recorded = await video.path();
      execFileSync('ffmpeg', ['-nostdin', '-loglevel', 'error', '-i', recorded, '-an', '-c:v', 'libx264',
        '-preset', 'veryfast', '-crf', '19', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', path.join(out, 'play.mp4')]);
      fs.unlinkSync(recorded);
    }
  } finally {
    await browser.close();
    fs.writeFileSync(path.join(out, 'observations.json'), JSON.stringify(report, null, 2));
  }
  console.log(path.basename(path.dirname(turn)), path.basename(turn), report.frames.length, 'frames',
    report.observationError || report.missing.join(', ') || 'route complete');
}

function runReview(exercise, options) {
  if (process.argv.length !== 4) throw Error('Pass a captured turn directory and a fresh review directory');
  review(path.resolve(process.argv[2]), path.resolve(process.argv[3]), exercise, options)
    .catch(error => { console.error(error); process.exitCode = 1; });
}

module.exports = { runReview };
