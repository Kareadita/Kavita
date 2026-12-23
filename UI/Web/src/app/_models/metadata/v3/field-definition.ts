import {FilterOption} from './filter-option';
import {FilterRuleComparison} from './filter-rule';

export enum FilterFieldCategory {
  Details = 'details',
  People = 'people',
  Publishing = 'publishing',
  Story = 'story',
  GenresAndTags = 'genresAndTags',
  Ratings = 'ratings',
  Reading = 'reading',
  KavitaPlus = 'kavitaPlus',
  Files = 'files',
  Other = 'other',
}

export enum FilterValueType {
  Text = 'text',
  Number = 'number',
  Year = 'year',
  Date = 'date',
  Days = 'days',
  Boolean = 'boolean',
  FileSize = 'fileSize',
  IdList = 'idList',
  EnumList = 'enumList',
  TextList = 'textList',
  FieldList = 'fieldList',
}

export enum FilterOptionSource {
  None = 'none',
  Inline = 'inline',
  Search = 'search',
}

export interface FieldOptions {
  source: FilterOptionSource;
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
