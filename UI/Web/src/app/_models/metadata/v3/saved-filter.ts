import {Filter} from './filter';
import {FilterEntity} from './filter-entity';

export interface SavedFilter {
  id: number;
  name: string;
  entity: FilterEntity;
  /** The encoded v3 filter. Null when it could not be read */
  filter: string | null;
  /** Shared with every user on the server */
  promoted: boolean;
  /** Username of the user the filter belongs to */
  owner: string | null;
}

/** A saved filter with its rules as they are stored, to tell whether the user changed them */
export interface OpenSavedFilter {
  saved: SavedFilter;
  stored: Filter;
}
