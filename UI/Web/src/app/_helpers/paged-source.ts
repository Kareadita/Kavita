import {signal} from '@angular/core';
import {forkJoin, Observable, Subscription} from 'rxjs';
import {map, tap} from 'rxjs/operators';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {PaginatedResult} from '../_models/pagination';

const pageSize = 100;
const maxRequests = 2;

export interface PagedSourceOptions<T> {
  /** Pages count from 1 */
  loadPage: (page: number, pageSize: number) => Observable<PaginatedResult<T[]>>;
  /** Leave out when the sort has no letters */
  loadJumpKeys?: () => Observable<JumpKey[]>;
  /** Where the list opens. Defaults to the top */
  start?: ResumePosition;
}

/**
 * One list of results, loaded in pages wherever the reader is. A slot is a result's position in the whole list.
 * A new filter or sort is a new source
 */
export class PagedSource<T> {
  private readonly options: PagedSourceOptions<T>;

  private pages = signal<ReadonlyMap<number, T[]>>(new Map());
  private totalItems = signal(0);
  private letters = signal<JumpKey[] | undefined>(undefined);
  private hasError = signal(false);

  readonly start: ResumePosition;
  readonly hasLetters: boolean;
  readonly total = this.totalItems.asReadonly();
  /** Undefined until they arrive */
  readonly jumpKeys = this.letters.asReadonly();
  /** The last request failed. Its slots load again when they are next asked for */
  readonly loadError = this.hasError.asReadonly();

  private readonly requests = new Map<number, Subscription>();
  private queue: number[] = [];
  private refreshRequest: Subscription | undefined;
  private lettersRequest: Subscription | undefined;
  private range: SlotRange;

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
    return this.options.loadPage(page + 1, pageSize).pipe(
      tap(response => this.replacePages([page], [response])),
      map(() => this),
    );
  }

  /** Undefined while the slot's page is loading */
  itemAt(slot: number): T | undefined {
    return this.pages().get(Math.floor(slot / pageSize))?.[slot % pageSize];
  }

  /** Every loaded item at its own slot, with holes for the rest */
  loadedItems(): T[] {
    const items: T[] = [];
    for (const [page, rows] of this.pages()) {
      rows.forEach((item, i) => items[page * pageSize + i] = item);
    }

    return items;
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

  /** Loads the total, the letters and the pages in view again. What is on screen stays until they are in */
  refresh() {
    this.cancelPages();
    this.refreshRequest?.unsubscribe();
    this.loadLetters();

    const pages = this.pagesOf(this.range);
    this.refreshRequest = forkJoin(pages.map(page => this.options.loadPage(page + 1, pageSize))).subscribe({
      next: responses => {
        this.refreshRequest = undefined;
        this.replacePages(pages, responses);
        this.ensureRange(this.range.from, this.range.to, this.range.direction);
      },
      error: () => {
        this.refreshRequest = undefined;
        this.hasError.set(true);
      },
    });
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
    this.requests.set(page, this.options.loadPage(page + 1, pageSize).subscribe({
      next: response => {
        this.requests.delete(page);
        this.hasError.set(false);

        // The list changed since the other pages loaded, so every slot may hold another result now
        if (response.pagination.totalItems !== this.totalItems()) {
          this.refresh();
          return;
        }

        this.pages.update(pages => new Map(pages).set(page, response.result));
        this.loadNext();
      },
      error: () => {
        this.requests.delete(page);
        this.hasError.set(true);
        this.loadNext();
      },
    }));
  }

  private loadLetters() {
    this.lettersRequest?.unsubscribe();
    this.lettersRequest = this.options.loadJumpKeys?.().subscribe({
      next: keys => this.letters.set(keys),
      error: () => this.letters.update(keys => keys ?? []),
    });
  }

  private replacePages(pages: number[], responses: PaginatedResult<T[]>[]) {
    this.hasError.set(false);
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
