/** Moves focus to the next or previous match of the selector. From outside the list, such as a search box above it, down goes to the first */
export function moveFocusByArrow(event: KeyboardEvent, container: HTMLElement, selector: string) {
  if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;

  event.preventDefault();
  const items = Array.from(container.querySelectorAll<HTMLElement>(selector)).filter(item => item.offsetParent !== null);
  const next = items.indexOf(document.activeElement as HTMLElement) + (event.key === 'ArrowDown' ? 1 : -1);
  items[Math.max(0, Math.min(items.length - 1, next))]?.focus();
}
