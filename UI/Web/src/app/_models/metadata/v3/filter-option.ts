export interface FilterOption {
  /** As written in a rule's value, such as `8` */
  value: string;
  label: string;
}

export interface FilterOptionsRequest {
  /** A field whose `options.source` is `search` */
  field: string;
  query?: string;
  /** Looks up these values instead of searching. A value the user cannot see comes back with no row */
  ids?: string[];
  pageNumber?: number;
  /** At most 100 */
  pageSize?: number;
}
