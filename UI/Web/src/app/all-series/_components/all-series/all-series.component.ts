import {ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked} from '@angular/core';
import {ActivatedRoute} from '@angular/router';
import {catchError, debounceTime, filter} from 'rxjs/operators';
import {takeUntilDestroyed, toSignal} from "@angular/core/rxjs-interop";
import {SeriesCardComponent} from '../../../cards/series-card/series-card.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {DecimalPipe, Location} from '@angular/common';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {BrowseTitlePipe} from "../../../_pipes/browse-title.pipe";
import {EMPTY, map, Observable, of, Subject, switchMap} from "rxjs";
import {KavitaTitleStrategy} from "../../../_services/kavita-title.strategy";
import {EVENTS, MessageHubService} from "../../../_services/message-hub.service";
import {BulkSelectionService} from "../../../cards/bulk-selection.service";
import {JumpbarService} from "../../../_services/jumpbar.service";
import {PagedSource} from "../../../_helpers/paged-source";
import {generateSeed} from "../../../_helpers/random";
import {ResumePosition} from "../../../_models/jumpbar/resume-position";
import {Series} from "../../../_models/series";
import {Filter} from "../../../_models/metadata/v3/filter";
import {FilterEntity} from "../../../_models/metadata/v3/filter-entity";
import {FilterNodeType} from "../../../_models/metadata/v3/filter-node-type";
import {FilterOptionSource} from "../../../_models/metadata/v3/field-definition";
import {FilterRule, FilterRuleComparison} from "../../../_models/metadata/v3/filter-rule";
import {FilterV3Service} from "../../../_services/filter-v3.service";
import {createFilter, getListValues, getUsableFields, hasDefaultSortField, isSameFilter} from "../../../_helpers/filter-tree";
import {FilterBarComponent} from "../../../filter/filter-bar/filter-bar.component";
import {EmptyStateComponent} from "../../../shared/_components/empty-state/empty-state.component";


@Component({
  selector: 'app-all-series',
  templateUrl: './all-series.component.html',
  styleUrls: ['./all-series.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [SideNavCompanionBarComponent, BulkOperationsComponent, CardDetailLayoutComponent, SeriesCardComponent,
    DecimalPipe, TranslocoDirective, FilterBarComponent, EmptyStateComponent],
})
export class AllSeriesComponent {

  private readonly kavitaTitleStrategy = inject(KavitaTitleStrategy);
  private readonly hubService = inject(MessageHubService);
  private readonly route = inject(ActivatedRoute);
  private readonly filterService = inject(FilterV3Service);
  private readonly jumpbarService = inject(JumpbarService);
  private readonly location = inject(Location);
  protected readonly bulkSelectionService = inject(BulkSelectionService);

  private readonly browseTitlePipe = new BrowseTitlePipe();
  private readonly open$ = new Subject<ResumePosition>();
  private readonly filterApplied$ = new Subject<void>();

  protected filter = signal<Filter<FilterEntity.Series>>(this.route.snapshot.data['filter'] ?? createFilter(FilterEntity.Series));
  /** From the link that opened the page. It describes that filter, so it goes away when the rules change */
  private linkTitle = signal<string | null>(this.route.snapshot.queryParamMap.get('title'));

  protected source = signal<PagedSource<Series> | undefined>(undefined);
  protected isLoading = signal(true);
  protected hasFailed = signal(false);

  /** Browsing one genre, tag or person names the page after it */
  private readonly browseTitle = toSignal(this.filterApplied$.pipe(
    switchMap(() => this.loadBrowseTitle()),
  ), {initialValue: ''});
  protected readonly title = computed(() =>
    this.linkTitle() || this.filter().name || this.browseTitle() || translate('all-series.title'));

  constructor() {
    this.bulkSelectionService.registerPagedSource('series', () => this.source());
    this.bulkSelectionService.registerPostAction(res => {
      if (res.effect === 'none') return;

      this.refresh();
    });

    this.open$.pipe(
      switchMap(start => this.createSource(start).open().pipe(
        catchError(() => {
          this.source.set(undefined);
          this.isLoading.set(false);
          this.hasFailed.set(true);
          return EMPTY;
        }),
      )),
      takeUntilDestroyed(),
    ).subscribe(source => {
      this.source.set(source);
      this.isLoading.set(false);
    });

    effect(onCleanup => {
      const source = this.source();
      onCleanup(() => source?.destroy());
    });

    this.hubService.messages$.pipe(
      filter(message => message.event === EVENTS.SeriesAdded || message.event === EVENTS.SeriesRemoved),
      debounceTime(6000),
      takeUntilDestroyed(),
    ).subscribe(() => this.refresh());

    effect(() => {
      const title = this.title();
      untracked(() => this.kavitaTitleStrategy.setFormattedTitle(title));
    });

    this.filterApplied$.next();
    this.openList(this.jumpbarService.getResume(this.location.path()));
  }

  protected updateFilter(filter: Filter) {
    if (!isSameFilter({...filter, sort: null}, {...this.filter(), sort: null})) {
      this.linkTitle.set(null);
    }

    this.filter.set(filter as Filter<FilterEntity.Series>);
    this.bulkSelectionService.deselectAll();
    this.filterApplied$.next();
    this.openList();
    this.filterService.updateUrl(filter, {title: this.linkTitle()}).subscribe();
  }

  /** Loads the same list again without moving the reader */
  protected refresh() {
    const source = this.source();
    if (source) {
      source.refresh();
    } else {
      this.openList(this.jumpbarService.getResume(this.location.path()));
    }
  }

  protected updateSeries(updatedSeries: Series) {
    this.source()?.update(s => s.id === updatedSeries.id, s => ({...s, ...updatedSeries}));
  }

  private openList(start: ResumePosition = {slot: 0, offset: 0, seed: generateSeed()}) {
    this.isLoading.set(true);
    this.hasFailed.set(false);
    this.open$.next(start);
  }

  private createSource(start: ResumePosition): PagedSource<Series> {
    const request = {scope: [], filter: this.filter(), seed: start.seed};
    return new PagedSource<Series>({
      start,
      loadPage: (page, pageSize, isOpening) => this.filterService.getPage(request, page, pageSize, {skipErrorToast: !isOpening}),
      loadJumpKeys: hasDefaultSortField(request.filter) ? () => this.filterService.getJumpKeys(request) : undefined,
    });
  }

  protected trackByIdentity = (_: number, item: Series) => `${item.name}_${item.localizedName}_${item.pagesRead}_${item.libraryId}`;

  private loadBrowseTitle(): Observable<string> {
    const children = this.filter().root.children;
    const rule = children[0];
    if (children.length !== 1 || rule.type !== FilterNodeType.Rule) return of('');

    const isList = rule.comparison === FilterRuleComparison.Contains && getListValues(rule).length === 1;
    if (!isList && rule.comparison !== FilterRuleComparison.Equal) return of('');
    // Only fields with a browse title are worth a request
    if (this.browseTitlePipe.transform(rule.field, rule.value) === '') return of('');

    return this.loadValueLabel(rule).pipe(
      map(label => label ? this.browseTitlePipe.transform(rule.field, label) : ''),
      catchError(() => of('')),
    );
  }

  private loadValueLabel(rule: FilterRule): Observable<string | undefined> {
    return this.filterService.getCatalogue().pipe(switchMap(catalogue => {
      const options = getUsableFields(catalogue, FilterEntity.Series).get(rule.field)?.options;

      switch (options?.source) {
        case FilterOptionSource.Search:
          return this.filterService.getOptions({field: rule.field, ids: [rule.value]}).pipe(map(page => page.result[0]?.label));
        case FilterOptionSource.Inline:
          return of(options.values.find(option => option.value === rule.value)?.label);
        default:
          return of(rule.value);
      }
    }));
  }
}
