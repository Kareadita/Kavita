import {ChangeDetectionStrategy, Component, computed, effect, inject, untracked} from '@angular/core';
import {SeriesCardComponent} from '../../../cards/series-card/series-card.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {DecimalPipe} from '@angular/common';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {browseTitle} from "../../../_helpers/browse-title";
import {KavitaTitleStrategy} from "../../../_services/kavita-title.strategy";
import {EVENTS} from "../../../_services/message-hub.service";
import {filteredList} from "../../../_helpers/filtered-list";
import {Series} from "../../../_models/series";
import {FilterEntity} from "../../../_models/metadata/v3/filter-entity";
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

  protected readonly list = filteredList({
    entity: FilterEntity.Series,
    selectAs: 'series',
    refreshOn: message => message.event === EVENTS.SeriesAdded || message.event === EVENTS.SeriesRemoved,
  });

  private readonly browseTitle = browseTitle(this.list.filter);
  protected readonly title = computed(() =>
    this.list.linkTitle() || this.list.filter().name || this.browseTitle() || translate('all-series.title'));

  constructor() {
    effect(() => {
      const title = this.title();
      untracked(() => this.kavitaTitleStrategy.setFormattedTitle(title));
    });
  }

  protected trackByIdentity = (_: number, item: Series) => `${item.name}_${item.localizedName}_${item.pagesRead}_${item.libraryId}`;
}
