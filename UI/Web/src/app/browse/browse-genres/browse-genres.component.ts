import {ChangeDetectionStrategy, ChangeDetectorRef, Component, EventEmitter, inject, OnInit} from '@angular/core';
import {openAsDetail} from '../../_helpers/detail-page';
import {CardDetailLayoutComponent} from "../../cards/card-detail-layout/card-detail-layout.component";
import {DecimalPipe, NgClass} from "@angular/common";
import {
  SideNavCompanionBarComponent
} from "../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component";
import {TranslocoDirective} from "@jsverse/transloco";
import {EmptyStateComponent} from "../../shared/_components/empty-state/empty-state.component";
import {JumpbarService} from "../../_services/jumpbar.service";
import {BrowsePerson} from "../../_models/metadata/browse/browse-person";
import {Pagination} from "../../_models/pagination";
import {JumpKey} from "../../_models/jumpbar/jump-key";
import {MetadataService} from "../../_services/metadata.service";
import {BrowseGenre} from "../../_models/metadata/browse/browse-genre";
import {ChapterFieldKey} from "../../_models/metadata/v3/chapter-field-key";
import {SeriesFieldKey} from "../../_models/metadata/v3/series-field-key";
import {FilterEntity} from "../../_models/metadata/v3/filter-entity";
import {FilterV3Service} from "../../_services/filter-v3.service";
import {CompactNumberPipe} from "../../_pipes/compact-number.pipe";
import {TruncatedTooltipDirective} from "../../_directives/truncated-tooltip.directive";

@Component({
  selector: 'app-browse-genres',
  imports: [
    CardDetailLayoutComponent,
    EmptyStateComponent,
    DecimalPipe,
    SideNavCompanionBarComponent,
    TranslocoDirective,
    CompactNumberPipe,
    NgClass,
    TruncatedTooltipDirective
  ],
  templateUrl: './browse-genres.component.html',
  styleUrl: './browse-genres.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BrowseGenresComponent implements OnInit {

  private readonly cdRef = inject(ChangeDetectorRef);
  private readonly metadataService = inject(MetadataService);
  private readonly jumpbarService = inject(JumpbarService);
  private readonly filterService = inject(FilterV3Service);

  isLoading = false;
  genres: Array<BrowseGenre> = [];
  pagination: Pagination = {currentPage: 0, totalPages: 0, totalItems: 0, itemsPerPage: 0};
  refresh: EventEmitter<void> = new EventEmitter();
  jumpKeys: Array<JumpKey> = [];
  trackByIdentity = (index: number, item: BrowsePerson) => `${item.id}`;

  ngOnInit() {
    this.isLoading = true;
    this.cdRef.markForCheck();

    this.metadataService.getGenreWithCounts(undefined, undefined).subscribe(d => {
      this.genres = d.result;
      this.pagination = d.pagination;
      this.jumpKeys = this.jumpbarService.getJumpKeys(this.genres, (d: BrowseGenre) => d.title);
      this.isLoading = false;
      this.cdRef.markForCheck();
    });
  }

  openFilter(genre: BrowseGenre) {
    if (genre.seriesCount > 0) {
      this.filterService.openFieldValue(FilterEntity.Series, SeriesFieldKey.Genres, genre.id, openAsDetail).subscribe();
    } else if (genre.chapterCount > 0) {
      this.filterService.openFieldValue(FilterEntity.Chapter, ChapterFieldKey.Genres, genre.id, openAsDetail).subscribe();
    }
  }
}
