/** What the marks of a jump bar stand for */
export enum JumpKeyKind {
  Letter = 'letter',
  Year = 'year',
  Page = 'page',
  /** The list is sorted by date, but its years would not split it well */
  PageInsteadOfYear = 'pageInsteadOfYear',
}
