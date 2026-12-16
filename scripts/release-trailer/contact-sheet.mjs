import { readdir, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { setup } from './lib/release.mjs';

const { args, release } = await setup();
const shotId = args.positional[0];
if (!shotId) throw new Error('Usage: node contact-sheet.mjs --release <folder> <shot>');

const captures = path.join(release.outDir, 'captures');
const dir = path.join(captures, shotId);
const stills = (await readdir(dir)).filter(f => f.endsWith('.png')).sort();
const columns = stills.length > 4 ? 4 : stills.length;

const html = `<!doctype html><html><body style="margin:0;background:#111;color:#eee;font:16px sans-serif">
<div style="display:grid;grid-template-columns:repeat(${columns},1fr);gap:8px;padding:8px">
${stills.map(f => `<figure style="margin:0"><img src="${pathToFileURL(path.join(dir, f))}" style="width:100%;display:block">
<figcaption style="padding:4px 0">${f}</figcaption></figure>`).join('')}
</div></body></html>`;
const htmlPath = path.join(captures, `${shotId}-sheet.html`);
await writeFile(htmlPath, html);

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
await page.goto(pathToFileURL(htmlPath).href);
await page.waitForLoadState('load');
const out = path.join(captures, `${shotId}-sheet.png`);
await page.screenshot({ path: out, fullPage: true });
await browser.close();
console.log(out);
