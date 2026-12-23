import {FilterEntity} from './filter-entity';

export interface SavedFilter {
  id: number;
  name: string;
  entity: FilterEntity;
  /** The encoded v3 filter. Null when it could not be read */
  filter: string | null;
}
