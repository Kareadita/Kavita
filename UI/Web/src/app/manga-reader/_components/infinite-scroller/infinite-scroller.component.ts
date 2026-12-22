import {DOCUMENT} from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  model,
  OnInit,
  output,
  Renderer2,
  signal,
  Signal,
  untracked,
  viewChild
} from '@angular/core';
import {BehaviorSubject, fromEvent, Observable, ReplaySubject, tap} from 'rxjs';
import {debounceTime} from 'rxjs/operators';
import {ReaderService} from '../../../_services/reader.service';
import {PAGING_DIRECTION} from '../../_models/reader-enums';
import {WebtoonImage} from '../../_models/webtoon-image';
import {MangaReaderService} from '../../_service/manga-reader.service';
import {takeUntilDestroyed, toSignal} from "@angular/core/rxjs-interop";
import {TranslocoDirective} from "@jsverse/transloco";
import {InfiniteScrollDirective} from "ngx-infinite-scroll";
import {ReaderSetting} from "../../_models/reader-setting";
import {ReadingProfile} from "../../../_models/preferences/reading-profiles";
import {BreakpointService} from "../../../_services/breakpoint.service";
import {Queue} from "../../../shared/data-structures/queue";
import {PullState} from "../../../shared/_components/pull-to-load/pull-to-load.component";
import {ChapterCapComponent} from "../../../shared/_components/chapter-cap/chapter-cap.component";
import {ChapterCapInfo} from "../../../_models/readers/chapter-cap-info";
import {ColorscapeService} from "../../../_services/colorscape.service";

/**
 * Default debounce time from scroll and scrollend event listeners
 */
const DEFAULT_SCROLL_DEBOUNCE = 20;
/**
 * Safari does not support the scrollEnd event, we can use scroll event with higher debounce time to emulate it
 */
const EMULATE_SCROLL_END_DEBOUNCE = 100;
/**
 * How many times the Webtoon reader will retry failed images
 */
const MAX_FAILED_IMG_RETRIES = 3;
/**
 * How long to wait for an image load/error event before treating it as a failure
 */
const IMAGE_RETRY_TIMEOUT_MS = 10_000;
/**
 * How far the page we jumped to can drift, as a fraction of the viewport height, before it counts as the user scrolling.
 * Images loading shifts the layout, measured at up to 62px on a 945px viewport
 */
const JUMPED_PAGE_DRIFT_TOLERANCE = 0.1;
/**
 * Distance from the bottom of the scroll content, in px, that still counts as "at the bottom".
 * Covers fractional layout heights; matches the tolerance used by the pull-to-load trigger.
 */
const BOTTOM_EDGE_TOLERANCE_PX = 8;
/**
 * Bitwise enums for configuring how much debug information we want
 */
const enum DEBUG_MODES {
  /**
   * No Debug information
   */
  None = 0,
  /**
   * Turn on debug logging
   */
  Logs = 2,
  /**
   * Turn on the action bar in UI
   */
  ActionBar = 4,
  /**
   * Turn on Page outline
   */
  Outline = 8
}

@Component({
  selector: 'app-infinite-scroller',
  templateUrl: './infinite-scroller.component.html',
  styleUrls: ['./infinite-scroller.component.scss'],
  imports: [TranslocoDirective, InfiniteScrollDirective, ChapterCapComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InfiniteScrollerComponent implements OnInit {
  private readonly document = inject<Document>(DOCUMENT);
  private readonly mangaReaderService = inject(MangaReaderService);
  private readonly readerService = inject(ReaderService);
  private readonly renderer = inject(Renderer2);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly breakpointService = inject(BreakpointService);
  private readonly colorscapeService = inject(ColorscapeService);

  scrollContainer = viewChild.required<ElementRef<HTMLDivElement>>('scroller');
  private readonly startCapElem = viewChild('startCap', {read: ElementRef<HTMLElement>});
  private readonly endCapElem = viewChild<ChapterCapComponent>('endCap');
  ignoreNextScrollEvent = signal(false);

  /**
   * Current page number aka what's recorded on screen
   */
  pageNum = model.required<number>();
  /**
   * Number of pages to prefetch ahead of position
   */
  bufferPages = input<number>(5);
  /**
   * Total number of pages
   */
  totalPages = input.required<number>();
  /**
   * Method to generate the src for Image loading
   */
  urlProvider = input.required<(page: number) => string>();
  readerSettings$ = input.required<Observable<ReaderSetting>>();
  readingProfile = input.required<ReadingProfile>();
  chapterId = input.required<number>();

  /** 'pull': scroll-through at the chapter end; 'click': explicit press on the preview card. */
  readonly loadNextChapter = output<'pull' | 'click'>();
  readonly loadPrevChapter = output<void>();

  goToPage = input<BehaviorSubject<number>>();
  bookmarkPage = input<ReplaySubject<number>>();
  fullscreenToggled = input<ReplaySubject<boolean>>();

  capInfo = input.required<ChapterCapInfo>();
  backgroundColor = input.required<string>();
  protected readonly capTextColor = computed(() =>
    this.colorscapeService.getContrastingTextColorFor(this.colorscapeService.hexToRGBA(this.backgroundColor())));

  readerElemRef!: ElementRef<HTMLDivElement>;

  /**
   * Stores and emits all the src urls
   */
  webtoonImages = signal<WebtoonImage[]>([]);
  /** Urls that need to be retried for download **/
  retryImages = new Queue<{page: number, src: string, chapterId: number, retryCount: number}>();
  isProcessingRetries = false;

  /**
   * Responsible for calculating current page on screen and uses hooks to trigger prefetching.
   * Note: threshold will fire differently due to size of images. 1 requires full image on screen. 0 means 1px on screen. We use 0.01 as 0 does not work currently.
   */
  intersectionObserver: IntersectionObserver = new IntersectionObserver((entries) => this.handleIntersection(entries), { threshold: 0.01 });
  /**
   * Direction we are scrolling. Controls calculations for prefetching
   */
  scrollingDirection = signal<PAGING_DIRECTION>(PAGING_DIRECTION.FORWARD);
  /**
   * Temp variable to keep track of scrolling position between scrolls to caclulate direction
   */
  prevScrollPosition: number = 0;
  /**
   * Temp variable to keep track of when the scrollTo() finishes, so we can start capturing scroll events again
   */
  currentPageElem: Element | null = null;
  /**
   * The minimum width of images in webtoon. On image loading, this is checked and updated. All images will get this assigned to them for rendering.
   */
  webtoonImageWidth = signal<number>(window.innerWidth || this.document.body.clientWidth || this.document.documentElement.clientWidth);
  /**
   * Used to tell if a scrollTo() operation is in progress
   */
  isScrolling = signal(false);
  /**
   * Pages that have been queued but have not yet fired load or error. Pages are added when queued (before the img is rendered)
   * so a freshly queued batch is always accounted for.
   */
  pendingPages = signal<Set<number>>(new Set());
  /**
   * Whether all prefetched images have loaded on the screen (not necessarily in viewport)
   */
  allImagesLoaded = computed(() => this.pendingPages().size === 0);
  /**
   * A jump to the current page is waiting for the pending pages to settle. Only set for a requested jump, an image loading must never move the user.
   */
  private scrollToCurrentPageWhenSettled = false;
  /**
   * A bottom sentinel trigger arrived while pages were still pending, so the chapter switch was
   * deferred instead of dropped (see moveToNextChapter). It is honored once the last pending page
   * settles, as long as the user is still at the bottom of the chapter.
   */
  private pendingBottomNextChapter = false;
  /** Provenance of the deferred request, replayed unchanged when settlePage/setPageNum honors it. */
  private pendingBottomNextChapterOrigin: 'pull' | 'click' = 'pull';
  /**
   * An IntersectionObserver prefetch window was skipped (pending pages or active scrolling) and
   * therefore never replayed - entries only fire on visibility flips. Replay the skipped window
   * once the reader goes idle, otherwise the queue freezes: content stops growing, the end of
   * chapter cap never appears and the next chapter cannot be reached on slow connections.
   */
  private skippedIntersectionPrefetch = false;
  /**
   * True until a jump to a page that wasn't rendered has landed. I.e. last progress on chapter open (or prev/next movement), or go to page.
   * Scroll events are ignored until then: pages added above make the browser scroll by itself
   */
  private jumpPending = true;
  /**
   * Where the current page sat in the viewport right after the jump to it, null once the user has scrolled away.
   * The scroll offset can't be used: it changes when earlier pages are added above
   */
  private jumpedPageTop: number | null = null;
  /**
   * Pages that have been queued for loading. If pruning is implemented, the page will be removed.
   */
  imagesLoaded = signal<Set<number>>(new Set());
  /**
   * If the manga reader is in fullscreen. Some math changes based on this value.
   */
  isFullscreenMode = signal(false);
  /**
   * Debug mode. Will show extra information. Use bitwise (|) operators between different modes to enable different output
   */
  debugMode: DEBUG_MODES = DEBUG_MODES.None;
  /**
   * Debug mode. Will filter out any messages in here so they don't hit the log
   */
  debugLogFilter: Array<string> = ['[PREFETCH]', '[Intersection]', '[Visibility]', '[Image Load]'];

  readerSettings!: Signal<ReaderSetting>;
  widthOverride!: Signal<string>;

  darknessStyle = computed(() => {
    return 'brightness(' + this.readerSettings().darkness + '%)';
  });
  isScrollingForwards = computed(() => this.scrollingDirection() === PAGING_DIRECTION.FORWARD);
  minPageLoaded = computed(() => Math.min(...this.imagesLoaded()));
  maxPageLoaded = computed(() => Math.max(...this.imagesLoaded()));
  scrollElement = computed<HTMLElement>(() => this.isFullscreenMode() ? this.readerElemRef.nativeElement : this.document.body);
  private readonly lastPageLoaded = computed(() => {
    const last = this.totalPages() - 1;
    return this.imagesLoaded().has(last) && !this.pendingPages().has(last);
  });

  private readonly firstPageLoaded = computed(() => this.imagesLoaded().has(0) && !this.pendingPages().has(0));

  protected readonly showStartCap = computed(() => this.firstPageLoaded() && this.capInfo().prevChapter !== null);
  protected readonly showEndCap = computed(() => this.lastPageLoaded()
    && (this.capInfo().nextChapter !== null || this.capInfo().nextChapterDisabled));

  /**
   * Kept as a getter (not computed) since it also reads window dimensions, which aren't reactive
   */
  get areImagesWiderThanWindow() {
    const [_, innerWidth] = this.getInnerDimensions();
    return this.webtoonImageWidth() > (innerWidth || document.body.clientWidth);
  }

  constructor() {
    const document = this.document;

    // This will always exist at this point in time since this is used within manga reader
    const reader = document.querySelector('.reading-area');
    if (reader !== null) {
      this.readerElemRef = new ElementRef(reader as HTMLDivElement);
    }

    let previousState: PullState = PullState.Idle;
    effect(() => {
      const endCap = this.endCapElem();
      if (!endCap) return;

      const currentState = endCap.pullState();

      // On mobile devices with a sufficiently small last image, the debounce from moving into idle
      // causes the scroll event to fire with a wrong page number. We ignore one scroll event to prevent this from
      // happening.
      if (previousState === PullState.Triggered && currentState === PullState.Idle) {
        this.debugLog('Ignoring next scroll event to compensate for PullToLoad debounce')
        this.ignoreNextScrollEvent.set(true);
      }

      previousState = currentState;
    });

    effect(() => {
      if (!this.showStartCap()) return;

      // Read before the cap renders, as it moves the pages. Scroll anchoring doesn't reliably hold the position here
      const isAtJumpedPage = untracked(() => this.isAtJumpedPage());
      afterNextRender(() => {
        if (isAtJumpedPage) {
          this.jumpToCurrentPage();
        } else {
          this.keepPagesBelowStartCap();
        }
      }, {injector: this.injector});
    });


    // Trigger initWebtoonReader when totalPages is set/changed
    effect(() => {
      this.totalPages();
      untracked(() => this.initWebtoonReader());
    });

    afterNextRender(() => this.scrollContainer().nativeElement.focus());

    this.destroyRef.onDestroy(() => this.intersectionObserver.disconnect());
  }

  /**
   * Responsible for binding the scroll handler to the correct event. On non-fullscreen, body is correct. However, on fullscreen, we must use the reader as that is what
   * gets promoted to fullscreen.
   */
  initScrollHandler() {
    const element = this.scrollElement();

    // Reset any modal-induced overflow lock (this can happen when Starting Over and ngBootstrap modal hasn't completed teardown)
    if (element === this.document.body) {
      setTimeout(() => {
        this.renderer.setStyle(element, 'overflow', 'auto');
        this.document.body.classList.remove('modal-open'); // ngBootstrap adds this
        // Increased to 200 to help edge cases; manga-reader#ngOnDestroy runs before it's init (??)
        // Calling navService#showNavBar which sets overflow to hidden causing the problems
      }, 200);
    }

    fromEvent(element, 'scroll')
      .pipe(
        debounceTime(DEFAULT_SCROLL_DEBOUNCE),
        takeUntilDestroyed(this.destroyRef),
        tap((event) => this.handleScrollEvent(event))
      )
      .subscribe();

    const isScrollEndSupported = 'onscrollend' in document;
    const scrollEndEvent = isScrollEndSupported ? 'scrollend' : 'scroll';
    const scrollEndDebounce = isScrollEndSupported ? DEFAULT_SCROLL_DEBOUNCE : EMULATE_SCROLL_END_DEBOUNCE;

    fromEvent(element, scrollEndEvent)
      .pipe(
        debounceTime(scrollEndDebounce),
        takeUntilDestroyed(this.destroyRef),
        tap((event) => this.handleScrollEndEvent(event))
      )
      .subscribe();
  }

  ngOnInit(): void {
    this.initScrollHandler();

    this.recalculateImageWidth();


    // TODO: Can this be a linkedSignal?
    this.readerSettings = toSignal(this.readerSettings$(), {injector: this.injector, requireSync: true});

    // Automatically updates when the breakpoint changes, or when reader settings changes
    this.widthOverride = computed(() => {
      const breakpoint = this.breakpointService.activeBreakpoint();
      const value = this.readerSettings().widthSlider;

      if (breakpoint <= this.readingProfile().disableWidthOverride) {
        return '';
      }
      return (value <= 0) ? '' : value + '%';
    });

    // perform jump so the page stays in view. Only width changes should trigger this, not page changes
    effect(() => {
      const width = this.widthOverride();
      const pageNum = untracked(this.pageNum);
      this.currentPageElem = this.document.querySelector('img#page-' + pageNum);
      if(!this.currentPageElem)
        return;

      const images = Array.from(document.querySelectorAll('img[id^="page-"]')) as HTMLImageElement[];
      images.forEach((img) => {
        this.renderer.setStyle(img, "width", width);

        if (img.naturalWidth > 0 && img.naturalHeight > 0) {
          const height = Math.round(img.getBoundingClientRect().width * img.naturalHeight / img.naturalWidth);
          this.renderer.setAttribute(img, 'height', height + '');
        }
      });

      this.prevScrollPosition = this.currentPageElem.getBoundingClientRect().top;
      this.currentPageElem.scrollIntoView();
    }, {injector: this.injector});

    const goToPage = this.goToPage();
    if (goToPage) {
      goToPage.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(page => {
        const isSamePage = this.pageNum() === page;
        if (isSamePage) { return; }
        // A page jump supersedes any deferred bottom request: the viewport only moves to the
        // target page once pending images settle, so honoring the request in between would
        // switch chapters instead of jumping to the page the user picked.
        this.pendingBottomNextChapter = false;
        this.debugLog('[GoToPage] jump has occurred from ' + this.pageNum() + ' to ' + page);

        if (this.pageNum() < page) {
          this.scrollingDirection.set(PAGING_DIRECTION.FORWARD);
        } else {
          this.scrollingDirection.set(PAGING_DIRECTION.BACKWARDS);
        }

        this.setPageNum(page, true);
      });
    }

    const bookmarkPage = this.bookmarkPage();
    if (bookmarkPage) {
      bookmarkPage.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(page => {
        const image = document.querySelector('img[id^="page-' + page + '"]');
        if (image) {
          this.renderer.addClass(image, 'bookmark-effect');

          setTimeout(() => {
            this.renderer.removeClass(image, 'bookmark-effect');
          }, 1000);
        }
      });
    }

    const fullscreenToggled = this.fullscreenToggled();
    if (fullscreenToggled) {
      fullscreenToggled.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(isFullscreen => {
        this.debugLog('[FullScreen] Fullscreen mode: ', isFullscreen);
        this.isFullscreenMode.set(isFullscreen);

        this.recalculateImageWidth();
        this.initScrollHandler();
        this.setPageNum(this.pageNum(), true);
      });
    }
  }


  recalculateImageWidth() {
    const [_, innerWidth] = this.getInnerDimensions();
    this.webtoonImageWidth.set(innerWidth || document.body.clientWidth || document.documentElement.clientWidth);
  }

  getVerticalOffset() {
    const reader = this.scrollElement();

    let offset = 0;
    if (reader instanceof Window) {
      offset = reader.scrollY;
    } else {
      offset = reader.scrollTop;
    }

    return (offset
      || document.body.scrollTop
      || document.documentElement.scrollTop
      || 0);
  }

  /**
   * On scroll in document, calculate if the user/javascript has scrolled to the current image element (and it's visible), update that scrolling has ended completely,
   * and calculate the direction the scrolling is occurring. This is not used for prefetching.
   * @param event Scroll Event
   */
  handleScrollEvent(event?: any) {
    const verticalOffset = this.getVerticalOffset();

    if (verticalOffset > this.prevScrollPosition) {
      this.scrollingDirection.set(PAGING_DIRECTION.FORWARD);
    } else {
      this.scrollingDirection.set(PAGING_DIRECTION.BACKWARDS);
    }
    this.prevScrollPosition = verticalOffset;

    if (this.isScrolling() && this.currentPageElem != null && this.isElementVisible(this.currentPageElem)) {
      this.debugLog('[Scroll] Image is visible from scroll, isScrolling is now false');
      this.isScrolling.set(false);
      this.jumpPending = false;
    }
  }

  handleScrollEndEvent(event?: any) {
    if (this.ignoreNextScrollEvent()) {
      this.ignoreNextScrollEvent.set(false);
      return;
    }

    if (this.jumpPending) return;

    // The jump's own scroll. A short last page can't reach the top, so the page before it would be saved
    if (this.isAtJumpedPage()) return;
    this.jumpedPageTop = null;

    if (!this.isScrolling()) {

      const closestImages = Array.from(document.querySelectorAll('img[id^="page-"]')) as HTMLImageElement[];
      const img = this.findClosestVisibleImage(closestImages);

      if (img != null) {
        this.setPageNum(parseInt(img.getAttribute('page') || this.pageNum() + '', 10));
      }
    }
  }

  getTotalHeight() {
    let totalHeight = 0;
    document.querySelectorAll('img[id^="page-"]').forEach(img => totalHeight += img.getBoundingClientRect().height);
    return Math.round(totalHeight);
  }

  getTotalScroll() {
    if (this.isFullscreenMode()) {
      return this.readerElemRef.nativeElement.offsetHeight + this.readerElemRef.nativeElement.scrollTop;
    }
    return document.body.offsetHeight + document.body.scrollTop;
  }

  getScrollTop() {
    if (this.isFullscreenMode()) {
      return this.readerElemRef.nativeElement.scrollTop;
    }
    return document.body.scrollTop;
  }

  // Scroll anchoring keeps the pages in place when the cap appears above them, except at scrollTop 0, where browsers skip it
  private keepPagesBelowStartCap() {
    const capHeight = this.startCapElem()?.nativeElement.offsetHeight ?? 0;
    const scrollTop = this.getScrollTop();
    if (capHeight === 0 || scrollTop >= capHeight) return;

    this.scrollElement().scrollTop = scrollTop + capHeight;
  }

  /**
   *
   * @returns Height, Width
   */
  getInnerDimensions() {
    let innerHeight = window.innerHeight;
    let innerWidth = window.innerWidth;

    if (this.isFullscreenMode()) {
      innerHeight = this.readerElemRef.nativeElement.clientHeight;
      innerWidth = this.readerElemRef.nativeElement.clientWidth;
    }
    return [innerHeight, innerWidth];
  }

  /**
   * Is any part of the element visible in the scroll port. Does not take into account
   * style properties, just scroll port visibility.
   * @param elem
   * @returns
   */
  isElementVisible(elem: Element) {
    if (elem === null || elem === undefined) { return false; }

    this.debugLog('[Visibility] Checking if Page ' + elem.getAttribute('id') + ' is visible');
    // NOTE: This will say an element is visible if it is 1 px offscreen on top
    const rect = elem.getBoundingClientRect();

    const [innerHeight, innerWidth] = this.getInnerDimensions();

    return (rect.bottom >= 0 &&
            rect.right >= 0 &&
            rect.top <= (innerHeight || document.body.clientHeight) &&
            rect.left <= (innerWidth || document.body.clientWidth)
          );
  }

  // pageNum can't be used: a short last page never becomes the image closest to the top
  isLastPageInView() {
    const lastPage = this.totalPages() - 1;
    if (this.pendingPages().has(lastPage)) return false;

    const img = this.document.querySelector('img#page-' + lastPage);
    if (!img) return false;

    const rect = img.getBoundingClientRect();
    const [innerHeight] = this.getInnerDimensions();
    // 1px covers fractional layout heights. A bottom above the viewport means it was scrolled past, still read
    return rect.height > 0 && rect.bottom <= innerHeight + 1;
  }

  /**
   * Find the closest visible image within the viewport.
   * @param images An array of HTML Image Elements
   * @returns Closest visible image or null if none are visible
   */
  findClosestVisibleImage(images: HTMLImageElement[]): HTMLImageElement | null {
    let closestImage: HTMLImageElement | null = null;
    let closestDistanceToTop = Number.MAX_VALUE; // Initialize to a high value.

    for (const image of images) {
      // Get the bounding rectangle of the image.
      const rect = image.getBoundingClientRect();

      // Calculate the distance of the current image to the top of the viewport.
      const distanceToTop = Math.abs(rect.top);

      // Check if the image is visible within the viewport.
      if (distanceToTop < closestDistanceToTop) {
        closestDistanceToTop = distanceToTop;
        closestImage = image;
      }
    }

    return closestImage;
  }


  initWebtoonReader() {
    // Reset positions on init. And mark as pending if we were on a different page before.
    this.jumpPending = this.pageNum() > 0;
    this.jumpedPageTop = null;
    this.scrollElement().scrollTop = 0;
    this.prevScrollPosition = 0;

    this.recalculateImageWidth();
    this.imagesLoaded.set(new Set());
    this.pendingPages.set(new Set());
    this.scrollToCurrentPageWhenSettled = false;
    this.pendingBottomNextChapter = false;
    this.webtoonImages.set([]);
    this.retryImages = new Queue<{page: number, src: string, chapterId: number, retryCount: number}>();
    const [startingIndex, endingIndex] = this.calculatePrefetchIndices();


    this.debugLog('[INIT] Prefetching pages ' + startingIndex + ' to ' + endingIndex + '. Current page: ', this.pageNum());
    for(let i = startingIndex; i <= endingIndex; i++) {
      this.loadWebtoonImage(i);
    }

    if (this.jumpPending) {
      afterNextRender(() => this.jumpToCurrentPage(), {injector: this.injector});
    }
  }

  /**
   * Page heights are reserved from their dimensions, so this doesn't wait for images: one that stalls would hold the position forever.
   * Without dimensions, settlePage scrolls once the images are in.
   */
  private jumpToCurrentPage() {
    const pageNum = this.pageNum();
    const pageElem = this.document.querySelector('img#page-' + pageNum);
    if (!pageElem) return;

    const hasUnknownHeight = this.webtoonImages().some(img => img.page <= pageNum && this.pageDimension(img.page) === null);
    if (hasUnknownHeight) {
      this.scrollToCurrentPageWhenSettled = true;
      return;
    }

    this.currentPageElem = pageElem;

    pageElem.scrollIntoView();

    this.prevScrollPosition = this.getVerticalOffset();
    this.jumpedPageTop = pageElem.getBoundingClientRect().top;
    this.jumpPending = false;
  }

  private isAtJumpedPage() {
    if (this.jumpedPageTop === null) return false;

    const pageElem = this.document.querySelector('img#page-' + this.pageNum());
    if (!pageElem) return false;

    const [innerHeight] = this.getInnerDimensions();
    const drift = Math.abs(pageElem.getBoundingClientRect().top - this.jumpedPageTop);
    return drift < innerHeight * JUMPED_PAGE_DRIFT_TOLERANCE;
  }

  /**
   * Callback for an image onLoad. At this point the image is already rendered in DOM (may not be visible)
   * @param img The image that loaded
   */
  onImageLoad(img: HTMLImageElement) {
    const imagePage = this.readerService.imageUrlToPageNum(img.src);
    this.debugLog('[Image Load] Image loaded: ', imagePage);

    if (img.width < this.webtoonImageWidth()) {
      this.webtoonImageWidth.set(img.width);
    }

    this.renderer.setAttribute(img, 'width', this.mangaReaderService.maxWidth() + '');
    this.renderer.setAttribute(img, 'height', img.height + '');

    this.attachIntersectionObserverElem(img);

    this.settlePage(imagePage);
  }

  /**
   * Marks a page as no longer loading (loaded or errored). Once every pending page has settled, performs the
   * deferred scroll to the current page if a jump is waiting for it.
   * @param page The page that fired load or error
   */
  private settlePage(page: number) {
    this.pendingPages.update(pending => {
      if (!pending.has(page)) return pending;
      const next = new Set(pending);
      next.delete(page);
      return next;
    });

    if (this.allImagesLoaded() && !this.scrollToCurrentPageWhenSettled) {
      this.jumpPending = false;
    }

    if (this.pendingBottomNextChapter && this.allImagesLoaded()) {
      // The last pending page settled. Honor the deferred bottom sentinel trigger when the user
      // is at the chapter end. If they linger just above the bottom (reading the end card, waiting
      // for images), keep the request alive — it is honored by setPageNum once they scroll back.
      // Only a genuine scroll away into the chapter makes the request stale.
      if (this.isAtScrollBottom()) {
        this.debugLog('[Image Load] Honoring deferred next chapter request');
        this.gotoNextChapterFromBottom();
      } else if (this.isFarFromScrollBottom()) {
        this.debugLog('[Image Load] Dropping stale deferred next chapter request');
        this.pendingBottomNextChapter = false;
      }
    }

    // Complete a waiting jump before growing the queue: extending prefetch first enqueues new
    // pending pages, and their requests could hold the deferred scroll indefinitely - every
    // settle may extend the window again, restarting the wait.
    if (this.allImagesLoaded() && this.scrollToCurrentPageWhenSettled) {
      this.scrollToCurrentPageWhenSettled = false;

      this.debugLog('[Initialization] All pending images have settled');
      this.debugLog('[Image Load] ! Loaded current page !', this.pageNum());
      this.currentPageElem = this.document.querySelector('img#page-' + this.pageNum());
      if (this.currentPageElem && !this.isElementVisible(this.currentPageElem)) {
        this.scrollToCurrentPage();
      } else {
        this.jumpPending = false;
      }
    }

    if (this.allImagesLoaded() && (this.skippedIntersectionPrefetch || this.highestVisibleQueuedPage() >= this.highestQueuedPage())) {
      // Two independent starvation sources end here: (1) a prefetch window lost to the
      // IntersectionObserver skip above - visibility flips are consumed once and never redelivered;
      // (2) an observer that never delivers entries at all, or whose scroll port never fires scrollend.
      // Emulate the observer's contract: while the last queued page is on screen the reader is at
      // the queue edge, so extend the window. Without this the queue freezes: content stops growing,
      // the end of chapter cap never appears and the next chapter becomes unreachable.
      // loadWebtoonImage dedupes and the check halts once the edge leaves the viewport.
      this.skippedIntersectionPrefetch = false;
      const edge = this.highestVisibleQueuedPage();
      this.debugLog('[Image Load] Extending prefetch window at queue edge', edge);
      this.prefetchWebtoonImages(edge >= 0 ? edge : undefined);
    }
  }

  onImageLoadError(img: HTMLImageElement) {
    const imagePage = this.readerService.imageUrlToPageNum(img.src);
    const chapterId = this.readerService.imageUrlToChapterId(img.src);
    this.debugLog('[Image Error] Failed to load page: ', imagePage);

    // An error counts as settled, otherwise a page that never loads would block allImagesLoaded
    this.settlePage(imagePage);

    // Let's set the height of the img since we already know it then retry
    const dimensions = this.mangaReaderService.getPageDimensions(imagePage);
    if (dimensions?.height) {
      this.renderer.setStyle(img, 'height', dimensions?.height + 'px');
      this.renderer.setStyle(img, 'border', '1px solid red');
    }

    if (!img.src.includes('&retry=')) {
      this.retryImages.enqueue({retryCount: 0, page: imagePage, src: img.src, chapterId: chapterId});
      this.processImageRetry();
    }
  }

  private async processImageRetry() {
    if (this.isProcessingRetries) return;
    this.isProcessingRetries = true;

    try {
      while (!this.retryImages.isEmpty()) {
        const item = this.retryImages.dequeue();
        if (!item) continue;

        this.debugLog('Retrying failed load of page ' +  item.page, ' retry count: ' + item.retryCount)
        // Skip stale (chapter id has changed)
        if (item?.chapterId !== this.chapterId()) continue;

        // Skip descoped DOM
        const pageElem = this.document.querySelector('img#page-' + item.page) as HTMLImageElement;
        if (!pageElem) continue;

        const urlWithoutRetry = item.src.split('&retry=')[0];
        pageElem.src = urlWithoutRetry + '&retry=' + item.retryCount;

        const success = await this.waitForLoadOrError(pageElem);

        if (success) {
          this.debugLog('Resolved a failed load for page: ', item.page);
          // Remove the error styling
          this.renderer.removeStyle(pageElem, 'border');
          this.renderer.removeStyle(pageElem, 'height');
          this.onImageLoad(pageElem);
        } else if (item.retryCount < MAX_FAILED_IMG_RETRIES) {
          item.retryCount++;
          this.retryImages.enqueue(item);
          await this.delay(1000 * item.retryCount); // Backoff pressure
        } else {
          console.error('Failed to load page ' + item.page + ' for chapter ' + item.chapterId + ' after ' + MAX_FAILED_IMG_RETRIES + ' retries');
        }
      }
    } finally {
      this.isProcessingRetries = false;
    }
  }

  private delay(ms: number): Promise<void> {
    return new Promise(resolve => setTimeout(resolve, ms));
  }

  private waitForLoadOrError(img: HTMLImageElement): Promise<boolean> {
    return new Promise(resolve => {
      const cleanup = () => {
        img.onload = null;
        img.onerror = null;
        clearTimeout(timer);
      };
      // Allow the image to load or timeout after ~10 seconds
      const timer = setTimeout(() => { cleanup(); resolve(false); }, IMAGE_RETRY_TIMEOUT_MS);
      img.onload = () => { cleanup(); resolve(true); };
      img.onerror = () => { cleanup(); resolve(false); };
    });
  }


  handleIntersection(entries: IntersectionObserverEntry[]) {
    if (!this.allImagesLoaded() || this.isScrolling()) {
      this.debugLog('[Intersection] Images are not loaded (or performing scrolling action), skipping any scroll calculations');
      // Visibility flips are consumed by the observer and never delivered again; remember the loss
      // so settlePage can replay the prefetch window once the reader goes idle.
      if (entries.some(entry => entry.isIntersecting)) {
        this.skippedIntersectionPrefetch = true;
      }
      return;
    }

    entries.forEach(entry => {
      const imagePage = parseInt(entry.target.attributes.getNamedItem('page')?.value + '', 10);
      this.debugLog('[Intersection] Page ' + imagePage + ' is visible: ', entry.isIntersecting);
      if (entry.isIntersecting) {
        this.debugLog('[Intersection] ! Page ' + imagePage + ' just entered screen');
        this.prefetchWebtoonImages(imagePage);
      }
    });
  }

  /**
   * Move to the next chapter and set the page
   * @param origin 'pull' when the bottom pull-to-load completed the scroll-through,
   *               'click' when the end card was explicitly pressed. Deferred requests replay it unchanged.
   */
  moveToNextChapter(origin: 'pull' | 'click' = 'pull') {
    if (!this.allImagesLoaded()) {
      // Don't drop the request: switch once the pending pages settle (see settlePage). Dropping
      // here left the bottom sentinel silently dead whenever images were still loading.
      this.pendingBottomNextChapter = true;
      this.pendingBottomNextChapterOrigin = origin;
      return;
    }

    this.pendingBottomNextChapterOrigin = origin;
    this.gotoNextChapterFromBottom();
  }

  /**
   * Performs the next chapter switch requested from the bottom sentinel.
   */
  private gotoNextChapterFromBottom() {
    this.pendingBottomNextChapter = false;
    const origin = this.pendingBottomNextChapterOrigin;
    this.pendingBottomNextChapterOrigin = 'pull';

    this.setPageNum(this.totalPages());
    this.loadNextChapter.emit(origin);
  }

  /**
   * Whether the scroll port sits at the bottom of the scroll content. Page dimensions are
   * reserved before their images load, so this stays stable while pending pages settle.
   */
  private isAtScrollBottom(): boolean {
    const element = this.scrollElement();
    return element.scrollHeight - (element.scrollTop + element.clientHeight) <= BOTTOM_EDGE_TOLERANCE_PX;
  }

  /**
   * Whether the scroll port is more than a viewport away from the bottom. A deferred next
   * chapter request is only stale once the user has clearly moved on to re-read the chapter,
   * not while they hover just above the bottom edge waiting for the last images.
   */
  private isFarFromScrollBottom(): boolean {
    const element = this.scrollElement();
    const [innerHeight] = this.getInnerDimensions();
    return element.scrollHeight - (element.scrollTop + element.clientHeight) > innerHeight;
  }

  /**
   * Set the page number, invoke prefetching and optionally scroll to the new page.
   * @param pageNum Page number to set to. Emits pageNumChange when the page actually changes.
   * @param scrollToPage Optional (default false) parameter to trigger scrolling to the newly set page
   */
  setPageNum(pageNum: number, scrollToPage: boolean = false) {
    if (pageNum >= this.totalPages()) {
      pageNum = this.totalPages() - 1;
    } else if (pageNum < 0) {
      pageNum = 0;
    }

    this.pageNum.set(pageNum);

    this.prefetchWebtoonImages();

    if (scrollToPage) {
      this.scrollToCurrentPage();
    }

    // Deferred next chapter requests (bottom sentinel fired while pages were still loading) are
    // re-attempted every time scrolling updates the page, so a user who drifts off the bottom
    // edge while waiting and then comes back still gets the switch they asked for.
    // gotoNextChapterFromBottom clears the flag before re-entering, so this cannot recurse.
    if (this.pendingBottomNextChapter && this.isFarFromScrollBottom()) {
      // The user has clearly moved on to re-read the chapter; the old bottom request is stale.
      // Without this drop it survives a far scroll-away (no further image settles to run the
      // settlePage staleness check) and fires when they next return to the bottom.
      this.debugLog('[Scroll] Dropping stale deferred next chapter request');
      this.pendingBottomNextChapter = false;
    }
    if (this.pendingBottomNextChapter && this.allImagesLoaded() && this.isAtScrollBottom()) {
      this.debugLog('[Scroll] Honoring deferred next chapter request at chapter end');
      this.gotoNextChapterFromBottom();
    }
  }



  /**
   * Performs the scroll for the current page element. Updates any state variables needed.
   */
  scrollToCurrentPage() {
    this.currentPageElem = document.querySelector('img#page-' + this.pageNum());
    if (!this.currentPageElem) {
      this.jumpPending = true;
      afterNextRender(() => this.jumpToCurrentPage(), {injector: this.injector});
      return;
    }
    this.debugLog('[GoToPage] Scrolling to page', this.pageNum());

    // Update prevScrollPosition, so the next scroll event properly calculates direction
    this.prevScrollPosition = this.currentPageElem.getBoundingClientRect().top;
    this.isScrolling.set(true);

    setTimeout(() => {
      if (this.currentPageElem) {
        this.debugLog('[Scroll] Scrolling to page ', this.pageNum());
        this.currentPageElem.scrollIntoView({behavior: 'smooth'});
      }
    }, 600);
  }

  private pageDimension(page: number): { width: number, height: number } | null {
    const dimensions = this.mangaReaderService.getPageDimensions(page);
    if (!dimensions || dimensions.width <= 0 || dimensions.height <= 0) return null;
    return dimensions;
  }

  pageNaturalWidth(page: number): number | null {
    return this.pageDimension(page)?.width ?? null;
  }

  /**
   * We will reserve image dimensions before they're loaded to ensure all scroll & offset calculations are correct
   */
  pageAspectRatio(page: number): string | null {
    const dimensions = this.pageDimension(page);
    return dimensions ? `${dimensions.width} / ${dimensions.height}` : null;
  }

  loadWebtoonImage(page: number) {
    if (this.imagesLoaded().has(page)) {
      this.debugLog('\t[PREFETCH] Skipping prefetch of ', page);
      return;
    }

    this.debugLog('\t[PREFETCH] Prefetching ', page);

    this.webtoonImages.update(images =>
      [...images, {src: this.urlProvider()(page), page}].sort((a, b) => a.page - b.page)
    );
    this.pendingPages.update(pending => new Set(pending).add(page));
    this.imagesLoaded.update(loaded => new Set(loaded).add(page));
  }

  attachIntersectionObserverElem(elem: HTMLImageElement) {
    if (elem !== null) {
      this.intersectionObserver.observe(elem);
      this.debugLog('[Intersection] Attached Intersection Observer to page', this.readerService.imageUrlToPageNum(elem.src));
    } else {
      console.error('Could not attach observer on elem'); // This never happens
    }
  }

  /**
   * Finds the ranges of indices to load from backend. totalPages - 1 is due to backend will automatically return last page for any page number
   * above totalPages. Webtoon reader might ask for that which results in duplicate last pages.
   * @param pageNum
   * @returns
   */
  calculatePrefetchIndices(pageNum: number = -1) {
    if (pageNum == -1) {
      pageNum = this.pageNum();
    }

    let startingIndex = Math.min(Math.max(pageNum - this.bufferPages(), 0), this.totalPages() - 1);
    let endingIndex = Math.min(Math.max(pageNum + this.bufferPages(), 0), this.totalPages() - 1);

    if (startingIndex > endingIndex) {
      const temp = startingIndex;
      startingIndex = endingIndex;
      endingIndex = temp;
    }

    return [startingIndex, endingIndex];
  }

  /**
   * Highest page number currently queued in webtoonImages, or -1 when nothing is queued.
   */
  private highestQueuedPage() {
    return this.webtoonImages().reduce((max, image) => Math.max(max, image.page), -1);
  }

  /**
   * Highest queued page currently intersecting the viewport, or -1 when none are visible. This mirrors
   * the IntersectionObserver contract synchronously: observer entries fire once per visibility flip and
   * can be swallowed by the skip gate, so the queue edge needs an independent way to be noticed.
   */
  private highestVisibleQueuedPage() {
    const viewportHeight = window.innerHeight;
    return [...document.querySelectorAll('img[id^=page-]')].reduce((max, img) => {
      const page = parseInt(img.getAttribute('page') ?? img.id.replace('page-', ''), 10);
      if (Number.isNaN(page)) {
        return max;
      }
      const rect = img.getBoundingClientRect();
      if (rect.bottom > 0 && rect.top < viewportHeight) {
        return Math.max(max, page);
      }
      return max;
    }, -1);
  }

  prefetchWebtoonImages(pageNum: number = -1) {
    if (pageNum === -1) {
      pageNum = this.pageNum();
    }

    const [startingIndex, endingIndex] = this.calculatePrefetchIndices(pageNum);
    if (startingIndex === 0 && endingIndex === 0) { return; }

    this.debugLog('\t[PREFETCH] prefetching pages: ' + startingIndex + ' to ' + endingIndex);
    for(let i = startingIndex; i <= endingIndex; i++) {
      this.loadWebtoonImage(i);
    }
  }

  debugLog(message: string, extraData?: any) {
    if (!(this.debugMode & DEBUG_MODES.Logs)) return;

    if (this.debugLogFilter.filter(str => message.replace('\t', '').startsWith(str)).length > 0) return;
    if (extraData !== undefined) {
      console.log(message, extraData);
    } else {
      console.log(message);
    }
  }

  showDebugBar() {
    return this.debugMode & DEBUG_MODES.ActionBar;
  }

  showDebugOutline() {
    return this.debugMode & DEBUG_MODES.Outline;
  }
}
