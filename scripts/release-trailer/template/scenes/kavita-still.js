import { createCaption } from '/caption.js';
import { createStill } from '/ui-still.js';
import { easeOutCubic, fadeOutAtEnd, progress } from '/ease.js';

// The part of the captured page to show, in the page's 1920 x 1080 pixels
const CROP = { x: 0, y: 0, width: 1920, height: 1080 };

export default {
  id: 'kavita-still',
  start: 4,
  duration: 5,
  mount(root) {
    const caption = createCaption(root, 'One feature<br>per scene,<br><em>in real Kavita</em>', { top: '8rem', duration: this.duration, compact: true });

    const still = createStill(root, { src: '/captures/home/00-home.png', crop: CROP, left: 1000, top: 200, width: 800 });

    return t => {
      caption(t);
      const reveal = easeOutCubic(progress(t, 0.4, 1.0));
      still.el.style.opacity = String(Math.min(reveal, fadeOutAtEnd(t, this.duration)));
      still.el.style.transform = `translateY(${(1 - reveal) * 1.5}rem)`;
    };
  },
};
