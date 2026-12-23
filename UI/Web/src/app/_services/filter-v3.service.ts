import {HttpClient, HttpParams} from '@angular/common/http';
import {inject, Injectable} from '@angular/core';
import {Router} from '@angular/router';
import {Observable, switchMap, throwError} from 'rxjs';
import {catchError, map, shareReplay} from 'rxjs/operators';
import {environment} from '../../environments/environment';
import {Annotation} from '../book-reader/_models/annotations/annotation';
import {withNewIds, withoutIds} from '../_helpers/filter-tree';
import {BrowsePerson} from '../_models/metadata/browse/browse-person';
import {QueryContext} from '../_models/metadata/v2/query-context';
import {FieldCatalogue} from '../_models/metadata/v3/field-catalogue';
import {Filter} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterOption, FilterOptionsRequest} from '../_models/metadata/v3/filter-option';
import {FilterRequest} from '../_models/metadata/v3/filter-request';
import {SavedFilter} from '../_models/metadata/v3/saved-filter';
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

  getCount(request: FilterRequest, context: QueryContext = QueryContext.None): Observable<number> {
    return this.httpClient.post<number>(`${this.baseUrl}/count`, this.toRequestBody(request), {params: {context}});
  }

  /**
   * @param userId Runs a series filter as someone else, who must share their profile
   */
  getPage<E extends FilterEntity>(request: FilterRequest<E>, pageNum?: number, pageSize?: number,
                                  context: QueryContext = QueryContext.None, userId?: number): Observable<PaginatedResult<FilterResults[E][]>> {
    let params = this.utilityService.addPaginationIfExists(new HttpParams().set('context', context), pageNum, pageSize);
    if (userId !== undefined) {
      params = params.set('userId', userId);
    }

    return this.httpClient.post<FilterResults[E][]>(`${this.baseUrl}/${resultRoutes[request.filter.entity]}`,
      this.toRequestBody(request), {observe: 'response', params}).pipe(
      map(response => this.utilityService.createPaginatedResult<FilterResults[E]>(response)));
  }

  encode(filter: Filter): Observable<string> {
    return this.httpClient.post<string>(`${this.baseUrl}/encode`, this.toFilterBody(filter), TextResonse);
  }

  /** Reads v2 strings too, and returns them as v3 */
  decode(encodedFilter: string): Observable<Filter> {
    return this.httpClient.post<Filter>(`${this.baseUrl}/decode`, {encodedFilter}).pipe(
      // The server writes "type" on children but not on the root
      map(filter => ({...filter, root: withNewIds({...filter.root, type: 'group'})})));
  }

  getSavedFilters(): Observable<SavedFilter[]> {
    return this.httpClient.get<SavedFilter[]>(this.baseUrl);
  }

  /** Creates the filter, or updates the user's filter with the same name */
  save(filter: Filter): Observable<SavedFilter> {
    return this.httpClient.post<SavedFilter>(this.baseUrl, this.toFilterBody(filter));
  }

  /** The page that shows this entity's results */
  filterRoute(entity: FilterEntity): string {
    return pageRoutes[entity];
  }

  openFilter(filter: Filter, options: {title?: string} = {}): Observable<boolean> {
    return this.encode(filter).pipe(switchMap(encodedFilter => {
      const title = options.title ? `&title=${encodeURIComponent(options.title)}` : '';
      return this.router.navigateByUrl(`/${this.filterRoute(filter.entity)}?${encodedFilter}${title}`);
    }));
  }

  private toRequestBody(request: FilterRequest) {
    return {scope: request.scope.map(withoutIds), filter: this.toFilterBody(request.filter)};
  }

  private toFilterBody(filter: Filter) {
    return {...filter, root: withoutIds(filter.root)};
  }
}

const resultRoutes: Record<FilterEntity, string> = {
  series: 'series',
  chapter: 'chapters',
  readingList: 'reading-lists',
  person: 'people',
  annotation: 'annotations',
};

const pageRoutes: Record<FilterEntity, string> = {
  series: 'all-series',
  chapter: 'browse/issues',
  readingList: 'lists',
  person: 'browse/people',
  annotation: 'browse/annotations',
};

interface FilterResults {
  series: Series;
  chapter: StandaloneChapter;
  readingList: ReadingList;
  person: BrowsePerson;
  annotation: Annotation;
}

interface CachedCatalogue {
  key: string;
  response$: Observable<FieldCatalogue>;
}
