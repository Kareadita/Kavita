import { easeOutCubic, progress } from './ease.js';

const rise = (el, t, from) => {
  const x = easeOutCubic(progress(t, from, from + 0.7));
  el.style.opacity = String(x);
  el.style.transform = `translateY(${(1 - x) * 1.5}rem)`;
};

// title: HTML, <em> parts render in Kavita green
export function titleScene({ id = 'title', start = 0, duration = 4, version, title }) {
  return {
    id,
    start,
    duration,
    mount(root) {
      const card = document.createElement('div');
      card.className = 'title-card';
      card.innerHTML = `
        <img class="logo" src="/kavita/images/logo.svg" alt="">
        <div class="kicker">Kavita <em>v${version}</em></div>
        <div class="release-title">${title}</div>`;
      root.appendChild(card);
      const logo = card.querySelector('.logo');
      const name = card.querySelector('.kicker');
      const release = card.querySelector('.release-title');

      return t => {
        const pop = easeOutCubic(progress(t, 0.2, 1.1));
        logo.style.opacity = String(progress(t, 0.2, 0.6));
        logo.style.transform = `scale(${0.85 + 0.15 * pop})`;

        const first = easeOutCubic(progress(t, 0.8, 1.5));
        name.style.opacity = String(first);
        name.style.transform = `translateY(${(1 - first) * 1.5}rem)`;

        const second = easeOutCubic(progress(t, 1.2, 1.9));
        release.style.opacity = String(second);
        release.style.transform = `translateY(${(1 - second) * 1.5}rem)`;
      };
    },
  };
}

// next: optional line under the link, like "Next: 1.0 and the mobile app"
export function outroScene({ id = 'outro', start, duration = 5, version, next }) {
  return {
    id,
    start,
    duration,
    mount(root) {
      const card = document.createElement('div');
      card.className = 'title-card outro';
      card.innerHTML = `
        <img class="logo" src="/kavita/images/logo.svg" alt="">
        <div class="name">Read the full <em>release notes</em></div>
        <div class="link">github.com/Kareadita/Kavita/releases/tag/v${version}</div>
        ${next ? `<div class="next">${next}</div>` : ''}`;
      root.appendChild(card);
      const parts = [...card.children];
      const starts = [0.2, 0.6, 1.0, 2.0];

      return t => parts.forEach((el, i) => rise(el, t, starts[i]));
    },
  };
}
