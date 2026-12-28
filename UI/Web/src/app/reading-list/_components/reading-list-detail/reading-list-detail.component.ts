import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  numberAttribute,
  OnInit,
  signal,
  TrackByFunction,
  viewChild
} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {DecimalPipe, DOCUMENT, Location, NgStyle} from '@angular/common';
import {ToastrService} from '@openng/ngx-toastr';
import {
  DraggableOrderedListComponent,
  IndexUpdateEvent,
  ItemRemoveEvent
} from '../draggable-ordered-list/draggable-ordered-list.component';
import {startWith, tap} from 'rxjs';
import {ReadingListItemComponent} from '../reading-list-item/reading-list-item.component';
import {LoadingComponent} from '../../../shared/loading/loading.component';
import {BadgeExpanderComponent} from '../../../shared/badge-expander/badge-expander.component';
import {ReadMoreComponent} from '../../../shared/read-more/read-more.component';
import {
  NgbDropdown,
  NgbDropdownItem,
  NgbDropdownMenu,
  NgbDropdownToggle,
  NgbNav,
  NgbNavChangeEvent,
  NgbNavContent,
  NgbNavItem,
  NgbNavLink,
  NgbNavOutlet,
  NgbTooltip
} from '@ng-bootstrap/ng-bootstrap';
import {ImageComponent} from '../../../shared/image/image.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {CardActionablesComponent} from "../../../_single-module/card-actionables/card-actionables.component";
import {FormControl, FormGroup, ReactiveFormsModule} from "@angular/forms";
import {PromotedIconComponent} from "../../../shared/_components/promoted-icon/promoted-icon.component";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {DetailsTabComponent} from "../../../_single-module/details-tab/details-tab.component";
import {IHasCast} from "../../../_models/common/i-has-cast";
import {User} from "../../../_models/user/user";
import {Breakpoint, BreakpointService} from "../../../_services/breakpoint.service";
import {ActionItem} from "../../../_models/actionables/action-item";
import {Action} from "../../../_models/actionables/action";
import {ActionResult} from "../../../_models/actionables/action-result";
import {getWritableResolvedData} from "../../../../libs/route-util";
import {Tabs} from "../../../_models/tabs";
import {TabTitlePipe} from "../../../_pipes/tab-title.pipe";
import {ConfirmService} from "../../../shared/confirm.service";
import {ColorscapeService} from "../../../_services/colorscape.service";
import {ColorScapeKind} from "../../../_models/theme/colorscape";
import {DateYearRangePipe} from "../../../_pipes/date-year-range.pipe";
import {FilterEntity} from "../../../_models/metadata/v3/filter-entity";
import {FilterV3Service} from "../../../_services/filter-v3.service";
import {ReadingListFieldKey} from "../../../_models/metadata/v3/reading-list-field-key";
import {ReadingList, ReadingListInfo, ReadingListItem} from "../../../_models/reading-list/reading-list";
import {ReadingListService} from "../../../_services/reading-list.service";
import {ActionService} from "../../../_services/action.service";
import {ActionFactoryService} from "../../../_services/action-factory.service";
import {UtilityService} from "../../../shared/_services/utility.service";
import {ImageService} from "../../../_services/image.service";
import {AccountService} from "../../../_services/account.service";
import {MangaFormat} from "../../../_models/manga-format";
import {LibraryType} from "../../../_models/library/library";
import {LibraryService} from "../../../_services/library.service";
import {ReaderService} from "../../../_services/reader.service";
import {disabled, form, FormField} from "@angular/forms/signals";
import {FilteredRows} from "../../../_helpers/filtered-rows";
import {countRules, createRule} from "../../../_helpers/filter-tree";
import {ChapterFieldKey} from "../../../_models/metadata/v3/chapter-field-key";
import {FilterRuleComparison} from "../../../_models/metadata/v3/filter-rule";
import {FilterBarComponent} from "../../../filter/filter-bar/filter-bar.component";
import {EmptyStateComponent} from "../../../shared/_components/empty-state/empty-state.component";


@Component({
  selector: 'app-reading-list-detail',
  templateUrl: './reading-list-detail.component.html',
  styleUrls: ['./reading-list-detail.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CardActionablesComponent, ImageComponent, NgbDropdown,
    NgbDropdownToggle, NgbDropdownMenu, NgbDropdownItem, ReadMoreComponent, BadgeExpanderComponent,
    LoadingComponent, DraggableOrderedListComponent,
    ReadingListItemComponent, DecimalPipe, TranslocoDirective, ReactiveFormsModule,
    NgbNav, NgbNavContent, NgbNavLink, NgbTooltip,
    RouterLink, NgStyle, NgbNavOutlet, NgbNavItem,
    PromotedIconComponent, DetailsTabComponent, TabTitlePipe, FormField, FilterBarComponent, EmptyStateComponent]
})
export class ReadingListDetailComponent implements OnInit {
  private readonly document = inject<Document>(DOCUMENT);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly readingListService = inject(ReadingListService);
  private readonly actionService = inject(ActionService);
  private readonly actionFactoryService = inject(ActionFactoryService);
  protected readonly utilityService = inject(UtilityService);
  protected readonly imageService = inject(ImageService);
  private readonly accountService = inject(AccountService);
  private readonly toastr = inject(ToastrService);
  private readonly libraryService = inject(LibraryService);
  private readonly readerService = inject(ReaderService);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);
  private readonly confirmService = inject(ConfirmService);
  protected readonly breakpointService = inject(BreakpointService);
  private readonly colorscapeService = inject(ColorscapeService);
  private readonly filterService = inject(FilterV3Service);


  private readonly dateYearRangePipe = new DateYearRangePipe();

  scrollingBlock = viewChild<ElementRef<HTMLDivElement>>('scrollingBlock');
  readingListId = input(0, {transform: numberAttribute});
  readingList = getWritableResolvedData(this.route, 'readingList');


  readingListSummary = computed(() => {
    return (this.readingList()?.summary || '').replace(/\n/g, '<br>');
  });
  imageUrl = computed(() => {
    const rl = this.readingList();
    return rl ? this.imageService.getReadingListCoverImage(rl.id) : '';
  });
  dateRangeLabel = computed<string | null>(() => {
    const rl = this.readingList();
    if (!rl || rl.startingYear === 0) return null;

    // Reading list dates start with 1, JS Date starts with 0
    const startMonth = rl.startingMonth > 0 ? rl.startingMonth - 1 : undefined;
    const endMonth = rl.startingMonth > 0 ? rl.endingMonth - 1 : undefined;

    const startDate = startMonth !== undefined ? new Date(rl.startingYear, startMonth) : new Date(rl.startingYear, 0);
    const endDate = rl.endingYear <= 0 ? null :
      (endMonth !== undefined ? new Date(rl.endingYear, endMonth) : new Date(rl.endingYear, 0));

    return this.dateYearRangePipe.transform(startDate, endDate, !!endMonth);
  });

  items = signal<Array<ReadingListItem>>([]);
  actions = computed(() => this.actionFactoryService
    .getReadingListActions(this.shouldRenderReadingListAction.bind(this))
    .filter(action => this.readingListService.actionListFilter(action, this.readingList(), this.isAdmin())));
  isAdmin = this.accountService.hasAdminRole;
  isLoading = signal(false);
  protected readonly list = new FilteredRows({
    scope: [createRule(ChapterFieldKey.ReadingLists, FilterRuleComparison.Contains, `${this.readingList().id}`)],
  });
  /** The items the filter leaves. Reading, continuing and the item count always go by the whole list */
  protected readonly shownItems = computed(() => this.list.pick(this.items()));
  protected readonly hasNoMatches = computed(() => {
    if (this.items().length === 0 || this.isLoading() || this.list.isLoading() || this.list.hasFailed()) return false;
    const matchesText = this.filterFn();
    return matchesText ? !this.shownItems().some(matchesText) : this.shownItems().length === 0;
  });
  accessibilityMode = computed(() => this.isOwnedReadingList() && this.list.isDefault()
    && (this.formGroup.accessibilityMode().value() || this.breakpointService.isMobile()));
  /** Only when every item is on the page, and not for a list whose next sync puts its own order back */
  protected readonly canSaveOrder = computed(() => this.isOwnedReadingList() && !this.readingList().canSync
    && !this.list.isDefault() && !this.list.isLoading() && !this.list.hasFailed()
    && countRules(this.list.filter().root) === 0 && this.list.filter().limit === 0 && this.filterFn() === null);
  missingItems = computed(() => {
    const rl = this.readingList();
    if (rl.totalItemsAtImport === 0) return 0;
    if (rl.itemCount > rl.totalItemsAtImport) return 0;
    return rl.totalItemsAtImport - rl.itemCount;
  });

  libraryTypes = signal<{[key: number]: LibraryType}>({});
  activeTabId = Tabs.Storyline;
  /** An admin can change every list, as on the server */
  isOwnedReadingList = computed(() => !this.accountService.hasReadOnlyRole()
    && (this.isAdmin() || this.readingList().ownedUserName === this.accountService.currentUser()?.username));
  rlInfo = signal<ReadingListInfo | null>(null);
  castInfo = signal<IHasCast>({
    characterLocked: false,
    characters: [],
    coloristLocked: false,
    colorists: [],
    coverArtistLocked: false,
    coverArtists: [],
    editorLocked: false,
    editors: [],
    imprintLocked: false,
    imprints: [],
    inkerLocked: false,
    inkers: [],
    languageLocked: false,
    lettererLocked: false,
    letterers: [],
    locationLocked: false,
    locations: [],
    pencillerLocked: false,
    pencillers: [],
    publisherLocked: false,
    publishers: [],
    teamLocked: false,
    teams: [],
    translatorLocked: false,
    translators: [],
    writerLocked: false,
    writers: []
  });

  filterFn = computed<((item: ReadingListItem) => boolean) | null>(() => {
    const text = this.formGroup.filter().value().trim().toLowerCase();
    if (!text) return null;
    return (item: ReadingListItem) => {
      return !!(item.title?.toLowerCase().includes(text)
        || item.seriesName?.toLowerCase().includes(text)
        || item.chapterNumber?.toLowerCase().includes(text)
        || item.volumeNumber?.toLowerCase().includes(text)
        || item.chapter?.titleName?.toLowerCase().includes(text)
        || item.chapter?.writerName?.toLowerCase().includes(text)
        || item.chapter?.pencillerName?.toLowerCase().includes(text));
    };
  });

  formModel = signal({
    edit: false,
    accessibilityMode: false,
    filter: ''
  });
  formGroup = form(this.formModel, path => {
    disabled(path.accessibilityMode, { when: () => this.breakpointService.isMobile() || !this.list.isDefault()})
  });

  trackByIdentity: TrackByFunction<ReadingListItem> = (index, item) => `${item.order}_${item.title}_${item.summary?.length}_${item.pagesRead}_${item.chapterId}`;

  get ScrollingBlockHeight() {
    if (this.scrollingBlock() === undefined) return 'calc(var(--vh)*100)';
    const navbar = this.document.querySelector('.navbar') as HTMLElement;
    if (navbar === null) return 'calc(var(--vh)*100)';

    const navbarHeight = navbar.offsetHeight;
    const totalHeight = navbarHeight + 21; //21px to account for padding
    return 'calc(var(--vh)*100 - ' + totalHeight + 'px)';
  }

  ngOnInit() {
    this.libraryService.getLibraries().pipe(
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(libraries => {
      const types: {[key: number]: LibraryType} = {};
      libraries.forEach(lib => {
        types[lib.id] = lib.type;
      });
      this.libraryTypes.set(types);
    });

    const id = this.readingListId();

    this.colorscapeService.loadColorScape(ColorScapeKind.ReadingList, id).subscribe();

    this.readingListService.getAllPeople(id).subscribe(allPeople => {
      this.castInfo.set(allPeople);
    });

    this.readingListService.getReadingListInfo(id).subscribe(info => {
      this.rlInfo.set(info);
    });

    this.getListItems();
  }

  getListItems() {
    this.isLoading.set(true);

    this.readingListService.getListItems(this.readingListId()).subscribe(items => {
      // The stored orders keep a gap where a file was deleted. The server counts places without gaps when an item moves
      this.items.set(items.map((item, order) => ({...item, order})));
      this.isLoading.set(false);
    });
  }


  readChapter(item: ReadingListItem) {
    const currentList = this.readingList();
    if (!currentList) return;
    const params = this.readerService.getQueryParamsObject(false, true, currentList.id);
    this.router.navigate(this.readerService.getNavigationArray(item.libraryId, item.seriesId, item.chapterId, item.seriesFormat), {queryParams: params});
  }


  handleReadingListActionCallback(result: ActionResult<ReadingList>) {
    switch (result.effect) {
      case 'update':
        this.readingList.set({...result.entity});
        break;
      case 'remove':
        this.router.navigateByUrl('/lists');
        break;
      case 'reload':
        this.router.navigateByUrl(`/list/${this.readingListId()}`);
        break;
      case 'none':
        break;
    }
  }

  shouldRenderReadingListAction(action: ActionItem<ReadingList>, entity: ReadingList, user: User) {
    switch (action.action) {
      case Action.Promote:
        return !entity.promoted;
      case Action.UnPromote:
          return entity.promoted;
      default:
        return true;
    }
  }

  editReadingList(readingList: ReadingList) {
    if (!readingList) return;
    this.actionService.editReadingList(readingList, (readingList: ReadingList) => {
      // Reload information around list
      this.readingListService.getReadingList(this.readingListId()).subscribe(rl => {
        this.readingList.set(rl!);
      });
    });
  }

  orderUpdated(event: IndexUpdateEvent<ReadingListItem>) {
    if (!this.readingList()) return;
    this.readingListService.updatePosition(this.readingList().id, event.item.id, event.fromPosition, event.toPosition).subscribe(() => {
      this.getListItems();
    });
  }

  removeItem(removeEvent: ItemRemoveEvent<ReadingListItem>) {
    if (!this.readingList()) return;
    this.readingListService.deleteItem(this.readingList().id, removeEvent.item.id).subscribe(() => {
      this.toastr.success(translate('toasts.item-removed'));
      // The items after it moved up a place
      this.getListItems();
    });
  }

  protected async saveOrder() {
    if (!await this.confirmService.confirm(translate('toasts.confirm-save-reading-list-order'))) return;

    const items = this.shownItems();
    this.readingListService.updateOrder(this.readingList().id, items.map(item => item.id)).subscribe(() => {
      this.items.set(items.map((item, order) => ({...item, order})));
      this.list.reset();
      this.toastr.success(translate('toasts.reading-list-order-saved'));
    });
  }

  protected clearFilters() {
    this.formGroup.filter().value.set('');
    if (!this.list.isDefault()) {
      this.list.reset();
    }
  }

  async removeRead() {
    if (!this.readingList()) return;

    if (!await this.confirmService.confirm(translate('toasts.confirm-delete-read-from-readinglist'))) return;

    this.isLoading.set(true);
    this.readingListService.removeRead(this.readingList().id).subscribe((resp) => {
      if (resp === 'Nothing to remove') {
        this.toastr.info(translate('toasts.nothing-to-remove'));
        return;
      }

      this.getListItems();
    });
  }

  read(incognitoMode: boolean = false) {
    if (!this.readingList()) return;
    const firstItem = this.items()[0];
    this.router.navigate(
      this.readerService.getNavigationArray(firstItem.libraryId, firstItem.seriesId, firstItem.chapterId, firstItem.seriesFormat),
      {queryParams: {readingListId: this.readingList().id, incognitoMode: incognitoMode}});
  }

  continue(incognitoMode: boolean = false) {
    if (!this.readingList()) return;
    const currentItems = this.items();
    let currentlyReadingChapter = currentItems[0];
    for (let i = 0; i < currentItems.length; i++) {
      if (currentItems[i].pagesRead >= currentItems[i].pagesTotal) {
        continue;
      }
      currentlyReadingChapter = currentItems[i];
      break;
    }

    this.router.navigate(
      this.readerService.getNavigationArray(currentlyReadingChapter.libraryId, currentlyReadingChapter.seriesId, currentlyReadingChapter.chapterId, currentlyReadingChapter.seriesFormat),
      {queryParams: {readingListId: this.readingList().id, incognitoMode: incognitoMode}});
  }

  toggleReorder() {
    this.formGroup.edit().value.update(x => !x);
  }


  onNavChange(event: NgbNavChangeEvent) {
    this.updateUrl(event.nextId);
  }

  private updateUrl(activeTab: Tabs) {
    const tokens = this.location.path().split('#');
    const newUrl = `${tokens[0]}#${activeTab}`;
    this.location.replaceState(newUrl)
  }

  switchTabsToDetail() {
    this.activeTabId = Tabs.Details;
    setTimeout(() => {
      const tabElem = this.document.querySelector('#details-tab');
      if (tabElem) {
        (tabElem as HTMLLIElement).scrollIntoView({ behavior: 'smooth', block: 'nearest', inline: 'center' });
      }
    }, 10);
  }

  openFilter(field: ReadingListFieldKey, value: string | number) {
    this.filterService.openFieldValue(FilterEntity.ReadingList, field, value).subscribe();
  }

  protected readonly Breakpoint = Breakpoint;
  protected readonly FilterField = ReadingListFieldKey;
  protected readonly FilterEntity = FilterEntity;
  protected readonly MangaFormat = MangaFormat;
  protected readonly Tabs = Tabs;
  protected readonly encodeURIComponent = encodeURIComponent;
}
