import {FilterEntityType} from '../_models/metadata/v2/filter-entity-type';
import {FilterEntity, toFilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterUtilitiesService} from '../shared/_services/filter-utilities.service';

/** Entities whose page reads v3 links. The other pages still need the v2 string */
export const v3PageEntities: FilterEntity[] = [FilterEntity.Series, FilterEntity.Chapter];

export const savedFilterIdParam = 'filterId';

export interface FilterLinkOptions {
  title?: string | null;
  /** Lets the page offer to save changes back to this filter */
  savedFilterId?: number | null;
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
  if (!v3PageEntities.includes(toFilterEntity(link.entityType))) return link.smartFilterEncoded ?? '';

  return toFilterQuery(link.smartFilterV3 ?? link.smartFilterEncoded ?? '', {savedFilterId: link.smartFilterId});
}

export function getSmartFilterLink(link: SmartFilterLink): string {
  return FilterUtilitiesService.getFilterLink(link.entityType, getSmartFilterQuery(link));
}
