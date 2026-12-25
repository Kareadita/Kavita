import {computed, signal} from '@angular/core';
import {defer, forkJoin, from, Observable, of, Subscription, throwError} from 'rxjs';
import {last, map, mergeMap, switchMap, tap, toArray} from 'rxjs/operators';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {VolumeGroup} from '../_models/metadata/v3/volume-group';
import {PaginatedResult} from '../_models/pagination';
import {CardSource} from './card-source';
import {hasGoodSpread, pageJumpKeys} from './jump-keys';

const pageSize = 100;
const maxRequests = 2;
/** Loading many pages at once takes one request for this many */
const pagesPerBlock = 10;

export interface PagedSourceOptions<T> {
  /** Pages count from 1. After opening, a failure shows in `loadError`, so it needs no toast */
  loadPage: (page: number, pageSize: number, isOpening: boolean) => Observable<PaginatedResult<T[]>>;
  /** Empty when the sort has nothing to group by */
  loadJumpKeys: () => Observable<JumpKey[]>;
  /** Which results share a card. Leave out when each has its own */
  loadVolumeGroups?: () => Observable<VolumeGroup[]>;
  /** Where the list opens. Defaults to the top */
  start?: ResumePosition;
}

/** The list changed while slots were selected, so some of them may stand for another result than the user picked */
export class ListChangedError extends Error {}

/**
 * One list of results, loaded in pages wherever the reader is. A slot is a result's position in the whole list.
 * A new filter or sort is a new source
 */
export class PagedSource<T> implements CardSource<T> {
  private readonly options: PagedSourceOptions<T>;

  private pages = signal<ReadonlyMap<number, T[]>>(new Map());
  private totalItems = signal(0);
  private letters = signal<JumpKey[] | undefined>(undefined);
  private groups = signal<VolumeGroup[]>([]);
  private hasPageError = signal(false);
  private hasLettersError = signal(false);

  readonly start: ResumePosition;
  readonly total = this.totalItems.asReadonly();
  private readonly spreadKeys = computed(() => {
    const keys = this.letters();
    return keys && hasGoodSpread(keys) ? keys : undefined;
  });
  /** Undefined until they arrive. Page numbers when the server's keys would not split the list well */
  readonly jumpKeys = computed(() => this.letters() && (this.spreadKeys() ?? pageJumpKeys(this.total())));
  readonly jumpKeyKind = computed(() => {
    const [key] = this.letters() ?? [];
    if (this.spreadKeys() || !this.letters()) return key?.kind ?? JumpKeyKind.Letter;
    return key ? JumpKeyKind.PageInstead : JumpKeyKind.Page;
  });
  readonly volumeGroups = this.groups.asReadonly();
  /** The last request failed. Its slots load again when they are next asked for */
  readonly loadError = computed(() => this.hasPageError() || this.hasLettersError());

  private readonly requests = new Map<number, Subscription>();
  private queue: number[] = [];
  private refreshRequest: Subscription | undefined;
  private lettersRequest: Subscription | undefined;
  private range: SlotRange;

  /** Set while a selection holds every result in its slot */
  private isSelected: ((slot: number) => boolean) | undefined;
  /** The server's list is known to differ from this one */
  private isStale = false;
  /** Selected before their page loaded from a changed list, so nobody has seen what is in them */
  private readonly doubtfulSlots = new Set<number>();

  constructor(options: PagedSourceOptions<T>) {
    this.options = options;
    this.start = options.start ?? {slot: 0, offset: 0};
    this.range = {from: this.start.slot, to: this.start.slot, direction: 1};
  }

  /** Emits this source once its first pages are in */
  open(): Observable<PagedSource<T>> {
    this.loadLetters();

    return this.requestList([Math.floor(this.start.slot / pageSize)], true).pipe(
      tap(list => this.replaceList(list)),
      map(() => this),
    );
  }

  /** Undefined while the slot's page is loading */
  itemAt(slot: number): T | undefined {
    return this.pages().get(Math.floor(slot / pageSize))?.[slot % pageSize];
  }

  resultSlot(slot: number): number {
    return slot;
  }

  /** Loads the pages these slots are on, then the next one in the scroll direction. Drops requests for any other page */
  ensureRange(from: number, to: number, direction: 1 | -1 = 1) {
    this.range = {from, to, direction};
    // It loads the range itself when it is done
    if (this.refreshRequest) return;

    const visible = this.pagesOf(this.range);
    const ahead = direction === 1 ? visible[visible.length - 1] + 1 : visible[0] - 1;
    const wanted = [...visible, ahead].filter(page => page >= 0 && page <= this.lastPage() && !this.pages().has(page));

    for (const [page, request] of this.requests) {
      if (wanted.includes(page)) continue;
      request.unsubscribe();
      this.requests.delete(page);
    }

    this.queue = wanted.filter(page => !this.requests.has(page));
    this.loadNext();
  }

  /**
   * Emits the result in each slot, once all of them are loaded. Fails when a page fails, and with a ListChangedError when
   * the slots can't be trusted anymore
   * @param getSlots Read again after loading, so slots added or dropped meanwhile count
   */
  resolve(getSlots: () => number[]): Observable<T[]> {
    return defer(() => {
      const slots = getSlots();
      const pages = [...new Set(slots.map(slot => Math.floor(slot / pageSize)))];
      const missing = pages.filter(page => !this.pages().has(page));
      if (slots.some(slot => this.doubtfulSlots.has(slot)) || (this.isStale && missing.length > 0)) {
        return throwError(() => new ListChangedError());
      }

      if (missing.length > 0) return this.loadMissing(missing).pipe(switchMap(() => this.resolve(getSlots)));

      return of(slots.map(slot => this.itemAt(slot)!));
    });
  }

  /** Loads the total, the letters, the groups and the pages in view again. What is on screen stays until they are in */
  refresh() {
    this.isStale = true;
    if (this.isSelected) return;

    this.cancelPages();
    this.refreshRequest?.unsubscribe();
    this.loadLetters();

    this.refreshRequest = this.requestList(this.pagesOf(this.range)).subscribe({
      next: list => {
        this.refreshRequest = undefined;
        this.replaceList(list);
        this.ensureRange(this.range.from, this.range.to, this.range.direction);
      },
      error: () => {
        this.refreshRequest = undefined;
        this.hasPageError.set(true);
      },
    });
  }

  /** Keeps every result in its slot until `release`. A refresh waits */
  hold(isSelected: (slot: number) => boolean) {
    this.isSelected = isSelected;
    if (!this.refreshRequest) return;

    this.refreshRequest.unsubscribe();
    this.refreshRequest = undefined;
    if (this.letters() !== undefined) {
      this.lettersRequest?.unsubscribe();
    }
    this.ensureRange(this.range.from, this.range.to, this.range.direction);
  }

  release() {
    if (!this.isSelected) return;
    this.isSelected = undefined;
    if (this.isStale) {
      this.refresh();
    }
  }

  /** Loads whatever failed again */
  retry() {
    this.hasPageError.set(false);
    if (this.isStale && !this.isSelected) {
      this.refresh();
      return;
    }

    if (this.hasLettersError()) {
      this.loadLetters();
    }
    this.ensureRange(this.range.from, this.range.to, this.range.direction);
  }

  update(isMatch: (item: T) => boolean, change: (item: T) => T) {
    this.pages.update(pages => new Map([...pages].map(([page, rows]) =>
      [page, rows.some(isMatch) ? rows.map(item => isMatch(item) ? change(item) : item) : rows])));
  }

  destroy() {
    this.cancelPages();
    this.refreshRequest?.unsubscribe();
    this.lettersRequest?.unsubscribe();
  }

  private loadNext() {
    while (this.requests.size < maxRequests && this.queue.length > 0) {
      this.loadPage(this.queue.shift()!);
    }
  }

  private loadPage(page: number) {
    this.requests.set(page, this.options.loadPage(page + 1, pageSize, false).subscribe({
      next: response => {
        this.requests.delete(page);
        this.hasPageError.set(false);

        // The list changed since the other pages loaded, so every slot may hold another result now
        if (response.pagination.totalItems !== this.totalItems()) {
          this.refresh();
          if (!this.isSelected) return;
        }

        if (this.isStale) {
          this.markDoubtful(page);
        }
        this.pages.update(pages => new Map(pages).set(page, response.result));
        this.loadNext();
      },
      error: () => {
        this.requests.delete(page);
        this.hasPageError.set(true);
        this.loadNext();
      },
    }));
  }

  private markDoubtful(page: number) {
    const first = page * pageSize;
    for (let slot = first; slot < first + pageSize; slot++) {
      if (this.isSelected?.(slot)) {
        this.doubtfulSlots.add(slot);
      }
    }
  }

  private loadMissing(pages: number[]): Observable<unknown> {
    return this.requestPages(pages).pipe(
      tap(load => {
        if (load.total !== this.totalItems()) {
          this.isStale = true;
          throw new ListChangedError();
        }

        this.pages.update(loaded => new Map([...load.pages, ...loaded]));
      }),
      last(),
    );
  }

  /** Emits once per request. Three or more pages of a block share one */
  private requestPages(pages: number[], isOpening: boolean = false): Observable<LoadedPages<T>> {
    const blocks = new Map<number, number[]>();
    for (const page of pages) {
      const block = Math.floor(page / pagesPerBlock);
      blocks.set(block, [...blocks.get(block) ?? [], page]);
    }

    const requests = [...blocks].flatMap(([block, wanted]) => wanted.length < 3
      ? wanted.map(page => ({first: page, request: {page: page + 1, size: pageSize}, wanted: [page]}))
      : [{first: block * pagesPerBlock, request: {page: block + 1, size: pageSize * pagesPerBlock}, wanted}]);

    return from(requests).pipe(
      mergeMap(({first, request, wanted}) => this.options.loadPage(request.page, request.size, isOpening).pipe(
        map(response => ({
          total: response.pagination.totalItems,
          pages: new Map(wanted.map(page => [page, response.result.slice((page - first) * pageSize, (page - first + 1) * pageSize)])),
        })),
      ), maxRequests),
    );
  }

  private loadLetters() {
    this.lettersRequest?.unsubscribe();
    this.lettersRequest = this.options.loadJumpKeys().subscribe({
      next: keys => {
        this.hasLettersError.set(false);
        this.letters.set(keys);
      },
      error: () => {
        this.hasLettersError.set(true);
        this.letters.update(keys => keys ?? []);
      },
    });
  }

  private requestList(pages: number[], isOpening: boolean = false): Observable<LoadedList<T>> {
    return forkJoin({
      loads: this.requestPages(pages, isOpening).pipe(toArray()),
      groups: this.options.loadVolumeGroups?.() ?? of([]),
    });
  }

  private replaceList({loads, groups}: LoadedList<T>) {
    this.isStale = false;
    this.doubtfulSlots.clear();
    this.hasPageError.set(false);
    this.pages.set(new Map(loads.flatMap(load => [...load.pages])));
    this.groups.set(groups);
    this.totalItems.set(loads[loads.length - 1].total);
  }

  private cancelPages() {
    this.requests.forEach(request => request.unsubscribe());
    this.requests.clear();
    this.queue = [];
  }

  /** At least one page, also for an empty list */
  private pagesOf(range: SlotRange): number[] {
    const last = Math.min(Math.floor(range.to / pageSize), this.lastPage());
    const first = Math.min(Math.floor(range.from / pageSize), last);
    return Array.from({length: last - first + 1}, (_, i) => first + i);
  }

  private lastPage() {
    return Math.max(Math.ceil(this.totalItems() / pageSize) - 1, 0);
  }
}

interface LoadedPages<T> {
  total: number;
  pages: Map<number, T[]>;
}

interface LoadedList<T> {
  loads: LoadedPages<T>[];
  groups: VolumeGroup[];
}

interface SlotRange {
  from: number;
  to: number;
  direction: 1 | -1;
}
