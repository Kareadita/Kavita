import {ChangeDetectionStrategy, ChangeDetectorRef, Component, EventEmitter, inject, OnInit} from '@angular/core';
import {openAsDetail} from '../../_helpers/detail-page';
import {CardDetailLayoutComponent} from "../../cards/card-detail-layout/card-detail-layout.component";
import {DecimalPipe, NgClass} from "@angular/common";
import {
  SideNavCompanionBarComponent
} from "../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component";
import {TranslocoDirective} from "@jsverse/transloco";
import {EmptyStateComponent} from "../../shared/_components/empty-state/empty-state.component";
import {MetadataService} from "../../_services/metadata.service";
import {JumpbarService} from "../../_services/jumpbar.service";
import {FilterUtilitiesService} from "../../shared/_services/filter-utilities.service";
import {BrowseGenre} from "../../_models/metadata/browse/browse-genre";
import {Pagination} from "../../_models/pagination";
import {JumpKey} from "../../_models/jumpbar/jump-key";
import {BrowsePerson} from "../../_models/metadata/browse/browse-person";
import {SeriesFilterField} from "../../_models/metadata/v2/series-filter-field";
import {FilterComparison} from "../../_models/metadata/v2/filter-comparison";
import {BrowseTag} from "../../_models/metadata/browse/browse-tag";
import {CompactNumberPipe} from "../../_pipes/compact-number.pipe";

import {TruncatedTooltipDirective} from "../../_directives/truncated-tooltip.directive";

@Component({
  selector: 'app-browse-tags',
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
  templateUrl: './browse-tags.component.html',
  styleUrl: './browse-tags.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BrowseTagsComponent implements OnInit {
  protected readonly FilterField = SeriesFilterField;

  private readonly cdRef = inject(ChangeDetectorRef);
  private readonly metadataService = inject(MetadataService);
  private readonly jumpbarService = inject(JumpbarService);
  protected readonly filterUtilityService = inject(FilterUtilitiesService);

  isLoading = false;
  tags: Array<BrowseTag> = [];
  pagination: Pagination = {currentPage: 0, totalPages: 0, totalItems: 0, itemsPerPage: 0};
  refresh: EventEmitter<void> = new EventEmitter();
  jumpKeys: Array<JumpKey> = [];
  trackByIdentity = (index: number, item: BrowsePerson) => `${item.id}`;

  ngOnInit() {
    this.isLoading = true;
    this.cdRef.markForCheck();

    this.metadataService.getTagWithCounts(undefined, undefined).subscribe(d => {
      this.tags = d.result;
      this.pagination = d.pagination;
      this.jumpKeys = this.jumpbarService.getJumpKeys(this.tags, (d: BrowseGenre) => d.title);
      this.isLoading = false;
      this.cdRef.markForCheck();
    });
  }

  openFilter(field: SeriesFilterField, tag: BrowseTag) {
    if (tag.seriesCount === 0) return; // We don't yet have an issue page
    this.filterUtilityService.applyFilter(['all-series'], field, FilterComparison.Equal, `${tag.id}`, openAsDetail).subscribe();
  }
}
