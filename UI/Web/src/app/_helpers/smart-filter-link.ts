import {FilterEntityType} from '../_models/metadata/v2/filter-entity-type';
import {FilterUtilitiesService} from '../shared/_services/filter-utilities.service';

export const savedFilterIdParam = 'filterId';

export interface FilterLinkOptions {
  title?: string | null;
  /** Lets the page offer to save changes back to this filter */
  savedFilterId?: number | null;
}

export interface OpenFilterOptions extends FilterLinkOptions {
  /** The page to open it on. Leave out for the entity's own page */
  path?: string;
}

export interface SmartFilterLink {
  entityType: FilterEntityType;
  smartFilterId: number;
  smartFilterEncoded?: string;
  smartFilterV3?: string;
}

export function toFilterQuery(encodedFilter: string, {title, savedFilterId}: FilterLinkOptions = {}): string {
  // The router writes a parameter without a value as "name=", and the side nav compares its links with the router's url
  const params = [encodedFilter.includes('=') ? encodedFilter : `${encodedFilter}=`];
  if (savedFilterId) {
    params.push(`${savedFilterIdParam}=${savedFilterId}`);
  }
  if (title) {
    params.push(`title=${encodeURIComponent(title)}`);
  }

  return params.join('&');
}

export function getSmartFilterQuery(link: SmartFilterLink): string {
  return toFilterQuery(link.smartFilterV3 ?? link.smartFilterEncoded ?? '', {savedFilterId: link.smartFilterId});
}

export function getSmartFilterLink(link: SmartFilterLink): string {
  return FilterUtilitiesService.getFilterLink(link.entityType, getSmartFilterQuery(link));
}
