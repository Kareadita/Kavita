import { execFileSync } from 'node:child_process';
import { readFile, mkdir } from 'node:fs/promises';
import path from 'node:path';
import { setup } from './lib/release.mjs';

// A quick review copy of rendered frames; export.mjs makes the file that ships
const { args, config, release } = await setup();
const name = args.positional[0];
if (!name) throw new Error('Usage: node encode.mjs --release <folder> <frames name>');

const frames = path.join(release.outDir, 'frames', name);
const { frames: expected, fps } = JSON.parse(await readFile(path.join(frames, 'frames.json'), 'utf8'));
const clips = path.join(release.outDir, 'clips');
await mkdir(clips, { recursive: true });
const output = path.join(clips, `${name}.mp4`);

execFileSync(config.ffmpeg, [
  '-y', '-loglevel', 'error',
  '-framerate', String(fps),
  '-i', path.join(frames, 'f%05d.png'),
  '-c:v', 'libx264', '-preset', 'slow', '-crf', '18',
  '-pix_fmt', 'yuv420p', '-movflags', '+faststart',
  output,
], { stdio: 'inherit' });

const probe = JSON.parse(execFileSync(config.ffprobe, [
  '-v', 'error', '-count_frames', '-select_streams', 'v:0',
  '-show_entries', 'stream=width,height,r_frame_rate,nb_read_frames',
  '-of', 'json', output,
]).toString()).streams[0];

const ok = probe.width === 1920 && probe.height === 1080 && probe.r_frame_rate === `${fps}/1`
  && Number(probe.nb_read_frames) === expected;
console.log(`${ok ? 'PASS' : 'FAIL'}  ${probe.width}x${probe.height}, ${probe.r_frame_rate} fps, ${probe.nb_read_frames} of ${expected} frames`);
console.log(output);
if (!ok) process.exitCode = 1;
