import {
  AfterViewInit,
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  EventEmitter,
  HostListener,
  inject,
  Injector,
  OnDestroy,
  OnInit,
  signal,
  Signal,
  untracked,
  viewChild
} from '@angular/core';
import {AsyncPipe, NgClass, NgStyle, PercentPipe} from '@angular/common';
import {ActivatedRoute, Router} from '@angular/router';
import {
  BehaviorSubject,
  catchError,
  concat,
  debounceTime,
  filter,
  forkJoin,
  fromEvent,
  map,
  Observable,
  of,
  ReplaySubject,
  Subject,
  tap
} from 'rxjs';
import {ChangeContext, LabelType, NgxSliderModule, Options} from '@angular-slider/ngx-slider';

import {NgbTooltip} from '@ng-bootstrap/ng-bootstrap';
import {ToastrService} from '@openng/ngx-toastr';
import {LayoutMode} from '../../_models/layout-mode';
import {FITTING_OPTION, PAGING_DIRECTION} from '../../_models/reader-enums';
import {ReaderSetting} from '../../_models/reader-setting';
import {MangaReaderService} from '../../_service/manga-reader.service';
import {CanvasRendererComponent} from '../canvas-renderer/canvas-renderer.component';
import {DoubleRendererComponent} from '../double-renderer/double-renderer.component';
import {DoubleReverseRendererComponent} from '../double-reverse-renderer/double-reverse-renderer.component';
import {SingleRendererComponent} from '../single-renderer/single-renderer.component';
import {ChapterInfo} from '../../../_models/readers/chapter-info';
import {DoubleNoCoverRendererComponent} from '../double-renderer-no-cover/double-no-cover-renderer.component';
import {takeUntilDestroyed, toObservable} from "@angular/core/rxjs-interop";
import {FullscreenIconPipe} from '../../../_pipes/fullscreen-icon.pipe';
import {ReaderModeIconPipe} from '../../../_pipes/reader-mode-icon.pipe';
import {FittingIconPipe} from '../../../_pipes/fitting-icon.pipe';
import {InfiniteScrollerComponent} from '../infinite-scroller/infinite-scroller.component';
import {SwipeDirective} from '../../../ng-swipe/ng-swipe.directive';
import {LoadingComponent} from '../../../shared/loading/loading.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {shareReplay} from "rxjs/operators";
import {DblClickDirective} from "../../../_directives/dbl-click.directive";
import {
  layoutModes,
  pageSplitOptions,
  ReadingProfile,
  ReadingProfileKind
} from "../../../_models/preferences/reading-profiles";
import {ConfirmService} from "../../../shared/confirm.service";
import {PageBookmark} from "../../../_models/readers/page-bookmark";
import {KeyBindEvent, KeyBindService} from "../../../_services/key-bind.service";
import {KeyBindTarget} from "../../../_models/preferences/preferences";
import {EntityTitleService} from "../../../_services/entity-title.service";
import {AccountService} from "../../../_services/account.service";
import {NavService} from "../../../_services/nav.service";
import {MemberService} from "../../../_services/member.service";
import {ReaderService} from "../../../_services/reader.service";
import {ReaderProgressService} from '../../../_services/reader-progress.service';
import {ReadingProfileSessionService} from '../../../_services/reading-profile-session.service';
import {UtilityService} from "../../../shared/_services/utility.service";
import {ReaderMode} from "../../../_models/preferences/reader-mode";
import {ReadingDirection} from "../../../_models/preferences/reading-direction";
import {PageSplitOption} from "../../../_models/preferences/page-split-option";
import {LibraryType} from "../../../_models/library/library";
import {MangaFormat} from "../../../_models/manga-format";
import {Stack} from "../../../shared/data-structures/stack";
import {SwipeEvent} from "../../../ng-swipe/ag-swipe.core";
import {disabled, form, FormField, FormRoot, max, min} from "@angular/forms/signals";
import {
  EnumOption,
  SettingSelectComponent
} from "../../../settings/_components/setting-enum-select/setting-select.component";
import {PrefetchChapterInfo} from "../../../_models/readers/prefetch-chapterinfo";
import {ChapterCapInfo} from "../../../_models/readers/chapter-cap-info";


const PREFETCH_PAGES = 10;

const CHAPTER_ID_NOT_FETCHED = -2;
const CHAPTER_ID_DOESNT_EXIST = -1;

const OVERLAY_AUTO_CLOSE_TIME = 3000;
const CLICK_OVERLAY_TIMEOUT = 3000;

enum KeyDirection {
  Right = 0,
  Left = 1,
  Up = 2,
  Down = 3
}

const KEYBIND_TARGETS = [
  {keyBindTarget: KeyBindTarget.PageLeft, description: 'prev-page'},
  {keyBindTarget: KeyBindTarget.PageRight, description: 'next-page'},
  {keyBindTarget: KeyBindTarget.PageUp, description: 'next-page'},
  {keyBindTarget: KeyBindTarget.PageDown, description: 'prev-page'},
  {keyBindTarget: KeyBindTarget.GoTo, description: 'go-to'},
  {keyBindTarget: KeyBindTarget.ToggleFullScreen},
  {keyBindTarget: KeyBindTarget.ToggleMenu},
  {keyBindTarget: KeyBindTarget.OpenHelp},
  {keyBindTarget: KeyBindTarget.Escape},
  {keyBindTarget: KeyBindTarget.BookmarkPage, description: 'bookmark'},
  {keyBindTarget: KeyBindTarget.OffsetDoublePage, description: 'offset-double-page'},
  {keyBindTarget: KeyBindTarget.PreviousChapter, description: 'previous-chapter'},
  {keyBindTarget: KeyBindTarget.NextChapter, description: 'next-chapter'},
  {keyBindTarget: KeyBindTarget.FirstPage, description: 'first-page'},
  {keyBindTarget: KeyBindTarget.LastPage, description: 'last-page'},
  {keyBindTarget: KeyBindTarget.NavigateToSettings, description: 'navigate-to-settings'},
  {key: translate('shortcuts-modal.double-click'), description: 'bookmark'},
];

interface FormModel {
  autoCloseMenu: boolean;
  pageSplitOption: PageSplitOption;
  fittingOption: FITTING_OPTION;
  /**
   * Width override percentage. 0 means off, as a range input has no representation for null.
   */
  widthSlider: number;
  layoutMode: LayoutMode;
  darkness: number;
  emulateBook: boolean;
  swipeToPaginate: boolean;
  pageOffset: boolean;
  readingDirection: ReadingDirection;
}

const DEFAULT_DARKNESS = 100;
const PREFETCH_PAGE_WINDOW = 10;

// TODO: Can I make this a helper with T for all pages?
function formModelsEqual(a: FormModel, b: FormModel): boolean {
  return (Object.keys(a) as Array<keyof FormModel>).every(key => a[key] === b[key]);
}

function toFormModel(readingProfile: ReadingProfile, mangaReaderService: MangaReaderService): FormModel {
  return {
    autoCloseMenu: readingProfile.autoCloseMenu,
    pageSplitOption: readingProfile.pageSplitOption,
    fittingOption: mangaReaderService.translateScalingOption(readingProfile.scalingOption),
    widthSlider: Math.min(100, Math.max(0, readingProfile.widthOverride ?? 0)),
    layoutMode: readingProfile.layoutMode || LayoutMode.Single,
    darkness: DEFAULT_DARKNESS,
    emulateBook: readingProfile.emulateBook,
    swipeToPaginate: readingProfile.swipeToPaginate,
    pageOffset: false,
    readingDirection: readingProfile.readingDirection,
  };
}

@Component({
  selector: 'app-manga-reader',
  templateUrl: './manga-reader.component.html',
  styleUrls: ['./manga-reader.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [MangaReaderService, ReaderProgressService, ReadingProfileSessionService],
  imports: [NgStyle, LoadingComponent, SwipeDirective, CanvasRendererComponent, SingleRendererComponent,
    DoubleRendererComponent, DoubleReverseRendererComponent, DoubleNoCoverRendererComponent, InfiniteScrollerComponent,
    NgxSliderModule, FormRoot, FormField, SettingSelectComponent, FittingIconPipe, ReaderModeIconPipe,
    FullscreenIconPipe, TranslocoDirective, PercentPipe, NgClass, AsyncPipe, DblClickDirective, NgbTooltip]
})
export class MangaReaderComponent implements OnInit, AfterViewInit, OnDestroy {

  readonly reader = viewChild.required<ElementRef>('reader');
  readonly readingArea = viewChild.required<ElementRef>('readingArea');
  readonly canvas = viewChild<ElementRef>('content');

  readonly canvasRenderer = viewChild(CanvasRendererComponent);
  readonly singleRenderer = viewChild(SingleRendererComponent);
  readonly doubleRenderer = viewChild(DoubleRendererComponent);
  readonly doubleReverseRenderer = viewChild(DoubleReverseRendererComponent);
  readonly doubleNoCoverRenderer = viewChild(DoubleNoCoverRendererComponent);
  readonly infiniteScroller = viewChild(InfiniteScrollerComponent);

  readonly imageElement = computed(() =>
    this.singleRenderer()?.imageElement()
    ?? this.doubleRenderer()?.imageElement()
    ?? this.doubleReverseRenderer()?.imageElement()
    ?? this.doubleNoCoverRenderer()?.imageElement()
    ?? this.canvasRenderer()?.canvas());

  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly accountService = inject(AccountService);
  private readonly navService = inject(NavService);
  private readonly memberService = inject(MemberService);
  private readonly cdRef = inject(ChangeDetectorRef);
  private readonly toastr = inject(ToastrService);
  private readonly profileSession = inject(ReadingProfileSessionService);
  private readonly confirmService = inject(ConfirmService);
  protected readonly readerService = inject(ReaderService);
  private readonly readerProgressService = inject(ReaderProgressService);
  protected readonly utilityService = inject(UtilityService);
  protected readonly mangaReaderService = inject(MangaReaderService);
  private readonly keyBindService = inject(KeyBindService);
  private readonly entityTitleService = inject(EntityTitleService);


  libraryId!: number;
  seriesId!: number;
  volumeId!: number;
  chapterId = signal<number>(0);
  chapterInfo = signal<ChapterInfo | null>(null);
  /**
   * Reading List id. Defaults to -1.
   */
  readingListId: number = CHAPTER_ID_DOESNT_EXIST;

  /**
   * If this is true, no progress will be saved.
   */
  incognitoMode = signal<boolean>(false);
  /**
   * If this is true, we are reading a bookmark. ChapterId will be 0. There is no continuous reading. Progress is not saved. Bookmark control is removed.
   */
  bookmarkMode = signal<boolean>(false);

  /**
   * If this is true, chapters will be fetched in the order of a reading list, rather than natural series order.
   */
  readingListMode: boolean = false;
  /**
   * The current page. UI will show this number + 1.
   */
  pageNum = signal<number>(0);
  /**
   * Total pages in the given Chapter
   */
  maxPages = signal<number>(1);
  totalSeriesPages = signal<number>(0);
  totalSeriesPagesRead = signal<number>(0);
  protected readonly readingProfile = this.profileSession.profile;
  /**
   * The reading profile itself, unless readingProfile is implicit
   */
  protected readonly parentReadingProfile = this.profileSession.parent;
  formModel = signal<FormModel>({
    autoCloseMenu: true,
    darkness: DEFAULT_DARKNESS,
    emulateBook: false,
    fittingOption: FITTING_OPTION.ORIGINAL,
    layoutMode: LayoutMode.Single,
    pageOffset: false,
    pageSplitOption: PageSplitOption.NoSplit,
    readingDirection: ReadingDirection.LeftToRight,
    swipeToPaginate: false,
    widthSlider: 0,
  });
  /**
   * Has formModel been seeded from the reading profile yet. Guards the template
   */
  formSeeded = signal<boolean>(false);
  /**
   * Portrait/narrow viewport, where the double renderer doesn't fit.
   */
  screenTooSmall = signal<boolean>(window.innerWidth <= window.innerHeight);

  //#region Computed signals representing enable/disable logic
  /**
   * The double renderer doesn't fit on a portrait/narrow viewport, so we fall back to Single.
   */
  private readonly forcedSingleLayout = computed(() => this.screenTooSmall() && !this.isReaderModeWebtoon());
  /**
   * The layout the reader is actually using, as opposed to the one the user picked.
   */
  private readonly effectiveLayoutMode = computed(() =>
    this.forcedSingleLayout() ? LayoutMode.Single : this.formModel().layoutMode);
  /**
   * Splitting and scaling only apply to a single-page, non-webtoon layout.
   */
  private readonly splitAndFitDisabled = computed(() =>
    this.isReaderModeWebtoon() || this.effectiveLayoutMode() !== LayoutMode.Single);
  private readonly coercedSplitAndFit = computed(() => {
    const model = this.formModel();
    const coerce = this.splitAndFitDisabled();

    return {
      pageSplitOption: coerce ? PageSplitOption.NoSplit : model.pageSplitOption,
      fittingOption: coerce ? FITTING_OPTION.HEIGHT : model.fittingOption,
    };
  });
  /**
   * Width override is only valid when scaling is Width and splitting is Fit or in webtoon mode.
   */
  private readonly widthOverrideEnabled = computed(() => {
    if (this.isReaderModeWebtoon()) return true;
    const {pageSplitOption, fittingOption} = this.coercedSplitAndFit();

    return pageSplitOption === PageSplitOption.FitSplit && fittingOption === FITTING_OPTION.WIDTH;
  });
  //#endregion

  formGroup = form(this.formModel, p => {
    min(p.darkness, 10);
    max(p.darkness, 100);
    min(p.widthSlider, 0);
    max(p.widthSlider, 100);

    // Note: deliberately not disabled on screenTooSmall. A narrow screen falls back to Single, but
    // the user can still pick Double and keep it - it just doesn't apply until there's room for it.
    disabled(p.layoutMode, {when: () => this.isReaderModeWebtoon()});
    disabled(p.pageSplitOption, {when: () => this.splitAndFitDisabled()});
    disabled(p.fittingOption, {when: () => this.splitAndFitDisabled()});
    disabled(p.pageOffset, {when: () => this.isReaderModeWebtoon() || this.effectiveLayoutMode() === LayoutMode.Single});
    disabled(p.widthSlider, {when: () => !this.widthOverrideEnabled()});
  });

  /**
   * The form model as it actually applies right now, with the disable-time coercions folded in.
   */
  effectiveModel = computed<FormModel>(() => {
    const model = this.formModel();

    return {
      ...model,
      ...this.coercedSplitAndFit(),
      layoutMode: this.effectiveLayoutMode(),
      widthSlider: this.widthOverrideEnabled() ? model.widthSlider : 0,
    };
  }, {equal: formModelsEqual});

  readingDirection = signal<ReadingDirection>(ReadingDirection.LeftToRight);
  pageSplitOption = computed(() => this.effectiveModel().pageSplitOption);
  private readonly persistableSettings = computed(() => ({
    model: this.formModel(),
    readerMode: this.readerMode(),
    readingDirection: this.readingDirection(),
  }));

  readerMode = signal<ReaderMode>(ReaderMode.LeftRight);
  readerModeSubject = new BehaviorSubject(this.readerMode());
  readerMode$: Observable<ReaderMode> = this.readerModeSubject.asObservable();

  isReaderModeWebtoon = computed(() => this.readerMode() === ReaderMode.Webtoon);
  isReaderUpDown = computed(() => this.readerMode() === ReaderMode.UpDown);
  isReaderLeftRight = computed(() => this.readerMode() === ReaderMode.LeftRight);

  isReadingDirectionLeftToRight = computed(() => this.readingDirection() === ReadingDirection.LeftToRight);

  pagingDirection = signal<PAGING_DIRECTION>(PAGING_DIRECTION.FORWARD);
  pagingDirectionSubject: Subject<PAGING_DIRECTION> = new BehaviorSubject(this.pagingDirection());
  pagingDirection$: Observable<PAGING_DIRECTION> = this.pagingDirectionSubject.asObservable();


  pageSplitOptionsTranslated = pageSplitOptions.map(this.translatePrefOptions);
  layoutModesTranslated = layoutModes.map(this.translatePrefOptions);

  isFullscreen = signal<boolean>(false);
  autoCloseMenu = computed(() => this.effectiveModel().autoCloseMenu);
  isLoading = signal<boolean>(true);
  hasBookmarkRights = computed(() => this.accountService.hasBookmarkRole() || this.accountService.hasAdminRole());

  protected readonly capInfo = computed<ChapterCapInfo>(() => ({
    prevChapter: this.prevChapter(),
    nextChapter: this.nextChapter(),
    nextChapterDisabled: this.nextChapterDisabled(),
    readingListMode: this.readingListMode,
  }));


  getPageFn!: (pageNum: number) => HTMLImageElement;


  /**
   * Used to render a page on the canvas or in the image tag. This Image element is prefetched by the cachedImages buffer.
   * @remarks Used for rendering to screen.
   */
  canvasImage = new Image();

  /**
   * A circular array of size PREFETCH_PAGES. Maintains prefetched Images around the current page to load from to avoid loading animation.
   * @see CircularArray
   */
  cachedImages = signal<Array<HTMLImageElement>>([]);
  /**
   * A stack of the chapter ids we come across during continuous reading mode. When we traverse a boundary, we use this to avoid extra API calls.
   * @see Stack
   */
  continuousChaptersStack: Stack<number> = new Stack();

  /**
   * An event emitter when a page change occurs. Used solely by the webtoon reader.
   */
  goToPageEvent!: BehaviorSubject<number>; // Renderer interaction

   /**
   * An event emitter when a bookmark on a page change occurs. Used solely by the webtoon reader.
   */
  showBookmarkEffectEvent: ReplaySubject<number> = new ReplaySubject<number>(1);
  showBookmarkEffect$: Observable<number> = this.showBookmarkEffectEvent.asObservable();
   /**
   * An event emitter when fullscreen mode is toggled. Used solely by the webtoon reader.
   */
  fullscreenEvent: ReplaySubject<boolean> = new ReplaySubject<boolean>(1);
  /**
   * If the menu is open/visible.
   */
  menuOpen = signal<boolean>(false);
  /**
   * If the prev page allows a page change to occur.
   */
  prevPageDisabled = signal<boolean>(false);
  /**
   * If the next page allows a page change to occur.
   */
  nextPageDisabled = signal<boolean>(false);

  pageOptions = computed(() => {
    const maxPages = this.maxPages();

    return {
      floor: 0,
      ceil: Math.max(0, maxPages - 1), // We -1 so that the slider UI shows us hitting the end, since visually we +1 everything.
      step: 1,
      boundPointerLabels: true,
      showSelectionBar: true,
      translate: (_: number, label: LabelType) => {
        if (label == LabelType.Floor) {
          return 1 + '';
        } else if (label === LabelType.Ceil) {
          return maxPages + '';
        }
        return (this.pageNum() + 1) + '';
      },
      animate: false
    } as Options;
  });

  refreshSlider: EventEmitter<void> = new EventEmitter<void>();

  /**
   * Used to store the Series name for UI
   */
  title = signal<string>('');
  /**
   * Timeout id for auto-closing menu overlay
   */
  menuTimeout: any;
  /**
   * If the click overlay is rendered on screen
   */
  showClickOverlay = signal<boolean>(false);
  private showClickOverlaySubject: ReplaySubject<boolean> = new ReplaySubject(1);
  showClickOverlay$ = this.showClickOverlaySubject.asObservable();
  /**
   * Next Chapter ID. This is not guaranteed to be a valid ChapterId. Prefetched on page load (non-blocking).
   */
  nextChapterId: number = CHAPTER_ID_NOT_FETCHED;
  /**
   * Previous Chapter ID. This is not guaranteed to be a valid ChapterId. Prefetched on page load (non-blocking).
   */
  prevChapterId: number = CHAPTER_ID_NOT_FETCHED;
  protected prevChapter = signal<PrefetchChapterInfo>(null);
  protected nextChapter = signal<PrefetchChapterInfo>(null);
  /**
   * Is there a next chapter. If not, this will disable UI controls.
   */
  nextChapterDisabled = signal<boolean>(false);
  /**
   * Is there a previous chapter. If not, this will disable UI controls.
   */
  prevChapterDisabled = signal<boolean>(false);
  /**
   * Has the next chapter been prefetched. Prefetched means the backend will cache the files.
   */
  nextChapterPrefetched: boolean = false;
  /**
   * Has the previous chapter been prefetched. Prefetched means the backend will cache the files.
   */
  prevChapterPrefetched: boolean = false;
  /**
   * If extended settings area is visible. Blocks auto-closing of menu.
   */
  settingsOpen = signal<boolean>(false);
  /**
   * A map of bookmarked pages to chapterTitle. Used for O(1) lookup time if a page is bookmarked or not.
   */
  bookmarks = signal<{[key: string]: string}>({});
  /**
   * Library Type used for rendering chapter or issue
   */
  libraryType: LibraryType = LibraryType.Manga;
  /**
   * Used for webtoon reader. When loading pages or data, this will disable the reader
   */
  inSetup = signal<boolean>(true);
  /**
   * If we render 2 pages at once or 1
   */
  layoutMode = computed(() => this.effectiveModel().layoutMode);
  /**
   * Background color for canvas/reader. User configured.
   */
  backgroundColor = signal<string>('#FFFFFF');

  /**
   * Previous amount of scroll left. Used for swipe to paginate functionality.
   */
  prevScrollLeft = 0;
  /**
   * Previous amount of scroll top. Used for swipe to paginate functionality.
   */
  prevScrollTop = 0;

  prevIsHorizontalScrollLeft = true;
  prevIsVerticalScrollLeft = true;

  /**
   * Has the user scrolled to the far right side. This is used for swipe to next page and must ensure user is at end of scroll then on next swipe, will move pages.
   */
  hasHitRightScroll = false;
  /**
   * Has the user scrolled once for the current page
   */
  hasScrolledX: boolean = false;
  /**
   * Has the user scrolled once in the Y axis for the current page
   */
  hasScrolledY: boolean = false;
  /**
   * Has the user scrolled to far left size. This doesn't include starting from no scroll
   */
  hasHitZeroScroll: boolean = false;
  /**
   * Has the user scrolled to the far top of the screen
   */
  hasHitZeroTopScroll: boolean = false;
  /**
   * Has the user scrolled to the far bottom of the screen
   */
  hasHitBottomTopScroll: boolean = false;

  /**
   * Has the progress of the current chapter been forced to 0 because of paging into a completed chapter
   */
  isReRead: boolean = false;

  /**
   * Show and log debug information
   */
  debugMode = signal<boolean>(false);
  /**
   * Width override label for manual width control
  */
  widthOverrideLabel$ : Observable<string> = new Observable<string>();
  /**
   * If bookmark mode, the title of the bookmark chapter, else the normal chapter title
   */
  chapterTitleLabel: Signal<string>;

  readingAreaWidth = computed(() => {
    const readingArea = this.readingArea();
    return readingArea?.nativeElement.scrollWidth - readingArea?.nativeElement.clientWidth;
  });

  readingAreaHeight = computed(() => {
    const readingArea = this.readingArea();
    return readingArea?.nativeElement.scrollHeight - readingArea?.nativeElement.clientHeight;
  });

  isHorizontalScrollLeft = computed(() => {
    const scrollLeft = this.readingArea()?.nativeElement?.scrollLeft || 0;
    // if scrollLeft is 0 and this.ReadingAreaWidth is 0, then there is no scroll needed
    // if they equal each other, it means we are at the end of the scroll area
    if (scrollLeft === 0 && this.readingAreaWidth() === 0) return false;
    if (scrollLeft === this.readingAreaWidth()) return false;
    return scrollLeft < this.readingAreaWidth();
  })

  isVerticalScrollLeft = computed(() => {
    const scrollTop = this.readingArea()?.nativeElement?.scrollTop || 0;
    return scrollTop < this.readingAreaHeight();
  });

  // Renderer interaction
  /**
   * Pushed to whenever anything a renderer cares about changes. This is a BehaviorSubject rather than
   * a derived stream for two reasons:
   *  - late subscribers get the current value synchronously, which infinite-scroller and single-renderer
   *    rely on via toSignal(..., {requireSync: true}),
   *  - the renderers are updated *before* the re-render that follows a settings change, otherwise they
   *    would re-render with the previous pageSplit/layoutMode (toObservable emits asynchronously).
   */
  private readonly readerSettingsSubject = new BehaviorSubject<ReaderSetting>(this.createReaderSettingsUpdate());
  readerSettings$: Observable<ReaderSetting> = this.readerSettingsSubject.asObservable();
  private currentImage: Subject<HTMLImageElement | null> = new ReplaySubject(1);
  currentImage$: Observable<HTMLImageElement | null> = this.currentImage.asObservable().pipe(
    shareReplay({refCount: true, bufferSize: 2})
  );

  private pageNumSubject: Subject<{pageNum: number, maxPages: number}> = new ReplaySubject(1);
  pageNum$: Observable<{pageNum: number, maxPages: number}> = this.pageNumSubject.asObservable();

  getPageUrl = (pageNum: number, chapterId: number = this.chapterId()) => {
    const imageKey = this.accountService.currentUserImageAuthKey();
    if (this.bookmarkMode()) return this.readerService.getBookmarkPageUrl(this.seriesId, imageKey!, pageNum);
    return this.readerService.getPageUrl(chapterId, pageNum);
  }

  CurrentPageBookmarked = computed(() => this.bookmarks().hasOwnProperty(this.pageNum()));

  // This is for the pagination area

  /**
   * Absolute layout needs a negative right property on the right pagination area when there is overflow.
   */
  get RightPaginationOffset() {
    if (this.isReaderLeftRight() && this.fittingOption() !== FITTING_OPTION.WIDTH) {
      return (this.readingArea()?.nativeElement?.scrollLeft || 0) * -1;
    }
    return 0;
  }


  protected readonly splitIconClass = computed(() => {
    const pageSplitOption = this.pageSplitOption();
    if (this.mangaReaderService.isSplitLeftToRight(pageSplitOption)) {
      return 'left-side';
    } else if (this.mangaReaderService.isNoSplit(pageSplitOption)) {
      return 'none';
    }
    return 'right-side';
  });

  protected readonly fittingOption = computed(() => this.effectiveModel().fittingOption);

  constructor() {
    this.navService.hideNavBar();
    this.navService.hideSideNav();
    this.cdRef.markForCheck();

    this.chapterTitleLabel = computed(() => {
      const chapterInfo = this.chapterInfo();
      const bookmarkMode = this.bookmarkMode();

      if (bookmarkMode) {
        // TODO: This currently doesn't work as bookmark reader doesn't have the page/chapter binding in bookmark info, we'd need a new API
        const bookmarks = this.bookmarks();
        if (!bookmarks.hasOwnProperty(this.pageNum())) return translate('manga-reader.bookmarks-title');
        return bookmarks[this.pageNum()];
      }

      // chapterInfo.chapterTitle is already contained in title if present
      return chapterInfo?.subtitle || '';
    });

    this.keyBindService.registerListener(
      this.destroyRef,
      async (e) => {
        switch (e.target) {
          case KeyBindTarget.Escape:
            if (this.menuOpen()) {
              this.toggleMenu();
              return;
            }
            this.exitReader();
            break;
          case KeyBindTarget.PageLeft:
            this.handlePageLeft(e);
            break;
          case KeyBindTarget.PageRight:
            this.handlePageRight(e);
            break;
          case KeyBindTarget.PageUp:
            this.handlePageUp(e);
            break;
          case KeyBindTarget.PageDown:
            this.handlePageDown(e);
            break;
          case KeyBindTarget.ToggleFullScreen:
            this.toggleFullscreen();
            break;
          case KeyBindTarget.BookmarkPage:
            this.bookmarkPage();
            break;
          case KeyBindTarget.OffsetDoublePage:
            this.togglePageOffset();
            break;
          case KeyBindTarget.GoTo:
          {
            const goToPageNum = await this.promptForPage();
            if (goToPageNum === null) { return; }
            this.goToPage(parseInt(goToPageNum.trim(), 10));
            break;
          }
          case KeyBindTarget.ToggleMenu:
            this.toggleMenu();
            break;
          case KeyBindTarget.OpenHelp:
            this.openShortcutModal();
            break;
          case KeyBindTarget.NextChapter:
            this.loadNextChapter();
            break;
          case KeyBindTarget.PreviousChapter:
            this.loadPrevChapter();
            break;
          case KeyBindTarget.FirstPage:
            this.goToPage(0);
            break;
          case KeyBindTarget.LastPage:
            this.goToPage(this.maxPages());
            break;
          case KeyBindTarget.NavigateToSettings:
          {
            this.toggleMenu();
            this.settingsOpen.set(!this.settingsOpen());
            this.cdRef.markForCheck();
            break;
          }

        }
      },
      KEYBIND_TARGETS.filter(k => !!k.keyBindTarget).map(k => k.keyBindTarget as KeyBindTarget),
    );

    this.registerSettingsEffects();
  }

  ngOnInit(): void {
    const libraryId = this.route.snapshot.paramMap.get('libraryId');
    const seriesId = this.route.snapshot.paramMap.get('seriesId');
    const chapterId = this.route.snapshot.paramMap.get('chapterId');
    if (libraryId === null || seriesId === null || chapterId === null) {
      this.router.navigateByUrl('/home');
      return;
    }

    this.getPageFn = this.getPage.bind(this);

    this.libraryId = parseInt(libraryId, 10);
    this.seriesId = parseInt(seriesId, 10);
    this.chapterId.set(parseInt(chapterId, 10));
    this.incognitoMode.set(this.route.snapshot.queryParamMap.get('incognitoMode') === 'true');
    this.bookmarkMode.set(this.route.snapshot.queryParamMap.get('bookmarkMode') === 'true');

    this.profileSession.attach({
      apply: (profile, kind) => kind === 'open' ? this.openReadingProfile(profile) : this.switchReadingProfile(profile),
      pack: () => this.packReadingProfile(),
      loadParent: true,
    });

    this.route.data.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(data => {
      if (data['readingProfile'] == null) {
        this.router.navigateByUrl('/home');
        return;
      }
      this.profileSession.open({libraryId: this.libraryId, seriesId: this.seriesId}, data['readingProfile'] as ReadingProfile);
    });

    const readingListId = this.route.snapshot.queryParamMap.get('readingListId');
    if (readingListId != null) {
      this.readingListMode = true;
      this.readingListId = parseInt(readingListId, 10);
    }

    this.continuousChaptersStack.push(this.chapterId());

    this.memberService.hasReadingProgress(this.libraryId).subscribe(progress => {
      if (!progress) {
        this.toggleMenu();
        this.toastr.info(translate('manga-reader.first-time-reading-manga'));
      }
    });

    this.init(true);

    // Use persistableSettings over effectiveModel in case the reader forces Single from Double, we dont save Single
    this.profileSession.autosave(toObservable(this.persistableSettings, {injector: this.injector}), 300);

    this.currentImage$.pipe(
      filter(() => this.readerMode() !== ReaderMode.Webtoon),
      filter(img => !!img),
      tap(() => {
        this.imageElement()?.nativeElement?.focus();
      }),
    ).subscribe();
  }

  ngAfterViewInit() {
    fromEvent(this.readingArea().nativeElement, 'scroll').pipe(debounceTime(20), takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      if (this.isReaderModeWebtoon()) return;
      // RightPaginationOffset reads scrollLeft straight off the DOM, so it can only refresh on a change detection pass.
      this.cdRef.markForCheck();
    });

    fromEvent(this.readingArea().nativeElement, 'scroll').pipe(debounceTime(200), takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      this.prevScrollLeft = this.readingArea()?.nativeElement?.scrollLeft || 0;
      this.prevScrollTop = this.readingArea()?.nativeElement?.scrollTop || 0;
      this.hasScrolledX = true;
      this.hasScrolledY = true;
    });
  }

  ngOnDestroy() {
    this.readerService.resetOverrideStyles();
    this.navService.showNavBar();
    this.navService.showSideNav();
    this.showBookmarkEffectEvent.complete();
    if (this.goToPageEvent !== undefined) this.goToPageEvent.complete();

    this.readerService.disableWakeLock();
    this.readerService.exitFullscreen();
  }

  private handlePageUp(e: KeyBindEvent) {
    if (this.isReaderUpDown() && this.checkIfPaginationAllowed(KeyDirection.Up)) {
      this.prevPage();
      return;
    }

    e.triggered = false;
  }

  private handlePageLeft(e: KeyBindEvent) {
    if (this.isReaderLeftRight() && this.checkIfPaginationAllowed(KeyDirection.Left)) {
      if (this.isReadingDirectionLeftToRight()) {
        this.prevPage();
      } else {
        this.nextPage();
      }
      return;
    }

    e.triggered = false;
  }

  private handlePageDown(e: KeyBindEvent) {
    if (this.isReaderUpDown() && this.checkIfPaginationAllowed(KeyDirection.Down)) {
      this.nextPage();
      return;
    }

    e.triggered = false;
  }

  private handlePageRight(e: KeyBindEvent) {
    if (this.isReaderLeftRight() && this.checkIfPaginationAllowed(KeyDirection.Right)) {
      if (this.isReadingDirectionLeftToRight()) {
        this.nextPage();
      } else {
        this.prevPage();
      }
      return;
    }

    e.triggered = false;
  }

  @HostListener('window:resize')
  @HostListener('window:orientationchange')
  onResize() {
    this.screenTooSmall.set(window.innerWidth <= window.innerHeight);
  }

  private openReadingProfile(readingProfile: ReadingProfile) {
    this.applyReadingProfile(readingProfile);
    this.setupReaderSettings();
    this.formSeeded.set(true);
    this.cdRef.markForCheck();
  }

  private applyReadingProfile(readingProfile: ReadingProfile) {
    this.formModel.set(toFormModel(readingProfile, this.mangaReaderService));
    this.formGroup().reset();

    this.readingDirection.set(readingProfile.readingDirection);
    this.readerMode.set(readingProfile.readerMode);
    this.backgroundColor.set(readingProfile.backgroundColor || '#000000');
    this.readerService.setOverrideStyles(this.backgroundColor());

    this.readerModeSubject.next(this.readerMode());
    this.pagingDirectionSubject.next(this.pagingDirection());
  }

  private switchReadingProfile(readingProfile: ReadingProfile) {
    const darkness = this.formModel().darkness;
    this.applyReadingProfile(readingProfile);
    this.formModel.update(model => ({...model, darkness}));
    this.pushReaderSettings();
    this.switchToWebtoonReaderIfPagesLikelyWebtoon();
    this.renderForReaderMode();
  }

  setupReaderSettings() {
    // Send the current width override value to the label
    this.widthOverrideLabel$ = this.readerSettings$.pipe(
      map(values => values.widthSlider <= 0 ? '' : values.widthSlider + '%'),
      takeUntilDestroyed(this.destroyRef)
    );

    // Paging direction and reader mode push synchronously here rather than being tracked by the effect
    // in registerSettingsEffects, because callers next() them immediately before re-rendering
    this.pagingDirection$.pipe(
      tap(dir => {
        this.pagingDirection.set(dir);
        this.pushReaderSettings();
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(() => {});

    this.readerMode$.pipe(
      tap(mode => {
        this.readerMode.set(mode);
        this.pushReaderSettings();
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(() => {});

    this.pushReaderSettings();
    this.cdRef.markForCheck();
  }

  /**
   * Publishes the current settings to the renderers. Always call this before anything that triggers
   * a re-render, so the renderers aren't working off the previous settings.
   */
  private pushReaderSettings() {
    this.readerSettingsSubject.next(untracked(() => this.createReaderSettingsUpdate()));
  }

  /**
   * Handles all value changes that need to trigger based on the form's model updates
   */
  private registerSettingsEffects() {
    let previousLayoutMode: LayoutMode | undefined;
    let settingsPrimed = false;

    // One effect rather than two, so that the ordering below is guaranteed: the renderers must have
    // the new settings before any of the re-render calls run.
    effect(() => {
      const model = this.effectiveModel();

      untracked(() => {
        this.pushReaderSettings();

        const layoutModeChanged = previousLayoutMode !== undefined && previousLayoutMode !== model.layoutMode;
        previousLayoutMode = model.layoutMode;

        // Re-render the current page when we switch layouts
        if (layoutModeChanged) {
          this.setPageNum(this.adjustPagesForDoubleRenderer(this.pageNum()));
          this.loadPage();
        }

        if (!settingsPrimed) {
          settingsPrimed = true;
          return;
        }

        this.mangaReaderService.setPageOffset(model.pageOffset);
        const adjustedPage = this.mangaReaderService.adjustForDoubleReader(this.pageNum());
        this.pageNumSubject.next({pageNum: adjustedPage, maxPages: this.maxPages()});
        this.pageNum.set(adjustedPage);
        this.goToPage(adjustedPage);

        const needsSplitting = this.mangaReaderService.isWidePage(this.readerService.imageUrlToPageNum(this.canvasImage.src));
        // If we need to split on a menu change, then we need to re-render.
        if (needsSplitting) {
          // If we need to re-render, to ensure things layout properly, let's update paging direction & reset render
          this.pagingDirectionSubject.next(PAGING_DIRECTION.FORWARD);
          this.canvasRenderer()?.reset();
          this.loadPage();
        }
      });
    });

    // Tell the user why the reader switched to a single page
    effect(() => {
      if (!this.forcedSingleLayout()) return;

      untracked(() => {
        if (this.formModel().layoutMode === LayoutMode.Single) return;

        this.toastr.info(translate('manga-reader.layout-mode-switched'));
      });
    });
  }


  createReaderSettingsUpdate(): ReaderSetting {
    const model = this.effectiveModel();

    return {
      pageSplit: model.pageSplitOption,
      fitting: model.fittingOption,
      widthSlider: model.widthSlider,
      layoutMode: model.layoutMode,
      darkness: model.darkness || DEFAULT_DARKNESS,
      pagingDirection: this.pagingDirection(),
      readerMode: this.readerMode(),
      emulateBook: model.emulateBook,
    };
  }

  // If we are in double mode, we need to check if our current page is on a right edge or not, if so adjust by decrementing by 1
  adjustPagesForDoubleRenderer(pageNum: number) {
    if (pageNum === this.maxPages() - 1) return pageNum;
    if (this.readerMode() !== ReaderMode.Webtoon && this.layoutMode() !== LayoutMode.Single) {
      return this.mangaReaderService.adjustForDoubleReader(pageNum);
    }
    return pageNum;
  }

  switchToWebtoonReaderIfPagesLikelyWebtoon() {
    if (this.isReaderModeWebtoon()) return;
    if (!this.readingProfile()!.allowAutomaticWebtoonReaderDetection) return;

    if (this.mangaReaderService.shouldBeWebtoonMode()) {
      this.readerMode.set(ReaderMode.Webtoon);
      this.toastr.info(translate('toasts.webtoon-override'));
      this.readerModeSubject.next(this.readerMode());
    }
  }

  /**
   * Gets a page from cache else gets a brand new Image
   * @param pageNum Page Number to load
   * @param forceNew Forces to fetch a new image
   * @param chapterId ChapterId to fetch page from. Defaults to current chapterId. Not used when in bookmark mode
   * @returns HTMLImageElement | undefined
   */
   getPage(pageNum: number, chapterId: number = this.chapterId(), forceNew: boolean = false) {

    let img: HTMLImageElement | undefined;
    if (this.bookmarkMode()) {
      img = this.cachedImages().find(img => this.readerService.imageUrlToPageNum(img.src) === pageNum);
    }
    else {
      img = this.cachedImages().find(img => {
        const urlChapterId = this.readerService.imageUrlToChapterId(img.src);
        const urlPageNum = this.readerService.imageUrlToPageNum(img.src);
         return urlPageNum === pageNum && (urlChapterId == chapterId || urlChapterId === -1);
        });
    }

    if (!img || forceNew) {
      img = new Image();
      img.src = this.getPageUrl(pageNum, chapterId);
      img.onload = () => {
        this.currentImage.next(img!);
        this.cdRef.markForCheck();
      }
    }

    return img;
  }


  /**
   * Is there any room to scroll in the direction we are giving? If so, return false. Otherwise, return true.
   * @param direction
   * @returns
   */
  checkIfPaginationAllowed(direction: KeyDirection) {
    const readingArea = this.readingArea();
    if (readingArea === undefined || readingArea.nativeElement === undefined) return true;

    const scrollLeft = readingArea?.nativeElement?.scrollLeft || 0;
    const scrollTop = readingArea?.nativeElement?.scrollTop || 0;

    switch (direction) {
      case KeyDirection.Right:
        if (this.prevIsHorizontalScrollLeft && !this.isHorizontalScrollLeft()) { return true; }
        this.prevIsHorizontalScrollLeft = this.isHorizontalScrollLeft();

        if (this.isHorizontalScrollLeft()) {
          return false;
        }
        break;
      case KeyDirection.Left:
        this.prevIsHorizontalScrollLeft = this.isHorizontalScrollLeft();
        if (scrollLeft > 0 || this.prevScrollLeft > 0) {
          return false;
        }
        break;
      case KeyDirection.Up:
        this.prevIsVerticalScrollLeft = this.isVerticalScrollLeft();
        if (scrollTop > 0|| this.prevScrollTop > 0) {
          return false;
        }
        break;
      case KeyDirection.Down:
        if (this.prevIsVerticalScrollLeft && !this.isVerticalScrollLeft()) { return true; }
        this.prevIsVerticalScrollLeft = this.isVerticalScrollLeft();

        if (this.isVerticalScrollLeft()) {
          return false;
        }
        break;
    }

    return true;
  }



  init(firstLoad: boolean, direction: 'Next' | 'Prev' | 'None' = 'None') {
    this.nextChapterId = CHAPTER_ID_NOT_FETCHED;
    this.prevChapterId = CHAPTER_ID_NOT_FETCHED;
    this.nextChapterDisabled.set(false);
    this.prevChapterDisabled.set(false);
    this.prevChapterPrefetched = false;
    this.nextChapterPrefetched = false;
    this.isReRead = false;
    this.prevChapter.set(null);
    this.nextChapter.set(null);
    this.pageNum.set(0);
    this.pagingDirectionSubject.next(PAGING_DIRECTION.FORWARD);
    this.inSetup.set(true);
    this.canvasImage.src = '';
    this.cdRef.markForCheck();

    this.cachedImages.set(Array.from({length: PREFETCH_PAGES}, () => new Image()));

    if (this.goToPageEvent) {
      // There was a bug where goToPage was emitting old values into infinite scroller between chapter loads. We explicitly clear it out between loads,
      // and we use a BehaviourSubject to ensure only latest value is sent
      this.goToPageEvent.complete();
    }

    if (this.bookmarkMode()) {
      this.readerService.getBookmarkInfo(this.seriesId).subscribe(bookmarkInfo => {
        this.setPageNum(0);
        this.title.set(bookmarkInfo.seriesName);
        this.libraryType = bookmarkInfo.libraryType;
        this.maxPages.set(bookmarkInfo.pages);
        this.mangaReaderService.load(bookmarkInfo);

        this.inSetup.set(false);
        this.cdRef.markForCheck();

        this.goToPageEvent = new BehaviorSubject<number>(this.pageNum());

        this.render();
      });

      setTimeout(() => {
        this.readerService.enableWakeLock(this.reader().nativeElement);
      }, 1000);
      return;
    }

    forkJoin({
      progress: this.readerService.getProgress(this.chapterId()),
      chapterInfo: this.readerService.getChapterInfo(this.chapterId(), true),
      bookmarks: this.readerService.getBookmarks(this.chapterId()),
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(results => {
      if (this.readingListMode && (results.chapterInfo.seriesFormat === MangaFormat.EPUB || results.chapterInfo.seriesFormat === MangaFormat.PDF)) {
        // Redirect to the book reader
        const params = this.readerService.getQueryParamsObject(this.incognitoMode(), this.readingListMode, this.readingListId);
        this.router.navigate(this.readerService.getNavigationArray(results.chapterInfo.libraryId, results.chapterInfo.seriesId, this.chapterId(), results.chapterInfo.seriesFormat), {queryParams: params});
        return;
      }

      const seriesChanged = !firstLoad && results.chapterInfo.seriesId !== this.seriesId;
      this.chapterInfo.set(results.chapterInfo);
      this.seriesId = results.chapterInfo.seriesId;
      this.libraryId = results.chapterInfo.libraryId;
      if (!firstLoad) {
        this.replaceReaderUrl();
      }
      if (seriesChanged) {
        const {libraryId, seriesId, seriesName} = results.chapterInfo;
        this.profileSession.switchTo$({libraryId, seriesId, seriesName}).subscribe();
      }

      this.mangaReaderService.load(results.chapterInfo);

      this.volumeId = results.chapterInfo.volumeId;
      this.maxPages.set(results.chapterInfo.pages);


      let page = results.progress.pageNum;

      // Handle an edge case where there is only 1 page, save progress instantly as progress saving is gated on pagination
      // Note: If this is a re-read, page will be 1 so we need to handle that
      if (direction !== 'Prev' && (page === 0 || page === 1) && this.maxPages() === 1) {
        if (!this.incognitoMode()) {
          this.saveProgress(1);
        }
      }

      // Reading forward into an already fully-read next chapter is a re-read: reset to the start so
      // it re-counts on completion (via reading sessions) instead of resuming at the last page.
      // Partially-read next chapters still resume where you left off. See readChapter()'s reread flow.
      // maxPages - 1 is the last page on screen without completion saved, page > 0 keeps an unread 1-page chapter out
      if (direction === 'Next' && page > 0 && page >= this.maxPages() - 1) {
        page = 0;
        this.isReRead = true;
      } else {
        // When a chapter is completed, we store the last page (maxPages - 1) as progress maxPages
        // We need to correct for this when using it pageNum again. See setPageNum method for the correction logic
        if (page === this.maxPages()) {
          page--;
        }

        if (page > this.maxPages()) {
          page = !firstLoad ? 0 : this.maxPages() - 1;
        }
      }

      page = this.adjustPagesForDoubleRenderer(page);

      this.totalSeriesPages.set(results.chapterInfo.seriesTotalPages);
      this.totalSeriesPagesRead.set(results.chapterInfo.seriesTotalPagesRead - page);

      this.setPageNum(page); // first call
      this.goToPageEvent = new BehaviorSubject<number>(this.pageNum());

      this.libraryType = results.chapterInfo.libraryType;
      this.title.set(results.chapterInfo.title);

      this.inSetup.set(false);

      // On a series switch this runs once the new series' profile has loaded, see switchReadingProfile
      if (!seriesChanged) {
        this.switchToWebtoonReaderIfPagesLikelyWebtoon();
      }
      this.cdRef.markForCheck();

      // From bookmarks, create map of pages to make lookup time O(1)
      this.setupBookmarks(results.bookmarks);

      this.fetchAdjacentChapters(this.chapterId());
      this.render();
    }, () => {
      setTimeout(() => {
        this.closeReader();
      }, 200);
    });
  }

  private fetchAdjacentChapters(chapterId: number) {
    this.readerService.getNextChapter(this.seriesId, this.volumeId, chapterId, this.readingListId).subscribe(nextId => {
      if (chapterId !== this.chapterId()) return;
      this.nextChapterId = nextId;
      this.nextChapterDisabled.set(nextId === CHAPTER_ID_DOESNT_EXIST || nextId === chapterId);
      this.prefetchAdjacentChapters();
    });
    this.readerService.getPrevChapter(this.seriesId, this.volumeId, chapterId, this.readingListId).subscribe(prevId => {
      if (chapterId !== this.chapterId()) return;
      this.prevChapterId = prevId;
      this.prevChapterDisabled.set(prevId === CHAPTER_ID_DOESNT_EXIST || prevId === chapterId);
      this.prefetchAdjacentChapters();
    });
  }

  private prefetchAdjacentChapters() {
    const currentPage = this.pageNum();
    if (!this.nextChapterPrefetched && this.nextChapterId > 0 && currentPage >= this.maxPages() - PREFETCH_PAGE_WINDOW) {
      this.nextChapterPrefetched = true;
      const nextChapterId = this.nextChapterId;
      this.readerService.getChapterInfo(nextChapterId).pipe(catchError(() => of(null))).subscribe(info => {
        if (!info || nextChapterId !== this.nextChapterId) return;
        this.nextChapter.set({chapterId: nextChapterId, info});
        this.prefetchStartOfChapter(nextChapterId, info.pages, PAGING_DIRECTION.FORWARD);
      });
    }
    if (!this.prevChapterPrefetched && this.prevChapterId > 0 && currentPage <= PREFETCH_PAGE_WINDOW) {
      this.prevChapterPrefetched = true;
      const prevChapterId = this.prevChapterId;
      this.readerService.getChapterInfo(prevChapterId).pipe(catchError(() => of(null))).subscribe(info => {
        if (!info || prevChapterId !== this.prevChapterId) return;
        this.prevChapter.set({chapterId: prevChapterId, info});
        this.prefetchStartOfChapter(prevChapterId, info.pages, PAGING_DIRECTION.BACKWARDS);
      });
    }
  }

  private setupBookmarks(bookmarks: PageBookmark[]) {
    const map: {[key: string]: string} = {};
    bookmarks.forEach(bookmark => {
      map[bookmark.page] = bookmark.chapterTitle ?? '';
    });
    this.bookmarks.set(map);
  }

  exitReader() {
    if (this.readerService.closeRateReviewModal() || this.readerService.closeShortCutModal()) return;

    if (this.bookmarkMode() || !this.isOnLastPage() || !this.chapterInfo()) {
      this.closeReader();
      return;
    }

    this.promptRateAndReview().subscribe(() => this.closeReader());
  }

  private isOnLastPage() {
    if (this.isReaderModeWebtoon()) return !!this.infiniteScroller()?.isLastPageInView();
    return this.pageNum() === this.maxPages() - 1 && !this.isOnFirstSplitHalf();
  }

  private isOnFirstSplitHalf() {
    return this.isSplitPage(this.pageNum()) && this.canvasRenderer()?.shouldMoveNext() === false;
  }

  private isSplitPage(pageNum: number) {
    return !this.mangaReaderService.isNoSplit(this.effectiveModel().pageSplitOption) && this.mangaReaderService.isWidePage(pageNum);
  }

  private promptRateAndReview() {
    const chapterInfo = this.chapterInfo()!;
    return this.readerService.promptRateAndReview({
      seriesId: this.seriesId,
      volumeId: this.volumeId,
      chapterId: this.chapterId(),
      seriesName: chapterInfo.seriesName,
      publicationStatus: chapterInfo.seriesPublicationStatus,
      readingListMode: this.readingListMode,
    });
  }

  private replaceReaderUrl() {
    this.readerService.replaceReaderUrl(this.libraryId, this.seriesId, this.chapterId(),
      this.chapterInfo()?.seriesFormat ?? MangaFormat.ARCHIVE, this.incognitoMode(), this.readingListMode, this.readingListId);
  }

  closeReader() {
    this.saveWebtoonCompletionIfLastPageInView();
    this.readerService.closeShortCutModal();
    this.readerService.closeReader(this.libraryId, this.seriesId, this.chapterId(), this.readingListMode, this.readingListId);
  }

  render() {
    if (this.isReaderModeWebtoon()) {
      this.isLoading.set(false);
    } else {
      this.loadPage();
    }
  }

  cancelMenuCloseTimer() {
    if (this.menuTimeout) {
      clearTimeout(this.menuTimeout);
    }
  }

  /**
   * Whenever the menu is interacted with, restart the timer. However, if the settings menu is open, don't restart, just cancel the timeout.
   */
  resetMenuCloseTimer() {
    if (this.menuTimeout) {
      clearTimeout(this.menuTimeout);
      if (!this.settingsOpen() && this.autoCloseMenu()) {
        this.startMenuCloseTimer();
      }
    }
  }

  startMenuCloseTimer() {
    if (!this.autoCloseMenu()) { return; }

    this.menuTimeout = setTimeout(() => {
      this.toggleMenu();
    }, OVERLAY_AUTO_CLOSE_TIME);
  }

  toggleMenu() {
    this.menuOpen.update(x => !x);

    if (this.menuTimeout) {
      clearTimeout(this.menuTimeout);
    }

    if (this.menuOpen() && !this.settingsOpen()) {
      this.startMenuCloseTimer();
    } else {
      this.showClickOverlay.set(false);
      this.settingsOpen.set(false);
      this.cdRef.markForCheck();
    }
  }

  resetSwipeModifiers() {
    this.prevScrollLeft = 0;
    this.prevScrollTop = 0;
    this.hasScrolledX = false;
    this.hasScrolledY = false;
    this.hasHitRightScroll = false;
    this.hasHitZeroScroll = false;
    this.hasHitBottomTopScroll = false;
    this.hasHitZeroTopScroll = false;
  }

  /**
   * This executes BEFORE fromEvent('scroll')
   * @returns
   * @param _
   */
  onSwipeMove(_: SwipeEvent) {
    this.prevScrollLeft = this.readingArea()?.nativeElement?.scrollLeft || 0;
    this.prevScrollTop = this.readingArea()?.nativeElement?.scrollTop || 0
  }

  triggerSwipePagination(direction: KeyDirection) {
    if (!this.effectiveModel().swipeToPaginate) return;

    switch(direction) {
      case KeyDirection.Down:
        this.nextPage();
        break;
      case KeyDirection.Right:
        this.isReadingDirectionLeftToRight() ? this.nextPage() : this.prevPage();
        break;
      case KeyDirection.Up:
        this.prevPage();
        break;
      case KeyDirection.Left:
          this.isReadingDirectionLeftToRight() ? this.prevPage() : this.nextPage();
          break;
    }

  }

  onSwipeEnd(event: SwipeEvent) {
    // Positive number means swiping right/down, negative means left
    switch (this.readerMode()) {
      case ReaderMode.Webtoon: break;
      case ReaderMode.LeftRight:
        {
          if (event.direction !== 'x') return;
          const scrollLeft = this.readingArea()?.nativeElement?.scrollLeft || 0;
          const direction = event.distance < 0 ? KeyDirection.Right : KeyDirection.Left;
          if (!this.checkIfPaginationAllowed(direction)) {
            return;
          }


          // We just came from a swipe where pagination was required, and we are now at the end of the swipe, so make the user do it once more
          if (direction === KeyDirection.Right) {
            this.hasHitZeroScroll = false;
            if (scrollLeft === 0 && this.readingAreaWidth() === 0) {
              this.triggerSwipePagination(direction);
              return;
            }
            if (!this.hasHitRightScroll && this.checkIfPaginationAllowed(direction)) {
              this.hasHitRightScroll = true;
              return;
            }
          } else if (direction === KeyDirection.Left) {
            this.hasHitRightScroll = false;

            // If we have not scrolled then let the user page back
            if (scrollLeft === 0 && this.prevScrollLeft === 0) {
              if (!this.hasScrolledX || this.hasHitZeroScroll) {
                this.triggerSwipePagination(direction);
                return;
              }
              this.hasHitZeroScroll = true;
              return;
            }
          }

          if (!this.hasHitRightScroll) {
            return;
          }

          this.triggerSwipePagination(direction);
          break;
        }
      case ReaderMode.UpDown:
        {
          if (event.direction !== 'y') return;
          const direction = event.distance < 0 ? KeyDirection.Down : KeyDirection.Up;
          const scrollTop = this.readingArea()?.nativeElement?.scrollTop || 0;
          if (!this.checkIfPaginationAllowed(direction)) return;


          if (direction === KeyDirection.Down) {
            this.hasHitZeroTopScroll = false;
            if (!this.hasHitBottomTopScroll && this.checkIfPaginationAllowed(direction)) {
              this.hasHitBottomTopScroll = true;
              return;
            }
          } else if (direction === KeyDirection.Up) {
            this.hasHitBottomTopScroll = false;

            // If we have not scrolled then let the user page back
            if (scrollTop === 0 && this.prevScrollTop === 0) {
              if (!this.hasScrolledY || this.hasHitZeroTopScroll) {
                this.triggerSwipePagination(direction);
                return;
              }
              this.hasHitZeroTopScroll = true;
              return;
            }
          }

          if (!this.hasHitBottomTopScroll) {
            return;
          }

          this.triggerSwipePagination(direction);
          break;
        }
    }
  }

  /**
   * Calls the correct prev- or nextPage method based on the direction, readingDirection, and readerMode
   *
   * readingDirection is ignored when readerMode is Webtoon or UpDown
   *
   * KeyDirection.Right: right or bottom click
   * KeyDirection.Left:  left or top click
   * @param event
   * @param direction
   */
  handlePageChange(event: any, direction: KeyDirection) {
    // Webtoons and UpDown reading mode should not take ReadingDirection into account
    if (this.isReaderModeWebtoon() || this.isReaderUpDown()) {
      if (direction === KeyDirection.Right) {
        this.nextPage(event);
      } else {
        this.prevPage(event);
      }
      return;
    }

    if (direction === KeyDirection.Right) {
      this.isReadingDirectionLeftToRight() ? this.nextPage(event) : this.prevPage(event);
    } else if (direction === KeyDirection.Left) {
      this.isReadingDirectionLeftToRight() ? this.prevPage(event) : this.nextPage(event);
    }
  }

  nextPage(event?: any) {
    if (event) {
      event.stopPropagation();
      event.preventDefault();
    }

    this.resetSwipeModifiers();

    this.isLoading.set(true);

    this.pagingDirectionSubject.next(PAGING_DIRECTION.FORWARD);

    const pageAmount = Math.max(this.canvasRenderer()!.getPageAmount(PAGING_DIRECTION.FORWARD), this.singleRenderer()!.getPageAmount(PAGING_DIRECTION.FORWARD),
                                this.doubleRenderer()!.getPageAmount(PAGING_DIRECTION.FORWARD),
                                this.doubleReverseRenderer()!.getPageAmount(PAGING_DIRECTION.FORWARD),
                                this.doubleNoCoverRenderer()!.getPageAmount(PAGING_DIRECTION.FORWARD)
                              );

    if (this.pageNum() + pageAmount >= this.maxPages()) {
      // Move to next volume/chapter automatically
      this.loadNextChapter();
      return;
    }

    // Paging to the second half of a split last page stays on the same page, which setPageNum does not save
    if (this.pageNum() === this.maxPages() - 1 && this.isOnFirstSplitHalf() && !this.incognitoMode() && !this.bookmarkMode()) {
      this.saveProgress(this.maxPages());
    }

    this.setPageNum(this.pageNum() + pageAmount);
    this.loadPage();
  }

  prevPage(event?: any) {
    if (event) {
      event.stopPropagation();
      event.preventDefault();
    }

    this.resetSwipeModifiers();

    this.isLoading.set(true);

    this.pagingDirectionSubject.next(PAGING_DIRECTION.BACKWARDS);


    const pageAmount = this.isReaderModeWebtoon() ? 1 : Math.max(this.canvasRenderer()!.getPageAmount(PAGING_DIRECTION.BACKWARDS),
                                this.singleRenderer()!.getPageAmount(PAGING_DIRECTION.BACKWARDS),
                                this.doubleRenderer()!.getPageAmount(PAGING_DIRECTION.BACKWARDS),
                                this.doubleNoCoverRenderer()!.getPageAmount(PAGING_DIRECTION.BACKWARDS),
                                this.doubleReverseRenderer()!.getPageAmount(PAGING_DIRECTION.BACKWARDS)
                              );

    const notInSplit = this.isReaderModeWebtoon() ? true : this.canvasRenderer()!.shouldMovePrev();

    if ((this.pageNum() - 1 < 0 && notInSplit)) {
      // Move to next volume/chapter automatically
      this.loadPrevChapter();
      return;
    }

    this.setPageNum(this.pageNum() - pageAmount);
    this.loadPage();
  }

  /**
   * Sets canvasImage's src to current page, but first attempts to use a pre-fetched image
   */
  setCanvasImage() {
    this.canvasImage = this.getPage(this.pageNum(), this.chapterId(), this.layoutMode() !== LayoutMode.Single);
    if (!this.canvasImage.complete) {
      this.canvasImage.addEventListener('load', () => {
        this.currentImage.next(this.canvasImage);
      }, false);
    } else {
      this.currentImage.next(this.canvasImage);
    }


    this.cdRef.markForCheck();
  }


  loadNextChapter(saveMaxProgress: boolean = false, origin: 'pull' | 'click' = 'pull') {
    this.saveWebtoonCompletionIfLastPageInView();

    if (this.nextPageDisabled() || this.nextChapterDisabled() || this.bookmarkMode()) {

      this.isLoading.set(false);

      if (this.bookmarkMode()) {
        this.toastr.info(translate('manga-reader.no-next-chapter'));
        return;
      }

      // Don't show the rate and review modal unless explictly on last page (aka fully read)
      if (!this.isOnLastPage()) {
        this.toastr.warning(translate('toasts.no-next-chapter', {entity: this.entityTitleService.formatChapterName(this.libraryType).toLowerCase()}));
        return;
      }

      // The bottom pull-to-load sentinel fires this same call when the user overshoots the end of
      // the final chapter with flung momentum. Kicking the reader out to the series page (with the
      // rate modal) on an overshoot feels like being ejected mid-read; keep the reader open there
      // and only exit on explicit navigation: the toolbar button / keyboard next-chapter (default
      // args) and an explicit press on the finish card (origin 'click' from the chapter cap).
      if (saveMaxProgress && origin !== 'click') {
        this.toastr.warning(translate('toasts.no-next-chapter', {entity: this.entityTitleService.formatChapterName(this.libraryType).toLowerCase()}));
        return;
      }

      if (this.readingListMode) {
        this.closeReader();
        return;
      }

      this.promptRateAndReview().subscribe(() => {
        this.router.navigate(['library', this.libraryId, 'series', this.seriesId]).catch(console.error);
      });

      return;
     }


    if (saveMaxProgress && !this.incognitoMode()) {
      this.saveProgress(this.maxPages() + 1);
    }

    if (this.nextChapterId === CHAPTER_ID_NOT_FETCHED || this.nextChapterId === this.chapterId()) {
      this.readerService.getNextChapter(this.seriesId, this.volumeId, this.chapterId(), this.readingListId).subscribe(chapterId => {
        this.nextChapterId = chapterId;
        this.loadChapter(chapterId, 'Next');
      });
    } else {
      this.loadChapter(this.nextChapterId, 'Next');
    }
  }

  loadPrevChapter() {
    if (this.prevPageDisabled() || this.prevChapterDisabled() || this.bookmarkMode()) {
      this.toastr.info(translate('manga-reader.no-prev-chapter'));
      this.isLoading.set(false);
      return;
    }
    this.continuousChaptersStack.pop();
    const prevChapter = this.continuousChaptersStack.peek();
    if (prevChapter != this.chapterId()) {
      if (prevChapter !== undefined) {
        this.chapterId.set(prevChapter);
        this.init(false, 'Prev');
        return;
      }
    }

    if (this.prevChapterId === CHAPTER_ID_NOT_FETCHED || this.prevChapterId === this.chapterId()) {
      this.readerService.getPrevChapter(this.seriesId, this.volumeId, this.chapterId(), this.readingListId).subscribe(chapterId => {
        this.prevChapterId = chapterId;
        this.loadChapter(chapterId, 'Prev');
      });
    } else {
      this.loadChapter(this.prevChapterId, 'Prev');
    }
  }

  loadChapter(chapterId: number, direction: 'Next' | 'Prev') {
    if (chapterId > 0) {
      this.isLoading.set(true);

      this.chapterId.set(chapterId);
      this.continuousChaptersStack.push(chapterId);
      this.init(false, direction);
      const msg = translate(direction === 'Next' ? 'toasts.load-next-chapter' : 'toasts.load-prev-chapter', {entity: this.entityTitleService.formatChapterName(this.libraryType).toLowerCase()});
      this.toastr.info(msg, '', {timeOut: 3000});
    } else {
      // This will only happen if no actual chapter can be found
      const msg = translate(direction === 'Next' ? 'toasts.no-next-chapter' : 'toasts.no-prev-chapter',
        {entity: this.entityTitleService.formatChapterName(this.libraryType).toLowerCase()});
      this.toastr.warning(msg);
      this.isLoading.set(false);
      if (direction === 'Prev') {
        this.prevPageDisabled.set(true);
      } else {
        this.nextPageDisabled.set(true);
      }
    }
  }



  renderPage() {
    const page = [this.canvasImage];

    this.canvasRenderer()?.renderPage(page);
    this.singleRenderer()?.renderPage(page);
    this.doubleRenderer()?.renderPage(page);
    this.doubleNoCoverRenderer()?.renderPage(page);
    this.doubleReverseRenderer()?.renderPage(page);

    // Originally this was only for fit to height, but when swiping was introduced, it made more sense to do it always to reset to the same view
    this.readingArea().nativeElement.scroll(0,0);

    this.isLoading.set(false);
  }

  /**
   * Maintains an array of images (that are requested from backend) around the user's current page. This allows for quick loading (seamless to user)
   * and also maintains page info (wide image, etc.) due to onload event.
   */
  prefetch() {
    // NOTE: This doesn't allow for any directionality
    // NOTE: This doesn't maintain 1 image behind at all times
    for(let i = 0; i <= PREFETCH_PAGES - 3; i++) {
      const numOffset = this.pageNum() + i;

      if (numOffset > this.maxPages() - 1) {
        break;
      }

      const images = this.cachedImages();
      const index = (numOffset % images.length + images.length) % images.length;
      const cachedImagePageNum = this.readerService.imageUrlToPageNum(images[index].src);
      if (cachedImagePageNum !== numOffset) {
        const page = this.getPage(numOffset, this.chapterId());
        this.cachedImages.update(cached => cached.map((img, i) => i === index ? page : img));
      }
    }
  }


  /**
   * This is responsible for setting up the image variables. This will be moved out to different renderers
   */
  loadPage() {
    if (this.isReaderModeWebtoon()) return;

    this.isLoading.set(true);
    this.setCanvasImage();

    this.renderPage();
    this.isLoading.set(false);

    this.prefetch();
  }

  setReadingDirection() {
    if (this.isReadingDirectionLeftToRight()) {
      this.readingDirection.set(ReadingDirection.RightToLeft);
    } else {
      this.readingDirection.set(ReadingDirection.LeftToRight);
    }

    // Manually update the form to keep the reading profile in sync
    this.formModel.update(model => ({...model, readingDirection: this.readingDirection()}));

    if (this.menuOpen() && this.readingProfile()!.showScreenHints) {
      this.showClickOverlay.set(true);
      this.showClickOverlaySubject.next(true);
      setTimeout(() => {
        this.showClickOverlay.set(false);
        this.showClickOverlaySubject.next(false);
      }, CLICK_OVERLAY_TIMEOUT);
    }
  }


  sliderDragUpdate(context: ChangeContext) {
    // This will update the value for value except when in webtoon due to how the webtoon reader
    // responds to page changes
    if (this.readerMode() !== ReaderMode.Webtoon) {
      this.setPageNum(context.value);
    }
  }

  sliderPageUpdate(context: ChangeContext) {
    const page = context.value;

    if (page > this.pageNum()) {
      this.pagingDirectionSubject.next(PAGING_DIRECTION.FORWARD);
    } else {
      this.pagingDirectionSubject.next(PAGING_DIRECTION.BACKWARDS);
    }

    this.setPageNum(this.adjustPagesForDoubleRenderer(page));
    this.refreshSlider.emit();
    this.goToPageEvent.next(this.pageNum());
    this.render();
  }

  setPageNum(pageNum: number) {
    const clampedPageNum = Math.max(Math.min(pageNum, this.maxPages() - 1), 0);
    const isSamePage = clampedPageNum === this.pageNum();

    this.pageNum.set(clampedPageNum);
    this.pageNumSubject.next({pageNum: clampedPageNum, maxPages: this.maxPages()});

    this.prefetchAdjacentChapters();

    // Due to the fact that we start at image 0, but page 1, we need the last page to have progress as page + 1 to be completed
    let tempPageNum = this.pageNum();
    // A split last page opens on its first half, nextPage saves completion on the second
    if (this.pageNum() == this.maxPages() - 1 && this.pagingDirection() === PAGING_DIRECTION.FORWARD && !this.isSplitPage(this.pageNum())) {
      tempPageNum = this.pageNum() + 1;
    }

    // We need to avoid calling this on first load (except if the chapter only has one page)
    if (!this.incognitoMode() && !this.bookmarkMode() && (!this.inSetup() || this.maxPages() === 1)) {
      if (isSamePage) {
        return;
      }

      // If the current read is a re-read, and we've paged to the first page. First set progress to 0, then to 1.
      // This ensures the session has the correct page count
      this.saveProgress(tempPageNum, this.isReRead && tempPageNum == 1);
    }
  }

  private saveWebtoonCompletionIfLastPageInView() {
    if (!this.isReaderModeWebtoon() || this.incognitoMode() || this.bookmarkMode()) return;
    if (this.isLoading() || this.inSetup()) return;
    if (!this.infiniteScroller()?.isLastPageInView()) return;

    this.saveProgress(this.maxPages() + 1);
  }

  private saveProgress(page: number, resetFirst = false) {
    this.readerProgressService.save({
      libraryId: this.libraryId,
      seriesId: this.seriesId,
      volumeId: this.volumeId,
      chapterId: this.chapterId(),
      page,
      resetFirst,
    });
  }

  /**
   * Loads the first 5 images (throwaway cache) from the given chapterId
   * @param chapterId
   * @param totalPages - Number of pages in the chapterId
   * @param direction Used to indicate if the chapter is behind or ahead of current chapter
   */
  prefetchStartOfChapter(chapterId: number, totalPages: number, direction: PAGING_DIRECTION) {
    const pages = direction === PAGING_DIRECTION.BACKWARDS ?
      Array.from({ length: Math.min(totalPages, 5) }, (_, i) => totalPages - 1 - i)
      : [0, 1, 2, 3, 4];

    pages.forEach(page => {
      const img = new Image();
      img.src = this.getPageUrl(page, chapterId);
    });
  }

  goToPage(pageNum: number) {
    let page = pageNum;

    if (page === undefined || this.pageNum() === page) { return; }

    if (page > this.maxPages()) {
      page = this.maxPages();
    } else if (page < 0) {
      page = 0;
    }

    if (!(page === 0 || page === this.maxPages() - 1)) {
      page -= 1;
    }

    if (page > this.pageNum()) {
      this.pagingDirectionSubject.next(PAGING_DIRECTION.FORWARD);
    } else {
      this.pagingDirectionSubject.next(PAGING_DIRECTION.BACKWARDS);
    }

    this.setPageNum(this.adjustPagesForDoubleRenderer(page));
    this.goToPageEvent.next(page);
    this.render();
  }

  // This is menu code
  clickOverlayClass(side: 'right' | 'left') {
    if (!this.showClickOverlay()) {
      return '';
    }

    if (this.isReadingDirectionLeftToRight()) {
      return side === 'right' ? 'highlight' : 'highlight-2';
    }
    return side === 'right' ? 'highlight-2' : 'highlight';
  }

  // This is menu only code
  async promptForPage() {
    const promptConfig = {...this.confirmService.defaultPrompt};
    promptConfig.header = translate('book-reader.go-to-page');
    promptConfig.content = translate('book-reader.go-to-page-prompt', {totalPages: this.maxPages()});

    const goToPageNum = await this.confirmService.prompt(undefined, promptConfig);

    if (goToPageNum === null || goToPageNum.trim().length === 0) { return null; }
    return goToPageNum;
  }

  // This is menu only code
  toggleFullscreen() {
    this.isFullscreen.set(this.readerService.toggleFullscreen());
  }

  togglePageOffset() {
    if (this.layoutMode() === LayoutMode.Single || this.isReaderModeWebtoon()) {
      return;
    }

    this.formModel.update(model => ({...model, pageOffset: !model.pageOffset}));
  }

  // This is menu only code
  toggleReaderMode() {
    switch(this.readerMode()) {
      case ReaderMode.LeftRight:
        this.pagingDirectionSubject.next(PAGING_DIRECTION.FORWARD);
        this.readerModeSubject.next(ReaderMode.UpDown);
        break;
      case ReaderMode.UpDown:
        this.readerModeSubject.next(ReaderMode.Webtoon);
        break;
      case ReaderMode.Webtoon:
        this.readerModeSubject.next(ReaderMode.LeftRight);
        break;
    }

    this.renderForReaderMode();
  }

  private renderForReaderMode() {
    // We must set this here because loadPage from render doesn't call if we aren't page splitting
    if (this.readerMode() !== ReaderMode.Webtoon) {
      this.canvasImage = this.getPage(this.pageNum());
      this.currentImage.next(this.canvasImage);
      this.pageNumSubject.next({pageNum: this.pageNum(), maxPages: this.maxPages()});
      this.cdRef.detectChanges(); // Must use detectChanges to ensure ViewChildren get updated again
    }

    this.render();
  }

  handleWebtoonPageChange(updatedPageNum: number) {
    this.setPageNum(updatedPageNum);
  }

  /**
   * Bookmarks the current page for the chapter
   */
  bookmarkPage(event: Event | undefined = undefined) {
    if (event) {
      event.stopPropagation();
      event.preventDefault();
    }
    if (this.bookmarkMode()) return;
    if (!(this.accountService.hasBookmarkRole() || this.accountService.hasAdminRole())) return;

    const pageNum = this.pageNum();
    // if canvasRenderer and doubleRenderer is undefined, then we are in webtoon mode
    const canvasRenderer = this.canvasRenderer();
    const doubleRenderer = this.doubleRenderer();
    const isDouble = canvasRenderer !== undefined && doubleRenderer !== undefined && Math.max(canvasRenderer.getBookmarkPageCount(), this.singleRenderer()!.getBookmarkPageCount(),
      doubleRenderer.getBookmarkPageCount(), this.doubleReverseRenderer()!.getBookmarkPageCount(), this.doubleNoCoverRenderer()!.getBookmarkPageCount()) > 1;

    // Don't use forkJoin() here because order matters
    const isAlreadyBookmarked = this.CurrentPageBookmarked();
    const apis = [];

    if (isAlreadyBookmarked) {
      apis.push(this.readerService.unbookmark(this.seriesId, this.volumeId, this.chapterId(), pageNum));

      if (isDouble) {
        apis.push(this.readerService.unbookmark(this.seriesId, this.volumeId, this.chapterId(), pageNum + 1));
      }

    } else {
      apis.push(this.readerService.bookmark(this.seriesId, this.volumeId, this.chapterId(), pageNum));

      if (isDouble) {
        apis.push(this.readerService.bookmark(this.seriesId, this.volumeId, this.chapterId(), pageNum + 1));
      }
    }

    concat(...apis).subscribe({
      complete: () => {
        /* We already update state ahead of time to give time to image pipeline converting */
      }, error: (err) => {
        this.setBookmark(pageNum, isDouble, isAlreadyBookmarked);
      }
    });

    // Show an effect on the image to show that it was bookmarked
    this.setBookmark(pageNum, isDouble, !isAlreadyBookmarked); // Update instantly as backend may take some time to convert image
    this.showBookmarkEffectEvent.next(pageNum);
  }

  private setBookmark(pageNum: number, isDouble: boolean, targetState: boolean) {
    const chapterTitle = this.chapterInfo()?.chapterTitle ?? '';

    if (targetState) {
      this.bookmarks.update(bookmarks => ({
        ...bookmarks,
        [pageNum]: chapterTitle,
        ...(isDouble ? {[pageNum + 1]: chapterTitle} : {}),
      }));
    } else {
      this.bookmarks.update(bookmarks => {
        const next = {...bookmarks};
        delete next[pageNum];
        if (isDouble) delete next[pageNum + 1];

        return next;
      });
    }
  }

  // This is menu only code
  /**
   * Turns off Incognito mode. This can only happen once if the user clicks the icon. This will modify URL state
   */
  turnOffIncognito() {
    this.incognitoMode.set(false);
    this.replaceReaderUrl();
    this.toastr.info(translate('toasts.incognito-off'));
    if (!this.bookmarkMode()) {
      this.saveProgress(this.pageNum());
    }
  }
  // menu only code
  updateParentPref() {
    this.profileSession.updateParent().subscribe(() => {
      this.toastr.success(translate('manga-reader.reading-profile-updated'));
    });
  }

  createNewProfileFromImplicit() {
    this.profileSession.promote().subscribe(() => {
      this.toastr.success(translate('manga-reader.reading-profile-promoted'));
    });
  }

  openShortcutModal() {
    this.readerService.openShortcutModal(KEYBIND_TARGETS);
  }

  translatePrefOptions<T extends number>(o: {text: string, value: T}): EnumOption<T> {
    return {value: o.value, title: translate('preferences.' + o.text)};
  }

  /**
   * Reads the raw formModel, never effectiveModel. The coercions in effectiveModel are runtime
   * fallbacks for the current screen/reader mode, not choices the user made, so persisting them
   * would quietly rewrite their profile: a portrait phone would overwrite Double with Single, and
   * Double mode would overwrite their page splitting with No Split.
   */
  private packReadingProfile(): ReadingProfile {
    const modelSettings = this.formModel();
    const profile = this.readingProfile()!;
    const data = {...profile};

    data.layoutMode = modelSettings.layoutMode;
    data.readerMode = this.readerMode();
    data.autoCloseMenu = modelSettings.autoCloseMenu;
    data.readingDirection = this.readingDirection();
    data.emulateBook = modelSettings.emulateBook;
    data.swipeToPaginate = modelSettings.swipeToPaginate;
    data.pageSplitOption = modelSettings.pageSplitOption;
    data.widthOverride = modelSettings.widthSlider <= 0 ? null : modelSettings.widthSlider;
    // ScalingOption.Automatic has no FITTING_OPTION of its own - the reader resolves it to Height or
    // Width for the current screen. Only persist a concrete option once the user has actually touched
    // the control, otherwise that resolution would silently destroy their Automatic setting.
    data.scalingOption = this.formGroup.fittingOption().dirty()
      ? this.mangaReaderService.translateFittingOption(modelSettings.fittingOption)
      : profile.scalingOption;
    data.disableWidthOverride = profile.disableWidthOverride;

    return data;
  }

  protected readonly ReadingProfileKind = ReadingProfileKind;
  protected readonly KeyDirection = KeyDirection;
  protected readonly ReaderMode = ReaderMode;
  protected readonly LayoutMode = LayoutMode;
  protected readonly ReadingDirection = ReadingDirection;
  protected readonly Math = Math;
}
