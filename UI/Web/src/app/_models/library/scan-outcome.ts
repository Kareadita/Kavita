export enum ScanOutcome {
  Completed = 0,
  /**
   * The scan finished, but the library has no series afterwards
   */
  CompletedEmpty = 1,
  RootEmpty = 2,
  RootUnreadable = 3,
  RootMissing = 4,
  Failed = 5,
}
