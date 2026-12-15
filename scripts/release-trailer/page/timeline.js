import { progress } from './ease.js';

const FADE = 0.3;
const stage = document.getElementById('stage');

async function loadFont() {
  const broken = new URLSearchParams(location.search).get('font') === 'missing';
  const url = broken ? '/kavita/fonts/Spartan/missing.woff2' : '/kavita/fonts/Spartan/Spartan-VariableFont_wght.woff2';
  const face = new FontFace('Spartan', `url(${url})`, { weight: '100 900' });
  document.fonts.add(await face.load());
}

// trailer.data maps a name to a JSON file the scenes read, usually one a capture saved
async function loadData(sources = {}) {
  const entries = await Promise.all(Object.entries(sources).map(async ([name, url]) => {
    const res = await fetch(url);
    if (!res.ok) throw new Error(`Missing ${url}, run the capture for it`);
    return [name, await res.json()];
  }));
  return Object.fromEntries(entries);
}

let mounted = [];

async function boot() {
  const { default: trailer } = await import('/release/trailer.js');
  document.title = `Kavita v${trailer.version} trailer`;
  const [data] = await Promise.all([loadData(trailer.data), loadFont()]);
  const { scenes } = trailer;
  mounted = scenes.map((scene, i) => {
    const root = document.createElement('section');
    root.className = 'scene';
    root.dataset.scene = scene.id;
    stage.appendChild(root);
    const previousKoboScreen = scenes[i - 1]?.lastKoboScreen?.(data);
    return { scene, root, update: scene.mount(root, { ...data, previousKoboScreen }) };
  });
  await Promise.all([...stage.querySelectorAll('img')].map(img => img.decode().catch(() => {
    throw new Error(`Cannot load ${img.getAttribute('src')}; run the shot that captures it first`);
  })));

  window.trailerInfo = {
    seconds: trailer.seconds,
    spans: scenes.map(({ id, start, duration }) => ({ id, start, duration })),
    checks: trailer.checks ?? {},
  };
}

window.ready = boot();

// A scene that hands the Kobo on to the next one sets fade: { out: false }, so the device does not blink at the cut
function sceneOpacity(scene, local) {
  const fadeIn = scene.fade?.in === false ? 1 : progress(local, 0, FADE);
  const fadeOut = scene.fade?.out === false ? 1 : 1 - progress(local, scene.duration - FADE, scene.duration);
  return Math.min(fadeIn, fadeOut);
}

window.renderAt = t => {
  for (const { scene, root, update } of mounted) {
    const local = t - scene.start;
    const active = local >= 0 && local < scene.duration;
    root.style.display = active ? 'block' : 'none';
    if (!active) continue;
    root.style.opacity = String(sceneOpacity(scene, local));
    update(local);
  }
  return new Promise(resolve => requestAnimationFrame(() => resolve()));
};
