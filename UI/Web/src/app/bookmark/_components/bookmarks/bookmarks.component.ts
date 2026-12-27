import {DecimalPipe, Location} from '@angular/common';
import {ChangeDetectionStrategy, Component, computed, inject, signal} from '@angular/core';
import {ActivatedRoute} from '@angular/router';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {BookmarkCardEntity, CardEntityFactory} from '../../../_models/card/card-entity';
import {FilterSort} from '../../../_models/metadata/v3/filter';
import {BookmarkSort} from '../../../_models/readers/bookmark-sort';
import {PageBookmark} from '../../../_models/readers/page-bookmark';
import {Series} from '../../../_models/series';
import {WikiLink} from '../../../_models/wiki';
import {BookmarkSortPipe} from '../../../_pipes/bookmark-sort.pipe';
import {CardConfigFactory} from '../../../_services/card-config-factory.service';
import {JumpbarService} from '../../../_services/jumpbar.service';
import {ReaderService} from '../../../_services/reader.service';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {BulkSelectionService} from '../../../cards/bulk-selection.service';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {EntityCardComponent} from '../../../cards/entity-card/entity-card.component';
import {FilterSortComponent} from '../../../filter/filter-sort/filter-sort.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {SearchInputComponent} from '../../../shared/_components/search-input/search-input.component';
import {
  SideNavCompanionBarComponent
} from '../../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';

@Component({
  selector: 'app-bookmarks',
  templateUrl: './bookmarks.component.html',
  styleUrl: './bookmarks.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [BookmarkSortPipe],
  imports: [SideNavCompanionBarComponent, BulkOperationsComponent, CardDetailLayoutComponent, DecimalPipe, TranslocoDirective, EntityCardComponent,
    SearchInputComponent, FilterSortComponent, EmptyStateComponent]
})
export class BookmarksComponent {
  private readonly readerService = inject(ReaderService);
  private readonly location = inject(Location);
  private readonly jumpbarService = inject(JumpbarService);
  private readonly bulkSelectionService = inject(BulkSelectionService);
  private readonly cardConfigFactory = inject(CardConfigFactory);
  private readonly bookmarkSortPipe = inject(BookmarkSortPipe);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  private bookmarks = signal<PageBookmark[]>([]);
  protected isLoading = signal(true);
  protected text = signal(this.params.get('text') ?? '');
  protected sort = signal<FilterSort>({
    field: Object.values(BookmarkSort).find(sort => sort === this.params.get('sort')) ?? BookmarkSort.Name,
    isAscending: this.params.get('desc') === null,
  });
  protected readonly sortOptions = Object.values(BookmarkSort).map(value => ({value, label: this.bookmarkSortPipe.transform(value)}));

  /** The bookmarks of each series, oldest first */
  private readonly bySeries = computed(() => {
    const groups = new Map<number, PageBookmark[]>();
    this.bookmarks().forEach(bookmark => {
      const group = groups.get(bookmark.seriesId);
      if (group) {
        group.push(bookmark);
      } else {
        groups.set(bookmark.seriesId, [bookmark]);
      }
    });
    return groups;
  });
  protected readonly hasBookmarks = computed(() => this.bookmarks().length > 0);

  private readonly shown = computed(() => {
    const text = this.text().trim().toLowerCase();
    const {field, isAscending} = this.sort();
    const direction = isAscending ? 1 : -1;

    return [...this.bySeries().values()]
      .filter(([{series}]) => [series!.name, series!.localizedName, series!.sortName].some(name => name?.toLowerCase().includes(text)))
      .map(group => ({group, name: group[0].series!.sortName.toLowerCase(), key: this.getSortKey(group, field)}))
      .sort((a, b) => direction * compare(a.key, b.key) || compare(a.name, b.name))
      .map(({group}) => group);
  });
  private readonly series = computed(() => this.shown().map(([bookmark]) => bookmark.series!));
  protected readonly cards = computed(() => this.shown().map(([bookmark]) => CardEntityFactory.bookmark(bookmark)));
  /** Letters only lead somewhere while the list is in name order */
  protected readonly jumpKeys = computed(() => {
    const {field, isAscending} = this.sort();
    if (field !== BookmarkSort.Name) return [];

    const keys = this.jumpbarService.getJumpKeys(this.series(), (series: Series) => series.sortName);
    return isAscending ? keys : keys.reverse();
  });

  protected readonly cardConfig = computed(() => {
    const countOf = (bookmark: PageBookmark) => this.bySeries().get(bookmark.seriesId)?.length ?? 0;
    return this.cardConfigFactory.forBookmark({overrides: {
      countFunc: countOf,
      subtitleFunc: bookmark => {
        const num = countOf(bookmark);
        return translate(num === 1 ? 'bookmarks.bookmark-label' : 'bookmarks.bookmarks-label', {num});
      },
    }});
  });

  constructor() {
    this.bulkSelectionService.registerDataSource('bookmark', () => this.series());
    this.bulkSelectionService.registerDataSource('bookmarkData', () => this.bookmarks());
    this.bulkSelectionService.registerPostAction(res => {
      if (res.effect === 'none') return;
      this.load();
    });

    this.load();
  }

  protected changeText(text: string) {
    this.text.set(text);
    this.onListChanged();
  }

  protected changeSort(sort: FilterSort) {
    this.sort.set(sort);
    this.onListChanged();
  }

  /** The action has already removed them on the server */
  protected removeSeries(seriesId: number) {
    this.bookmarks.update(bookmarks => bookmarks.filter(bookmark => bookmark.seriesId !== seriesId));
  }

  protected trackByIdentity = (_: number, {data}: BookmarkCardEntity) => `${data.series!.name}_${data.seriesId}_${data.series!.pagesRead}`;

  private load() {
    this.isLoading.set(true);
    this.readerService.getAllBookmarks().subscribe({
      next: bookmarks => {
        this.bookmarks.set(bookmarks);
        this.isLoading.set(false);
      },
      error: () => this.isLoading.set(false),
    });
  }

  private getSortKey(group: PageBookmark[], field: string): string {
    switch (field) {
      case BookmarkSort.LastRead:
        return group[0].series!.latestReadDate;
      case BookmarkSort.Bookmarked:
        return group[group.length - 1].createdUtc;
      default:
        return group[0].series!.sortName.toLowerCase();
    }
  }

  /** Selected cards are known by their position, so they cannot stay selected */
  private onListChanged() {
    this.bulkSelectionService.deselectAll();

    const params = new URLSearchParams();
    if (this.text().trim() !== '') {
      params.set('text', this.text().trim());
    }
    if (this.sort().field !== BookmarkSort.Name) {
      params.set('sort', this.sort().field);
    }
    if (!this.sort().isAscending) {
      params.set('desc', 'true');
    }
    this.location.replaceState(this.location.path().split('?')[0], params.toString(), this.location.getState());
  }

  protected readonly WikiLink = WikiLink;
}

// Same order as the server and the jump bar, where é comes after z
function compare(a: string, b: string): number {
  if (a === b) return 0;
  return a < b ? -1 : 1;
}
