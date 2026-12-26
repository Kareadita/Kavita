import {inject, Injectable} from '@angular/core';
import {FilterV2} from "../_models/metadata/v2/filter-v2";
import {environment} from "../../environments/environment";
import {HttpClient} from "@angular/common/http";
import {forkJoin, map, Observable} from "rxjs";
import {SmartFilter} from "../_models/metadata/v2/smart-filter";
import {toFilterEntityType} from "../_models/metadata/v3/filter-entity";
import {SavedFilter} from "../_models/metadata/v3/saved-filter";
import {FilterUtilitiesService} from "../shared/_services/filter-utilities.service";

@Injectable({
  providedIn: 'root'
})
export class FilterService {
  private httpClient = inject(HttpClient);


  baseUrl = environment.apiUrl;

  saveFilter(filter: FilterV2<number>) {
    const apiRoute = FilterUtilitiesService.getApiRoutePrefixForEntityType('filter/update/', filter.entityType) ;
    return this.httpClient.post(this.baseUrl + apiRoute, filter);
  }
  getAllFilters(): Observable<SmartFilter[]> {
    return forkJoin({
      saved: this.httpClient.get<SavedFilter[]>(this.baseUrl + 'filter/v3'),
      v2: this.httpClient.get<{id: number, filter: string}[]>(this.baseUrl + 'filter'),
    }).pipe(map(({saved, v2}) => saved.map(({id, name, entity, filter}) => ({
      id, name, filter,
      entityType: toFilterEntityType(entity),
      filterV2: v2.find(f => f.id === id)?.filter,
    }))));
  }
  deleteFilter(filterId: number) {
    return this.httpClient.delete(this.baseUrl + 'filter?filterId=' + filterId);
  }
  renameSmartFilter(filter: SmartFilter) {
    return this.httpClient.post(this.baseUrl + `filter/rename?filterId=${filter.id}&name=${filter.name.trim()}`, {});
  }
}
