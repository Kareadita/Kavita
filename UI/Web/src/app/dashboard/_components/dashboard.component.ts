import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
  TemplateRef,
  viewChild
} from '@angular/core';
import {Router, RouterLink} from '@angular/router';
import {asyncScheduler, filter, merge, Observable, of, Subject, Subscription, switchMap} from 'rxjs';
import {catchError, map, tap, throttleTime} from 'rxjs/operators';
import {rxResource, takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {CarouselReelComponent, NextPageLoader} from '../../carousel/_components/carousel-reel/carousel-reel.component';
import {NgTemplateOutlet} from '@angular/common';
import {
  SideNavCompanionBarComponent
} from '../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {SeriesFilterField} from "../../_models/metadata/v2/series-filter-field";
import {FilterComparison} from "../../_models/metadata/v2/filter-comparison";
import {DashboardService} from "../../_services/dashboard.service";
import {MetadataService} from "../../_services/metadata.service";
import {RecommendationService} from "../../_services/recommendation.service";
import {Genre} from "../../_models/metadata/genre";
import {DashboardStream} from "../../_models/dashboard/dashboard-stream";
import {StreamType} from "../../_models/dashboard/stream-type.enum";
import {LoadingComponent} from "../../shared/loading/loading.component";
import {ScrobblingService} from "../../_services/scrobbling.service";
import {ToastrService} from '@openng/ngx-toastr';
import {SettingsTabId} from "../../sidenav/preference-nav/preference-nav.component";
import {ReaderService} from "../../_services/reader.service";
import {QueryContext} from "../../_models/metadata/v2/query-context";
import {LicenseService} from "../../_services/license.service";
import {EntityCardComponent} from "../../cards/entity-card/entity-card.component";
import {CardConfigFactory} from "../../_services/card-config-factory.service";
import {CardEntity, CardEntityFactory, ReadingListCardEntity, SeriesCardEntity} from "../../_models/card/card-entity";
import {PromotedIconComponent} from "../../shared/_components/promoted-icon/promoted-icon.component";
import {FilterEntityType, renderableFilterEntityTypes} from "../../_models/metadata/v2/filter-entity-type";
import {ReadingListService} from "../../_services/reading-list.service";
import {PersonService} from "../../_services/person.service";
import {AnnotationService} from "../../_services/annotation.service";
import {ScrobbleProviderNamePipe} from "../../_pipes/scrobble-provider-name.pipe";
import {FilterUtilitiesService} from "../../shared/_services/filter-utilities.service";
import {AccountService} from "../../_services/account.service";
import {LibraryService} from "../../_services/library.service";
import {SeriesService} from "../../_services/series.service";
import {ImageService} from "../../_services/image.service";
import {EVENTS, MessageHubService} from "../../_services/message-hub.service";
import {RecentlyAddedItem} from "../../_models/recently-added-item";
import {SeriesSortField} from "../../_models/metadata/series-filter";
import {PaginatedResult} from "../../_models/pagination";
import {DashboardEmptyStateComponent} from "./dashboard-empty-state/dashboard-empty-state.component";
import {EmptyStateComponent} from "../../shared/_components/empty-state/empty-state.component";

enum StreamId {
  OnDeck,
  RecentlyUpdatedSeries,
  NewlyAddedSeries,
  MoreInGenre,
}

function mapPaginatedResult<T, U>(fn: (t: T) => U) {
  return map<PaginatedResult<T[]>, PaginatedResult<U[]>>(paginatedResult => {
    const result = new PaginatedResult<U[]>();

    result.pagination = paginatedResult.pagination;
    result.result = paginatedResult.result.map(fn);

    return result;
  });
}

type StreamResult = 'has-items' | 'empty' | 'error';

const dashboardReloadEvents: string[] = [EVENTS.DashboardUpdate, EVENTS.SeriesAdded, EVENTS.SeriesRemoved, EVENTS.ScanSeries];

@Component({
  selector: 'app-dashboard',
  templateUrl: './dashboard.component.html',
  styleUrls: ['./dashboard.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [SideNavCompanionBarComponent, CarouselReelComponent, TranslocoDirective,
    NgTemplateOutlet, LoadingComponent, EntityCardComponent, PromotedIconComponent, DashboardEmptyStateComponent,
    EmptyStateComponent, RouterLink]
})
export class DashboardComponent {

  private readonly destroyRef = inject(DestroyRef);
  private readonly filterUtilityService = inject(FilterUtilitiesService);
  private readonly metadataService = inject(MetadataService);
  private readonly recommendationService = inject(RecommendationService);
  protected readonly accountService = inject(AccountService);
  private readonly libraryService = inject(LibraryService);
  protected readonly seriesService = inject(SeriesService);
  private readonly readingListService = inject(ReadingListService);
  private readonly personService = inject(PersonService);
  private readonly annotationService = inject(AnnotationService);
  private readonly router = inject(Router);
  protected readonly imageService = inject(ImageService);
  private readonly messageHub = inject(MessageHubService);
  private readonly cdRef = inject(ChangeDetectorRef);
  private readonly dashboardService = inject(DashboardService);
  private readonly scrobblingService = inject(ScrobblingService);
  private readonly toastr = inject(ToastrService);
  private readonly readerService = inject(ReaderService);
  private readonly licenseService = inject(LicenseService);
  private readonly cardConfigFactory = inject(CardConfigFactory);

  protected titleTemplateRef = viewChild<TemplateRef<{ $implicit: CardEntity }>>('title');

  private readonly scrobbleProviderNamePipe = new ScrobbleProviderNamePipe();

  private readonly librariesResource = rxResource({stream: () => this.libraryService.getLibraries()});
  protected readonly libraries = computed(() => this.librariesResource.value());
  protected readonly emptyStateResource = this.libraryService.getEmptyStateResource(() => (this.libraries()?.length ?? 0) > 0);
  // hasSeries is checked against false, so a pending fetch (undefined) doesn't flash the empty state
  protected readonly showEmptyState = computed(() => {
    const libraries = this.libraries();
    if (libraries === undefined) return false;
    return libraries.length === 0 || this.emptyStateResource.value()?.hasSeries === false;
  });

  isLoadingDashboard = signal<boolean>(true);

  protected streams: Array<DashboardStream> = [];
  protected genre: Genre | undefined;
  private readonly refreshStreamsWithDelay$ = new Subject<void>();
  private readonly refreshStreamsWithoutDelay$ = new Subject<void>();

  private loadSubscription?: Subscription;
  protected readonly streamData = signal<Record<number, any[]>>({});

  private streamCount = signal(0);
  private streamResults = signal<Record<number, StreamResult>>({});
  protected readonly isLoadingStreams = computed(() => Object.keys(this.streamResults()).length < this.streamCount());
  protected readonly allStreamsEmpty = computed(() => {
    const results = Object.values(this.streamResults());
    return this.streamCount() > 0 && !this.isLoadingStreams() && !results.includes('has-items');
  });

  seriesConfig = computed(() => this.cardConfigFactory.forSeries(undefined, true));
  recentlyUpdatedConfig = computed(() => this.cardConfigFactory.forRecentlyUpdated({
    overrides: {
      readFunc: this.handleRecentlyAddedChapterRead.bind(this)
    }
  }));

  protected readonly readingListConfig = computed(() => this.cardConfigFactory.forReadingList({titleRef: this.titleTemplateRef(), overrides: {allowSelection: false, actionableFunc: () => []}}));

  protected readonly StreamType = StreamType;
  protected readonly StreamId = StreamId;

  constructor() {
    this.loadDashboard();
    this.destroyRef.onDestroy(() => this.loadSubscription?.unsubscribe());

    merge(
      this.refreshStreamsWithDelay$.pipe(
        throttleTime(10_000, asyncScheduler, {leading: true, trailing: true})
      ),
      this.refreshStreamsWithoutDelay$
    ).pipe(
      takeUntilDestroyed(this.destroyRef),
      tap(() => {
        this.loadDashboard(true);
        this.emptyStateResource.reload();
      })
    ).subscribe();

    // A finished or failed library scan sends this once its outcome is saved; an aborted one sends LibraryModified instead
    this.messageHub.messages$.pipe(
      filter(res => res.event === EVENTS.NotificationProgress && res.meta?.name === EVENTS.ScanProgress
        && res.meta?.eventType === 'ended'),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(() => this.emptyStateResource.reload());

    this.messageHub.messages$.pipe(
      filter(res => res.event === EVENTS.LibraryModified),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(() => this.reloadEmptyState());

    // TODO: Make the event have a stream Id so I can refresh just that stream
    this.messageHub.messages$.pipe(
      filter(res => dashboardReloadEvents.includes(res.event)),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(() => this.refreshStreamsWithDelay$.next());

    if (this.licenseService.hasActiveLicense()) {
      this.scrobblingService.checkExpiredTokens()
        .pipe(
          takeUntilDestroyed(this.destroyRef),
          filter(providers => providers.length > 0),
          map(providers => providers.map(this.scrobbleProviderNamePipe.transform).join(', ')),
          switchMap(providerNames => this.toastr.error(providerNames, translate('toasts.tokens-expired')).onTap),
          tap(() => this.router.navigateByUrl('/settings#' + SettingsTabId.Connections).catch(console.error))
        ).subscribe();
    }
  }

  smartFilterNextPage(stream: DashboardStream): NextPageLoader<SeriesCardEntity | ReadingListCardEntity> | null {
    const filter = stream.smartFilterDecoded;
    if (!filter) return null;

    switch (stream.entityType) {
      case FilterEntityType.Series:
        return (pageNum: number, pageSize: number) => {
          return this.seriesService.getAllSeriesV2(pageNum, pageSize, filter, QueryContext.Dashboard)
            .pipe(mapPaginatedResult(series => CardEntityFactory.series(series)));
        }
      case FilterEntityType.ReadingList:
        return (pageNum: number, pageSize: number) => {
          return this.readingListService.getAllReadingLists(filter, pageNum, pageSize)
            .pipe(mapPaginatedResult(rl => CardEntityFactory.readingList(rl)));
        }
    }

    return null;
  }

  onDeckNextPage(stream: DashboardStream) {
    return (pageNum: number, pageSize: number) => {
      return this.seriesService.getOnDeck(pageNum, pageSize)
        .pipe(mapPaginatedResult(series => CardEntityFactory.series(series)));
    }
  }
  onRecentlyAddedNextPage(stream: DashboardStream) {
    return (pageNum: number, pageSize: number) => {
      return this.seriesService.getRecentlyAdded(pageNum, pageSize)
        .pipe(mapPaginatedResult(series => CardEntityFactory.series(series)));
    }
  }

  /**
   * Soft prevents full page refresh
   */
  loadDashboard(softRefresh = false) {
    this.loadSubscription?.unsubscribe();

    if (!softRefresh) {
      this.isLoadingDashboard.set(true);
      this.streamResults.set({});
      this.streamData.set({});
      this.streamCount.set(0);
      this.cdRef.markForCheck();
    }

    const subscription = new Subscription();
    this.loadSubscription = subscription;

    subscription.add(this.dashboardService.getDashboardStreams().pipe(
      map(streams => streams.filter(s => s.streamType !== StreamType.SmartFilter || renderableFilterEntityTypes.includes(s.entityType))),
      tap(streams => {
        this.streams = streams;
        this.streamCount.set(streams.length);

        // Remove streams that have been deleted
        const ids = new Set(streams.map(s => s.id));
        this.streamResults.update(results => this.filterRemovedStreams(results, ids));
        this.streamData.update(items => this.filterRemovedStreams(items, ids));

        for (const stream of streams) {
          subscription.add(this.fetchStreamItems(stream, softRefresh).pipe(
            this.trackStream(stream.id),
            tap(items => {
              this.streamData.update(all => ({...all, [stream.id]: items}));
              this.cdRef.markForCheck();
            })).subscribe());
        }

        this.isLoadingDashboard.set(false);
        this.cdRef.markForCheck();
      })).subscribe());
  }

  private filterRemovedStreams<T>(record: Record<number, T>, ids: Set<number>): Record<number, T> {
    return Object.fromEntries(Object.entries(record).filter(([id]) => ids.has(Number(id))));
  }

  private fetchStreamItems(s: DashboardStream, softRefresh: boolean): Observable<any[]> {
    switch (s.streamType) {
      case StreamType.OnDeck:
        return this.seriesService.getOnDeck(1, 20)
          .pipe(map(d => d.result.map(series => CardEntityFactory.series(series, { isOnDeck: true }))));
      case StreamType.NewlyAdded:
        return this.seriesService.getRecentlyAdded(1, 20)
          .pipe(map(d => d.result.map(series => CardEntityFactory.series(series))));
      case StreamType.RecentlyUpdated:
        return this.seriesService.getRecentlyUpdatedSeries(1, 20)
          .pipe(map(d => d.map(series => CardEntityFactory.recentlyUpdatedSeries(series))));
      case StreamType.SmartFilter:
        return this.filterUtilityService.decodeFilter(s.smartFilterEncoded!).pipe(
          switchMap(filter => {
            s.smartFilterDecoded = filter;
            switch (s.entityType) {
              case FilterEntityType.Series:
                return this.seriesService.getAllSeriesV2(0, 20, filter, QueryContext.Dashboard).pipe(map(d => d.result.map(series => CardEntityFactory.series(series))));
              case FilterEntityType.ReadingList:
                return this.readingListService.getAllReadingLists(filter, 0, 20).pipe(map(d => d.result.map(rl => CardEntityFactory.readingList(rl))));
              case FilterEntityType.Person:
                return this.personService.getAuthorsToBrowse(filter, 0, 20).pipe(map(d => d.result));
              case FilterEntityType.Annotation:
                return this.annotationService.getAllAnnotationsFiltered(filter, 0, 20).pipe(map(d => d.result));
              case FilterEntityType.Chapter:
                return of([]);
            }
          }));
      case StreamType.MoreInGenre:
        return this.metadataService.getAllGenres([], QueryContext.Dashboard).pipe(
          switchMap(genres => {
            if (genres.length === 0) return of([]);

            const existing = softRefresh ? genres.find(g => g.id === this.genre?.id) : undefined;
            this.genre = existing ?? genres[Math.floor(Math.random() * genres.length)];
            return this.recommendationService.getMoreIn(0, this.genre.id, 0, 30)
              .pipe(map(d => d.result.map(series => CardEntityFactory.series(series))));
          }));
      default:
        return of([]);
    }
  }

  protected reloadEmptyState() {
    this.librariesResource.reload();
    this.emptyStateResource.reload();
  }

  private trackStream<T extends readonly unknown[]>(streamId: number) {
    return (source: Observable<T>): Observable<T | never[]> => source.pipe(
      tap(items => this.setStreamResult(streamId, items.length > 0 ? 'has-items' : 'empty')),
      catchError(() => {
        this.setStreamResult(streamId, 'error');
        return of([]);
      }),
    );
  }

  private setStreamResult(streamId: number, result: StreamResult) {
    this.streamResults.update(results => ({...results, [streamId]: result}));
  }

  reloadStream(streamId: number, onDeck = false) {
    const index = this.streams.findIndex(s => s.id === streamId);
    if (index < 0) return;
    // if (onDeck) {
    //
    //   this.refreshStreams$.next();
    //   this.cdRef.markForCheck();
    // } else {
    //   // We can't just patch the streamId anymore since we aren't passing the data back
    //   //this.streams[index] = {...this.streams[index]};
    //   const entityMap = new Map<number, any>([data].map(e => [e.id, e]));
    //   this.bulkSelectionService.patchArray(this.streams[index], data);
    //   this.cdRef.markForCheck();
    // }

    // TODO: Need to figure out a better way to refresh just one stream (or patch in the changes into the stream
    // We can't just patch the streamId anymore since we aren't passing the data back
    this.refreshStreamsWithoutDelay$.next();
  }

  async handleRecentlyAddedChapterClick(item: RecentlyAddedItem) {
    await this.router.navigate(['library', item.libraryId, 'series', item.seriesId]);
  }

  async handleRecentlyAddedChapterRead(item: RecentlyAddedItem) {
    // Get Continue Reading point and open directly
    this.readerService.getCurrentChapter(item.seriesId).subscribe(chapter => {
      this.readerService.readChapter(item.libraryId, item.seriesId, chapter, false);
    });
  }

  async handleFilterSectionClick(stream: DashboardStream) {
    switch (stream.entityType) {
      case FilterEntityType.Series:
        await this.router.navigateByUrl('all-series?' + stream.smartFilterEncoded);
        break;
      case FilterEntityType.ReadingList:
        await this.router.navigateByUrl('lists?' + stream.smartFilterEncoded);
        break;
      case FilterEntityType.Annotation:
        await this.router.navigateByUrl('browse/annotations?' + stream.smartFilterEncoded);
        break;
      case FilterEntityType.Person:
        await this.router.navigateByUrl('browse/people?' + stream.smartFilterEncoded);
        break;
    }
  }

  // TODO: See if we can put this into the carousel and have a custom tokens (not in the original list) to forward to a callback handler
  handleSectionClick(streamId: StreamId) {
    if (streamId === StreamId.RecentlyUpdatedSeries) {
      const params: any = {};
      params['page'] = 1;
      params['title'] = translate('dashboard.recently-updated-title');
      const filter = this.metadataService.createDefaultFilterDto('series');
      if (filter.sortOptions) {
        filter.sortOptions.sortField = SeriesSortField.LastChapterAdded;
        filter.sortOptions.isAscending = false;
      }
      this.filterUtilityService.applyFilterWithParams(['all-series'], filter, params).subscribe();
    } else if (streamId === StreamId.OnDeck) {
      const params: any = {};
      params['page'] = 1;
      params['title'] = translate('dashboard.on-deck-title');

      const filter = this.metadataService.createDefaultFilterDto('series');
      filter.statements.push({field: SeriesFilterField.ReadProgress, comparison: FilterComparison.GreaterThan, value: '0'});
      filter.statements.push({field: SeriesFilterField.ReadProgress, comparison: FilterComparison.NotEqual, value: '100'});
      if (filter.sortOptions) {
        filter.sortOptions.sortField = SeriesSortField.ReadProgress;
        filter.sortOptions.isAscending = false;
      }
      this.filterUtilityService.applyFilterWithParams(['all-series'], filter, params).subscribe();
    } else if (streamId === StreamId.NewlyAddedSeries) {
      const params: any = {};
      params['page'] = 1;
      params['title'] = translate('dashboard.recently-added-title');
      const filter = this.metadataService.createDefaultFilterDto('series');
      if (filter.sortOptions) {
        filter.sortOptions.sortField = SeriesSortField.Created;
        filter.sortOptions.isAscending = false;
      }
      this.filterUtilityService.applyFilterWithParams(['all-series'], filter, params).subscribe();
    } else if (streamId === StreamId.MoreInGenre) {
      const params: any = {};
      params['page'] = 1;
      params['title'] = translate('dashboard.more-in-genre-title', {genre: this.genre?.title});
      const filter = this.metadataService.createDefaultFilterDto('series');
      filter.statements.push({field: SeriesFilterField.Genres, value: this.genre?.id + '', comparison: FilterComparison.MustContains});
      this.filterUtilityService.applyFilterWithParams(['all-series'], filter, params).subscribe();
    }
  }

  protected readonly SettingsTabId = SettingsTabId;
  protected readonly FilterEntityType = FilterEntityType;
}
