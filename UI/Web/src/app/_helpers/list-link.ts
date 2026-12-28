import {Location} from '@angular/common';
import {ParamMap} from '@angular/router';
import {FilterSort} from '../_models/metadata/v3/filter';

/** The sort a link asks for, or the first of the fields in ascending order */
export function readSort(params: ParamMap, fields: string[]): FilterSort {
  return {
    field: fields.find(field => field === params.get('sort')) ?? fields[0],
    isAscending: params.get('desc') === null,
  };
}

/** Puts a list's sort and filters in the page's link, without a new history entry. Leaves out what is not set */
export function writeListLink(location: Location, sort: FilterSort, defaultField: string, filters: Record<string, string>) {
  const params = new URLSearchParams();
  Object.entries(filters).filter(([_, value]) => value !== '').forEach(([key, value]) => params.set(key, value));
  if (sort.field !== defaultField) {
    params.set('sort', sort.field);
  }
  if (!sort.isAscending) {
    params.set('desc', 'true');
  }
  location.replaceState(location.path().split('?')[0], params.toString(), location.getState());
}
