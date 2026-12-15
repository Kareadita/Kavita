export const clamp01 = x => Math.min(1, Math.max(0, x));

export const progress = (t, from, to) => clamp01((t - from) / (to - from));

export const easeOutCubic = x => 1 - Math.pow(1 - x, 3);

export const easeInOutCubic = x => x < 0.5 ? 4 * x * x * x : 1 - Math.pow(-2 * x + 2, 3) / 2;

export const lerp = (a, b, x) => a + (b - a) * x;

// Matches the caption's fade-out, for anything that should leave with it at the cut
export const fadeOutAtEnd = (t, duration) => 1 - progress(t, duration - 0.35, duration - 0.05);