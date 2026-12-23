import {inject} from '@angular/core';
import {RedirectCommand, ResolveFn, Router} from '@angular/router';
import {catchError, map, of, switchMap} from 'rxjs';
import {withOfferedComparisons} from '../_helpers/filter-tree';
import {Filter} from '../_models/metadata/v3/filter';
import {FilterV3Service} from '../_services/filter-v3.service';

/**
 * Reads the filter in the url, v2 or v3, or null when there is none. A link that cannot be read goes to the user's smart filters
 */
export const filterV3Resolver: ResolveFn<Filter | null> = (route, state) => {
  const filterService = inject(FilterV3Service);
  const router = inject(Router);

  const queryStart = state.url.indexOf('?');
  if (queryStart === -1) return of(null);

  // A v3 string is one parameter and can sit beside others like title. A v2 string is itself several parameters
  const encodedFilter = route.queryParamMap.keys.find(key => key.startsWith('3.')) ?? state.url.substring(queryStart + 1);

  return filterService.decode(encodedFilter).pipe(
    switchMap(filter => filterService.getCatalogue().pipe(
      map(catalogue => withOfferedComparisons(filter, catalogue)),
      catchError(() => of(filter)),
    )),
    // The error interceptor has already shown the reason
    catchError(() => of(new RedirectCommand(router.parseUrl('/all-filters')))),
  );
};
