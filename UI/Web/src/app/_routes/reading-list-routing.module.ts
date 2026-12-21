import {Routes} from "@angular/router";
import {ReadingListsComponent} from "../reading-list/_components/reading-lists/reading-lists.component";
import {authGuard} from "../_guards/auth.guard";
import {readingListResolver} from "../_resolvers/reading-list.resolver";
import {UrlFilterResolver} from "../_resolvers/url-filter.resolver";

// TODO: I can't figure out how to use this pattern and have the resolver work for readingList detail page.
export const routes: Routes = [
  {
    path: '',
    component: ReadingListsComponent,
    pathMatch: 'full',
    resolve: {
      filter: UrlFilterResolver
    }
  },
  {
    path: ':readingListId',
    runGuardsAndResolvers: 'always',
    canActivate: [authGuard],
    data: {reuseRoute: false},
    resolve: { readingList: readingListResolver },
    loadComponent: () => import('../reading-list/_components/reading-list-detail/reading-list-detail.component').then(c => c.ReadingListDetailComponent),
  }
];
