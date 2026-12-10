'use strict';
const { chromium } = require('playwright');
const { spawn } = require('node:child_process');
const net = require('node:net');
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

async function freePort() {
  const listener = net.createServer();
  await new Promise((resolve, reject) => listener.once('error', reject).listen(0, '127.0.0.1', resolve));
  const port = listener.address().port;
  await new Promise(resolve => listener.close(resolve));
  return port;
}

async function run() {
  const port = await freePort();
  const server = spawn('dotnet', ['demo/RNAssistant.MockDemo/bin/Debug/net8.0/RNAssistant.MockDemo.dll',
    '--live', '--port', String(port), '--data-root', process.argv[2]], { stdio: ['ignore', 'pipe', 'inherit'] });
  let browser;
  try {
    await new Promise((resolve, reject) => {
      const timeout = setTimeout(() => reject(Error('MockDemo startup timed out')), 15000);
      timeout.unref();
      server.once('error', reject);
      server.once('exit', code => reject(Error('MockDemo exited ' + code)));
      server.stdout.on('data', data => {
        if (String(data).includes('URL:')) {
          clearTimeout(timeout);
          resolve();
        }
      });
    });
    browser = await chromium.launch({ executablePath: process.env.BROWSER_EXECUTABLE || undefined });
    const page = await browser.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.setDefaultTimeout(15000);
    await page.goto('http://127.0.0.1:' + port + '/');
    const panel = page.locator('.conversation-panel:visible');
    try {
      await panel.locator('[data-chat-node=chatInput]').fill('Вычисли 173 + 246. Ответь только числом.');
      await panel.locator('[data-chat-node=sendButton]').click();
      const answer = panel.locator('[data-chat-node=messages]').getByText('419', { exact: true });
      await answer.waitFor({ timeout: 35000 });
      // Reload only after the terminal run has reached the composer and its
      // separate follow-up request has finished.
      await panel.locator('[data-chat-node=chatFollowUpText]').waitFor({ timeout: 20000 });
      await page.reload();
      await answer.waitFor();
      assert.deepEqual(errors, []);
      const log = fs.readFileSync(path.join(process.argv[2], 'logs', 'rnassistant.log'), 'utf8');
      assert.doesNotMatch(log, /\[ERROR\]/);
    } catch (error) {
      console.error(errors, (await page.locator('body').innerText()).slice(0, 1200));
      throw error;
    }
    console.log('PASS Office chat through MockDemo and reload');
  } finally {
    server.kill();
    if (browser) await browser.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
