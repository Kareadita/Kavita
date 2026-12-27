import {DOCUMENT, Location, NgClass, NgTemplateOutlet} from '@angular/common';
import {
  afterNextRender,
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  computed,
  contentChild,
  DestroyRef,
  effect,
  ElementRef,
  EventEmitter,
  inject,
  Injector,
  input,
  output,
  signal,
  TemplateRef,
  TrackByFunction,
  viewChild,
  WritableSignal
} from '@angular/core';
import {NavigationCancel, NavigationError, NavigationStart, Router, RoutesRecognized} from '@angular/router';
import {VirtualScrollerComponent} from '@kareadita/ngx-virtual-scroller';
import {LoadingComponent} from "../../shared/loading/loading.component";
import {EmptyStateComponent} from "../../shared/_components/empty-state/empty-state.component";
import {MetadataFilterComponent} from "../../metadata-filter/metadata-filter.component";
import {TranslocoDirective} from "@jsverse/transloco";
import {CardActionablesComponent} from "../../_single-module/card-actionables/card-actionables.component";
import {filter} from "rxjs/operators";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {tap} from "rxjs";
import {FilterV2} from "../../_models/metadata/v2/filter-v2";
import {FilterSettingsBase, ValidFilterEntity} from "../../metadata-filter/filter-settings";
import {ActionItem} from "../../_models/actionables/action-item";
import {ActionResult} from "../../_models/actionables/action-result";
import {MetadataService} from "../../_services/metadata.service";
import {JumpbarService, keySize} from "../../_services/jumpbar.service";
import {Pagination} from "../../_models/pagination";
import {JumpKey} from "../../_models/jumpbar/jump-key";
import {JumpKeyKind} from "../../_models/jumpbar/jump-key-kind";
import {FilterEvent, SeriesSortField} from "../../_models/metadata/series-filter";
import {CardSource} from "../../_helpers/card-source";
import {ResumePosition} from "../../_models/jumpbar/resume-position";
import {CardPlaceholderComponent} from "../card-placeholder/card-placeholder.component";
import {BannerComponent} from "../../shared/_components/banner/banner.component";
import {isDetailPage} from "../../_helpers/detail-page";
import {minJumpKeys} from "../../_helpers/jump-keys";
import {isMobileDevice} from "../../_helpers/browser";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {CompactNumberPipe} from "../../_pipes/compact-number.pipe";
import {JumpKeyKindPipe} from "../../_pipes/jump-key-kind.pipe";
import {JumpKeyLabelPipe} from "../../_pipes/jump-key-label.pipe";
import {JumpKeyTitlePipe} from "../../_pipes/jump-key-title.pipe";


const ANIMATION_TIME_MS = 0;
const scrollCheckMs = 100;
/** Scrolling past more cards than this between two checks is dragging the scrollbar. Nothing loads until it slows down */
const fastScrollSlots = 100;

/**
 * Provides a virtualized card layout, jump bar, and metadata filter bar.
 *
 * How to use:
 * - For filtering:
 *    - pass a filterSettings which will bootstrap the filtering bar
 *    - pass a jumpbar method binding to calc the count for the entity (not implemented yet)
 * - For card layout
 *    - Pass an identity function for trackby
 *    - Pass a pagination object for the total count
 *    - Pass the items or a source that loads them in pages
 */
@Component({
  selector: 'app-card-detail-layout',
  imports: [LoadingComponent, VirtualScrollerComponent, CardActionablesComponent, MetadataFilterComponent, TranslocoDirective, NgTemplateOutlet, NgClass, EmptyStateComponent, CardPlaceholderComponent, BannerComponent,
    NgbTooltip, JumpKeyKindPipe, JumpKeyLabelPipe, JumpKeyTitlePipe,
    CompactNumberPipe],
  templateUrl: './card-detail-layout.component.html',
  styleUrls: ['./card-detail-layout.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true
})
export class CardDetailLayoutComponent<TFilter extends number, TSort extends number> implements AfterViewInit {
  private readonly document = inject<Document>(DOCUMENT);
  private readonly jumpbarService = inject(JumpbarService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly metadataService = inject(MetadataService);
  private readonly location = inject(Location);
  private readonly injector = inject(Injector);


  header = input('');
  isLoading = input(false);
  pagination = input<Pagination | undefined>();
  items = input<any[]>([]);
  /**
   * Loads the items in pages, wherever the reader is. Use instead of items, pagination, jumpBarKeys and customSort
   */
  source = input<CardSource<any>>();
  /** What the source is sorted by, for the text about the jump bar */
  sortLabel = input('');
  /** The source could not be opened at all, so there is nothing to show but a retry button */
  hasFailed = input(false);

  /**
   * Parent scroll for virtualize pagination
   */
  parentScroll = input<Element | Window>();

  // We need to pass filterOpen from the grandfather to the metadata filter due to the filter button being in a separate component
  filterOpen = input<EventEmitter<boolean>>();
  /**
   * Should filtering be shown on the page
   */
  filteringDisabled = input(false);
  /**
   * Any actions to exist on the header for the parent collection (library, collection)
   */
  actions = input<ActionItem<any>[]>([]);
  /**
   * A trackBy to help with rendering. This is required as without it there are issues when scrolling
   */
  trackByIdentity = input.required<TrackByFunction<any>>();
  filterSettings = input<FilterSettingsBase | undefined>();
  entityType = input<ValidFilterEntity | 'other'>();
  refresh = input<EventEmitter<void>>();


  /**
   * Will force the jumpbar to be disabled - in cases where you're not using a traditional filter config
   */
  customSort = input(false);
  jumpBarKeys = input<Array<JumpKey>>([]); // This is approx 784 pixels tall, original keys
  gridColumnsTemplate = input('repeat(auto-fill, 10rem)');

  itemClicked = output<any>();
  applyFilter = output<FilterEvent>();
  /** Load again after hasFailed */
  retry = output<void>();

  itemTemplate = contentChild.required<TemplateRef<any>>('cardItem');
  noDataTemplate = contentChild<TemplateRef<any>>('noData');
  /**
   * Template that is rendered next to the save button
   */
  extraButtonsRef = contentChild<TemplateRef<any>>('extraButtons');
  /**
   * Template that is rendered above the grid, but always below the filter
   */
  topBar = contentChild<TemplateRef<any>>('topBar');

  private virtualScroller = viewChild(VirtualScrollerComponent);
  private scrollElement = viewChild(VirtualScrollerComponent, {read: ElementRef<HTMLElement>});
  private grid = viewChild<ElementRef<HTMLElement>>('container');

  bufferAmount: number = 1;
  resumed: boolean = false;

  private viewportHeight = signal(0);

  private place: ResumePosition = {slot: 0, offset: 0};
  private placeUrl: string | undefined;
  private columns = 0;
  private lastCheckedSlot = 0;
  private scrollCheck: ReturnType<typeof setTimeout> | undefined;
  private isLeaving = false;

  /** Slot numbers for a source. A new array makes the scroller measure and draw everything again, so loading a page must not make one */
  protected readonly rows = computed(() => {
    const source = this.source();
    return source ? Array.from({length: source.total()}, (_, slot) => slot) : this.items();
  });

  protected readonly isBusy = computed(() => {
    const source = this.source();
    return !!source && !source.loadError() && !!this.virtualScroller()?.viewPortItems.some(slot => source.itemAt(slot) === undefined);
  });

  protected readonly showJumpBar = computed(() => {
    const viewport = this.virtualScroller()?.viewPortInfo;
    const overflows = (viewport?.maxScrollPosition ?? 0) > 0;
    const hasKeys = this.jumpBarKeysToRender().length >= minJumpKeys;

    const source = this.source();
    if (!source) return hasKeys && this.items().length > 0 && overflows;
    if (source.total() === 0) return false;

    // Keeps the bar's width free until the letters are in. Adding it later could drop a column and move every card
    const isMeasured = (viewport?.endIndex ?? 0) > 0;
    return (hasKeys || source.jumpKeys() === undefined) && (overflows || !isMeasured);
  });

  filterSignal: WritableSignal<FilterV2<number, number> | undefined> = signal(undefined);

  effectivePagination = computed(() => {
    const p = this.pagination();
    if (p) return p;
    const items = this.items();
    return {currentPage: 1, itemsPerPage: items.length, totalItems: items.length, totalPages: 1};
  });

  protected readonly jumpKeyKind = computed(() => this.source()?.jumpKeyKind() ?? JumpKeyKind.Letter);
  protected readonly hasPageKeys = computed(() => [JumpKeyKind.Page, JumpKeyKind.PageInstead].includes(this.jumpKeyKind()));
  /** Turning a letter over shows how many it has, and a longer text on the others needs a tooltip */
  protected readonly hasKeyTooltips = computed(() =>
    !this.isMobileDevice && ![JumpKeyKind.Letter, JumpKeyKind.SeriesLetter].includes(this.jumpKeyKind()));

  jumpBarKeysToRender = computed(() => {
    const source = this.source();
    const keys = source ? source.jumpKeys() ?? [] : this.jumpBarKeys();
    if (this.viewportHeight() <= 0) return [...keys];

    const height = this.viewportHeight() - keySize;
    return this.hasPageKeys()
      ? this.jumpbarService.generatePageBar(keys, height)
      : this.jumpbarService.generateJumpBar(keys, height);
  });

  /** Dates and page numbers. The whole bar takes the smaller size, also for page 1 */
  protected readonly hasLongKeys = computed(() => this.jumpBarKeysToRender().some(key => key.title.length > 2));

  hasCustomSort = computed(() => {
    const customSort = this.customSort();
    const filteringDisabled = this.filteringDisabled();
    const filter = this.filterSignal();
    const entityType = this.entityType();

    if (this.source()) return false;
    if (customSort) return true;
    if (filteringDisabled) return false;

    const isNonStandardEntity = !entityType || entityType === 'other';

    const defaultOptions = isNonStandardEntity ? SeriesSortField.SortName : this.metadataService.getDefaultSortField(entityType);
    return (defaultOptions !== filter?.sortOptions?.sortField) || !filter?.sortOptions?.isAscending;
  });

  /** On a touch screen the tooltip would stay open over the cards after a jump */
  protected readonly isMobileDevice = isMobileDevice();

  trackItem = (index: number, item: any) => {
    const source = this.source();
    if (!source) return this.trackByIdentity()(index, item);

    const loaded = source.itemAt(item);
    return loaded === undefined ? `slot-${item}` : this.trackByIdentity()(item, loaded);
  };

  constructor() {
    this.router.events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationStart) {
        // On browser back the address bar already shows the next page, so the last address noted has to do
        if (event.navigationTrigger !== 'popstate') {
          this.notePlace();
        }
        if (this.placeUrl !== undefined) {
          this.jumpbarService.saveResume(this.placeUrl, {...this.place, slot: this.source()?.resultSlot(this.place.slot) ?? this.place.slot});
        }
        this.isLeaving = true;
      } else if (event instanceof RoutesRecognized) {
        if (isDetailPage(event.state.root, this.router.currentNavigation())) return;

        this.jumpbarService.forget(this.placeUrl ?? this.router.url);
      } else if (event instanceof NavigationCancel || event instanceof NavigationError) {
        this.isLeaving = false;
      }
    });

    effect(onCleanup => {
      const source = this.source();
      const scroller = this.virtualScroller();
      const element = this.scrollElement()?.nativeElement;
      if (!source || !scroller || !element) return;

      const check = () => this.checkScroll(source);
      const changes = scroller.vsChange.subscribe(check);
      element.addEventListener('scroll', check, {passive: true});
      const resizes = new ResizeObserver(() => this.keepPlace());
      resizes.observe(element);

      // The scroller gets the new list in this render
      afterNextRender(() => this.goTo(source, source.start), {injector: this.injector});

      onCleanup(() => {
        changes.unsubscribe();
        element.removeEventListener('scroll', check);
        resizes.disconnect();
        clearTimeout(this.scrollCheck);
        this.scrollCheck = undefined;
      });
    });

    // Save jump key on navigation away
    this.router.events.pipe(
      filter(event => event instanceof NavigationStart),
      takeUntilDestroyed(),
      tap(() => this.tryToSaveJumpKey({})),
    ).subscribe();

    // Subscribe to refresh emitter (with cleanup on change)
    effect((onCleanup) => {
      const refreshEmitter = this.refresh();
      if (!refreshEmitter) return;
      const sub = refreshEmitter.subscribe(() => this.virtualScroller()?.refresh());
      onCleanup(() => sub.unsubscribe());
    });

    // Resume scroll position when jump bar keys change
    effect(() => {
      if (this.source()) return;

      const keysToRender = this.jumpBarKeysToRender();
      if (keysToRender.length === 0 || this.resumed) return;

      this.resumed = true;
      this.tryResumeScrollPosition(keysToRender);
    });

  }

  ngAfterViewInit() {
    const container = this.document.querySelector('.viewport-container');
    if (!container) return;

    const observer = new ResizeObserver(entries => {
      const h = (entries[0]?.contentRect.height || 10) - 30;
      this.viewportHeight.set(h);
    });

    observer.observe(container);
    this.destroyRef.onDestroy(() => observer.disconnect());
  }

  performAction(event: ActionItem<void> | ActionResult<void>) {
    // Skip ActionResults - they've already been handled
    if ('effect' in event) return;
  }

  applyMetadataFilter(event: FilterEvent<number, number>) {
    this.applyFilter.emit(event as FilterEvent<TFilter, TSort>);
    this.filterSignal.set(event.filterV2);
  }


  protected retryLoading() {
    // The button goes away, which would drop the focus to the top of the page
    this.scrollElement()?.nativeElement.focus({preventScroll: true});
    this.source()?.retry();
  }

  private goTo(source: CardSource<any>,position: ResumePosition) {
    const scroller = this.virtualScroller();
    if (!scroller) return;

    this.place = position;
    this.lastCheckedSlot = position.slot;

    scroller.scrollToIndex(position.slot, true, position.offset, ANIMATION_TIME_MS);

    const {startIndexWithBuffer, endIndexWithBuffer} = scroller.viewPortInfo;
    source.ensureRange(position.slot, position.slot + endIndexWithBuffer - startIndexWithBuffer);
  }

  private checkScroll(source: CardSource<any>) {
    if (this.scrollCheck !== undefined) return;

    this.scrollCheck = setTimeout(() => {
      this.scrollCheck = undefined;
      const viewport = this.virtualScroller()?.viewPortInfo;
      if (!viewport) return;

      const moved = viewport.startIndexWithBuffer - this.lastCheckedSlot;
      this.lastCheckedSlot = viewport.startIndexWithBuffer;
      if (Math.abs(moved) > fastScrollSlots) {
        this.checkScroll(source);
        return;
      }

      source.ensureRange(viewport.startIndexWithBuffer, viewport.endIndexWithBuffer, moved < 0 ? -1 : 1);
      this.notePlace();
    }, scrollCheckMs);
  }

  /** Scrolls back to the first card on screen when a resize changes how many fit in a row */
  private keepPlace() {
    const columns = this.countColumns();
    if (columns === this.columns) return;

    const isFirstLayout = this.columns === 0;
    this.columns = columns;
    if (isFirstLayout) return;

    const scroller = this.virtualScroller();
    scroller?.invalidateAllCachedMeasurements();
    scroller?.scrollToIndex(this.place.slot, true, this.place.offset, ANIMATION_TIME_MS);
  }

  private notePlace() {
    const source = this.source();
    if (!source || this.isLeaving || this.countColumns() !== this.columns) return;

    const top = this.scrollElement()?.nativeElement.getBoundingClientRect().top ?? 0;
    const cards = Array.from(this.grid()?.nativeElement.children ?? []) as HTMLElement[];
    const first = cards.find(card => card.getBoundingClientRect().bottom > top + 1);
    if (!first) return;

    const slot = Number(first.dataset['slot']);
    const margin = parseFloat(getComputedStyle(first).marginTop);
    // Keeping the slot while it is in this row stops the place drifting over several resizes
    const isInRow = this.place.slot >= slot && this.place.slot < slot + this.columns;
    this.place = {
      slot: isInRow ? this.place.slot : slot,
      offset: top + margin - first.getBoundingClientRect().top,
      seed: source.start.seed,
    };
    this.placeUrl = this.location.path(true);
  }

  private countColumns() {
    const grid = this.grid()?.nativeElement;
    return grid ? getComputedStyle(grid).gridTemplateColumns.split(' ').length : 0;
  }

  scrollTo(jumpKey: JumpKey) {
    if (this.hasCustomSort()) return;

    const source = this.source();
    if (source) {
      this.goTo(source, {slot: jumpKey.startIndex ?? 0, offset: 0});
      return;
    }

    const keys = this.jumpBarKeys();
    let targetIndex = 0;
    for(let i = 0; i < keys.length; i++) {
      if (keys[i].key === jumpKey.key) break;
      targetIndex += keys[i].size;
    }

    this.virtualScroller()?.scrollToIndex(targetIndex, true, 0, ANIMATION_TIME_MS);
    setTimeout(() => this.jumpbarService.saveResumePosition(this.router.url, this.virtualScroller()!.viewPortInfo.startIndex), ANIMATION_TIME_MS + 100);
  }

  tryToSaveJumpKey(item: any) {
    // A source keeps its place in notePlace
    if (this.source()) return;

    let name = '';
    if (item.hasOwnProperty('sortName')) {
      name = item.sortName;
    } else if (item.hasOwnProperty('seriesSortName')) { // Reading List Item
      name = item.seriesSortName;
    } else if (item.hasOwnProperty('seriesName')) {
      name = item.seriesName;
    } else if (item.hasOwnProperty('name')) {
      name = item.name;
    } else if (item.hasOwnProperty('title')) {
      name = item.title;
    }
    this.jumpbarService.saveResumeKey(this.router.url, name.charAt(0));
    const scroller = this.virtualScroller();
    if (scroller) {
      this.jumpbarService.saveResumePosition(this.router.url, scroller.viewPortInfo.scrollStartPosition);
    }
  }

  private tryResumeScrollPosition(keysToRender: Array<JumpKey>) {
    // Check if there is an exact scroll position to restore
    const scrollOffset = this.jumpbarService.getResumePosition(this.router.url);
    if (scrollOffset > 0) {
      setTimeout(() => {
        this.virtualScroller()?.scrollToPosition(scrollOffset, ANIMATION_TIME_MS);
      }, 100);
    } else {
      const resumeKey = this.jumpbarService.getResumeKey(this.router.url);
      if (resumeKey === '') return;
      const keys = keysToRender.filter(k => k.key === resumeKey);
      if (keys.length < 1) return;

      setTimeout(() => this.scrollTo(keys[0]), 100);
    }
  }
}
