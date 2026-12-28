import {Location} from '@angular/common';
import {computed, inject, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {ActivatedRoute} from '@angular/router';
import {catchError, EMPTY, Observable, startWith, Subject, switchMap} from 'rxjs';
import {BrowseGenre} from '../_models/metadata/browse/browse-genre';
import {allBrowseMetadataSorts, BrowseMetadataRequest, BrowseMetadataSort} from '../_models/metadata/browse/browse-metadata-request';
import {BrowseTag} from '../_models/metadata/browse/browse-tag';
import {FilterSort} from '../_models/metadata/v3/filter';
import {PaginatedResult} from '../_models/pagination';
import {JumpbarService} from '../_services/jumpbar.service';
import {readSort, writeListLink} from './list-link';

const sortFields = allBrowseMetadataSorts.map(String);

/**
 * The genres or tags of a browse page, with its name search and sort kept in the link.
 * Call it where inject() works
 */
export function browseMetadataList<T extends BrowseGenre | BrowseTag>(
  fetch: (request: BrowseMetadataRequest) => Observable<PaginatedResult<T[]>>,
): BrowseMetadataList<T> {
  return new BrowseMetadataList(fetch);
}

export class BrowseMetadataList<T extends BrowseGenre | BrowseTag> {
  private readonly location = inject(Location);
  private readonly jumpbarService = inject(JumpbarService);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;
  private readonly load$ = new Subject<void>();

  private currentItems = signal<T[]>([]);
  private isFetching = signal(true);
  private hasFetchFailed = signal(false);
  private currentText = signal(this.params.get('text') ?? '');
  private currentSort = signal(readSort(this.params, sortFields));

  readonly items = this.currentItems.asReadonly();
  readonly isLoading = this.isFetching.asReadonly();
  readonly hasFailed = this.hasFetchFailed.asReadonly();
  readonly text = this.currentText.asReadonly();
  readonly sort = this.currentSort.asReadonly();
  readonly isFiltered = computed(() => this.text().trim() !== '');
  /** Letters only lead somewhere while the list is in name order */
  readonly jumpKeys = computed(() => {
    const {field, isAscending} = this.sort();
    if (Number(field) !== BrowseMetadataSort.Name) return [];

    const keys = this.jumpbarService.getJumpKeys(this.items(), (item: T) => item.title);
    return isAscending ? keys : keys.reverse();
  });

  constructor(fetch: (request: BrowseMetadataRequest) => Observable<PaginatedResult<T[]>>) {
    this.load$.pipe(
      startWith(undefined),
      switchMap(() => fetch({
        name: this.text().trim(),
        sortBy: Number(this.sort().field),
        isAscending: this.sort().isAscending,
      }).pipe(catchError(() => {
        this.currentItems.set([]);
        this.hasFetchFailed.set(true);
        this.isFetching.set(false);
        return EMPTY;
      }))),
      takeUntilDestroyed(),
    ).subscribe(({result}) => {
      this.currentItems.set(result);
      this.isFetching.set(false);
    });
  }

  changeText(text: string) {
    this.currentText.set(text);
    this.onListChanged();
  }

  changeSort(sort: FilterSort) {
    this.currentSort.set(sort);
    this.onListChanged();
  }

  load() {
    this.isFetching.set(true);
    this.hasFetchFailed.set(false);
    this.load$.next();
  }

  private onListChanged() {
    writeListLink(this.location, this.sort(), sortFields[0], {text: this.text().trim()});
    this.load();
  }
}
