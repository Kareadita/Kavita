import {DecimalPipe} from '@angular/common';
import {ChangeDetectionStrategy, Component} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {createRule} from '../../../_helpers/filter-tree';
import {filteredList} from '../../../_helpers/filtered-list';
import {FilterEntity} from '../../../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../../../_models/metadata/v3/filter-rule';
import {SeriesFieldKey} from '../../../_models/metadata/v3/series-field-key';
import {Series} from '../../../_models/series';
import {EVENTS} from '../../../_services/message-hub.service';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {SeriesCardComponent} from '../../../cards/series-card/series-card.component';
import {FilterBarComponent} from '../../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';

@Component({
  selector: 'app-want-to-read',
  templateUrl: './want-to-read.component.html',
  styleUrls: ['./want-to-read.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [SideNavCompanionBarComponent, FilterBarComponent, BulkOperationsComponent, CardDetailLayoutComponent, SeriesCardComponent,
    EmptyStateComponent, DecimalPipe, TranslocoDirective]
})
export class WantToReadComponent {
  protected readonly list = filteredList({
    entity: FilterEntity.Series,
    scope: [createRule(SeriesFieldKey.WantToRead, FilterRuleComparison.Equal, 'true')],
    selectAs: 'series',
    refreshOn: message => message.event === EVENTS.SeriesRemoved,
  });

  protected trackByIdentity = (_: number, item: Series) => `${item.id}_${item.name}_${item.localizedName}_${item.pagesRead}`;
}
