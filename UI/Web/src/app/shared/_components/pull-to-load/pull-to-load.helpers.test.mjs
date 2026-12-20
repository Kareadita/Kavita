import assert from 'node:assert/strict';
import {mkdtempSync, readFileSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {dirname, join} from 'node:path';
import {fileURLToPath, pathToFileURL} from 'node:url';
import {spawnSync} from 'node:child_process';
import test from 'node:test';

const here = dirname(fileURLToPath(import.meta.url));
const helpersTs = join(here, 'pull-to-load.helpers.ts');

function compileHelpers() {
  const outDir = mkdtempSync(join(tmpdir(), 'pull-to-load-helpers-'));
  const tsc = join(here, '../../../../../node_modules/typescript/bin/tsc');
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

  return pathToFileURL(join(outDir, 'pull-to-load.helpers.js')).href;
}

const helpers = await import(compileHelpers());

test('short chapters with no overflow cannot scroll in either direction', () => {
  const metrics = {scrollTop: 0, clientHeight: 800, scrollHeight: 800};
  assert.equal(helpers.hasOverflow(metrics), false);
  assert.equal(helpers.canScrollInDirection(metrics, 120), false);
  assert.equal(helpers.canScrollInDirection(metrics, -120), false);
});

test('tall chapters can scroll until the matching boundary', () => {
  const top = {scrollTop: 0, clientHeight: 800, scrollHeight: 2400};
  const middle = {scrollTop: 600, clientHeight: 800, scrollHeight: 2400};
  const bottom = {scrollTop: 1600, clientHeight: 800, scrollHeight: 2400};

  assert.equal(helpers.canScrollInDirection(top, 120), true);
  assert.equal(helpers.canScrollInDirection(top, -120), false);
  assert.equal(helpers.canScrollInDirection(middle, 120), true);
  assert.equal(helpers.canScrollInDirection(middle, -120), true);
  assert.equal(helpers.canScrollInDirection(bottom, 120), false);
  assert.equal(helpers.canScrollInDirection(bottom, -120), true);
});

test('wheel delta modes convert to pixels', () => {
  assert.equal(helpers.wheelDeltaPixels(3, 0, 800), 3);
  assert.equal(helpers.wheelDeltaPixels(3, 1, 800), 48);
  assert.equal(helpers.wheelDeltaPixels(1, 2, 800), 800);
});

test('pull direction matches the chapter cap that should receive the input', () => {
  assert.equal(helpers.pullDirectionMatches('up', 80), true);
  assert.equal(helpers.pullDirectionMatches('up', -80), false);
  assert.equal(helpers.pullDirectionMatches('down', -80), true);
  assert.equal(helpers.pullDirectionMatches('down', 80), false);
});

test('arrow and page keys produce signed pull deltas', () => {
  assert.equal(helpers.keyDeltaPixels('ArrowDown', 800), 40);
  assert.equal(helpers.keyDeltaPixels('ArrowUp', 800), -40);
  assert.ok(helpers.keyDeltaPixels('PageDown', 800) > 0);
  assert.ok(helpers.keyDeltaPixels('PageUp', 800) < 0);
  assert.equal(helpers.keyDeltaPixels('ArrowLeft', 800), 0);
});

test('helpers source stays free of Angular imports so the regression tests can compile it alone', () => {
  const source = readFileSync(helpersTs, 'utf8');
  assert.equal(source.includes('@angular'), false);
  writeFileSync(join(tmpdir(), 'pull-to-load-helpers-source-check.txt'), 'ok');
});
