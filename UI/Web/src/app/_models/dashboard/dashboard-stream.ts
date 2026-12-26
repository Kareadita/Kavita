import {Observable} from "rxjs";
import {StreamType} from "./stream-type.enum";
import {CommonStream} from "../common-stream";
import {FilterEntityType} from "../metadata/v2/filter-entity-type";
import {FilterRequest} from "../metadata/v3/filter-request";

export interface DashboardStream extends CommonStream {
  id: number;
  name: string;
  isProvided: boolean;
  api: Observable<any[]>;
  smartFilterId: number;
  smartFilterEncoded?: string;
  smartFilterRequest?: FilterRequest;
  streamType: StreamType;
  order: number;
  visible: boolean;
  entityType: FilterEntityType;
}


