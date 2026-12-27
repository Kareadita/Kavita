import {ChangeDetectionStrategy, Component, computed, inject} from '@angular/core';
import {DecimalPipe} from '@angular/common';
import {ActivatedRoute, Router} from '@angular/router';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbTooltip} from '@ng-bootstrap/ng-bootstrap';
import {createRule} from '../../../_helpers/filter-tree';
import {filteredList} from '../../../_helpers/filtered-list';
import {Action} from '../../../_models/actionables/action';
import {ActionItem} from '../../../_models/actionables/action-item';
import {ActionResult} from '../../../_models/actionables/action-result';
import {UserCollection} from '../../../_models/collection-tag';
import {SeriesAddedToCollectionEvent} from '../../../_models/events/series-added-to-collection-event';
import {FilterEntity} from '../../../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../../../_models/metadata/v3/filter-rule';
import {SeriesFieldKey} from '../../../_models/metadata/v3/series-field-key';
import {Series} from '../../../_models/series';
import {ColorScapeKind} from '../../../_models/theme/colorscape';
import {DefaultDatePipe} from '../../../_pipes/default-date.pipe';
import {ProviderImagePipe} from '../../../_pipes/provider-image.pipe';
import {ScrobbleProviderNamePipe} from '../../../_pipes/scrobble-provider-name.pipe';
import {UtcToLocalTimePipe} from '../../../_pipes/utc-to-local-time.pipe';
import {AccountService} from '../../../_services/account.service';
import {ActionFactoryService} from '../../../_services/action-factory.service';
import {CollectionTagService} from '../../../_services/collection-tag.service';
import {ColorscapeService} from '../../../_services/colorscape.service';
import {DrawerService} from '../../../_services/drawer.service';
import {ImageService} from '../../../_services/image.service';
import {EVENTS, Message} from '../../../_services/message-hub.service';
import {ScrobbleProvider} from '../../../_services/scrobbling.service';
import {CardActionablesComponent} from '../../../_single-module/card-actionables/card-actionables.component';
import {
  SmartCollectionDrawerComponent
} from '../../../_single-module/smart-collection-drawer/smart-collection-drawer.component';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {SeriesCardComponent} from '../../../cards/series-card/series-card.component';
import {FilterBarComponent} from '../../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {PromotedIconComponent} from '../../../shared/_components/promoted-icon/promoted-icon.component';
import {ImageComponent} from '../../../shared/image/image.component';
import {ReadMoreComponent} from '../../../shared/read-more/read-more.component';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {getWritableResolvedData} from '../../../../libs/route-util';

@Component({
  selector: 'app-collection-detail',
  templateUrl: './collection-detail.component.html',
  styleUrls: ['./collection-detail.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [SideNavCompanionBarComponent, FilterBarComponent, CardActionablesComponent, ImageComponent, ReadMoreComponent,
    BulkOperationsComponent, CardDetailLayoutComponent, SeriesCardComponent, EmptyStateComponent, TranslocoDirective, NgbTooltip,
    DecimalPipe, DefaultDatePipe, ProviderImagePipe, ScrobbleProviderNamePipe, PromotedIconComponent, UtcToLocalTimePipe]
})
export class CollectionDetailComponent {
  protected readonly imageService = inject(ImageService);
  private readonly collectionService = inject(CollectionTagService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly actionFactoryService = inject(ActionFactoryService);
  private readonly accountService = inject(AccountService);
  private readonly drawerService = inject(DrawerService);
  private readonly colorscapeService = inject(ColorscapeService);

  protected readonly collectionTag = getWritableResolvedData(this.route, 'collection');
  protected readonly summary = computed(() => (this.collectionTag().summary ?? '').replace(/\n/g, '<br>'));
  protected readonly collectedSeries = computed(() => {
    const collectionTag = this.collectionTag();
    if (collectionTag.source === ScrobbleProvider.Kavita) return null;

    if (!collectionTag.missingSeriesFromSource) return collectionTag.totalSourceCount;

    // This is not the most pretty, but it saves us needing to add a new field. And is deterministic
    const missingSeries = collectionTag.missingSeriesFromSource
      .split('<br/>')
      .filter(s => s.length > 0)
      .length;

    return collectionTag.totalSourceCount - missingSeries;
  });

  protected readonly collectionTagActions = computed(() => {
    const user = this.accountService.currentUser();
    if (!user) return [];
    return this.actionFactoryService.getCollectionTagActions(this.shouldRenderCollection.bind(this))
      .filter(action => this.collectionService.actionListFilter(action, user));
  });

  protected readonly list = filteredList({
    entity: FilterEntity.Series,
    scope: [createRule(SeriesFieldKey.CollectionTags, FilterRuleComparison.Contains, `${this.collectionTag().id}`)],
    collapsesRelated: false,
    selectAs: 'series',
    refreshOn: message => this.changesCollection(message),
  });

  protected trackByIdentity = (_: number, item: Series) => `${item.id}_${item.name}_${item.localizedName}_${item.pagesRead}`;

  constructor() {
    this.loadColorScape();
  }

  protected async handleActionCallback(result: ActionResult<UserCollection>) {
    switch (result.effect) {
      case 'update':
        this.collectionService.getCollectionById(this.collectionTag().id).subscribe(tag => {
          this.collectionTag.set(tag);
        });
        break;
      case 'remove':
        await this.router.navigateByUrl('/collections');
        break;
      case 'reload':
        this.loadColorScape();
        this.list.refresh();
        break;
      case 'none':
        break;
    }
  }

  protected openSyncDetailDrawer() {
    const ref = this.drawerService.open(SmartCollectionDrawerComponent, {position: 'end', panelClass: ''});
    ref.setInput('collection', this.collectionTag());
  }

  private shouldRenderCollection(action: ActionItem<UserCollection>, entity: UserCollection) {
    switch (action.action) {
      case Action.Promote:
        return !entity.promoted;
      case Action.UnPromote:
        return entity.promoted;
      default:
        return true;
    }
  }

  private changesCollection(message: Message<unknown>): boolean {
    switch (message.event) {
      case EVENTS.CollectionUpdated:
        return (message.payload as SeriesAddedToCollectionEvent).tagId === this.collectionTag().id;
      case EVENTS.SeriesRemoved:
        return true;
      default:
        return false;
    }
  }

  private loadColorScape() {
    this.colorscapeService.loadColorScape(ColorScapeKind.Collection, this.collectionTag().id).subscribe();
  }

  protected readonly ScrobbleProvider = ScrobbleProvider;
}
