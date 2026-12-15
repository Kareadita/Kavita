# Release trailer

> [!IMPORTANT]
> **This is an AI-controlled codebase.** Everything in this folder is written and maintained by an AI coding agent, directed by the Kavita maintainers, to generate a short video trailer for each Kavita release. It is not part of Kavita: nothing here is built, tested or shipped with the app, and it is not held to the main codebase's review standard. Use it as a tool, not as an example of how Kavita is written.

The engine renders a silent 1920 x 1080 trailer at 60 fps from a web page, frame by frame: Playwright steps the page to each moment and screenshots it, then ffmpeg encodes the frames. The page shows two kinds of material:

- **Real Kavita UI**, captured as stills from a running server by scripted browser sessions ("shots").
- **A drawn Kobo** for device features, since filming a real e-reader needs a camera rig. Every Kobo scene carries the small print "Simulated Kobo screen".

Each release keeps its own scenes and shots in a release folder outside this repo. This folder is only the engine and a starter template.

## Requirements

- Node 20 or newer
- ffmpeg and ffprobe
- A Kavita server to capture from, with a test user restricted to Teen or below
- Chromium for Playwright: `npx playwright install chromium`

## Setup

```
cd scripts/release-trailer
npm install
copy config.example.json config.json
```

`config.json` is gitignored. Its fields:

| Field | Meaning |
| --- | --- |
| `outRoot` | Folder each release's output goes under, as `kavita-trailer-<version>` |
| `ffmpeg` | Path to ffmpeg; ffprobe is looked for next to it. Leave out to use the PATH |
| `kavitaUrl` | Kavita to capture from. `KAVITA_URL` overrides it for one run, like the Angular dev server on `http://localhost:4200` |
| `fps` | Frames per second, 60 |
| `privacy.otherUsers` | Regex sources for usernames that must never appear in a still, like `"admin"` or `"polish-[\\w-]+"` |
| `kavitaRoot` | Kavita checkout for fonts, the logo and covers. Defaults to the checkout this folder is in |

## A release folder

Copy `template/` somewhere private (it will hold captures of your library) and change `release.json`'s version.

```
my-release/
  release.json      { "version": "0.9.3" }, optional "outDir"
  trailer.js        length, scene list, data files, checks
  scenes/*.js       one file per scene
  shots/*.mjs       one capture script per scene that shows Kavita
  data/*.js         plain ES modules both scenes and shots import (series ids, cover files)
  tools/*.mjs       release-only prep steps, run with run.mjs
```

### trailer.js

```js
import { outroScene, titleScene } from '/cards.js';
import library from './scenes/library.js';

export default {
  version: '0.9.3',
  seconds: 19,
  data: { covers: '/captures/library/covers.json' },
  scenes: [titleScene({ version: '0.9.3', title: 'Release <em>title</em>' }), library, outroScene({ start: 14, version: '0.9.3' })],
  checks: { labels: [], determinism: undefined },
};
```

Scenes must cover every frame from 0 to `seconds` with no gap and no overlap; `render.mjs --check` fails otherwise.

### A scene

```js
export default {
  id: 'library',
  start: 4,
  duration: 5,
  fade: { in: true, out: true },          // false on a side that hands a Kobo screen to the next scene
  lastKoboScreen: data => '<html>',       // what the next Kobo scene crossfades from
  mount(root, data) {                     // build the DOM once; data holds trailer.data plus previousKoboScreen
    return t => {};                       // update for local time t, called for every frame
  },
};
```

`update(t)` must depend on `t` only: frames are rendered in any order, and the check renders some of them in fresh pages and compares the pixels.

Scenes import the engine by absolute path (`/caption.js`) and their own files by relative path (`../data/covers.js`). The page serves:

| Path | From |
| --- | --- |
| `/caption.js`, `/kobo.js`, `/ui-still.js`, `/cards.js`, `/ease.js` | `page/` |
| `/captures/<shot>/` | the stills and JSON a shot saved |
| `/covers/` | Kavita's `config/covers` |
| `/out/` | the release's output folder |
| `/release/` | the release folder |

### Building blocks

- `cards.js`: `titleScene` and `outroScene`, the opening and closing cards with the version.
- `caption.js`: the caption top left (`compact: true` when a still sits under it) and the small print bottom right.
- `ui-still.js`: a captured still in a rounded frame with a "Kavita" label, cropped and zoomed in page pixels; `stepThrough` for a sequence of stills.
- `kobo.js`: the drawn device and its screens: a shelf of covers, a text page with a progress line, a book page with stars, a review and related books.
- `styles.css`: everything visual, including `.plus-badge` for features that need Kavita+.

### A shot

```js
export default {
  account: 'trailer-reader',
  async run({ page, release, goto, api, settle, snap, saveJson }) {
    await goto('/home');
    await settle(1500);
    await snap('home');            // captures/<shot>/00-home.png at 3840 x 2160
  },
};
```

`snap` refuses to save a still whose text shows an email address or a name from `privacy.otherUsers`. `api(route, body)` calls Kavita's API as the shot's account, to set up state before a still.

## Commands

All take `--release <folder>`.

```
node login.mjs --release <folder> <account>                 # KAVITA_PASSWORD set, or --interactive
node capture.mjs --release <folder> <shot>
node contact-sheet.mjs --release <folder> <shot>            # every still of a shot on one page
node run.mjs --release <folder> <tool>
node render.mjs --release <folder> --check
node render.mjs --release <folder> --name draft-1 [--ranges 4-9,30-36]
node encode.mjs --release <folder> draft-1                  # review copy in clips/
node export.mjs --release <folder> draft-1                  # the file that ships, in export/
```

Output lands in `<outRoot>/kavita-trailer-<version>/`: `auth/` (saved logins), `captures/`, `frames/`, `clips/` and `export/`.

## Rules the trailers follow

- **No private data.** Capture as a test user restricted to Teen or below. Blur folder names in the page before a still, never afterwards. A still that shows another user's name is not used.
- **Real footage over illustration.** A Kavita feature is shown in Kavita. A timer next to a number shows nothing.
- **Claims match the code.** Every caption is checked against the code before it is drawn, and a Kavita+ feature is labeled with the badge only when it needs a license.
- **Crossfades, never flashes.** Screen changes on the drawn Kobo fade through blank paper.
- **Readable on a phone.** Nothing smaller than 32 px at 1920 wide. Give each scene time to be read, about 5 s per idea.
- **Under 10 MB.** `export.mjs` fails above it, so the file embeds in GitHub release notes and posts to Discord.

## Adding the trailer to GitHub release notes

Drag the exported MP4 into the release notes editor. GitHub uploads it and inserts a `https://github.com/user-attachments/assets/...` link; left on its own line, it shows as a player.
