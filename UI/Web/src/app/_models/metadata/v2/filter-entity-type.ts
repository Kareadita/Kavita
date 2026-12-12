export enum FilterEntityType {
  Series = 0,
  ReadingList = 1,
  Person = 2,
  Annotation = 3
}

/** Smart filter types the dashboard and Customize can render. Person and Annotation filters can be saved but are hidden until they render */
export const renderableFilterEntityTypes = [FilterEntityType.Series, FilterEntityType.ReadingList];
