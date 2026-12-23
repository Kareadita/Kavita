import {FieldDefinition, FilterFieldCategory} from './field-definition';
import {FilterEntity} from './filter-entity';

export interface FilterSortOption {
  value: string;
  label: string;
  requiresKavitaPlus: boolean;
  /** The sort needs the filter to name exactly one value of this field */
  requiresField?: string | null;
}

export interface FilterEntityCatalogue {
  value: FilterEntity;
  label: string;
  fields: FieldDefinition[];
  sorts: FilterSortOption[];
}

export interface FieldCatalogue {
  version: string;
  locale: string;
  categories: {value: FilterFieldCategory, label: string}[];
  entities: FilterEntityCatalogue[];
}
