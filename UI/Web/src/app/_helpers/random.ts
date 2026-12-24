/** A seed for a repeatable random sort. The server takes 0 up to the largest 32-bit integer */
export function generateSeed(): number {
  return Math.floor(Math.random() * 0x7fffffff);
}

/** Generates a unique string for label/input id wiring **/
export function generateUniqueId(): string {
  try {
    if (crypto && crypto.randomUUID) {
      return 'id-' + crypto.randomUUID();
    }
    // eslint-disable-next-line @typescript-eslint/no-unused-vars
  } catch(ex) { /* Swallow */ }

  // Fallback for browsers without crypto.randomUUID (which has happened multiple times in my user base)
  return 'id-' + Math.random().toString(36).slice(2, 11) + '-' + Date.now().toString(36);
}
