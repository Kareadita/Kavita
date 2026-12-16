import { execFileSync } from 'node:child_process';
import { mkdir, readFile, stat } from 'node:fs/promises';
import path from 'node:path';
import { setup } from './lib/release.mjs';

// 10 MB = GitHub's video attachment cap on a free plan, also Discord's free upload cap
const SIZE_LIMIT = 10 * 1000 * 1000;

const { args, config, release } = await setup();
const name = args.positional[0];
if (!name) throw new Error('Usage: node export.mjs --release <folder> <frames name>');

const frames = path.join(release.outDir, 'frames', name);
const { frames: count, fps } = JSON.parse(await readFile(path.join(frames, 'frames.json'), 'utf8'));
const seconds = count / fps;
const out = path.join(release.outDir, 'export');
await mkdir(out, { recursive: true });
const file = path.join(out, `kavita-${release.version}-trailer.mp4`);

execFileSync(config.ffmpeg, [
  '-y', '-loglevel', 'error',
  '-framerate', String(fps), '-i', path.join(frames, 'f%05d.png'),
  '-c:v', 'libx264', '-preset', 'veryslow', '-tune', 'animation', '-crf', '18',
  '-pix_fmt', 'yuv420p', '-movflags', '+faststart', '-an',
  file,
], { stdio: 'inherit' });

const probe = JSON.parse(execFileSync(config.ffprobe, ['-v', 'error', '-select_streams', 'v:0',
  '-show_entries', 'stream=width,height,r_frame_rate,codec_name:format=duration', '-of', 'json', file]).toString());
const s = probe.streams[0];
const size = (await stat(file)).size;
const duration = Number(probe.format.duration);
const ok = s.width === 1920 && s.height === 1080 && s.codec_name === 'h264' && s.r_frame_rate === `${fps}/1`
  && Math.abs(duration - seconds) < 0.1 && size < SIZE_LIMIT;
console.log(`${ok ? 'PASS' : 'FAIL'}  ${path.basename(file)}: ${s.width}x${s.height} ${s.codec_name} ${s.r_frame_rate} fps, ${duration.toFixed(2)} s, ${(size / 1e6).toFixed(2)} MB (limit ${SIZE_LIMIT / 1e6} MB)`);
console.log(file);
if (!ok) process.exitCode = 1;
