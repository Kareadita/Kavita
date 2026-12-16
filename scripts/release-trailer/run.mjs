import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { setup } from './lib/release.mjs';

// Runs <release>/tools/<name>.mjs, a release's own prep step (joining capture timings, pulling comic pages)
const { args, config, release } = await setup();
const name = args.positional[0];
if (!name) throw new Error('Usage: node run.mjs --release <folder> <tool>, like race-data for <folder>/tools/race-data.mjs');

const { default: tool } = await import(pathToFileURL(path.join(release.dir, 'tools', `${name}.mjs`)));
await tool({ config, release, args: args.positional.slice(1) });
