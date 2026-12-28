import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  TemplateRef,
  viewChild
} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {DecimalPipe, Location} from '@angular/common';
import {ActivatedRoute} from '@angular/router';
import {catchError, EMPTY, startWith, Subject, switchMap} from 'rxjs';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';
import {TranslocoDirective} from "@jsverse/transloco";
import {ScrobbleProvider} from "../../../_services/scrobbling.service";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ProviderImagePipe} from "../../../_pipes/provider-image.pipe";
import {ScrobbleProviderNamePipe} from "../../../_pipes/scrobble-provider-name.pipe";
import {ImageComponent} from "../../../shared/image/image.component";
import {User} from "../../../_models/user/user";
import {BulkOperationsComponent} from "../../../cards/bulk-operations/bulk-operations.component";
import {BulkSelectionService} from "../../../cards/bulk-selection.service";
import {ActionService} from "../../../_services/action.service";
import {WikiLink} from "../../../_models/wiki";
import {EntityCardComponent} from "../../../cards/entity-card/entity-card.component";
import {CardEntity, CardEntityFactory, CollectionCardEntity} from "../../../_models/card/card-entity";
import {CardConfigFactory} from "../../../_services/card-config-factory.service";
import {ActionItem} from "../../../_models/actionables/action-item";
import {Action} from "../../../_models/actionables/action";
import {PromotedIconComponent} from "../../../shared/_components/promoted-icon/promoted-icon.component";
import {ActionResult} from "../../../_models/actionables/action-result";
import {CollectionTagService} from "../../../_services/collection-tag.service";
import {JumpbarService} from "../../../_services/jumpbar.service";
import {ImageService} from "../../../_services/image.service";
import {AccountService} from "../../../_services/account.service";
import {UserCollection} from "../../../_models/collection-tag";
import {TranslocoInjectComponent} from '../../../shared/_components/transloco-inject/transloco-inject.component';
import {TranslocoSlotDirective} from '../../../_directives/transloco-slot.directive';
import {readSort, writeListLink} from '../../../_helpers/list-link';
import {allCollectionSorts, CollectionSort} from '../../../_models/collection/collection-request';
import {FilterSort} from '../../../_models/metadata/v3/filter';
import {CollectionSortPipe} from '../../../_pipes/collection-sort.pipe';
import {FilterSortComponent} from '../../../filter/filter-sort/filter-sort.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';

const sortFields = allCollectionSorts.map(String);
/** As the link has it. Empty for every collection */
type SmartChoice = '' | 'true' | 'false';


@Component({
  selector: 'app-all-collections',
  templateUrl: './all-collections.component.html',
  styleUrls: ['./all-collections.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [CollectionSortPipe],
  imports: [SideNavCompanionBarComponent, CardDetailLayoutComponent, DecimalPipe,
    TranslocoDirective, BulkOperationsComponent, EntityCardComponent, PromotedIconComponent, ImageComponent, NgbTooltip,
    ProviderImagePipe, ScrobbleProviderNamePipe, FilterSortComponent, EmptyStateComponent,
    TranslocoInjectComponent, TranslocoSlotDirective]
})
export class AllCollectionsComponent {

  private readonly collectionService = inject(CollectionTagService);
  private readonly jumpbarService = inject(JumpbarService);
  public readonly imageService = inject(ImageService);
  public readonly accountService = inject(AccountService);
  public readonly bulkSelectionService = inject(BulkSelectionService);
  public readonly actionService = inject(ActionService);
  private readonly cardConfigFactory = inject(CardConfigFactory);
  private readonly location = inject(Location);
  private readonly collectionSortPipe = inject(CollectionSortPipe);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;
  private readonly load$ = new Subject<void>();

  protected readonly ScrobbleProvider = ScrobbleProvider;
  protected readonly WikiLink = WikiLink;

  protected cardSubtitleTemplateRef = viewChild<TemplateRef<{ $implicit: CardEntity }>>('subtitle');
  protected cardTitleTemplateRef = viewChild<TemplateRef<{ $implicit: CardEntity }>>('title');


  isLoading = signal<boolean>(true);
  protected hasFailed = signal(false);
  protected sort = signal(readSort(this.params, sortFields));
  protected smart = signal<SmartChoice>((['true', 'false'] as const).find(choice => choice === this.params.get('smart')) ?? '');
  protected readonly sortOptions = allCollectionSorts.map(sort => ({value: String(sort), label: this.collectionSortPipe.transform(sort)}));
  collections = signal<UserCollection[]>([]);
  collectionEntities = computed(() => this.collections().map(c => CardEntityFactory.collection(c)));

  collectionConfig = computed(() => {
    return this.cardConfigFactory.forCollection({shouldRenderAction: this.shouldRenderCollection.bind(this),
      titleRef: this.cardTitleTemplateRef(), subtitleRef: this.cardSubtitleTemplateRef()});
  });

  /** Letters only lead somewhere while the list is in name order */
  protected readonly jumpbarKeys = computed(() => {
    const {field, isAscending} = this.sort();
    if (Number(field) !== CollectionSort.Name) return [];

    const keys = this.jumpbarService.getJumpKeys(this.collections(), (collection: UserCollection) => collection.title);
    return isAscending ? keys : keys.reverse();
  });
  trackByIdentity = (index: number, item: CollectionCardEntity) => `${item.data.id}_${item.data.title}_${item.data.owner}_${item.data.promoted}`;


  constructor() {
    this.bulkSelectionService.registerDataSource('collection', () => this.collections());
    this.bulkSelectionService.registerPostAction((res: ActionResult<UserCollection[]>) => {
      if (res.effect === 'none') return;
      if (res.effect === 'update') {
        const updatedItems = this.collections().map(item => {
          const updated = res.entity.find(u => u.id === item.id);
          return updated ? { ...updated } : item;
        });
        this.collections.set([...updatedItems]);
        return;
      }
      this.loadPage();
    });

    this.load$.pipe(
      startWith(undefined),
      switchMap(() => this.collectionService.allCollections({
        sortBy: Number(this.sort().field),
        isAscending: this.sort().isAscending,
        ...(this.smart() !== '' && {isSmart: this.smart() === 'true'}),
      }).pipe(catchError(() => {
        this.collections.set([]);
        this.hasFailed.set(true);
        this.isLoading.set(false);
        return EMPTY;
      }))),
      takeUntilDestroyed(),
    ).subscribe(collections => {
      this.collections.set(collections);
      this.isLoading.set(false);
    });
  }

  protected changeSort(sort: FilterSort) {
    this.sort.set(sort);
    this.onListChanged();
  }

  protected changeSmart(event: Event) {
    this.smart.set((event.target as HTMLSelectElement).value as SmartChoice);
    this.onListChanged();
  }

  shouldRenderCollection(action: ActionItem<UserCollection>, entity: UserCollection, _: User) {

    const hasPromotionRights = this.accountService.canCurrentUserInvokeAction(action.action);

    switch (action.action) {
      case Action.Promote:
        return !hasPromotionRights || !entity.promoted;
      case Action.UnPromote:
        return !hasPromotionRights || entity.promoted;
      default:
        return true;
    }
  }

  updateCollection(updatedEntity: UserCollection) {
    const originalEntity = this.collections().find(s => s.id == updatedEntity.id);
    if (originalEntity) {
      Object.assign(originalEntity, updatedEntity);
      this.collections.set([...this.collections()]);
    }
  }

  loadPage() {
    this.isLoading.set(true);
    this.hasFailed.set(false);
    this.load$.next();
  }

  /** Selected cards are known by their position, so they cannot stay selected */
  private onListChanged() {
    this.bulkSelectionService.deselectAll();
    writeListLink(this.location, this.sort(), sortFields[0], {smart: this.smart()});
    this.loadPage();
  }
}
