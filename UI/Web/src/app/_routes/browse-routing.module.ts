import {Routes} from "@angular/router";
import {BrowsePeopleComponent} from "../browse/browse-people/browse-people.component";
import {BrowseGenresComponent} from "../browse/browse-genres/browse-genres.component";
import {BrowseTagsComponent} from "../browse/browse-tags/browse-tags.component";
import {BrowseIssuesComponent} from "../browse/browse-issues/browse-issues.component";
import {filterV3Resolver} from "../_resolvers/filter-v3.resolver";
import {UrlFilterResolver} from "../_resolvers/url-filter.resolver";
import {AllAnnotationsComponent} from "../all-annotations/all-annotations.component";


export const routes: Routes = [
  // Legacy route
  {path: 'authors', component: BrowsePeopleComponent, pathMatch: 'full',
    resolve: {
      filter: UrlFilterResolver
    },
    runGuardsAndResolvers: 'always',
  },
  {path: 'people', component: BrowsePeopleComponent, pathMatch: 'full',
    resolve: {
      filter: UrlFilterResolver
    },
    runGuardsAndResolvers: 'always',
  },
  {path: 'issues', component: BrowseIssuesComponent, pathMatch: 'full',
    title: 'title.browse-issues',
    resolve: {
      filter: filterV3Resolver
    },
    runGuardsAndResolvers: 'always',
  },
  {path: 'genres',component: BrowseGenresComponent, pathMatch: 'full', title: 'title.browse-genres'},
  {path: 'tags', component: BrowseTagsComponent, pathMatch: 'full', title: 'title.browse-tags'},
  {path: 'annotations', component: AllAnnotationsComponent, pathMatch: 'full',
    resolve: {
      filter: UrlFilterResolver,
    },
    runGuardsAndResolvers: 'always'
  }
];
