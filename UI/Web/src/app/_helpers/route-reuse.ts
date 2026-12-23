import {ActivatedRouteSnapshot, BaseRouteReuseStrategy, Route} from "@angular/router";
import {filterV3Resolver} from '../_resolvers/filter-v3.resolver';
import {UrlFilterResolver} from "../_resolvers/url-filter.resolver";

/**
* Default route reuse strategy, except if the routes resolves filters or sets reuseRoute to false
 * I.e. smart filters shouldn't re-use
 */
export class KavitaRouteReuseStrategy extends BaseRouteReuseStrategy {
  override shouldReuseRoute(future: ActivatedRouteSnapshot, curr: ActivatedRouteSnapshot): boolean {
    return super.shouldReuseRoute(future, curr) && !neverReuse(future.routeConfig);
  }
}

function neverReuse(route: Route | null): boolean {
  if (!route) return false;

  const filterResolver = route.resolve?.['filter'];
  return filterResolver === UrlFilterResolver || filterResolver === filterV3Resolver || route.data?.['reuseRoute'] === false;
}
