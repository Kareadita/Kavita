import {Routes} from '@angular/router';
import {LibraryDetailComponent} from '../library-detail/library-detail.component';
import {filterV3Resolver} from "../_resolvers/filter-v3.resolver";
import {libraryResolver} from "../_resolvers/library.resolver";


export const routes: Routes = [
  {
    path: '',
    component: LibraryDetailComponent,
    data: {titleField: 'library', titleProp: 'name'},
    resolve: {
      library: libraryResolver,
      filter: filterV3Resolver
    }
  }
];
