import {Routes} from "@angular/router";
import {AllSeriesComponent} from "../all-series/_components/all-series/all-series.component";
import {filterV3Resolver} from "../_resolvers/filter-v3.resolver";


export const routes: Routes = [
  {path: '', component: AllSeriesComponent, pathMatch: 'full',
    title: 'title.all-series',
    runGuardsAndResolvers: 'always',
    resolve: {
      filter: filterV3Resolver
    }
  },
];
