import {CardEntityFactory, ReadingListCardEntity, SeriesCardEntity} from '../_models/card/card-entity';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {ReadingList} from '../_models/reading-list/reading-list';
import {Series} from '../_models/series';
import {StandaloneChapter} from '../_models/standalone-chapter';
import {ChapterResultCard, groupChapters} from './group-chapters';

export type FilterRowCard = SeriesCardEntity | ReadingListCardEntity | ChapterResultCard;

/** Filter results as the cards of one row, such as on the dashboard. People and annotations have no row cards yet */
export function toRowCards(entity: FilterEntity, results: unknown[]): FilterRowCard[] {
  switch (entity) {
    case FilterEntity.Series:
      return (results as Series[]).map(series => CardEntityFactory.series(series));
    case FilterEntity.ReadingList:
      return (results as ReadingList[]).map(list => CardEntityFactory.readingList(list));
    case FilterEntity.Chapter:
      return groupChapters(results as StandaloneChapter[]);
    default:
      return [];
  }
}
