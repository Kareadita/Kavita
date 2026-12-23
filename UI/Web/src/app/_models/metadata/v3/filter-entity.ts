import {FilterEntityType} from '../v2/filter-entity-type';

/**
 * What a v3 filter returns. Dashboard and side nav streams name the same thing with the FilterEntityType number
 */
export enum FilterEntity {
  Series = 'series',
  Chapter = 'chapter',
  ReadingList = 'readingList',
  Person = 'person',
  Annotation = 'annotation',
}

const entityTypes: Record<FilterEntity, FilterEntityType> = {
  [FilterEntity.Series]: FilterEntityType.Series,
  [FilterEntity.Chapter]: FilterEntityType.Chapter,
  [FilterEntity.ReadingList]: FilterEntityType.ReadingList,
  [FilterEntity.Person]: FilterEntityType.Person,
  [FilterEntity.Annotation]: FilterEntityType.Annotation,
};

const entities: Record<FilterEntityType, FilterEntity> = {
  [FilterEntityType.Series]: FilterEntity.Series,
  [FilterEntityType.Chapter]: FilterEntity.Chapter,
  [FilterEntityType.ReadingList]: FilterEntity.ReadingList,
  [FilterEntityType.Person]: FilterEntity.Person,
  [FilterEntityType.Annotation]: FilterEntity.Annotation,
};

export function toFilterEntityType(entity: FilterEntity) {
  return entityTypes[entity];
}

export function toFilterEntity(entityType: FilterEntityType) {
  return entities[entityType];
}
