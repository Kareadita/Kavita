export interface ScrollMetrics {
  scrollTop: number;
  clientHeight: number;
  scrollHeight: number;
}

const SCROLL_EPSILON_PX = 1;

/**
 * True when the container can still move in the wheel/key direction.
 * Short chapters whose content fits in the viewport cannot scroll, so this is false.
 */
export function canScrollInDirection(metrics: ScrollMetrics, deltaY: number, epsilon = SCROLL_EPSILON_PX): boolean {
  const maxScroll = metrics.scrollHeight - metrics.clientHeight;
  if (maxScroll <= epsilon) return false;
  if (deltaY > 0) return metrics.scrollTop < maxScroll - epsilon;
  if (deltaY < 0) return metrics.scrollTop > epsilon;
  return false;
}

export function hasOverflow(metrics: ScrollMetrics, epsilon = SCROLL_EPSILON_PX): boolean {
  return metrics.scrollHeight - metrics.clientHeight > epsilon;
}

/** Convert a wheel event's deltaY into pixels. */
export function wheelDeltaPixels(deltaY: number, deltaMode: number, pageHeight: number): number {
  if (deltaMode === 1) return deltaY * 16;
  if (deltaMode === 2) return deltaY * pageHeight;
  return deltaY;
}

/**
 * Pull-to-load "up" sits at the bottom and triggers on downward input.
 * Pull-to-load "down" sits at the top and triggers on upward input.
 */
export function pullDirectionMatches(direction: 'up' | 'down', deltaY: number): boolean {
  return direction === 'up' ? deltaY > 0 : deltaY < 0;
}

export function keyDeltaPixels(key: string, pageHeight: number): number {
  switch (key) {
    case 'ArrowDown':
      return 40;
    case 'ArrowUp':
      return -40;
    case 'PageDown':
      return Math.max(40, pageHeight * 0.9);
    case 'PageUp':
      return -Math.max(40, pageHeight * 0.9);
    default:
      return 0;
  }
}
