import {FilterRule} from './filter-rule';

export type FilterNode = FilterRule | FilterGroup;

export interface FilterGroup {
  /** Client only, never sent to the server */
  id: number;
  type: 'group';
  op: 'and' | 'or';
  children: FilterNode[];
}
