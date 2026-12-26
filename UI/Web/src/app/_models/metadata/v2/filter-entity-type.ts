export enum FilterEntityType {
  Series = 0,
  ReadingList = 1,
  Person = 2,
  Annotation = 3,
  Chapter = 4
}

/**
 * Smart filter types the dashboard and Customize can render. Person and Annotation filters can be saved but are hidden until they render
 * When adding a type, add its cards to toRowCards, DashboardComponent and ManageSmartFiltersComponent
 */
export const renderableFilterEntityTypes = [FilterEntityType.Series, FilterEntityType.Chapter, FilterEntityType.ReadingList];
