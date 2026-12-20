import assert from 'node:assert/strict';
import {createServer} from 'node:http';
import {mkdtempSync, readFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {dirname, join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {spawn, spawnSync} from 'node:child_process';
import test from 'node:test';
const here = dirname(fileURLToPath(import.meta.url));
const webRoot = join(here, '../../../../../');
const helpersTs = join(here, 'pull-to-load.helpers.ts');

function compileHelpers() {
  const outDir = mkdtempSync(join(tmpdir(), 'pull-to-load-browser-'));
  const tsc = join(webRoot, 'node_modules/typescript/bin/tsc');
  const result = spawnSync(process.execPath, [
    tsc,
    helpersTs,
    '--target', 'ES2022',
    '--module', 'ES2022',
    '--moduleResolution', 'bundler',
    '--skipLibCheck',
    '--ignoreConfig',
    '--outDir', outDir,
  ], {encoding: 'utf8'});
  if (result.status !== 0) {
    throw new Error(`Failed to compile pull-to-load helpers:\n${result.stdout}\n${result.stderr}`);
  }
  return readFileSync(join(outDir, 'pull-to-load.helpers.js'), 'utf8');
}

function fixtureHtml(helpersJs, {tall}) {
  const pageHeight = tall ? 2400 : 180;
  return `<!DOCTYPE html>
<html>
<head>
  <meta charset="utf-8" />
  <style>
    html, body { margin: 0; height: 100%; overflow-y: auto; }
    .strip { height: 20px; background: #444; color: #fff; }
    .page { height: ${pageHeight}px; background: #222; color: #fff; }
  </style>
</head>
<body>
  <div class="strip" id="prev-strip">prev</div>
  <div class="page" id="page">chapter</div>
  <div class="strip" id="next-strip">next</div>
  <script type="module">
    ${helpersJs}

    const ARM_DELAY_MS = 100;
    const ARMED_HEIGHT_PX = 300;

    function metrics() {
      const doc = document.documentElement;
      const body = document.body;
      return {
        scrollTop: doc.scrollTop || body.scrollTop,
        clientHeight: doc.clientHeight || body.clientHeight,
        scrollHeight: Math.max(doc.scrollHeight, body.scrollHeight),
      };
    }

    function createPull(direction, stripId) {
      const state = {value: 'idle', pullPx: 0, armTimer: null, triggered: 0};
      const strip = document.getElementById(stripId);

      function inRange() {
        const rect = strip.getBoundingClientRect();
        return rect.height > 0 && rect.bottom >= 0 && rect.top <= window.innerHeight;
      }

      function armSoon() {
        if (state.armTimer !== null || state.value !== 'idle') return;
        state.armTimer = setTimeout(() => {
          state.armTimer = null;
          if (!inRange()) return;
          state.value = 'armed';
          state.pullPx = 0;
          strip.style.height = ARMED_HEIGHT_PX + 'px';
        }, ARM_DELAY_MS);
      }

      function handle(deltaY) {
        if (state.value === 'triggered' || deltaY === 0) return false;
        if (!pullDirectionMatches(direction, deltaY) && state.value !== 'armed') return false;
        if (!inRange()) return false;

        const current = metrics();
        const pullingFurther = pullDirectionMatches(direction, deltaY);
        if (pullingFurther && canScrollInDirection(current, deltaY)) return false;

        if (!pullingFurther) {
          if (state.value === 'armed' && !canScrollInDirection(current, deltaY)) {
            state.pullPx = Math.max(0, state.pullPx - Math.abs(deltaY));
            if (state.pullPx === 0) {
              state.value = 'idle';
              strip.style.height = '20px';
            }
            return true;
          }
          return false;
        }

        if (state.value === 'idle') {
          armSoon();
          return true;
        }

        if (state.value === 'armed') {
          if (hasOverflow(metrics()) && canScrollInDirection(metrics(), deltaY)) return false;
          state.pullPx += Math.abs(deltaY);
          if (state.pullPx >= ARMED_HEIGHT_PX) {
            state.value = 'triggered';
            state.triggered += 1;
          }
          return true;
        }
        return false;
      }

      return {handle, state};
    }

    const prev = createPull('down', 'prev-strip');
    const next = createPull('up', 'next-strip');

    function onDelta(deltaY) {
      next.handle(deltaY);
      prev.handle(deltaY);
    }

    document.body.addEventListener('wheel', (event) => {
      const deltaY = wheelDeltaPixels(event.deltaY, event.deltaMode, window.innerHeight);
      const nextConsumed = next.handle(deltaY);
      const prevConsumed = prev.handle(deltaY);
      if (nextConsumed || prevConsumed) event.preventDefault();
    }, {passive: false});

    document.addEventListener('keydown', (event) => {
      const deltaY = keyDeltaPixels(event.key, window.innerHeight);
      if (!deltaY) return;
      const nextConsumed = next.handle(deltaY);
      const prevConsumed = prev.handle(deltaY);
      if (nextConsumed || prevConsumed) event.preventDefault();
    });

    window.__reader = {
      metrics,
      nextCount: () => next.state.triggered,
      prevCount: () => prev.state.triggered,
      nextState: () => next.state.value,
      prevState: () => prev.state.value,
      onDelta,
    };
  </script>
</body>
</html>`;
}

function getJson(url) {
  return fetch(url).then(async (res) => {
    if (!res.ok) throw new Error(`${url} -> ${res.status}`);
    return res.json();
  });
}

async function waitForChrome(port) {
  for (let i = 0; i < 40; i++) {
    try {
      return await getJson(`http://127.0.0.1:${port}/json/version`);
    } catch {
      await new Promise((r) => setTimeout(r, 150));
    }
  }
  throw new Error('Chrome debugging port did not come up');
}

class CdpPage {
  constructor(ws) {
    this.ws = ws;
    this.id = 0;
    this.pending = new Map();
    this.sessionId = null;
    ws.addEventListener('message', (event) => {
      const msg = JSON.parse(event.data);
      if (msg.id && this.pending.has(msg.id)) {
        this.pending.get(msg.id)(msg);
        this.pending.delete(msg.id);
      }
    });
  }

  send(method, params = {}, sessionId = this.sessionId) {
    const id = ++this.id;
    const payload = {id, method, params};
    if (sessionId) payload.sessionId = sessionId;
    this.ws.send(JSON.stringify(payload));
    return new Promise((resolve) => this.pending.set(id, resolve));
  }

  async evaluate(expression) {
    const result = await this.send('Runtime.evaluate', {expression, returnByValue: true, awaitPromise: true});
    if (result.result?.exceptionDetails) {
      throw new Error(result.result.exceptionDetails.text || 'evaluate failed');
    }
    return result.result?.result?.value;
  }
}

async function withPage(html, run) {
  const server = createServer((_, res) => {
    res.writeHead(200, {'content-type': 'text/html; charset=utf-8'});
    res.end(html);
  });
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const {port: pagePort} = server.address();

  const debugPort = 9333 + Math.floor(Math.random() * 200);
  const chrome = spawn('google-chrome', [
    '--headless=new',
    '--disable-gpu',
    '--no-sandbox',
    `--user-data-dir=${mkdtempSync(join(tmpdir(), 'kavita-chrome-'))}`,
    `--remote-debugging-port=${debugPort}`,
    '--window-size=1280,900',
    'about:blank',
  ], {stdio: 'ignore'});

  try {
    const version = await waitForChrome(debugPort);
    const ws = new WebSocket(version.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => {
      ws.addEventListener('open', resolve);
      ws.addEventListener('error', reject);
    });
    const page = new CdpPage(ws);
    const created = await page.send('Target.createTarget', {url: `http://127.0.0.1:${pagePort}/`}, null);
    const attached = await page.send('Target.attachToTarget', {targetId: created.result.targetId, flatten: true}, null);
    page.sessionId = attached.result.sessionId;
    await page.send('Page.enable');
    await page.send('Runtime.enable');
    await new Promise((r) => setTimeout(r, 250));
    await run(page);
    ws.close();
  } finally {
    chrome.kill('SIGKILL');
    server.close();
  }
}

async function wheel(page, deltaY, times) {
  await page.send('Input.dispatchMouseEvent', {type: 'mouseMoved', x: 120, y: 120});
  for (let i = 0; i < times; i++) {
    await page.send('Input.dispatchMouseEvent', {type: 'mouseWheel', x: 120, y: 120, deltaX: 0, deltaY});
  }
}

async function key(page, keyName, times) {
  for (let i = 0; i < times; i++) {
    await page.send('Input.dispatchKeyEvent', {type: 'keyDown', key: keyName, windowsVirtualKeyCode: keyName === 'ArrowDown' ? 40 : 38});
    await page.send('Input.dispatchKeyEvent', {type: 'keyUp', key: keyName, windowsVirtualKeyCode: keyName === 'ArrowDown' ? 40 : 38});
  }
}

const helpersJs = compileHelpers();

test('short webtoon with no scrollbar can pull to the next chapter', async () => {
  await withPage(fixtureHtml(helpersJs, {tall: false}), async (page) => {
    const metrics = JSON.parse(await page.evaluate('JSON.stringify(window.__reader.metrics())'));
    assert.equal(metrics.scrollHeight <= metrics.clientHeight + 1, true);

    await wheel(page, 120, 1);
    await new Promise((r) => setTimeout(r, 150));
    assert.equal(await page.evaluate('window.__reader.nextCount()'), 0);

    await wheel(page, 120, 4);
    await new Promise((r) => setTimeout(r, 100));
    assert.equal(await page.evaluate('window.__reader.nextCount()'), 1);
    assert.equal(await page.evaluate('window.__reader.prevCount()'), 0);
  });
});

test('short webtoon with no scrollbar can pull to the previous chapter', async () => {
  await withPage(fixtureHtml(helpersJs, {tall: false}), async (page) => {
    await wheel(page, -120, 1);
    await new Promise((r) => setTimeout(r, 150));
    assert.equal(await page.evaluate('window.__reader.prevCount()'), 0);

    await wheel(page, -120, 4);
    await new Promise((r) => setTimeout(r, 100));
    assert.equal(await page.evaluate('window.__reader.prevCount()'), 1);
    assert.equal(await page.evaluate('window.__reader.nextCount()'), 0);
  });
});

test('short webtoon arrow keys can reach next and previous chapters', async () => {
  await withPage(fixtureHtml(helpersJs, {tall: false}), async (page) => {
    await key(page, 'ArrowDown', 1);
    await new Promise((r) => setTimeout(r, 150));
    await key(page, 'ArrowDown', 8);
    await new Promise((r) => setTimeout(r, 50));
    assert.equal(await page.evaluate('window.__reader.nextCount()'), 1);
  });

  await withPage(fixtureHtml(helpersJs, {tall: false}), async (page) => {
    await key(page, 'ArrowUp', 1);
    await new Promise((r) => setTimeout(r, 150));
    await key(page, 'ArrowUp', 8);
    await new Promise((r) => setTimeout(r, 50));
    assert.equal(await page.evaluate('window.__reader.prevCount()'), 1);
  });
});

test('tall chapters ignore mid-scroll wheel input for chapter changes', async () => {
  await withPage(fixtureHtml(helpersJs, {tall: true}), async (page) => {
    const metrics = JSON.parse(await page.evaluate('JSON.stringify(window.__reader.metrics())'));
    assert.equal(metrics.scrollHeight > metrics.clientHeight + 1, true);

    await page.evaluate('window.scrollTo(0, 400)');
    await wheel(page, 120, 6);
    await wheel(page, -120, 6);
    await new Promise((r) => setTimeout(r, 150));
    assert.equal(await page.evaluate('window.__reader.nextCount()'), 0);
    assert.equal(await page.evaluate('window.__reader.prevCount()'), 0);
  });
});
