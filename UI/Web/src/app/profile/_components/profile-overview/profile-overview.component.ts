import {ChangeDetectionStrategy, Component, computed, inject, input, signal} from '@angular/core';
import {AsyncPipe} from "@angular/common";
import {catchError, map, Observable, of, OperatorFunction, tap} from "rxjs";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {FilterEntityType} from "../../../_models/metadata/v2/filter-entity-type";
import {CardEntityFactory, SeriesCardEntity} from "../../../_models/card/card-entity";
import {
  CarouselReelComponent,
  NextPageLoader
} from "../../../carousel/_components/carousel-reel/carousel-reel.component";
import {FilterCombination} from "../../../_models/metadata/v2/filter-combination";
import {SeriesFilterField} from "../../../_models/metadata/v2/series-filter-field";
import {FilterComparison} from "../../../_models/metadata/v2/filter-comparison";
import {FilterStatement} from "../../../_models/metadata/v2/filter-statement";
import {SeriesSortField} from "../../../_models/metadata/series-filter";
import {FilterV2} from "../../../_models/metadata/v2/filter-v2";
import {EntityCardComponent} from "../../../cards/entity-card/entity-card.component";
import {SeriesService} from "../../../_services/series.service";
import {CardConfigFactory} from "../../../_services/card-config-factory.service";
import {MemberInfo} from "../../../_models/user/member-info";
import {QueryContext} from "../../../_models/metadata/v2/query-context";
import {Series} from "../../../_models/series";
import {EmptyStateComponent} from "../../../shared/_components/empty-state/empty-state.component";

type OverviewStream = {
  title: string;
  api: Observable<SeriesCardEntity[]>;
  nextPageLoader: NextPageLoader<SeriesCardEntity>;
}

const JustFinishedReadingFilter = {
  entityType: FilterEntityType.Series,
  limitTo: 20,
  offset: 0,
  combination: FilterCombination.And,
  statements: [
    {
      field: SeriesFilterField.ReadProgress,
      comparison: FilterComparison.GreaterThanEqual,
      value: '100'
    } as FilterStatement
  ],
  name: translate('profile-overview.just-finished-reading'),
  sortOptions: {
    sortField: SeriesSortField.ReadProgress,
    isAscending: false
  }
} as FilterV2;

@Component({
  selector: 'app-profile-overview',
  imports: [
    AsyncPipe,
    CarouselReelComponent,
    TranslocoDirective,
    EntityCardComponent,
    EmptyStateComponent
  ],
  templateUrl: './profile-overview.component.html',
  styleUrl: './profile-overview.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ProfileOverviewComponent {

  private readonly seriesService = inject(SeriesService);
  private readonly cardConfigFactory = inject(CardConfigFactory);

  memberInfo = input.required<MemberInfo>();

  private streamHasItems = signal<Record<string, boolean>>({});

  streams = computed<OverviewStream[]>(() => {
    const memberId = this.memberInfo().id;
    const seriesMapper: OperatorFunction<Series[], SeriesCardEntity[]> = map(
      series => series.map(s => CardEntityFactory.series(s))
    );

    return this.createStreams(memberId, seriesMapper).map((stream, index) => ({
      ...stream,
      api: stream.api.pipe(
        catchError(() => of([])),
        tap(items => this.streamHasItems.update(r => ({...r, [`${memberId}-${index}`]: items.length > 0}))),
      ),
    }));
  });

  protected readonly allStreamsEmpty = computed(() => {
    const memberId = this.memberInfo().id;
    const results = this.streams().map((_, index) => this.streamHasItems()[`${memberId}-${index}`]);
    return results.every(hasItems => hasItems === false);
  });

  seriesConfig = computed(() => this.cardConfigFactory.forSeries({overrides: {allowSelection: false}}));

  private createStreams(memberId: number, seriesMapper: OperatorFunction<Series[], SeriesCardEntity[]>): OverviewStream[] {
    return [
      {
        title: translate('profile-overview.currently-reading'),
        api: this.seriesService
          .getCurrentlyReading(memberId, 0, 20)
          .pipe(map(pr => pr.result), seriesMapper),
        nextPageLoader: (pageNum, pageSize) => this.seriesService
          .getCurrentlyReading(memberId, pageNum, pageSize)
          .pipe(map(pr => pr.result), seriesMapper),
      },
      {
        title: translate('profile-overview.want-to-read'),
        api: this.seriesService
          .getWantToRead(0, 20, undefined, memberId)
          .pipe(map(pr => pr.result), seriesMapper),
        nextPageLoader: (pageNum, pageSize) => this.seriesService
          .getWantToRead(pageNum, pageSize, undefined, memberId)
          .pipe(map(pr => pr.result), seriesMapper),
      },
      {
        title: translate('profile-overview.just-finished-reading'),
        api: this.seriesService
          .getAllSeriesV2(0, 20, JustFinishedReadingFilter, QueryContext.None, memberId)
          .pipe(map(pr => pr.result), seriesMapper),
        nextPageLoader: (pageNum, pageSize) => this.seriesService
          .getAllSeriesV2(pageNum, pageSize, JustFinishedReadingFilter, QueryContext.None, memberId)
          .pipe(map(pr => pr.result), seriesMapper),
      }
    ];
  }

}
