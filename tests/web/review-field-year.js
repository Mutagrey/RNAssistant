'use strict';

const fs = require('node:fs');
const path = require('node:path');
const { runReview } = require('./record-visual-review');

// Each frozen HTML has its own visible controls. The evaluator maps the common
// actions to those controls and keeps the mapping beside the recording.
async function inspect({ page, report, frame, stamp, out, turn }) {
  const route = JSON.parse(fs.readFileSync(path.join(turn, 'public-route.json'), 'utf8'));
  if (route.sha256 !== report.sha256) throw Error('Control map belongs to a different revision');
  fs.copyFileSync(path.join(turn, 'public-route.json'), path.join(out, 'public-route.json'));
  for (const step of route.steps) {
    if (!/^[a-z0-9-]+$/.test(step.name)) throw Error('Expected a screenshot name');
    for (const action of step.actions) {
      try {
        if (action.waitMs !== undefined) {
          await page.waitForTimeout(action.waitMs);
        } else {
          const target = page.locator(action.selector);
          if (action.checked !== undefined) await target.setChecked(action.checked);
          else if (action.option !== undefined) await target.selectOption({ value: String(action.option) });
          else if (action.keys) {
            for (const key of action.keys) await target.press(key);
          }
          else if (action.scroll) await target.scrollIntoViewIfNeeded();
          else if (action.hover) await target.hover();
          else await target.click(action.position ? { position: action.position } : {});
        }
        report.actions.push({ step: step.name, ms: stamp(), ...action });
      } catch (error) {
        report.missing.push(step.name + ': ' + error.message.split('\n')[0]);
        break;
      }
    }
    await page.waitForTimeout(300);
    await frame(step.name);
  }
}

runReview(inspect, { origin: 'https://field.test/index.html' });
