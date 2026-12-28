export enum BrowseMetadataSort {
  Name = 0,
  SeriesCount = 1,
  ChapterCount = 2,
}

export const allBrowseMetadataSorts = [BrowseMetadataSort.Name, BrowseMetadataSort.SeriesCount, BrowseMetadataSort.ChapterCount];

export interface BrowseMetadataRequest {
  /** Only names that contain this text */
  name: string;
  sortBy: BrowseMetadataSort;
  isAscending: boolean;
}
