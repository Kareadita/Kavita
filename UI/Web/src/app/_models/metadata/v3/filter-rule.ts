import {FilterNodeType} from './filter-node-type';

export enum FilterRuleComparison {
  Equal = 'equal',
  NotEqual = 'notEqual',
  GreaterThan = 'greaterThan',
  GreaterThanEqual = 'greaterThanEqual',
  LessThan = 'lessThan',
  LessThanEqual = 'lessThanEqual',
  Contains = 'contains',
  MustContains = 'mustContains',
  NotContains = 'notContains',
  Matches = 'matches',
  BeginsWith = 'beginsWith',
  EndsWith = 'endsWith',
  IsBefore = 'isBefore',
  IsAfter = 'isAfter',
  IsInLast = 'isInLast',
  IsNotInLast = 'isNotInLast',
  IsEmpty = 'isEmpty',
  IsNotEmpty = 'isNotEmpty',
}

export interface FilterRule {
  /** Client only, never sent to the server */
  id: number;
  type: FilterNodeType.Rule;
  /** Entity-qualified field key, such as `series.writers` */
  field: string;
  comparison: FilterRuleComparison;
  /** Always text. Lists are comma separated */
  value: string;
}
