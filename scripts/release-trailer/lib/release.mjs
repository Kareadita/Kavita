import { existsSync } from 'node:fs';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const engineDir = path.dirname(path.dirname(fileURLToPath(import.meta.url)));

// --name value pairs become flags, a --flag with no value is true, everything else is positional
export function parseArgs(list) {
  const flags = {};
  const positional = [];
  for (let i = 0; i < list.length; i++) {
    if (!list[i].startsWith('--')) {
      positional.push(list[i]);
      continue;
    }
    const key = list[i].slice(2);
    const next = list[i + 1];
    if (next === undefined || next.startsWith('--')) {
      flags[key] = true;
    } else {
      flags[key] = next;
      i++;
    }
  }
  return { flags, positional };
}

export async function loadConfig() {
  const file = path.join(engineDir, 'config.json');
  if (!existsSync(file)) throw new Error(`Copy config.example.json to ${file} and fill it in`);
  const raw = JSON.parse(await readFile(file, 'utf8'));
  if (!raw.outRoot) throw new Error('config.json needs outRoot, the folder each release\'s output goes under');

  const exe = process.platform === 'win32' ? '.exe' : '';
  const ffmpeg = raw.ffmpeg ?? 'ffmpeg';
  return {
    kavitaRoot: raw.kavitaRoot ?? path.resolve(engineDir, '../..'),
    ffmpeg,
    ffprobe: raw.ffprobe ?? (raw.ffmpeg ? path.join(path.dirname(raw.ffmpeg), `ffprobe${exe}`) : 'ffprobe'),
    outRoot: raw.outRoot,
    fps: raw.fps ?? 60,
    // KAVITA_URL points a run at another Kavita UI, like the Angular dev server on 4200
    kavitaUrl: process.env.KAVITA_URL ?? raw.kavitaUrl ?? 'http://localhost:5000',
    otherUsers: raw.privacy?.otherUsers ?? [],
  };
}

export async function loadRelease(dir, config) {
  if (!dir || dir === true) throw new Error('--release <folder> is required: the folder holding release.json');
  const releaseDir = path.resolve(dir);
  const metaFile = path.join(releaseDir, 'release.json');
  if (!existsSync(metaFile)) throw new Error(`No release.json in ${releaseDir}`);
  const meta = JSON.parse(await readFile(metaFile, 'utf8'));
  if (!meta.version) throw new Error(`${metaFile} needs a version, like "0.9.2"`);

  return {
    dir: releaseDir,
    version: meta.version,
    outDir: meta.outDir ?? path.join(config.outRoot, `kavita-trailer-${meta.version}`),
  };
}

export async function setup(argv = process.argv.slice(2)) {
  const args = parseArgs(argv);
  const config = await loadConfig();
  const release = await loadRelease(args.flags.release, config);
  return { args, config, release };
}

// A login lives in one origin's localStorage, so each origin gets its own file
export function authPath(release, kavitaUrl, account) {
  const port = new URL(kavitaUrl).port || '80';
  return path.join(release.outDir, 'auth', `${account}@${port}.json`);
}
