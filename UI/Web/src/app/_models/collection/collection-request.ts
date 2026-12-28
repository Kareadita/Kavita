export enum CollectionSort {
  Name = 0,
  SeriesCount = 1,
}

export const allCollectionSorts = [CollectionSort.Name, CollectionSort.SeriesCount];

export interface CollectionRequest {
  ownedOnly?: boolean;
  /** Newest change first, whatever sortBy says */
  sortByLastModified?: boolean;
  sortBy?: CollectionSort;
  isAscending?: boolean;
  /** Whether it syncs from another site. Leave out for both */
  isSmart?: boolean;
}
