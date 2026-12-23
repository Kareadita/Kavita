export type FilterRuleComparison =
  | 'equal'
  | 'notEqual'
  | 'greaterThan'
  | 'greaterThanEqual'
  | 'lessThan'
  | 'lessThanEqual'
  | 'contains'
  | 'mustContains'
  | 'notContains'
  | 'matches'
  | 'beginsWith'
  | 'endsWith'
  | 'isBefore'
  | 'isAfter'
  | 'isInLast'
  | 'isNotInLast'
  | 'isEmpty'
  | 'isNotEmpty';

export interface FilterRule {
  /** Client only, never sent to the server */
  id: number;
  type: 'rule';
  /** Entity-qualified field key, such as `series.writers` */
  field: string;
  comparison: FilterRuleComparison;
  /** Always text. Lists are comma separated */
  value: string;
}
