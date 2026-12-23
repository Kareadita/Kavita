import {effect, signal, WritableSignal} from '@angular/core';

/**
 * A signal that keeps its value in local storage. Call it where inject() works.
 * The initial value is not stored, so a later release can change it for everyone who never set their own
 */
export function persistedSignal<T>(key: string, initial: T): WritableSignal<T> {
  const start = read(key, initial);
  const state = signal(start);
  let stored = start;

  effect(() => {
    const value = state();
    if (value === stored) return;

    stored = value;
    try {
      localStorage.setItem(key, JSON.stringify(value));
    } catch {
      // Storage can be full or blocked. The value still works until the page closes
    }
  });

  return state;
}

function read<T>(key: string, initial: T): T {
  try {
    const stored = localStorage.getItem(key);
    return stored === null ? initial : JSON.parse(stored);
  } catch {
    return initial;
  }
}
