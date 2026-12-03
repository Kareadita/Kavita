import {ScrobbleProvider} from "../../_services/scrobbling.service";

export interface ScrobbleError {
  comment: string;
  details: string;
  provider: ScrobbleProvider;
  seriesId: number;
  libraryId: number;
  created: string;
}
