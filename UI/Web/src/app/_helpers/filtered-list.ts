import {Location} from '@angular/common';
import {computed, effect, inject, signal} from '@angular/core';
import {takeUntilDestroyed, toSignal} from '@angular/core/rxjs-interop';
import {ActivatedRoute} from '@angular/router';
import {EMPTY, Subject, switchMap} from 'rxjs';
import {catchError, debounceTime, filter} from 'rxjs/operators';
import {BulkSelectionEntityDataSource, BulkSelectionService} from '../cards/bulk-selection.service';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {Filter} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterNode} from '../_models/metadata/v3/filter-group';
import {FilterRule} from '../_models/metadata/v3/filter-rule';
import {FilterResults, FilterV3Service} from '../_services/filter-v3.service';
import {JumpbarService} from '../_services/jumpbar.service';
import {Message, MessageHubService} from '../_services/message-hub.service';
import {createFilter, getSort, isSameFilter} from './filter-tree';
import {PagedSource} from './paged-source';
import {generateSeed} from './random';

export interface FilteredListOptions<E extends FilterEntity> {
  entity: E;
  /** What the page starts with when its link has no filter. The user can edit or remove them */
  defaultRules?: FilterNode[];
  /** Always applied and never shown, such as the collection being viewed */
  scope?: FilterRule[];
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

export class FilteredList<E extends FilterEntity> {
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly filterService = inject(FilterV3Service);
  private readonly jumpbarService = inject(JumpbarService);
  private readonly bulkSelectionService = inject(BulkSelectionService);
  private readonly hubService = inject(MessageHubService);

  private readonly options: FilteredListOptions<E>;
  private readonly defaultFilter: Filter<E>;
  private readonly open$ = new Subject<ResumePosition>();

  private currentFilter = signal<Filter<E>>(undefined!);
  private currentLinkTitle = signal<string | null>(this.route.snapshot.queryParamMap.get('title'));
  private currentSource = signal<PagedSource<FilterResults[E]> | undefined>(undefined);
  private isOpening = signal(true);
  private hasOpenFailed = signal(false);

  readonly filter = this.currentFilter.asReadonly();
  /** From the link that opened the page. It describes that filter, so it goes away when the rules change */
  readonly linkTitle = this.currentLinkTitle.asReadonly();
  /** Undefined until the first page is in */
  readonly source = this.currentSource.asReadonly();
  readonly isLoading = this.isOpening.asReadonly();
  readonly hasFailed = this.hasOpenFailed.asReadonly();

  private readonly catalogue = toSignal(this.filterService.getCatalogue().pipe(catchError(() => EMPTY)));
  /** What the list is sorted by, in words */
  readonly sortLabel = computed(() => {
    const sorts = this.catalogue()?.entities.find(entity => entity.value === this.options.entity)?.sorts;
    return sorts?.find(sort => sort.value === getSort(this.filter()).field)?.label ?? '';
  });

  constructor(options: FilteredListOptions<E>) {
    this.options = options;
    this.defaultFilter = createFilter(options.entity, options.defaultRules);
    this.currentFilter.set(this.route.snapshot.data['filter'] ?? this.defaultFilter);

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

    this.open(this.jumpbarService.getResume(this.location.path()));
  }

  /** Shows the results of another filter or sort, from the top. A filter for another entity opens that entity's page */
  apply(filter: Filter) {
    if (filter.entity !== this.options.entity) {
      this.filterService.openFilter(filter).subscribe();
      return;
    }

    if (!isSameFilter({...filter, sort: null}, {...this.filter(), sort: null})) {
      this.currentLinkTitle.set(null);
    }

    this.currentFilter.set(filter as Filter<E>);
    this.bulkSelectionService.deselectAll();
    this.open();
    this.filterService.updateUrl(filter, this.defaultFilter, {title: this.linkTitle()}).subscribe();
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
      this.open(this.jumpbarService.getResume(this.location.path()));
    }
  }

  private open(start: ResumePosition = {slot: 0, offset: 0, seed: generateSeed()}) {
    this.isOpening.set(true);
    this.hasOpenFailed.set(false);
    this.open$.next(start);
  }

  private createSource(start: ResumePosition): PagedSource<FilterResults[E]> {
    const request = {scope: this.options.scope ?? [], filter: this.filter(), seed: start.seed};
    return new PagedSource<FilterResults[E]>({
      start,
      loadPage: (page, pageSize, isOpening) => this.filterService.getPage(request, page, pageSize, {skipErrorToast: !isOpening}),
      loadJumpKeys: () => this.filterService.getJumpKeys(request),
      loadVolumeGroups: this.options.groupsVolumes ? () => this.filterService.getVolumeGroups(request) : undefined,
    });
  }
}
