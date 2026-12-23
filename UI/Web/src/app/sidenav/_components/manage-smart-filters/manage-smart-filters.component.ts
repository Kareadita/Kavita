import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  OnInit,
  signal,
  TemplateRef,
  viewChild
} from '@angular/core';
import {FilterService} from "../../../_services/filter.service";
import {SmartFilter} from "../../../_models/metadata/v2/smart-filter";
import {TranslocoDirective} from "@jsverse/transloco";
import {APP_BASE_HREF, AsyncPipe, NgTemplateOutlet} from "@angular/common";
import {RouterLink} from "@angular/router";
import {EmptyStateComponent} from "../../../shared/_components/empty-state/empty-state.component";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {CarouselReelComponent} from "../../../carousel/_components/carousel-reel/carousel-reel.component";
import {SeriesCardComponent} from "../../../cards/series-card/series-card.component";
import {Observable, of, switchMap, tap} from "rxjs";
import {SeriesService} from "../../../_services/series.service";
import {QueryContext} from "../../../_models/metadata/v2/query-context";
import {map, shareReplay} from "rxjs/operators";
import {FilterUtilitiesService} from "../../../shared/_services/filter-utilities.service";
import {ActionFactoryService} from "../../../_services/action-factory.service";
import {ActionResult} from "../../../_models/actionables/action-result";
import {FilterEntityType, renderableFilterEntityTypes} from "../../../_models/metadata/v2/filter-entity-type";
import {ReadingListService} from "../../../_services/reading-list.service";
import {PersonService} from "../../../_services/person.service";
import {AnnotationService} from "../../../_services/annotation.service";
import {FilterEntityTypePipe} from "../../../_pipes/filter-entity-type.pipe";
import {CardConfigFactory} from "../../../_services/card-config-factory.service";
import {EntityCardComponent} from "../../../cards/entity-card/entity-card.component";
import {PromotedIconComponent} from "../../../shared/_components/promoted-icon/promoted-icon.component";
import {CardEntity, CardEntityFactory} from "../../../_models/card/card-entity";
import {Action} from "../../../_models/actionables/action";
import {User} from "../../../_models/user/user";
import {ActionItem} from "../../../_models/actionables/action-item";
import {EVENTS, MessageHubService} from "../../../_services/message-hub.service";
import {DashboardService} from "../../../_services/dashboard.service";
import {NavService} from "../../../_services/nav.service";
import {CardActionablesComponent} from "../../../_single-module/card-actionables/card-actionables.component";
import {FilterFieldComponent} from "../../../shared/_components/filter-field/filter-field.component";
import {SettingSelectComponent} from "../../../settings/_components/setting-enum-select/setting-select.component";
import {form, FormField} from "@angular/forms/signals";

const AllTypes = -1;

interface FormModel {
  entityType: FilterEntityType | typeof AllTypes;
}

@Component({
  selector: 'app-manage-smart-filters',
  imports: [FormField, TranslocoDirective, CarouselReelComponent, SeriesCardComponent, AsyncPipe, CardActionablesComponent,
    FilterEntityTypePipe, EntityCardComponent, PromotedIconComponent, FilterFieldComponent, SettingSelectComponent,
    NgTemplateOutlet, RouterLink, EmptyStateComponent],
  templateUrl: './manage-smart-filters.component.html',
  styleUrls: ['./manage-smart-filters.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ManageSmartFiltersComponent implements OnInit {

  private readonly filterService = inject(FilterService);
  private readonly filterUtilityService = inject(FilterUtilitiesService);
  private readonly seriesService = inject(SeriesService);
  private readonly readingListService = inject(ReadingListService);
  private readonly personService = inject(PersonService);
  private readonly annotationService = inject(AnnotationService);
  private readonly actionFactoryService = inject(ActionFactoryService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cardConfigFactory = inject(CardConfigFactory);
  private readonly messageHub = inject(MessageHubService);
  private readonly dashboardService = inject(DashboardService);
  private readonly sideNavService = inject(NavService);
  protected readonly baseUrl = inject(APP_BASE_HREF);

  target = input<'_self' | '_blank'>('_blank');

  protected titleTemplateRef = viewChild<TemplateRef<{ $implicit: CardEntity }>>('title');

  protected readonly filters = signal<SmartFilter[]>([]);
  protected readonly hasFilterControl = computed(() => this.filters().length >= 1);
  protected readonly filteredItems = computed(() => {
    const filterVal = this.filterQuery().toLowerCase();
    const entityType = this.formModel().entityType;

    return this.filters()
      .filter(item => entityType === AllTypes || item.entityType === entityType)
      .filter(item => !filterVal || item.name.toLowerCase().includes(filterVal));
  });
  protected readonly groupedItems = computed(() => {
    const items = this.filteredItems();
    return renderableFilterEntityTypes
      .map(entityType => ({entityType, items: items.filter(item => item.entityType === entityType)}))
      .filter(group => group.items.length > 0);
  });

  protected readonly formModel = signal<FormModel>({
    entityType: AllTypes
  });
  protected readonly formGroup = form(this.formModel);
  filterApiMap = signal<{ [key: number]: Observable<any> }>({});
  actions = computed(() => this.actionFactoryService.getSmartFilterActions(this.shouldRenderFunc.bind(this)));
  filterQuery = signal<string>('');
  private readonly dashboardFilters = signal<Set<number>>(new Set<number>());
  private readonly sideNavFilters = signal<Set<number>>(new Set<number>());


  protected readonly readingListConfig = computed(() => this.cardConfigFactory.forReadingList({titleRef: this.titleTemplateRef(), overrides: {allowSelection: false, actionableFunc: () => []}}));

  constructor() {
    this.loadData();

    this.messageHub.messages$.pipe(
      tap(msg => {
        if (msg.event === EVENTS.SideNavUpdate) {
          this.sideNavService.getSideNavStreams(true).subscribe(streams => {
            this.sideNavFilters.set(new Set(streams.map(stream => stream.smartFilterId)));
          });
        } else if (msg.event === EVENTS.DashboardUpdate) {
          this.dashboardService.getDashboardStreams(true).subscribe(streams => {
            this.dashboardFilters.set(new Set(streams.map(stream => stream.smartFilterId)));
          });
        }
      }),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe();
  }

  ngOnInit() {
    this.sideNavService.getSideNavStreams(true).subscribe(streams => {
      this.sideNavFilters.set(new Set(streams.map(stream => stream.smartFilterId)));
    });
    this.dashboardService.getDashboardStreams(true).subscribe(streams => {
      this.dashboardFilters.set(new Set(streams.map(stream => stream.smartFilterId)));
    });
  }

  getFilterLink(filter: SmartFilter) {
    return this.baseUrl + FilterUtilitiesService.getFilterLink(filter.entityType, filter.filter);
  }

  shouldRenderFunc(action: ActionItem<SmartFilter>, item: SmartFilter, user: User) {
    switch (action.action) {
      case Action.AddToDashboard:
        return !this.dashboardFilters().has(item.id);
      case Action.AddToSideNav:
        return !this.sideNavFilters().has(item.id);
    }

    return true;
  }

  loadData() {
    this.filterService.getAllFilters().subscribe(allFilters => {
      const filters = allFilters.filter(f => renderableFilterEntityTypes.includes(f.entityType));
      this.filters.set(filters);

      const newApiMap: { [key: number]: Observable<any> } = {};
      this.filterApiMap.set({});
      for (const filter of filters) {
        newApiMap[filter.id] = this.filterUtilityService.decodeFilter(filter.filter).pipe(
          switchMap(filter => {
            switch (filter.entityType) {
              case FilterEntityType.Series:
                return this.seriesService.getAllSeriesV2(0, 20, filter, QueryContext.Dashboard).pipe(map(d => d.result));
              case FilterEntityType.ReadingList:
                return this.readingListService.getAllReadingLists(filter, 0, 20).pipe(map(d => d.result.map(rl => CardEntityFactory.readingList(rl))));
              case FilterEntityType.Person:
                return this.personService.getAuthorsToBrowse(filter, 0, 20).pipe(map(d => d.result));
              case FilterEntityType.Annotation:
                return this.annotationService.getAllAnnotationsFiltered(filter, 0, 20).pipe(map(d => d.result));
              case FilterEntityType.Chapter:
                return of([]);
            }
          }))
          .pipe(takeUntilDestroyed(this.destroyRef), shareReplay({bufferSize: 1, refCount: true}));
      }

      this.filterApiMap.set(newApiMap);
    });
  }

  resetFilter() {
    this.filterQuery.set('');
  }

  isErrored(filter: SmartFilter) {
    return !decodeURIComponent(filter.filter).includes('¦');
  }

  handleActionCallback(result: ActionResult<SmartFilter>) {
    switch (result.effect) {
      case 'update':
      case 'remove':
      case 'reload':
        this.resetFilter();
        this.loadData();
        break
      case 'none':
        break;
    }
  }

  protected readonly entityTypeOptions = [AllTypes, ...renderableFilterEntityTypes];
  protected readonly AllTypes = AllTypes;
  protected readonly FilterEntityType = FilterEntityType;
}
