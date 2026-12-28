import {DestroyRef, effect, inject, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {EMPTY, Subject, switchMap} from 'rxjs';
import {catchError, debounceTime, filter} from 'rxjs/operators';
import {BulkSelectionEntityDataSource, BulkSelectionService} from '../cards/bulk-selection.service';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterResults} from '../_services/filter-v3.service';
import {JumpbarService} from '../_services/jumpbar.service';
import {Message, MessageHubService} from '../_services/message-hub.service';
import {PageFilter, PageFilterOptions} from './page-filter';
import {PagedSource} from './paged-source';
import {generateSeed} from './random';

export interface FilteredListOptions<E extends FilterEntity> extends PageFilterOptions<E> {
  /** What the cards are selected as. Leave out when the page has no bulk actions */
  selectAs?: BulkSelectionEntityDataSource;
  /** Whether this server event can change the results */
  refreshOn?: (message: Message<unknown>) => boolean;
  /** Loads which issues share a volume card. Only for issues */
  groupsVolumes?: boolean;
  /** Bulk changes show on the cards and nothing reloads, so an issue marked as read stays in an unread list for now */
  updatesInPlace?: boolean;
}

/**
 * The results of a page that has a filter: reads the filter from the link, loads the list, and keeps both current.
 * Call it where inject() works, on a route that uses filterV3Resolver
 */
export function filteredList<E extends FilterEntity>(options: FilteredListOptions<E>): FilteredList<E> {
  return new FilteredList(options);
}

export class FilteredList<E extends FilterEntity> extends PageFilter<E> {
  private readonly jumpbarService = inject(JumpbarService);
  private readonly bulkSelectionService = inject(BulkSelectionService);
  private readonly hubService = inject(MessageHubService);

  private readonly groupsVolumes: boolean;
  private readonly open$ = new Subject<ResumePosition>();

  private currentSource = signal<PagedSource<FilterResults[E]> | undefined>(undefined);
  private isOpening = signal(true);
  private hasOpenFailed = signal(false);

  /** Undefined until the first page is in */
  readonly source = this.currentSource.asReadonly();
  readonly isLoading = this.isOpening.asReadonly();
  readonly hasFailed = this.hasOpenFailed.asReadonly();

  constructor(options: FilteredListOptions<E>) {
    super(options);
    this.groupsVolumes = options.groupsVolumes ?? false;

    if (options.selectAs) {
      this.bulkSelectionService.registerPagedSource(options.selectAs, () => this.source());
      this.bulkSelectionService.registerPostAction(res => {
        if (res.effect === 'none') return;

        if (res.effect === 'update' && options.updatesInPlace) {
          this.update(res.entity);
        } else {
          this.refresh();
        }
      });
      inject(DestroyRef).onDestroy(() => this.bulkSelectionService.deselectAll());
    }

    this.open$.pipe(
      switchMap(start => this.createSource(start).open().pipe(
        catchError(() => {
          this.currentSource.set(undefined);
          this.isOpening.set(false);
          this.hasOpenFailed.set(true);
          return EMPTY;
        }),
      )),
      takeUntilDestroyed(),
    ).subscribe(source => {
      this.currentSource.set(source);
      this.isOpening.set(false);
    });

    effect(onCleanup => {
      const source = this.source();
      onCleanup(() => source?.destroy());
    });

    this.hubService.messages$.pipe(
      filter(message => options.refreshOn?.(message) ?? false),
      debounceTime(6000),
      takeUntilDestroyed(),
    ).subscribe(() => this.refresh());

    this.open(this.jumpbarService.getResume(this.location.path(true)));
  }

  /** Puts changed results on their cards */
  update(changed: FilterResults[E][]) {
    const byId = new Map(changed.map(item => [item.id, item]));
    this.source()?.update(item => byId.has(item.id), item => ({...item, ...byId.get(item.id)}));
  }

  /** Loads the same list again without moving the reader */
  refresh() {
    const source = this.source();
    if (source) {
      source.refresh();
    } else {
      this.open(this.jumpbarService.getResume(this.location.path(true)));
    }
  }

  protected override load() {
    this.bulkSelectionService.deselectAll();
    this.open();
  }

  private open(start: ResumePosition = {slot: 0, offset: 0, seed: generateSeed()}) {
    this.isOpening.set(true);
    this.hasOpenFailed.set(false);
    this.open$.next(start);
  }

  private createSource(start: ResumePosition): PagedSource<FilterResults[E]> {
    const request = {scope: this.scope, filter: this.filter(), seed: start.seed};
    return new PagedSource<FilterResults[E]>({
      start,
      loadPage: (page, pageSize, isOpening) => this.filterService.getPage(request, page, pageSize, {skipErrorToast: !isOpening}),
      loadJumpKeys: () => this.filterService.getJumpKeys(request),
      loadVolumeGroups: this.groupsVolumes ? () => this.filterService.getVolumeGroups(request) : undefined,
    });
  }
}
