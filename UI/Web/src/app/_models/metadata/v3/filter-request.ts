import {Filter} from './filter';
import {FilterEntity} from './filter-entity';
import {FilterRule} from './filter-rule';

export interface FilterRequest<E extends FilterEntity = FilterEntity> {
  /** Rules the page itself adds, such as the collection being viewed. Never shown to the user or saved */
  scope: FilterRule[];
  filter: Filter<E>;
  /** Keeps the Random sort in the same order for every page. Other sorts ignore it */
  seed?: number;
}
