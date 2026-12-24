import {computed, signal} from '@angular/core';
import {defer, forkJoin, from, Observable, of, Subscription, throwError} from 'rxjs';
import {last, map, mergeMap, switchMap, tap} from 'rxjs/operators';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {PaginatedResult} from '../_models/pagination';

const pageSize = 100;
const maxRequests = 2;
/** Loading a long selection takes one request for this many pages */
const pagesPerBlock = 10;

export interface PagedSourceOptions<T> {
  /** Pages count from 1. After opening, a failure shows in `loadError`, so it needs no toast */
  loadPage: (page: number, pageSize: number, isOpening: boolean) => Observable<PaginatedResult<T[]>>;
  /** Leave out when the sort has no letters */
  loadJumpKeys?: () => Observable<JumpKey[]>;
  /** Where the list opens. Defaults to the top */
  start?: ResumePosition;
}

/** The list changed while slots were selected, so some of them may stand for another result than the user picked */
export class ListChangedError extends Error {}

/**
 * One list of results, loaded in pages wherever the reader is. A slot is a result's position in the whole list.
 * A new filter or sort is a new source
 */
export class PagedSource<T> {
  private readonly options: PagedSourceOptions<T>;

  private pages = signal<ReadonlyMap<number, T[]>>(new Map());
  private totalItems = signal(0);
  private letters = signal<JumpKey[] | undefined>(undefined);
  private hasPageError = signal(false);
  private hasLettersError = signal(false);

  readonly start: ResumePosition;
  readonly hasLetters: boolean;
  readonly total = this.totalItems.asReadonly();
  /** Undefined until they arrive */
  readonly jumpKeys = this.letters.asReadonly();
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
    this.hasLetters = options.loadJumpKeys !== undefined;
    this.range = {from: this.start.slot, to: this.start.slot, direction: 1};
  }

  /** Emits this source once its first page is in */
  open(): Observable<PagedSource<T>> {
    this.loadLetters();

    const page = Math.floor(this.start.slot / pageSize);
    return this.options.loadPage(page + 1, pageSize, true).pipe(
      tap(response => this.replacePages([page], [response])),
      map(() => this),
    );
  }

  /** Undefined while the slot's page is loading */
  itemAt(slot: number): T | undefined {
    return this.pages().get(Math.floor(slot / pageSize))?.[slot % pageSize];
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

  /** Loads the total, the letters and the pages in view again. What is on screen stays until they are in */
  refresh() {
    this.isStale = true;
    if (this.isSelected) return;

    this.cancelPages();
    this.refreshRequest?.unsubscribe();
    this.loadLetters();

    const pages = this.pagesOf(this.range);
    this.refreshRequest = forkJoin(pages.map(page => this.options.loadPage(page + 1, pageSize, false))).subscribe({
      next: responses => {
        this.refreshRequest = undefined;
        this.replacePages(pages, responses);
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
    const blocks = new Map<number, number[]>();
    for (const page of pages) {
      const block = Math.floor(page / pagesPerBlock);
      blocks.set(block, [...blocks.get(block) ?? [], page]);
    }

    const loads = [...blocks].map(([block, missing]) => missing.length === 1
      ? {first: missing[0], request: {page: missing[0] + 1, size: pageSize}, missing}
      : {first: block * pagesPerBlock, request: {page: block + 1, size: pageSize * pagesPerBlock}, missing});

    return from(loads).pipe(
      mergeMap(({first, request, missing}) => this.options.loadPage(request.page, request.size, false).pipe(
        tap(response => {
          if (response.pagination.totalItems !== this.totalItems()) {
            this.isStale = true;
            throw new ListChangedError();
          }

          this.pages.update(loaded => {
            const next = new Map(loaded);
            for (const page of missing.filter(page => !next.has(page))) {
              const start = (page - first) * pageSize;
              next.set(page, response.result.slice(start, start + pageSize));
            }
            return next;
          });
        }),
      ), maxRequests),
      last(),
    );
  }

  private loadLetters() {
    this.lettersRequest?.unsubscribe();
    this.lettersRequest = this.options.loadJumpKeys?.().subscribe({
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

  private replacePages(pages: number[], responses: PaginatedResult<T[]>[]) {
    this.isStale = false;
    this.doubtfulSlots.clear();
    this.hasPageError.set(false);
    this.pages.set(new Map(pages.map((page, i) => [page, responses[i].result])));
    this.totalItems.set(responses[responses.length - 1].pagination.totalItems);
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

interface SlotRange {
  from: number;
  to: number;
  direction: 1 | -1;
}
