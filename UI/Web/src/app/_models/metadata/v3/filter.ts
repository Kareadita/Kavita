import {FilterEntity} from './filter-entity';
import {FilterGroup} from './filter-group';

export interface FilterSort {
  /** Entity-qualified sort key, such as `series.sortName` */
  field: string;
  isAscending: boolean;
}

export interface Filter<E extends FilterEntity = FilterEntity> {
  v: 3;
  name?: string | null;
  entity: E;
  root: FilterGroup;
  sort?: FilterSort | null;
  /** 0 means no limit */
  limit: number;
  /** Empty uses the user's preference */
  collapseSeriesRelationships?: boolean | null;
}
