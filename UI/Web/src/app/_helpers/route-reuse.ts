import {ActivatedRouteSnapshot, BaseRouteReuseStrategy, Route} from "@angular/router";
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

  return route.resolve?.['filter'] === UrlFilterResolver || route.data?.['reuseRoute'] === false;
}
