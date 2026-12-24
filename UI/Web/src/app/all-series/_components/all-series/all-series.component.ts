import {ChangeDetectionStrategy, Component, computed, effect, inject, untracked} from '@angular/core';
import {catchError} from 'rxjs/operators';
import {toObservable, toSignal} from "@angular/core/rxjs-interop";
import {SeriesCardComponent} from '../../../cards/series-card/series-card.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {DecimalPipe} from '@angular/common';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {BrowseTitlePipe} from "../../../_pipes/browse-title.pipe";
import {map, Observable, of, switchMap} from "rxjs";
import {KavitaTitleStrategy} from "../../../_services/kavita-title.strategy";
import {EVENTS} from "../../../_services/message-hub.service";
import {filteredList} from "../../../_helpers/filtered-list";
import {Series} from "../../../_models/series";
import {Filter} from "../../../_models/metadata/v3/filter";
import {FilterEntity} from "../../../_models/metadata/v3/filter-entity";
import {FilterNodeType} from "../../../_models/metadata/v3/filter-node-type";
import {FilterOptionSource} from "../../../_models/metadata/v3/field-definition";
import {FilterRule, FilterRuleComparison} from "../../../_models/metadata/v3/filter-rule";
import {FilterV3Service} from "../../../_services/filter-v3.service";
import {getListValues, getUsableFields} from "../../../_helpers/filter-tree";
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
  private readonly filterService = inject(FilterV3Service);

  private readonly browseTitlePipe = new BrowseTitlePipe();

  protected readonly list = filteredList({
    entity: FilterEntity.Series,
    selectAs: 'series',
    refreshOn: message => message.event === EVENTS.SeriesAdded || message.event === EVENTS.SeriesRemoved,
  });

  /** Browsing one genre, tag or person names the page after it */
  private readonly browseTitle = toSignal(toObservable(this.list.filter).pipe(
    switchMap(filter => this.loadBrowseTitle(filter)),
  ), {initialValue: ''});
  protected readonly title = computed(() =>
    this.list.linkTitle() || this.list.filter().name || this.browseTitle() || translate('all-series.title'));

  constructor() {
    effect(() => {
      const title = this.title();
      untracked(() => this.kavitaTitleStrategy.setFormattedTitle(title));
    });
  }

  protected updateSeries(updatedSeries: Series) {
    this.list.source()?.update(s => s.id === updatedSeries.id, s => ({...s, ...updatedSeries}));
  }

  protected trackByIdentity = (_: number, item: Series) => `${item.name}_${item.localizedName}_${item.pagesRead}_${item.libraryId}`;

  private loadBrowseTitle(filter: Filter): Observable<string> {
    const children = filter.root.children;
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
