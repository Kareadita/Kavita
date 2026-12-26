export interface CommonStream {
  id: number;
  name: string;
  isProvided: boolean;
  order: number;
  visible: boolean;
  smartFilterEncoded?: string;
  /** Undefined when the server could not read the filter */
  smartFilterV3?: string;
}
