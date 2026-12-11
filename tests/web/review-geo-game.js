'use strict';

const { runReview } = require('./record-visual-review');

async function play({ page, report, frame, click, stamp, second }) {
  const start = /старт|начать|бурить/iu;
  const pause = /пауз|приостанов/iu;
  const resume = /продолж|возобнов|пауз|пуск/iu;
  async function rotate() {
    const surfaces = await page.locator('canvas:visible, svg:visible').all();
    const boxes = (await Promise.all(surfaces.map(el => el.boundingBox()))).filter(Boolean);
    const scene = boxes.sort((a, b) => b.width * b.height - a.width * a.height)[0];
    if (!scene || scene.width < 220 || scene.height < 120) { report.missing.push('rotation surface'); return; }
    const x = scene.x + scene.width * .32, y = scene.y + scene.height * .36;
    const clear = await page.evaluate(({ x, y }) => {
      const hit = document.elementFromPoint(x, y);
      return !!hit && !hit.closest('button,[role=button],dialog,[aria-modal=true]');
    }, { x, y });
    if (!clear) { report.missing.push('rotation point obscured'); return; }
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x + 115, y + 24, { steps: 12 });
    await page.mouse.up();
    report.actions.push({ ms: stamp(), action: 'rotate', dx: 115, dy: 24 });
    await page.waitForTimeout(350);
    await frame('rotated');
  }
  async function pauseAndResume(label) {
    if (!await click(label + '-pause', pause)) { report.missing.push(label + '-pause'); return; }
    await frame(label + '-pause');
    await page.waitForTimeout(1000);
    await frame(label + '-hold');
    if (label === 'play') await rotate();
    if (!await click(label + '-resume', resume)) report.missing.push(label + '-resume');
  }
  await frame('initial');
  if (!await click('start', start)) throw Error('Visible start control unavailable');
  for (const [run, key] of [['up', 'ArrowUp'], ['down', 'ArrowDown']]) {
    if (run === 'down') {
      if (!await click('reset', /заново|нов[а-яё]* (игр|проход)|сначала|рестарт|сброс/iu))
        throw Error('Visible restart control unavailable');
      await frame('reset');
      await click('start again', start); // Some games restart immediately.
    }
    await page.waitForTimeout(850);
    report.actions.push({ ms: stamp(), action: 'keydown', key });
    await page.keyboard.down(key);
    await page.waitForTimeout(1260);
    await page.keyboard.up(key);
    report.actions.push({ ms: stamp(), action: 'keyup', key });
    await frame(run + '-steered');
    if (run === 'up') await pauseAndResume('play');
    await page.waitForTimeout(3100);
    await frame(run + '-middle');
    await page.waitForTimeout(9200);
    await frame(run + '-finish');
    if (second && await click(run + '-replay', /повтор|реплей/iu)) {
      await page.waitForTimeout(2800);
      await frame(run + '-replay');
      if (run === 'up') await pauseAndResume('replay');
      await page.waitForTimeout(11500);
      await frame(run + '-replay-finish');
    } else if (second) report.missing.push(run + '-replay');
  }
}

if (require.main === module) runReview(play, { origin: 'https://game.invalid/' });
