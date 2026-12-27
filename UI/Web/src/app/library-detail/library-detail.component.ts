import {ChangeDetectionStrategy, Component, computed, inject} from '@angular/core';
import {ActivatedRoute, Router} from '@angular/router';
import {DecimalPipe} from '@angular/common';
import {TranslocoDirective} from '@jsverse/transloco';
import {createRule} from '../_helpers/filter-tree';
import {filteredList} from '../_helpers/filtered-list';
import {ActionResult} from '../_models/actionables/action-result';
import {NotificationProgressEvent} from '../_models/events/notification-progress-event';
import {SeriesAddedEvent} from '../_models/events/series-added-event';
import {SeriesRemovedEvent} from '../_models/events/series-removed-event';
import {Library} from '../_models/library/library';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../_models/metadata/v3/filter-rule';
import {SeriesFieldKey} from '../_models/metadata/v3/series-field-key';
import {Series} from '../_models/series';
import {ActionFactoryService} from '../_services/action-factory.service';
import {KavitaTitleStrategy} from '../_services/kavita-title.strategy';
import {EVENTS, Message} from '../_services/message-hub.service';
import {CardActionablesComponent} from '../_single-module/card-actionables/card-actionables.component';
import {BulkOperationsComponent} from '../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../cards/card-detail-layout/card-detail-layout.component';
import {SeriesCardComponent} from '../cards/series-card/series-card.component';
import {FilterBarComponent} from '../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../shared/_components/empty-state/empty-state.component';
import {
  SideNavCompanionBarComponent
} from '../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {getWritableResolvedData} from '../../libs/route-util';

@Component({
  selector: 'app-library-detail',
  templateUrl: './library-detail.component.html',
  styleUrls: ['./library-detail.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [SideNavCompanionBarComponent, CardActionablesComponent, FilterBarComponent, CardDetailLayoutComponent, SeriesCardComponent,
    BulkOperationsComponent, DecimalPipe, TranslocoDirective, EmptyStateComponent]
})
export class LibraryDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly kavitaTitleStrategy = inject(KavitaTitleStrategy);
  private readonly actionFactoryService = inject(ActionFactoryService);

  protected readonly library = getWritableResolvedData(this.route, 'library');
  protected readonly actions = computed(() => this.actionFactoryService.getLibraryActions());

  protected readonly list = filteredList({
    entity: FilterEntity.Series,
    defaultRules: [createRule(SeriesFieldKey.Libraries, FilterRuleComparison.Contains, `${this.library().id}`)],
    selectAs: 'series',
    refreshOn: message => this.changesLibrary(message),
  });

  protected trackByIdentity = (_: number, item: Series) => `${item.id}_${item.name}_${item.localizedName}_${item.pagesRead}`;

  protected handleActionCallback(event: ActionResult<Library>) {
    switch (event.effect) {
      case 'update':
        this.library.set({...event.entity});
        this.kavitaTitleStrategy.setFormattedTitle(event.entity.name);
        break;
      case 'remove':
      case 'reload':
        this.router.navigateByUrl(this.router.url); // TODO: This is a hack until we have an api for non-admin users
        break;
      case 'none':
        break;
    }
  }

  private changesLibrary(message: Message<unknown>): boolean {
    switch (message.event) {
      case EVENTS.SeriesAdded:
      case EVENTS.SeriesRemoved:
        return (message.payload as SeriesAddedEvent | SeriesRemovedEvent).libraryId === this.library().id;
      case EVENTS.NotificationProgress: {
        const progress = message.payload as NotificationProgressEvent;
        return progress.eventType === 'ended' && progress.body?.libraryName === this.library().name;
      }
      default:
        return false;
    }
  }
}
