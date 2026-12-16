import { easeOutCubic, progress } from './ease.js';

export function createCaption(parent, html, { top, duration, compact = false }) {
  const el = document.createElement('div');
  el.className = compact ? 'caption compact' : 'caption';
  el.style.top = top;
  el.innerHTML = `<div class="bar"></div><div class="text">${html}</div>`;
  parent.appendChild(el);

  return t => {
    const x = easeOutCubic(progress(t, 0.15, 0.85));
    const out = duration ? 1 - progress(t, duration - 0.35, duration - 0.05) : 1;
    el.style.opacity = String(Math.min(x, out));
    el.style.transform = `translateY(${(1 - x) * 1.5}rem)`;
  };
}

export function createSmallPrint(parent, parts) {
  const el = document.createElement('div');
  el.className = 'small-print';
  el.innerHTML = parts.map(p => `<span>${p}</span>`).join('<span class="dot"></span>');
  parent.appendChild(el);
}
