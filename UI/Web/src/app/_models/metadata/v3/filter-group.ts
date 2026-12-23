import {FilterNodeType} from './filter-node-type';
import {FilterRule} from './filter-rule';

export enum FilterOperator {
  And = 'and',
  Or = 'or',
}

export type FilterNode = FilterRule | FilterGroup;

export interface FilterGroup {
  /** Client only, never sent to the server */
  id: number;
  type: FilterNodeType.Group;
  op: FilterOperator;
  children: FilterNode[];
}
