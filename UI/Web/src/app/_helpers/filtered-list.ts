import {Location} from '@angular/common';
import {computed, DestroyRef, effect, inject, signal} from '@angular/core';
import {takeUntilDestroyed, toSignal} from '@angular/core/rxjs-interop';
import {ActivatedRoute, convertToParamMap} from '@angular/router';
import {EMPTY, of, Subject, switchMap} from 'rxjs';
import {catchError, debounceTime, filter} from 'rxjs/operators';
import {BulkSelectionEntityDataSource, BulkSelectionService} from '../cards/bulk-selection.service';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {Filter, FilterSort} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterNode} from '../_models/metadata/v3/filter-group';
import {FilterRule} from '../_models/metadata/v3/filter-rule';
import {OpenSavedFilter} from '../_models/metadata/v3/saved-filter';
import {FilterResults, FilterV3Service} from '../_services/filter-v3.service';
import {JumpbarService} from '../_services/jumpbar.service';
import {Message, MessageHubService} from '../_services/message-hub.service';
import {createFilter, getSort, isSameFilter, withoutScope} from './filter-tree';
import {PagedSource} from './paged-source';
import {generateSeed} from './random';
import {savedFilterIdParam} from './smart-filter-link';

/** The rules a page adds itself, for each entity it has a list of */
export type FilterScopes = Partial<Record<FilterEntity, FilterRule[]>>;

export interface FilteredListOptions<E extends FilterEntity> {
  entity: E;
  /** What the page starts with when its link has no filter. The user can edit or remove them */
  defaultRules?: FilterNode[];
  /** What the page starts sorted by when its link has no filter. Leave out for the server's own order */
  defaultSort?: FilterSort;
  /** Always applied and never shown, such as the collection being viewed. Saved with a smart filter made on the page */
  scope?: FilterRule[];
  /** Lists in the page's other tabs. A filter for one of them opens on this page instead of on the entity's own page */
  siblingScopes?: FilterScopes;
  /** Whether related series start as one card. Leave out to follow the user's preference */
  collapsesRelated?: boolean;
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
  // Switching tabs clears the address, but the route still holds the filter the page was opened with
  private readonly hasLink = this.location.path().includes('?');
  private readonly linkParams = this.hasLink ? this.route.snapshot.queryParamMap : convertToParamMap({});

  private currentFilter = signal<Filter<E>>(undefined!);
  private currentLinkTitle = signal<string | null>(this.linkParams.get('title'));
  private savedFilterId = signal(Number(this.linkParams.get(savedFilterIdParam)) || null);
  private currentSavedFilter = signal<OpenSavedFilter | null>(null);
  private currentSource = signal<PagedSource<FilterResults[E]> | undefined>(undefined);
  private isOpening = signal(true);
  private hasOpenFailed = signal(false);

  readonly scope: FilterRule[];
  readonly scopes: FilterScopes;
  readonly filter = this.currentFilter.asReadonly();
  /** From the link that opened the page. It describes that filter, so it goes away when the rules change */
  readonly linkTitle = this.currentLinkTitle.asReadonly();
  /** The smart filter this page was opened with, or was saved as. Null when there is none the user can see */
  readonly savedFilter = this.currentSavedFilter.asReadonly();
  readonly isSavedFilterEdited = computed(() => {
    const open = this.savedFilter();
    return open !== null && !isSameFilter(open.stored, this.filter());
  });
  /** Whether the user left the rules as the page starts */
  readonly hasDefaultRules = computed(() => isSameFilter({...this.defaultFilter, root: this.filter().root}, this.defaultFilter));
  /** Whether there is something to save or clear that no smart filter holds yet */
  readonly hasUnsavedRules = computed(() => this.savedFilterId() === null && !this.hasDefaultRules());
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
    this.scope = options.scope ?? [];
    this.scopes = {...options.siblingScopes, [options.entity]: this.scope};
    this.defaultFilter = {
      ...createFilter(options.entity, options.defaultRules),
      sort: options.defaultSort,
      collapseSeriesRelationships: options.collapsesRelated,
    };
    // Links from before v3 hold the page's scope as a rule
    this.currentFilter.set(withoutScope((this.hasLink ? this.route.snapshot.data['filter'] : null) ?? this.defaultFilter, this.scope));

    this.loadSavedFilter();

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

  /**
   * Shows the results of another filter or sort, from the top. A filter for another entity opens that entity's page
   * @param saved The smart filter it comes from, when that is not the one already open
   */
  apply(filter: Filter, saved?: OpenSavedFilter | null) {
    if (filter.entity !== this.options.entity) {
      const path = this.scopes[filter.entity] ? this.location.path().split('?')[0] : undefined;
      this.filterService.openFilter(filter, {savedFilterId: saved?.saved.id ?? this.savedFilterId(), path}).subscribe();
      return;
    }

    if (saved) {
      this.setSavedFilter(saved);
    }

    if (!isSameFilter({...filter, sort: null}, {...this.filter(), sort: null})) {
      this.currentLinkTitle.set(null);
    }

    this.currentFilter.set(filter as Filter<E>);
    this.bulkSelectionService.deselectAll();
    this.open();
    this.updateUrl();
  }

  /** The results on the page were saved as this smart filter, so nothing has to load */
  markSaved(saved: OpenSavedFilter) {
    this.currentFilter.set(saved.stored as Filter<E>);
    this.setSavedFilter(saved);
    this.updateUrl();
  }

  /** Back to the rules the page starts with. The sort and the limit stay */
  clearRules() {
    this.apply({...this.filter(), name: null, root: this.defaultFilter.root});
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

  private setSavedFilter(saved: OpenSavedFilter) {
    this.savedFilterId.set(saved.saved.id);
    this.currentSavedFilter.set(saved);
    this.currentLinkTitle.set(null);
  }

  private updateUrl() {
    this.filterService.updateUrl(this.filter(), this.defaultFilter, {title: this.linkTitle(), savedFilterId: this.savedFilterId()}).subscribe();
  }

  private loadSavedFilter() {
    const id = this.savedFilterId();
    if (id === null) return;

    this.filterService.getSavedFilters().pipe(
      switchMap(filters => {
        const saved = filters.find(f => f.id === id && f.filter !== null);
        return saved ? this.filterService.openSaved(saved, this.scope) : of(null);
      }),
      catchError(() => EMPTY),
      takeUntilDestroyed(),
    ).subscribe(saved => {
      if (this.savedFilterId() !== id) return;

      this.savedFilterId.set(saved?.saved.id ?? null);
      this.currentSavedFilter.set(saved);
    });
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
      loadVolumeGroups: this.options.groupsVolumes ? () => this.filterService.getVolumeGroups(request) : undefined,
    });
  }
}
