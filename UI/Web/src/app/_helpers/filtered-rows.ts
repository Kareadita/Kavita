import {signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {EMPTY, map, Observable, of, Subject, switchMap} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {FilterSort} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterSortKey} from '../_models/metadata/v3/filter-sort-key';
import {ReadingListItem} from '../_models/reading-list/reading-list';
import {PageFilter, PageFilterOptions} from './page-filter';
import {generateSeed} from './random';

/** Which of a reading list's items the filter leaves, for a page that already has them all. Only the ids load */
export class FilteredRows extends PageFilter<FilterEntity.Chapter> {
  private readonly load$ = new Subject<void>();
  private seed = generateSeed();

  private result = signal<LoadedIds | undefined>(undefined);
  private isBusy = signal(false);
  private hasLoadFailed = signal(false);

  readonly isLoading = this.isBusy.asReadonly();
  readonly hasFailed = this.hasLoadFailed.asReadonly();

  constructor(options: Omit<PageFilterOptions<FilterEntity.Chapter>, 'entity'>) {
    super({...options, entity: FilterEntity.Chapter});

    this.load$.pipe(
      switchMap(() => {
        const sort = this.sort();
        // Every item in its own order needs no request
        const ids$: Observable<number[] | null> = this.isDefault()
          ? of(null)
          : this.filterService.getReadingListChapterIds({scope: this.scope, filter: this.filter(), seed: this.seed});
        return ids$.pipe(
          map(ids => ({ids, sort})),
          catchError(() => {
            this.result.set(undefined);
            this.isBusy.set(false);
            this.hasLoadFailed.set(true);
            return EMPTY;
          }),
        );
      }),
      takeUntilDestroyed(),
    ).subscribe(result => {
      this.result.set(result);
      this.isBusy.set(false);
    });

    this.refresh();
  }

  /** The items the filter leaves, in its order. Empty until the ids are in */
  pick(items: ReadingListItem[]): ReadingListItem[] {
    const result = this.result();
    if (!result) return [];
    if (result.ids === null) return items;

    const ranks = new Map(result.ids.map((id, index) => [id, index]));
    const matches = items.filter(item => ranks.has(item.chapterId));
    // An issue can be in the list twice, and its id says nothing about the second place
    if (result.sort.field === FilterSortKey.ChapterReadingListOrder) {
      return result.sort.isAscending ? matches : matches.reverse();
    }

    return matches.sort((a, b) => ranks.get(a.chapterId)! - ranks.get(b.chapterId)!);
  }

  /** Loads the ids again after the list changed */
  refresh() {
    this.isBusy.set(true);
    this.hasLoadFailed.set(false);
    this.load$.next();
  }

  protected override load() {
    this.seed = generateSeed();
    this.refresh();
  }
}

interface LoadedIds {
  /** Null for every item */
  ids: number[] | null;
  sort: FilterSort;
}
