import {ActivatedRouteSnapshot, Navigation, NavigationBehaviorOptions} from '@angular/router';

/** For opening an item whose page is a list, such as a genre's series. Other detail pages set `isDetail` in their route data */
export const openAsDetail: NavigationBehaviorOptions = {info: {isDetail: true}};

export function isDetailPage(root: ActivatedRouteSnapshot, navigation: Navigation | null): boolean {
  if (navigation?.extras.info === openAsDetail.info) return true;

  for (let route: ActivatedRouteSnapshot | null = root; route; route = route.firstChild) {
    if (route.data['isDetail']) return true;
  }
  return false;
}
