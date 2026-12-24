/** Where a reader was in a card grid, in terms that survive a resized window */
export interface ResumePosition {
  /** Position in the results of the first card on screen */
  slot: number;
  /** Pixels scrolled into that card's row */
  offset: number;
  /** The seed the page's random sort used, so coming back shows the same order */
  seed?: number;
}
