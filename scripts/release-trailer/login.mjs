import { mkdir } from 'node:fs/promises';
import path from 'node:path';
import { chromium } from 'playwright';
import { authPath, setup } from './lib/release.mjs';

const { args, config, release } = await setup();
const account = args.positional[0];
if (!account) throw new Error('Usage: node login.mjs --release <folder> <account> [--interactive]   (without --interactive, set KAVITA_PASSWORD)');

const statePath = authPath(release, config.kavitaUrl, account);
await mkdir(path.dirname(statePath), { recursive: true });

if (args.flags.interactive) {
  const browser = await chromium.launch({ headless: false });
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  await page.goto(`${config.kavitaUrl}/login`);
  console.log(`Sign in as ${account} in the browser window`);
  await page.waitForURL(url => !url.pathname.startsWith('/login'), { timeout: 5 * 60_000 });
  await page.waitForTimeout(1500);
  await page.context().storageState({ path: statePath });
  await browser.close();
} else {
  const password = process.env.KAVITA_PASSWORD;
  if (!password) throw new Error('Set KAVITA_PASSWORD, or pass --interactive to sign in by hand');
  const res = await fetch(`${config.kavitaUrl}/api/account/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ username: account, password }),
  });
  if (!res.ok) throw new Error(`Login failed: ${res.status}`);
  const user = await res.json();

  const browser = await chromium.launch();
  const page = await browser.newPage();
  await page.goto(`${config.kavitaUrl}/login`);
  await page.evaluate(u => localStorage.setItem('kavita-user', JSON.stringify(u)), user);
  await page.context().storageState({ path: statePath });
  await browser.close();
}
console.log(`Saved ${statePath}`);
