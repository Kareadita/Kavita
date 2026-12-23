import {FilterOption} from './filter-option';
import {FilterRuleComparison} from './filter-rule';

export type FilterFieldCategory =
  | 'details'
  | 'people'
  | 'publishing'
  | 'story'
  | 'genresAndTags'
  | 'ratings'
  | 'reading'
  | 'kavitaPlus'
  | 'files'
  | 'other';

export type FilterValueType =
  | 'text'
  | 'number'
  | 'year'
  | 'date'
  | 'days'
  | 'boolean'
  | 'fileSize'
  | 'idList'
  | 'enumList'
  | 'textList'
  | 'fieldList';

export interface FieldOptions {
  source: 'none' | 'inline' | 'search';
  /** Filled only when the source is `inline` */
  values: FilterOption[];
}

export interface FieldDefinition {
  key: string;
  label: string;
  category: FilterFieldCategory;
  valueType: FilterValueType;
  /** In display order. The server also accepts older comparisons that are not listed here */
  comparisons: {value: FilterRuleComparison, label: string}[];
  options: FieldOptions;
  hint?: string | null;
  requiresKavitaPlus: boolean;
}
