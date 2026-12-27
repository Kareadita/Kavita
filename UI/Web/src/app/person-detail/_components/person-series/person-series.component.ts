import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {ActivatedRoute} from '@angular/router';
import {TranslocoDirective} from '@jsverse/transloco';
import {filteredList} from '../../../_helpers/filtered-list';
import {FilterEntity} from '../../../_models/metadata/v3/filter-entity';
import {Person} from '../../../_models/metadata/person';
import {Series} from '../../../_models/series';
import {FilterResultCountPipe} from '../../../_pipes/filter-result-count.pipe';
import {EVENTS} from '../../../_services/message-hub.service';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {SeriesCardComponent} from '../../../cards/series-card/series-card.component';
import {FilterBarComponent} from '../../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {personScopes} from '../../_helpers/person-scopes';

/** The Series tab of a person's page */
@Component({
  selector: 'app-person-series',
  imports: [TranslocoDirective, FilterBarComponent, FilterResultCountPipe, CardDetailLayoutComponent, BulkOperationsComponent, SeriesCardComponent,
    EmptyStateComponent],
  templateUrl: './person-series.component.html',
  styleUrl: './person-series.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PersonSeriesComponent {
  private readonly scopes = personScopes((inject(ActivatedRoute).snapshot.data['person'] as Person).id);

  protected readonly list = filteredList({
    entity: FilterEntity.Series,
    scope: this.scopes[FilterEntity.Series],
    siblingScopes: this.scopes,
    selectAs: 'series',
    refreshOn: message => message.event === EVENTS.SeriesAdded || message.event === EVENTS.SeriesRemoved,
  });

  protected trackByIdentity = (_: number, item: Series) => `${item.id}_${item.name}_${item.localizedName}_${item.pagesRead}`;

  protected readonly FilterEntity = FilterEntity;
}
