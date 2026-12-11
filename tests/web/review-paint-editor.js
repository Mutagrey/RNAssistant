'use strict';

const fs = require('node:fs');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const { runReview } = require('./record-visual-review');

// Decode pixels from user-visible screenshots and downloaded PNGs outside the editor.
function pixels(png) {
  return execFileSync('ffmpeg', ['-loglevel', 'error', '-i', 'pipe:0', '-f', 'rawvideo', '-pix_fmt', 'rgba', 'pipe:1'],
    { input: png, maxBuffer: 64 * 1024 * 1024 });
}
function changed(a, b) {
  if (a.length !== b.length) throw Error('Image dimensions changed');
  let count = 0;
  for (let i = 0; i < a.length; i += 4)
    if ([0, 1, 2, 3].some(k => Math.abs(a[i + k] - b[i + k]) > 12)) count++;
  return count;
}

async function draw({ page, report, frame, click, stamp, out, second }) {
  report.pixels = {};
  await frame('initial');
  const canvases = await page.locator('canvas:visible').all();
  const boxes = (await Promise.all(canvases.map(el => el.boundingBox()))).filter(Boolean);
  const box = boxes.sort((a, b) => b.width * b.height - a.width * a.height)[0];
  if (!box || box.width < 150 || box.height < 100) throw Error('A visible drawing surface is required');
  const viewport = page.viewportSize();
  const x = Math.max(0, Math.ceil(box.x)), y = Math.max(0, Math.ceil(box.y));
  const clip = { x, y, width: Math.floor(Math.min(viewport.width, box.x + box.width)) - x,
    height: Math.floor(Math.min(viewport.height, box.y + box.height)) - y };
  const shot = async () => {
    await page.mouse.move(2, 2);
    return pixels(await page.screenshot({ clip }));
  };
  async function stroke(label, points) {
    const positions = points.map(([u, v]) => [x + u * clip.width, y + v * clip.height]);
    await page.mouse.move(...positions[0]);
    await page.mouse.down();
    try {
      for (const point of positions.slice(1)) await page.mouse.move(...point, { steps: 12 });
    } finally { await page.mouse.up(); }
    report.actions.push({ action: label, ms: stamp(), positions });
  }
  async function download(name) {
    const waiter = page.waitForEvent('download', { timeout: 3500 }).catch(() => null);
    await click('export', /png|сохранить рисунок|экспорт|скачать/iu);
    const file = await waiter;
    if (!file) { report.missing.push(name + ' PNG'); return null; }
    const filename = path.join(out, name + '.png');
    await file.saveAs(filename);
    const bytes = fs.readFileSync(filename);
    if (bytes.subarray(0, 8).toString('hex') !== '89504e470d0a1a0a') throw Error('Downloaded file is not PNG');
    report.actions.push({ action: name + '-png', ms: stamp(), width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) });
    return pixels(bytes);
  }
  async function selectLayer(name) {
    const options = [page.getByRole('button', { name: new RegExp(name, 'iu') }),
      page.getByText(name, { exact: true })];
    for (const candidate of options) {
      if (await candidate.count() !== 1 || !await candidate.isVisible()) continue;
      await candidate.click();
      report.actions.push({ action: 'select layer', name, ms: stamp() });
      return true;
    }
    report.missing.push('select layer ' + name);
    return false;
  }
  async function toggleTower() {
    const title = /(?:видим|скры|показ).*вышк|вышк.*(?:видим|скры|показ)/iu;
    const candidates = [page.getByTitle(title), page.getByRole('button', { name: title }),
      page.getByRole('checkbox', { name: /вышк/iu })];
    let row = page.getByText('Вышка', { exact: true });
    if (await row.count() === 1) {
      for (let level = 0; level < 3; level++) {
        row = row.locator('..');
        candidates.push(row.getByTitle(/скры|показ|видим/iu), row.getByRole('checkbox'));
      }
    }
    for (const control of candidates) {
      if (await control.count() !== 1 || !await control.isVisible()) continue;
      await control.click();
      report.actions.push({ action: 'toggle tower visibility', ms: stamp() });
      return true;
    }
    report.missing.push('tower visibility');
    return false;
  }
  if (second) await selectLayer('Фон');
  const clear = await shot();
  const blankPNG = await download('blank-export');
  await click('brush', /кисть|карандаш/iu);
  const colors = page.locator('input[type=color]:visible');
  if (await colors.count()) await colors.first().fill('#2475b8');
  await stroke('ground', [[.2,.7],[.35,.68],[.5,.7],[.65,.67],[.8,.7]]);
  const ink = await shot();
  report.pixels.stroke = changed(clear, ink);
  await frame('first-stroke');
  if (await click('undo', /отмен|undo|назад/iu)) report.pixels.afterUndo = changed(clear, await shot());
  else report.missing.push('undo');
  if (await click('redo', /вернуть|повтор|возврат|redo|впер[её]д/iu)) report.pixels.afterRedo = changed(ink, await shot());
  else report.missing.push('redo');
  if (await click('eraser', /ластик|стиратель/iu)) {
    await stroke('erase', [[.34,.67],[.51,.7],[.63,.67]]);
    report.pixels.erased = changed(ink, await shot());
    await click('undo eraser', /отмен|undo|назад/iu);
  } else report.missing.push('eraser');
  if (second) await selectLayer('Вышка');
  await click('brush again', /кисть|карандаш/iu);
  if (await colors.count()) await colors.first().fill('#d04c33');
  await stroke('tower', [[.35,.68],[.47,.22],[.49,.22],[.61,.68]]);
  await stroke('brace', [[.39,.53],[.56,.53],[.43,.4],[.53,.4]]);
  await frame('drawing');
  const full = await download('drawing-export');
  if (blankPNG && full) report.pixels.exportedInk = changed(blankPNG, full);
  if (second && await toggleTower()) {
    await frame('hidden-tower');
    report.pixels.backgroundDifference = changed(ink, await shot());
    const hidden = await download('hidden-export');
    if (hidden && full && blankPNG) {
      report.pixels.hiddenVsFull = changed(hidden, full);
      report.pixels.hiddenVsBlank = changed(hidden, blankPNG);
    }
    if (await toggleTower()) {
      const restored = await download('restored-export');
      if (restored && full) report.pixels.restoredExportDifference = changed(full, restored);
    }
  }
}

if (require.main === module) runReview(draw, { origin: 'https://editor.invalid/', downloads: true });
