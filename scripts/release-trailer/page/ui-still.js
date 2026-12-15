import { clamp01 } from './ease.js';

// Stills are 2x captures; crops are given in the captured page's own pixels (1920 wide for a full page)
const PAGE_WIDTH = 1920;
// The label sits above the frame; matches .ui-still .frame top (3.75rem)
const LABEL_SPACE = 60;

// src: one still, or several stacked in one frame for a scene that steps through them
// label: null leaves the space above the frame for the scene's own header
export function createStill(parent, { src, crop, left, top, width, label = 'Kavita', pageWidth = PAGE_WIDTH }) {
  const sources = Array.isArray(src) ? src : [src];
  const el = document.createElement('div');
  el.className = 'ui-still';
  el.style.top = `${top}px`;
  const labelHtml = label === null ? '' : `<div class="label">${label}</div>`;
  el.innerHTML = `${labelHtml}<div class="frame">${sources.map(s => `<img src="${s}" alt="">`).join('')}</div>`;
  parent.appendChild(el);

  const frame = el.querySelector('.frame');
  const images = [...el.querySelectorAll('img')];
  const view = { crop, left, width, scale: 1 };

  // offsetY: page pixels to move one image up inside the frame, for a pan between stills
  function place(img, offsetY = 0) {
    img.style.width = `${pageWidth * view.scale}px`;
    img.style.transform = `translate(${-view.crop.x * view.scale}px, ${-(view.crop.y + offsetY) * view.scale}px)`;
  }

  function setView(next) {
    Object.assign(view, next);
    view.scale = view.width / view.crop.width;
    el.style.left = `${view.left}px`;
    el.style.width = `${view.width}px`;
    frame.style.height = `${view.crop.height * view.scale}px`;
    images.forEach(img => place(img));
  }

  setView({});

  return {
    el,
    images,
    get scale() {
      return view.scale;
    },
    setView,
    pan: place,
    // Where a point of the captured page lands on the stage
    toStage(x, y) {
      return { x: view.left + (x - view.crop.x) * view.scale, y: top + LABEL_SPACE + (y - view.crop.y) * view.scale };
    },
  };
}

// Each still fades in over the one before it; a covered still is hidden so a shorter one never shows its bottom edge
export function stepThrough(images, times, t, fade) {
  images.forEach((img, i) => {
    const fadeIn = i === 0 ? 1 : clamp01((t - times[i]) / fade);
    const covered = i + 1 < images.length && t >= times[i + 1] + fade;
    img.style.opacity = String(covered ? 0 : fadeIn);
  });
}
