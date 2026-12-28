import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {DecimalPipe, NgClass} from '@angular/common';
import {TranslocoDirective} from '@jsverse/transloco';
import {TruncatedTooltipDirective} from '../../_directives/truncated-tooltip.directive';
import {browseMetadataList} from '../../_helpers/browse-metadata-list';
import {openAsDetail} from '../../_helpers/detail-page';
import {BrowseGenre} from '../../_models/metadata/browse/browse-genre';
import {allBrowseMetadataSorts} from '../../_models/metadata/browse/browse-metadata-request';
import {ChapterFieldKey} from '../../_models/metadata/v3/chapter-field-key';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {SeriesFieldKey} from '../../_models/metadata/v3/series-field-key';
import {BrowseMetadataSortPipe} from '../../_pipes/browse-metadata-sort.pipe';
import {CompactNumberPipe} from '../../_pipes/compact-number.pipe';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {MetadataService} from '../../_services/metadata.service';
import {CardDetailLayoutComponent} from '../../cards/card-detail-layout/card-detail-layout.component';
import {FilterSortComponent} from '../../filter/filter-sort/filter-sort.component';
import {EmptyStateComponent} from '../../shared/_components/empty-state/empty-state.component';
import {SearchInputComponent} from '../../shared/_components/search-input/search-input.component';
import {
  SideNavCompanionBarComponent
} from '../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';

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
    TruncatedTooltipDirective,
    SearchInputComponent,
    FilterSortComponent,
  ],
  providers: [BrowseMetadataSortPipe],
  templateUrl: './browse-genres.component.html',
  styleUrl: './browse-genres.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BrowseGenresComponent {

  private readonly metadataService = inject(MetadataService);
  private readonly filterService = inject(FilterV3Service);
  private readonly sortPipe = inject(BrowseMetadataSortPipe);

  protected readonly list = browseMetadataList(request => this.metadataService.getGenreWithCounts(request));
  protected readonly sortOptions = allBrowseMetadataSorts.map(sort => ({value: String(sort), label: this.sortPipe.transform(sort)}));
  protected readonly trackByIdentity = (_: number, item: BrowseGenre) => `${item.id}`;

  protected openFilter(genre: BrowseGenre) {
    if (genre.seriesCount > 0) {
      this.filterService.openFieldValue(FilterEntity.Series, SeriesFieldKey.Genres, genre.id, openAsDetail).subscribe();
    } else if (genre.chapterCount > 0) {
      this.filterService.openFieldValue(FilterEntity.Chapter, ChapterFieldKey.Genres, genre.id, openAsDetail).subscribe();
    }
  }
}
