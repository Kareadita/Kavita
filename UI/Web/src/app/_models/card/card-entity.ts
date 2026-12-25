import {ReadingList, ReadingListItem} from "../reading-list/reading-list";
import {Chapter} from "../chapter";
import {IHasProgress} from "../common/i-has-progress";
import {StandaloneChapter} from "../standalone-chapter";
import {Series} from "../series";
import {RelationKind} from "../series-detail/relation-kind";
import {Volume} from "../volume";
import {UserCollection} from "../collection-tag";
import {LibraryType} from "../library/library";
import {PageBookmark} from "../readers/page-bookmark";
import {RelatedSeriesPair} from "../../_single-module/related-tab/related-tab.component";
import {SeriesGroup} from "../series-group";
import {RecommendationSource} from "../kavitaplus/recommendation-source.enum";

/**
 * Discriminated union representing any entity that can be displayed as a card.
 * Backend returns entityType + data; UI patches in context properties as needed.
 *
 * Usage:
 *   if (entity.entityType === 'series') {
 *     // TypeScript knows entity.data is Series
 *     console.log(entity.data.libraryId);
 *   }
 */
export type CardEntity =
  | SeriesCardEntity
  | CollectionCardEntity
  | ReadingListCardEntity
  | VolumeCardEntity
  | ChapterCardEntity
  | ChapterGroupCardEntity
  | ReadingListItemCardEntity
  | BookmarkCardEntity
  | RelatedSeriesCardEntity
  | RecentlyUpdatedSeriesCardEntity;

export interface SeriesCardEntity {
  entityType: 'series';
  data: Series;
  /** UI-patched: Relationship to another series when displayed in relations context */
  relation?: RelationKind;
  /** UI-patched: Whether this card appears in the On Deck stream */
  isOnDeck?: boolean;
  /** UI-patched: Why this series was recommended, when shown in a recommendations context */
  recommendationSource?: RecommendationSource;
}

export interface CollectionCardEntity {
  entityType: 'collection';
  data: UserCollection;
}

export interface ReadingListCardEntity {
  entityType: 'readinglist';
  data: ReadingList;
}

export interface VolumeCardEntity {
  entityType: 'volume';
  data: Volume;
  /** Required context for routing and actions */
  seriesId: number;
  libraryId: number;
}

export interface ChapterCardEntity {
  entityType: 'chapter';
  data: Chapter;
  /** Required context for routing and actions */
  seriesId: number;
  libraryId: number;
  /** UI-patched: Library type affects title rendering */
  libraryType?: LibraryType;
  /** UI-patched: Suppresses "cannot read" warning for special cases */
  suppressArchiveWarning?: boolean;
}

/** Issue results of one volume on one card */
export interface ChapterGroup {
  volumeId: number;
  seriesId: number;
  libraryId: number;
  seriesName: string;
  chapters: StandaloneChapter[];
}

export function getGroupProgress(group: ChapterGroup): IHasProgress {
  return {
    pages: group.chapters.reduce((sum, c) => sum + c.pages, 0),
    pagesRead: group.chapters.reduce((sum, c) => sum + c.pagesRead, 0),
  };
}

export interface ChapterGroupCardEntity {
  entityType: 'chapterGroup';
  data: ChapterGroup;
}

export interface ReadingListItemCardEntity {
  entityType: 'readinglist-item';
  data: ReadingListItem;
}

export interface BookmarkCardEntity {
  entityType: 'bookmark';
  data: PageBookmark;
}

export interface RelatedSeriesCardEntity {
  entityType: 'related';
  data: RelatedSeriesPair;
}
export interface RecentlyUpdatedSeriesCardEntity {
  entityType: 'recentlyUpdatedSeries';
  data: SeriesGroup;
}

/**
 * Type guard utilities for working with CardEntity
 */
export const CardEntityGuards = {
  isSeries: (e: CardEntity): e is SeriesCardEntity => e.entityType === 'series',
  isCollection: (e: CardEntity): e is CollectionCardEntity => e.entityType === 'collection',
  isReadingList: (e: CardEntity): e is ReadingListCardEntity => e.entityType === 'readinglist',
  isVolume: (e: CardEntity): e is VolumeCardEntity => e.entityType === 'volume',
  isChapter: (e: CardEntity): e is ChapterCardEntity => e.entityType === 'chapter',
  isChapterGroup: (e: CardEntity): e is ChapterGroupCardEntity => e.entityType === 'chapterGroup',
  isReadingListItem: (e: CardEntity): e is ReadingListItemCardEntity => e.entityType === 'readinglist-item',
  isBookmark: (e: CardEntity): e is BookmarkCardEntity => e.entityType === 'bookmark',
  isRelatedSeries: (e: CardEntity): e is RelatedSeriesCardEntity => e.entityType === 'related',
  isRecentlyUpdatedSeries: (e: CardEntity): e is RecentlyUpdatedSeriesCardEntity => e.entityType === 'recentlyUpdatedSeries',
};

/**
 * Helper to extract the underlying data with proper typing
 */
export function getCardEntityData<T extends CardEntity>(entity: T): T['data'] {
  return entity.data;
}

/**
 * Helper to create CardEntity wrappers (useful for UI patching)
 */
export const CardEntityFactory = {
  series: (data: Series, context?: Partial<Omit<SeriesCardEntity, 'entityType' | 'data'>>): SeriesCardEntity => ({
    entityType: 'series',
    data,
    ...context
  }),

  collection: (data: UserCollection): CollectionCardEntity => ({
    entityType: 'collection',
    data
  }),

  readingList: (data: ReadingList): ReadingListCardEntity => ({
    entityType: 'readinglist',
    data
  }),

  volume: (data: Volume, seriesId: number, libraryId: number): VolumeCardEntity => ({
    entityType: 'volume',
    data,
    seriesId,
    libraryId
  }),

  chapter: (data: Chapter, seriesId: number, libraryId: number, context?: Partial<Omit<ChapterCardEntity, 'entityType' | 'data' | 'seriesId' | 'libraryId'>>): ChapterCardEntity => ({
    entityType: 'chapter',
    data,
    seriesId,
    libraryId,
    ...context
  }),

  chapterGroup: (chapters: StandaloneChapter[]): ChapterGroupCardEntity => {
    const {volumeId, seriesId, libraryId, seriesName} = chapters[0];
    return {entityType: 'chapterGroup', data: {volumeId, seriesId, libraryId, seriesName, chapters}};
  },

  readingListItem: (data: ReadingListItem): ReadingListItemCardEntity => ({
    entityType: 'readinglist-item',
    data
  }),

  bookmark: (data: PageBookmark): BookmarkCardEntity => ({
    entityType: 'bookmark',
    data
  }),

  related: (data: RelatedSeriesPair): RelatedSeriesCardEntity => ({
    entityType: 'related',
    data
  }),

  recentlyUpdatedSeries: (data: SeriesGroup): RecentlyUpdatedSeriesCardEntity => ({
    entityType: 'recentlyUpdatedSeries',
    data
  }),
};
