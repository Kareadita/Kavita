import { createServer } from 'node:http';
import { createHash } from 'node:crypto';
import { readFile, mkdir, rm, writeFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { chromium } from 'playwright';
import { engineDir, setup } from './lib/release.mjs';

const { args, config, release } = await setup();

const mounts = {
  '/kavita/fonts/': path.join(config.kavitaRoot, 'UI/Web/src/assets/fonts'),
  '/kavita/images/': path.join(config.kavitaRoot, 'UI/Web/src/assets/images'),
  '/covers/': path.join(config.kavitaRoot, 'Kavita.Server/config/covers'),
  '/captures/': path.join(release.outDir, 'captures'),
  '/out/': release.outDir,
  '/release/': release.dir,
  '/': path.join(engineDir, 'page'),
};
const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.woff2': 'font/woff2',
  '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.jpg': 'image/jpeg', '.json': 'application/json' };

const server = createServer(async (req, res) => {
  const url = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  const prefix = Object.keys(mounts).find(p => url.startsWith(p));
  const root = mounts[prefix];
  const file = path.resolve(root, '.' + url.slice(prefix.length - 1).replace(/\/$/, '/index.html'));
  if (!file.startsWith(path.resolve(root)) || !existsSync(file)) {
    res.writeHead(404).end();
    return;
  }
  res.writeHead(200, { 'Content-Type': types[path.extname(file)] ?? 'application/octet-stream' });
  res.end(await readFile(file));
});
await new Promise(r => server.listen(0, '127.0.0.1', r));
const base = `http://127.0.0.1:${server.address().port}`;

const browser = await chromium.launch();
try {
  if (args.flags.check) {
    await runChecks();
  } else {
    await renderFrames(args.flags.name, args.flags.ranges);
  }
} finally {
  await browser.close();
  server.close();
}

async function openPage(query = '') {
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.goto(`${base}/index.html${query}`);
  try {
    await page.evaluate(() => window.ready);
  } catch (e) {
    throw new Error(`The page did not boot: ${errors[0] ?? e.message}`);
  }
  const faces = await page.evaluate(async () => (await document.fonts.load('700 64px Spartan')).length);
  if (faces === 0) throw new Error('Spartan did not load');
  return page;
}

async function renderFrames(name, rangesText) {
  if (!name || name === true) throw new Error('--name is required, like --name draft-1');
  const dir = path.join(release.outDir, 'frames', name);
  await rm(dir, { recursive: true, force: true });
  await mkdir(dir, { recursive: true });

  const page = await openPage();
  const { seconds } = await page.evaluate(() => window.trailerInfo);
  const ranges = rangesText && rangesText !== true ? parseRanges(rangesText) : [[0, seconds]];
  let index = 0;
  for (const [from, to] of ranges) {
    const count = Math.round((to - from) * config.fps);
    for (let i = 0; i < count; i++) {
      await page.evaluate(t => window.renderAt(t), from + i / config.fps);
      await page.screenshot({ path: path.join(dir, `f${String(index).padStart(5, '0')}.png`) });
      index++;
    }
    console.log(`${from}-${to} s: ${count} frames`);
  }
  await writeFile(path.join(dir, 'frames.json'), JSON.stringify({ ranges, fps: config.fps, frames: index }));
  console.log(`${index} frames in ${dir}`);
}

async function runChecks() {
  let broken = false;
  try {
    const page = await openPage('?font=missing');
    await page.close();
  } catch {
    broken = true;
  }
  report('Font check fails when the @font-face URL is broken', broken);

  const page = await openPage();
  const { seconds, spans, checks } = await page.evaluate(() => window.trailerInfo);
  const frames = Math.round(seconds * config.fps);
  const gaps = [];
  for (let i = 0; i < frames; i++) {
    const t = i / config.fps;
    const active = spans.filter(s => t >= s.start && t < s.start + s.duration).length;
    if (active !== 1) {
      gaps.push(`${t.toFixed(2)} s (${active} scenes)`);
    }
  }
  report(`Every frame from 0 to ${seconds} s has exactly one scene${gaps.length ? `, first bad: ${gaps[0]}, ${gaps.length} frames` : ''}`, gaps.length === 0);

  for (const label of checks.labels ?? []) {
    await page.evaluate(t => window.renderAt(t), label.at);
    const heights = await page.evaluate(selector => [...document.querySelectorAll(selector)]
      .filter(el => el.getClientRects().length > 0)
      .map(el => Math.round(el.getBoundingClientRect().height)), label.selector);
    report(`${label.name}: ${label.count} at least ${label.minHeight} px tall at ${label.at} s (found ${heights.length}: ${heights.join(', ') || 'none'})`,
      heights.length === label.count && heights.every(h => h >= label.minHeight));
  }
  await page.close();

  const times = checks.determinism ?? spans.map(s => s.start + s.duration / 2);
  for (const t of times) {
    const hashes = [];
    for (let i = 0; i < 2; i++) {
      const fresh = await openPage();
      await fresh.evaluate(at => window.renderAt(at), t);
      hashes.push(createHash('sha256').update(await fresh.screenshot()).digest('hex'));
      await fresh.close();
    }
    report(`Frame at ${t.toFixed(2)} s is the same in two fresh pages (${hashes[0].slice(0, 12)})`, hashes[0] === hashes[1]);
  }
}

function report(label, ok) {
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${label}`);
  if (!ok) process.exitCode = 1;
}

function parseRanges(text) {
  return text.split(',').map(r => r.split('-').map(Number));
}
