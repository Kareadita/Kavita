import { outroScene, titleScene } from '/cards.js';
import kavitaStill from './scenes/kavita-still.js';
import koboPage from './scenes/kobo-page.js';

const version = '0.0.0';

export default {
  version,
  seconds: 19,
  // name -> JSON file the scenes receive in mount(root, data), usually one a shot saved with saveJson
  data: {},
  scenes: [
    titleScene({ version, title: 'Your release title,<br><em>one line in green</em>' }),
    kavitaStill,
    koboPage,
    outroScene({ start: 14, version }),
  ],
  checks: {
    // Text that must stay readable on a phone: { name, at, selector, count, minHeight }
    labels: [],
    // Leave out to check the middle of every scene
    determinism: undefined,
  },
};
