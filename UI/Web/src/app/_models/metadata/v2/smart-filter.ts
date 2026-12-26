import {FilterEntityType} from "./filter-entity-type";

export interface SmartFilter {
  id: number;
  name: string;
  /** The encoded v3 filter. Null when it could not be read */
  filter: string | null;
  /** For pages that still open v2 links. Undefined when v2 cannot hold the filter, such as one for issues */
  filterV2?: string;
  entityType: FilterEntityType;
}
