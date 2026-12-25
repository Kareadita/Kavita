/** What the marks of a jump bar stand for */
export enum JumpKeyKind {
  Letter = 0,
  Year = 1,
  /** The key is a year and month: 2024-04 */
  Month = 2,
  /** The key is where a step starts */
  Number = 3,

  // The rest never comes from the server
  SeriesLetter = 100,
  Page = 101,
  /** The value the list is sorted by would not split it well */
  PageInstead = 102,
}
