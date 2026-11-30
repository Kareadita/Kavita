import {SeriesEventBody} from './series-event-body';

export interface ScanSeriesFailedBody extends SeriesEventBody {
  libraryName: string;
}
