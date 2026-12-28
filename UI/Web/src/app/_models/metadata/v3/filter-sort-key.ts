/** The sorts the UI names itself. The full list comes from the FieldCatalogue */
export enum FilterSortKey {
  SeriesSortName = 'series.sortName',
  SeriesCreated = 'series.createdDate',
  SeriesLastChapterAdded = 'series.lastChapterAdded',
  SeriesTimeToRead = 'series.timeToRead',
  SeriesReadProgress = 'series.readProgress',
  ChapterNumber = 'chapter.number',
  ChapterReadingListOrder = 'chapter.readingListOrder',
  ReadingListTitle = 'readingList.title',
  PersonName = 'person.name',
  AnnotationCreated = 'annotation.created',
}
