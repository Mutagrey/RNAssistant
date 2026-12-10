'use strict';

const fs = require('node:fs/promises');
const path = require('node:path');
const { execFile, execFileSync } = require('node:child_process');
const execFileAsync = require('node:util').promisify(execFile);
const { setTimeout: delay } = require('node:timers/promises');

// Capture the actual viewport, including time spent waiting for the provider.
// Keep the source frames and their monotonic timings if the encoder fails.
async function startRecording(page, root) {
  const directory = path.join(root, 'capture');
  await fs.mkdir(directory);
  execFileSync('ffmpeg', ['-version'], { stdio: 'ignore' });
  const frames = [];
  let stopped = false;
  let failure;

  async function capture() {
    const time = performance.now();
    const name = String(frames.length).padStart(6, '0') + '.jpg';
    await page.screenshot({ path: path.join(directory, name), quality: 92, timeout: 5000 });
    frames.push({ name, time });
  }

  async function sample() {
    while (!stopped) {
      await delay(180);
      if (!stopped) await capture();
    }
  }

  await capture();
  await fs.writeFile(path.join(directory, 'start.json'), JSON.stringify({
    epochMs: performance.timeOrigin + frames[0].time
  }));
  const pending = sample().catch(error => { failure = error; });
  await delay(1500);
  return async function finish() {
    if (stopped) return;
    stopped = true;
    await pending;
    if (failure) throw failure;
    await capture();
    const lines = [];
    frames.forEach(({ name, time }, index) => {
      const next = frames[index + 1];
      const seconds = next ? (next.time - time) / 1000 : 2;
      lines.push("file '" + name + "'", 'duration ' + seconds.toFixed(4));
    });
    lines.push("file '" + frames.at(-1).name + "'");
    await fs.writeFile(path.join(directory, 'frames.txt'), lines.join('\n') + '\n');
    await execFileAsync('ffmpeg', ['-nostdin', '-loglevel', 'error', '-f', 'concat', '-i', 'frames.txt',
      '-vf', 'fps=25,scale=in_range=full:out_range=limited', '-color_range', 'tv',
      '-c:v', 'libx264', '-preset', 'veryfast', '-crf', '18',
      '-pix_fmt', 'yuv420p', '-movflags', '+faststart', '../run.mp4'], { cwd: directory });
  };
}

module.exports = { startRecording };
