import {FilterEntityType} from '../v2/filter-entity-type';

/**
 * What a v3 filter returns. Dashboard and side nav streams name the same thing with the FilterEntityType number
 */
export type FilterEntity = 'series' | 'chapter' | 'readingList' | 'person' | 'annotation';

const entityTypes: Record<FilterEntity, FilterEntityType> = {
  series: FilterEntityType.Series,
  chapter: FilterEntityType.Chapter,
  readingList: FilterEntityType.ReadingList,
  person: FilterEntityType.Person,
  annotation: FilterEntityType.Annotation,
};

const entities: Record<FilterEntityType, FilterEntity> = {
  [FilterEntityType.Series]: 'series',
  [FilterEntityType.Chapter]: 'chapter',
  [FilterEntityType.ReadingList]: 'readingList',
  [FilterEntityType.Person]: 'person',
  [FilterEntityType.Annotation]: 'annotation',
};

export function toFilterEntityType(entity: FilterEntity) {
  return entityTypes[entity];
}

export function toFilterEntity(entityType: FilterEntityType) {
  return entities[entityType];
}
