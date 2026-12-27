import {Routes} from '@angular/router';
import {AllCollectionsComponent} from '../collections/_components/all-collections/all-collections.component';
import {CollectionDetailComponent} from '../collections/_components/collection-detail/collection-detail.component';
import {filterV3Resolver} from "../_resolvers/filter-v3.resolver";
import {collectionResolver} from "../_resolvers/collection.resolver";

export const routes: Routes = [
  {path: '', component: AllCollectionsComponent, pathMatch: 'full', data: {reuseRoute: false}, title: 'title.collections'},
  {path: ':collectionId', component: CollectionDetailComponent,
    data: {titleField: 'collection', titleProp: 'title', isDetail: true},
    resolve: {
      collection: collectionResolver,
      filter: filterV3Resolver
    },
    runGuardsAndResolvers: 'always',
  },
];
