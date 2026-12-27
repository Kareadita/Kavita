import {Routes} from '@angular/router';
import {WantToReadComponent} from '../want-to-read/_components/want-to-read/want-to-read.component';
import {filterV3Resolver} from "../_resolvers/filter-v3.resolver";

export const routes: Routes = [
  {path: '', component: WantToReadComponent, pathMatch: 'full', title: 'title.want-to-read', runGuardsAndResolvers: 'always', resolve: {
    filter: filterV3Resolver
    }
  },
];
