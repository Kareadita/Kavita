import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {TranslocoSlotDirective} from '../../../_directives/transloco-slot.directive';
import {filteredList} from '../../../_helpers/filtered-list';
import {FilterEntity} from '../../../_models/metadata/v3/filter-entity';
import {ReadingList} from '../../../_models/reading-list/reading-list';
import {WikiLink} from '../../../_models/wiki';
import {FilterResultCountPipe} from '../../../_pipes/filter-result-count.pipe';
import {CardConfigFactory} from '../../../_services/card-config-factory.service';
import {EVENTS} from '../../../_services/message-hub.service';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {FilterBarComponent} from '../../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {TranslocoInjectComponent} from '../../../shared/_components/transloco-inject/transloco-inject.component';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {ReadingListComponent} from '../reading-list/reading-list.component';

@Component({
  selector: 'app-reading-lists',
  templateUrl: './reading-lists.component.html',
  styleUrls: ['./reading-lists.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [SideNavCompanionBarComponent, FilterBarComponent, CardDetailLayoutComponent, BulkOperationsComponent, ReadingListComponent,
    EmptyStateComponent, TranslocoDirective, TranslocoInjectComponent, TranslocoSlotDirective, FilterResultCountPipe]
})
export class ReadingListsComponent {
  private readonly cardConfigFactory = inject(CardConfigFactory);

  protected readonly list = filteredList({
    entity: FilterEntity.ReadingList,
    selectAs: 'readingList',
    refreshOn: message => message.event === EVENTS.ReadingListUpdated,
  });
  protected readonly cardConfig = this.cardConfigFactory.forReadingList();

  protected readonly FilterEntity = FilterEntity;
  protected readonly WikiLink = WikiLink;

  protected trackByIdentity = (_: number, item: ReadingList) => `${item.id}`;
}
