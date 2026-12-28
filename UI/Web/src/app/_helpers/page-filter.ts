import {Location} from '@angular/common';
import {computed, inject, signal} from '@angular/core';
import {takeUntilDestroyed, toSignal} from '@angular/core/rxjs-interop';
import {ActivatedRoute, convertToParamMap} from '@angular/router';
import {EMPTY, of, switchMap} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {Filter, FilterSort} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterNode} from '../_models/metadata/v3/filter-group';
import {FilterRule} from '../_models/metadata/v3/filter-rule';
import {OpenSavedFilter} from '../_models/metadata/v3/saved-filter';
import {FilterV3Service} from '../_services/filter-v3.service';
import {createFilter, getSort, isSameFilter, withoutScope} from './filter-tree';
import {savedFilterIdParam} from './smart-filter-link';

/** The rules a page adds itself, for each entity it has a list of */
export type FilterScopes = Partial<Record<FilterEntity, FilterRule[]>>;

export interface PageFilterOptions<E extends FilterEntity> {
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
}

/** The filter of a page: read from the link, kept in the link, and tied to the smart filter it came from. A subclass loads the results */
export abstract class PageFilter<E extends FilterEntity> {
  protected readonly location = inject(Location);
  protected readonly filterService = inject(FilterV3Service);
  private readonly route = inject(ActivatedRoute);

  private readonly entity: E;
  private readonly defaultFilter: Filter<E>;
  // Switching tabs clears the address, but the route still holds the filter the page was opened with
  private readonly hasLink = this.location.path().includes('?');
  private readonly linkParams = this.hasLink ? this.route.snapshot.queryParamMap : convertToParamMap({});

  private currentFilter = signal<Filter<E>>(undefined!);
  private currentLinkTitle = signal<string | null>(this.linkParams.get('title'));
  private savedFilterId = signal(Number(this.linkParams.get(savedFilterIdParam)) || null);
  private currentSavedFilter = signal<OpenSavedFilter | null>(null);

  readonly scope: FilterRule[];
  readonly scopes: FilterScopes;
  readonly filter = this.currentFilter.asReadonly();
  readonly sort = computed(() => getSort(this.filter(), this.scope));
  /** From the link that opened the page. It describes that filter, so it goes away when the rules change */
  readonly linkTitle = this.currentLinkTitle.asReadonly();
  /** The smart filter this page was opened with, or was saved as. Null when there is none the user can see */
  readonly savedFilter = this.currentSavedFilter.asReadonly();
  readonly isSavedFilterEdited = computed(() => {
    const open = this.savedFilter();
    return open !== null && !isSameFilter(open.stored, this.filter(), this.scope);
  });
  /** Whether the page shows what it does without a filter in its link */
  readonly isDefault = computed(() => isSameFilter(this.filter(), this.defaultFilter, this.scope));
  /** Whether the user left the rules as the page starts */
  readonly hasDefaultRules = computed(() => isSameFilter({...this.defaultFilter, root: this.filter().root}, this.defaultFilter));
  /** Whether there is something to save or clear that no smart filter holds yet */
  readonly hasUnsavedRules = computed(() => this.savedFilterId() === null && !this.hasDefaultRules());

  private readonly catalogue = toSignal(this.filterService.getCatalogue().pipe(catchError(() => EMPTY)));
  /** What the list is sorted by, in words */
  readonly sortLabel = computed(() => {
    const sorts = this.catalogue()?.entities.find(entity => entity.value === this.entity)?.sorts;
    return sorts?.find(sort => sort.value === this.sort().field)?.label ?? '';
  });

  protected constructor(options: PageFilterOptions<E>) {
    this.entity = options.entity;
    this.scope = options.scope ?? [];
    this.scopes = {...options.siblingScopes, [options.entity]: this.scope};
    this.defaultFilter = {
      ...createFilter(options.entity, options.defaultRules),
      sort: options.defaultSort,
      collapseSeriesRelationships: options.collapsesRelated,
    };
    // The link can hold the page's scope as a rule
    this.currentFilter.set(withoutScope((this.hasLink ? this.route.snapshot.data['filter'] : null) ?? this.defaultFilter, this.scope));

    this.loadSavedFilter();
  }

  /** The filter or sort changed, so the results load from the top */
  protected abstract load(): void;

  /**
   * Shows the results of another filter or sort, from the top. A filter for another entity opens that entity's page
   * @param saved The smart filter it comes from, when that is not the one already open
   */
  apply(filter: Filter, saved?: OpenSavedFilter | null) {
    if (filter.entity !== this.entity) {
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
    this.load();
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

  /** Back to what the page shows without a filter in its link */
  reset() {
    this.savedFilterId.set(null);
    this.currentSavedFilter.set(null);
    this.apply(this.defaultFilter);
  }

  private setSavedFilter(saved: OpenSavedFilter) {
    this.savedFilterId.set(saved.saved.id);
    this.currentSavedFilter.set(saved);
    this.currentLinkTitle.set(null);
  }

  private updateUrl() {
    this.filterService.updateUrl(this.filter(), this.defaultFilter, this.scope,
      {title: this.linkTitle(), savedFilterId: this.savedFilterId()}).subscribe();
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
}
