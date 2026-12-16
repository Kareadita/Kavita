import { mkdir, rm, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { authPath, setup } from './lib/release.mjs';

const { args, config, release } = await setup();
const shotId = args.positional[0];
if (!shotId) throw new Error('Usage: node capture.mjs --release <folder> <shot>, like s03 for <folder>/shots/s03.mjs');

const { default: shot } = await import(pathToFileURL(path.join(release.dir, 'shots', `${shotId}.mjs`)));
const outDir = path.join(release.outDir, 'captures', shotId);
await rm(outDir, { recursive: true, force: true });
await mkdir(outDir, { recursive: true });

const EMAIL = /[\w.+-]+@[\w-]+\.[\w.]+/;
// Each entry is a regex source, so a family of test accounts can be one entry, like "polish-[\\w-]+"
const otherUsers = config.otherUsers.length ? new RegExp(`\\b(${config.otherUsers.join('|')})\\b`) : null;

const browser = await chromium.launch();
const context = await browser.newContext({
  viewport: { width: 1920, height: 1080 },
  deviceScaleFactor: 2,
  storageState: authPath(release, config.kavitaUrl, shot.account),
});
const page = await context.newPage();
let index = 0;

const ctx = {
  page,
  release,
  async goto(url) {
    await page.goto(config.kavitaUrl + url);
    await page.waitForLoadState('networkidle');
    if (new URL(page.url()).pathname.startsWith('/login')) throw new Error(`Not logged in as ${shot.account}, run login.mjs`);
  },
  async api(route, body, method = 'POST') {
    const token = await page.evaluate(() => JSON.parse(localStorage.getItem('kavita-user') ?? '{}').token);
    const res = await page.request.fetch(`${config.kavitaUrl}/api/${route}`, {
      method,
      headers: { Authorization: `Bearer ${token}` },
      data: body,
    });
    if (!res.ok()) throw new Error(`${method} ${route} failed: ${res.status()}`);
    const text = await res.text();
    return text ? JSON.parse(text) : null;
  },
  async saveJson(name, data) {
    await writeFile(path.join(outDir, `${name}.json`), JSON.stringify(data, null, 2));
    console.log(`Saved ${name}.json`);
  },
  async settle(ms = 800) {
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(ms);
  },
  // scope: privacy-scan only this element, for shots clipped to it (an admin's own name is in the nav bar)
  async snap(name, { scope, ...options } = {}) {
    const text = await page.evaluate(selector => document.querySelector(selector ?? 'body').innerText, scope);
    const leak = text.match(EMAIL) ?? (otherUsers && text.match(otherUsers));
    if (leak) throw new Error(`Privacy scan failed on ${name}: "${leak[0]}"`);

    const file = path.join(outDir, `${String(index++).padStart(2, '0')}-${name}.png`);
    const png = await page.screenshot({ path: file, ...options });
    const width = png.readUInt32BE(16);
    const height = png.readUInt32BE(20);
    if (!options.clip && (width !== 3840 || height !== 2160)) throw new Error(`${name} is ${width}x${height}, not 3840x2160`);
    console.log(`PASS  ${path.basename(file)} ${width}x${height}`);
  },
};

try {
  await shot.run(ctx);
  await writeFile(path.join(outDir, 'scene.json'), JSON.stringify({ shot: shotId, account: shot.account, stills: index }));
} finally {
  await browser.close();
}
