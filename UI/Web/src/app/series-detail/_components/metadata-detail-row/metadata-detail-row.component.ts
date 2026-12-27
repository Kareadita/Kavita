import {ChangeDetectionStrategy, Component, inject, input} from '@angular/core';
import {AgeRatingImageComponent} from "../../../_single-module/age-rating-image/age-rating-image.component";
import {CompactNumberPipe} from "../../../_pipes/compact-number.pipe";
import {ReadTimeLeftPipe} from "../../../_pipes/read-time-left.pipe";
import {ReadTimePipe} from "../../../_pipes/read-time.pipe";
import {IHasCast} from "../../../_models/common/i-has-cast";
import {HourEstimateRange} from "../../../_models/series-detail/hour-estimate-range";
import {AgeRating} from "../../../_models/metadata/age-rating";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {IHasReadingTime} from "../../../_models/common/i-has-reading-time";
import {TranslocoDirective} from "@jsverse/transloco";
import {LibraryType} from "../../../_models/library/library";
import {ImageComponent} from "../../../shared/image/image.component";
import {ImageService} from "../../../_services/image.service";
import {FilterV3Service} from "../../../_services/filter-v3.service";
import {FilterEntity} from "../../../_models/metadata/v3/filter-entity";
import {SeriesFieldKey} from "../../../_models/metadata/v3/series-field-key";
import {MangaFormat} from "../../../_models/manga-format";
import {SeriesFormatComponent} from "../../../shared/series-format/series-format.component";
import {BytesPipe} from "../../../_pipes/bytes.pipe";
import {AccountService} from "../../../_services/account.service";

@Component({
  selector: 'app-metadata-detail-row',
  imports: [
    AgeRatingImageComponent,
    CompactNumberPipe,
    ReadTimeLeftPipe,
    ReadTimePipe,
    NgbTooltip,
    TranslocoDirective,
    ImageComponent,
    SeriesFormatComponent,
    BytesPipe
  ],
  standalone: true,
  templateUrl: './metadata-detail-row.component.html',
  styleUrl: './metadata-detail-row.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class MetadataDetailRowComponent {
  protected readonly imageService = inject(ImageService);
  private readonly filterService = inject(FilterV3Service);
  private readonly accountService = inject(AccountService);

  entity = input.required<IHasCast>();
  readingTimeEntity = input.required<IHasReadingTime>();
  hasReadingProgress = input<boolean>(false);
  readingTimeLeft = input<HourEstimateRange | null>(null);
  ageRating = input<AgeRating>(AgeRating.Unknown);
  libraryType = input.required<LibraryType>();
  mangaFormat = input.required<MangaFormat>();
  releaseYear = input<number | undefined>(undefined);
  totalBytes = input<number | undefined>(undefined);
  totalReads = input(0);

  hasDownloadRole = this.accountService.hasDownloadRole;

  openFilter(field: SeriesFieldKey, value: string | number) {
    this.filterService.openFieldValue(FilterEntity.Series, field, value).subscribe();
  }

  protected readonly LibraryType = LibraryType;
  protected readonly FilterField = SeriesFieldKey;
  protected readonly MangaFormat = MangaFormat;
}
