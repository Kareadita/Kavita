import {Location} from '@angular/common';
import {HttpClient, HttpContext, HttpParams} from '@angular/common/http';
import {inject, Injectable} from '@angular/core';
import {NavigationBehaviorOptions, Router} from '@angular/router';
import {Observable, of, switchMap, throwError} from 'rxjs';
import {catchError, map, shareReplay} from 'rxjs/operators';
import {environment} from '../../environments/environment';
import {Annotation} from '../book-reader/_models/annotations/annotation';
import {
  createFilter,
  createRule,
  includesScope,
  isSameFilter,
  needsScopeToSort,
  withNewIds,
  withOfferedComparisons,
  withoutIds,
  withoutScope,
  withScope
} from '../_helpers/filter-tree';
import {FilterRowCard, toRowCards} from '../_helpers/filter-row';
import {generateSeed} from '../_helpers/random';
import {FilterLinkOptions, OpenFilterOptions, toFilterQuery} from '../_helpers/smart-filter-link';
import {SKIP_ERROR_TOAST} from '../_interceptors/error.interceptor';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {BrowsePerson} from '../_models/metadata/browse/browse-person';
import {QueryContext} from '../_models/metadata/v2/query-context';
import {FieldCatalogue} from '../_models/metadata/v3/field-catalogue';
import {Filter} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterNodeType} from '../_models/metadata/v3/filter-node-type';
import {FilterOption, FilterOptionsRequest} from '../_models/metadata/v3/filter-option';
import {FilterRequest} from '../_models/metadata/v3/filter-request';
import {FilterRule, FilterRuleComparison} from '../_models/metadata/v3/filter-rule';
import {OpenSavedFilter, SavedFilter} from '../_models/metadata/v3/saved-filter';
import {VolumeGroup} from '../_models/metadata/v3/volume-group';
import {PaginatedResult} from '../_models/pagination';
import {ReadingList} from '../_models/reading-list/reading-list';
import {Series} from '../_models/series';
import {StandaloneChapter} from '../_models/standalone-chapter';
import {UtilityService} from '../shared/_services/utility.service';
import {TextResonse} from '../_types/text-response';
import {AccountService} from './account.service';

@Injectable({
  providedIn: 'root'
})
export class FilterV3Service {
  private readonly httpClient = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly accountService = inject(AccountService);
  private readonly utilityService = inject(UtilityService);

  private readonly baseUrl = environment.apiUrl + 'filter/v3';

  private catalogue: CachedCatalogue | undefined;

  /** Requested once, then again only when the user, their role or their language changes */
  getCatalogue(): Observable<FieldCatalogue> {
    const user = this.accountService.currentUser();
    const key = `${user?.id}|${this.accountService.hasAdminRole()}|${user?.preferences?.locale}`;
    if (this.catalogue?.key === key) return this.catalogue.response$;

    const response$ = this.httpClient.get<FieldCatalogue>(`${this.baseUrl}/fields`).pipe(
      catchError(error => {
        this.catalogue = undefined;
        return throwError(() => error);
      }),
      shareReplay(1),
    );
    this.catalogue = {key, response$};

    return response$;
  }

  getOptions(request: FilterOptionsRequest): Observable<PaginatedResult<FilterOption[]>> {
    return this.httpClient.post<FilterOption[]>(`${this.baseUrl}/options`, request, {observe: 'response'}).pipe(
      map(response => this.utilityService.createPaginatedResult<FilterOption>(response)));
  }

  /** Runs while the user edits, so a failure shows no toast */
  getCount(request: FilterRequest, context: QueryContext = QueryContext.None): Observable<number> {
    return this.httpClient.post<number>(`${this.baseUrl}/count`, this.toRequestBody(request), {
      params: {context},
      context: new HttpContext().set(SKIP_ERROR_TOAST, true),
    });
  }

  /** Where each letter or year starts in the results. Empty when the sort has neither. A failure shows no toast */
  getJumpKeys(request: FilterRequest, context: QueryContext = QueryContext.None): Observable<JumpKey[]> {
    return this.httpClient.post<JumpKey[]>(`${this.baseUrl}/jump-keys`, this.toRequestBody(request), {
      params: {context},
      context: new HttpContext().set(SKIP_ERROR_TOAST, true),
    });
  }

  /** Which issue results are neighbours of the same volume. A failure shows no toast */
  getVolumeGroups(request: FilterRequest, context: QueryContext = QueryContext.None): Observable<VolumeGroup[]> {
    return this.httpClient.post<VolumeGroup[]>(`${this.baseUrl}/chapters/volume-groups`, this.toRequestBody(request), {
      params: {context},
      context: new HttpContext().set(SKIP_ERROR_TOAST, true),
    });
  }

  /** The issues of a reading list that match, in the filter's order. The scope has to name the list */
  getReadingListChapterIds(request: FilterRequest): Observable<number[]> {
    return this.httpClient.post<number[]>(`${this.baseUrl}/chapters/ids`, this.toRequestBody(request));
  }

  getPage<E extends FilterEntity>(request: FilterRequest<E>, pageNum?: number, pageSize?: number,
                                  options: PageOptions = {}): Observable<PaginatedResult<FilterResults[E][]>> {
    let params = this.utilityService.addPaginationIfExists(new HttpParams().set('context', options.context ?? QueryContext.None), pageNum, pageSize);
    if (options.userId !== undefined) {
      params = params.set('userId', options.userId);
    }

    const context = new HttpContext().set(SKIP_ERROR_TOAST, options.skipErrorToast ?? false);
    return this.httpClient.post<FilterResults[E][]>(`${this.baseUrl}/${resultRoutes[request.filter.entity]}`,
      this.toRequestBody(request), {observe: 'response', params, context}).pipe(
      map(response => this.utilityService.createPaginatedResult<FilterResults[E]>(response)));
  }

  /** What getRowPage needs for each page of a saved filter's row */
  openRow(encodedFilter: string): Observable<FilterRequest> {
    return this.decode(encodedFilter).pipe(map(filter => ({scope: [], filter, seed: generateSeed()})));
  }

  /** Results as cards, without the libraries hidden from the dashboard. A volume's issues share a card, so there can be fewer than pageSize */
  getRowPage(request: FilterRequest, pageNum: number = 1, pageSize: number = 20): Observable<PaginatedResult<FilterRowCard[]>> {
    return this.getPage(request, pageNum, pageSize, {context: QueryContext.Dashboard}).pipe(
      map(({result, pagination}) => ({pagination, result: toRowCards(request.filter.entity, result)})));
  }

  encode(filter: Filter): Observable<string> {
    return this.httpClient.post<string>(`${this.baseUrl}/encode`, this.toFilterBody(filter), TextResonse);
  }

  /** For a link to the page that applies this scope itself */
  encodeForPage(filter: Filter, scope: FilterRule[]): Observable<string> {
    return this.encode(needsScopeToSort(filter) ? withScope(filter, scope) : filter);
  }

  /** Reads v2 strings too, and returns them as v3 */
  decode(encodedFilter: string): Observable<Filter> {
    return this.httpClient.post<Filter>(`${this.baseUrl}/decode`, {encodedFilter}).pipe(
      // The server writes "type" on children but not on the root
      map(filter => ({...filter, root: withNewIds({...filter.root, type: FilterNodeType.Group})})));
  }

  /** Like decode, with the comparisons the filter drawer offers. Comparisons that give the same results become one */
  decodeForEditing(encodedFilter: string): Observable<Filter> {
    return this.decode(encodedFilter).pipe(switchMap(filter => this.getCatalogue().pipe(
      map(catalogue => withOfferedComparisons(filter, catalogue)),
      catchError(() => of(filter)),
    )));
  }

  /** The user's own, and the ones other users promoted */
  getSavedFilters(): Observable<SavedFilter[]> {
    return this.httpClient.get<SavedFilter[]>(this.baseUrl);
  }

  /** @param scope Of the page it opens on */
  openSaved(saved: SavedFilter, scope: FilterRule[]): Observable<OpenSavedFilter> {
    return this.decodeForEditing(saved.filter ?? '').pipe(map(stored =>
      ({saved, stored: withoutScope(stored, scope), includesScope: includesScope(stored, scope)})));
  }

  /** Stores the changes to an open smart filter */
  updateSaved(open: OpenSavedFilter, changed: Filter, scope: FilterRule[]): Observable<OpenSavedFilter> {
    const dropsSort = !open.includesScope && needsScopeToSort(changed);
    const stored = {...changed, name: open.saved.name, sort: dropsSort ? null : changed.sort};
    return this.save(open.includesScope ? withScope(stored, scope) : stored).pipe(map(saved => ({...open, saved, stored})));
  }

  isOwn(saved: SavedFilter): boolean {
    return saved.owner === this.accountService.currentUser()?.username;
  }

  /** Creates the filter, or updates the user's filter with the same name */
  save(filter: Filter): Observable<SavedFilter> {
    return this.httpClient.post<SavedFilter>(this.baseUrl, this.toFilterBody(filter));
  }

  /** The page that shows this entity's results */
  filterRoute(entity: FilterEntity): string {
    return pageRoutes[entity];
  }

  openFilter(filter: Filter, options: OpenFilterOptions = {}, extras?: NavigationBehaviorOptions): Observable<boolean> {
    return this.encode(filter).pipe(switchMap(encodedFilter =>
      this.router.navigateByUrl(`${options.path ?? `/${this.filterRoute(filter.entity)}`}?${toFilterQuery(encodedFilter, options)}`, extras)));
  }

  /** Opens everything that has this value in a list field, such as the series of one genre */
  openFieldValue(entity: FilterEntity, field: string, value: string | number, extras?: NavigationBehaviorOptions): Observable<boolean> {
    return this.openFilter(createFilter(entity, [createRule(field, FilterRuleComparison.Contains, `${value}`)]), {}, extras);
  }

  /**
   * Puts the filter in the address bar without loading the page again, so a reload or a shared link shows the same results
   * @param defaultFilter What the page shows without a filter in its link
   * @param scope Rules the page applies itself
   */
  updateUrl(filter: Filter, defaultFilter: Filter, scope: FilterRule[], options: FilterLinkOptions = {}): Observable<void> {
    const needsNoLink = !options.savedFilterId && isSameFilter(filter, defaultFilter, scope);
    const query$ = needsNoLink ? of('') : this.encodeForPage(filter, scope).pipe(map(encoded => toFilterQuery(encoded, options)));
    return query$.pipe(map(query => {
      const [address, tab] = this.location.path(true).split('#');
      const path = address.split('?')[0];
      this.location.replaceState(`${path}${query ? `?${query}` : ''}${tab ? `#${tab}` : ''}`, '', this.location.getState());
    }));
  }

  /** What the server's v3 routes take */
  toRequestBody(request: FilterRequest) {
    return {scope: request.scope.map(withoutIds), filter: this.toFilterBody(request.filter), seed: request.seed};
  }

  private toFilterBody(filter: Filter) {
    return {...filter, root: withoutIds(filter.root)};
  }
}

const resultRoutes: Record<FilterEntity, string> = {
  [FilterEntity.Series]: 'series',
  [FilterEntity.Chapter]: 'chapters',
  [FilterEntity.ReadingList]: 'reading-lists',
  [FilterEntity.Person]: 'people',
  [FilterEntity.Annotation]: 'annotations',
};

const pageRoutes: Record<FilterEntity, string> = {
  [FilterEntity.Series]: 'all-series',
  [FilterEntity.Chapter]: 'browse/issues',
  [FilterEntity.ReadingList]: 'lists',
  [FilterEntity.Person]: 'browse/people',
  [FilterEntity.Annotation]: 'browse/annotations',
};

export interface FilterResults {
  [FilterEntity.Series]: Series;
  [FilterEntity.Chapter]: StandaloneChapter;
  [FilterEntity.ReadingList]: ReadingList;
  [FilterEntity.Person]: BrowsePerson;
  [FilterEntity.Annotation]: Annotation;
}

interface PageOptions {
  context?: QueryContext;
  /** Runs a series filter as someone else, who must share their profile */
  userId?: number;
  skipErrorToast?: boolean;
}

interface CachedCatalogue {
  key: string;
  response$: Observable<FieldCatalogue>;
}
