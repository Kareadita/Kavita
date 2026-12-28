import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {BrowseMetadataSort} from '../_models/metadata/browse/browse-metadata-request';

@Pipe({
  name: 'browseMetadataSort',
})
export class BrowseMetadataSortPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform(sort: BrowseMetadataSort): string {
    switch (sort) {
      case BrowseMetadataSort.Name:
        return this.translocoService.translate('browse-metadata-sort-pipe.name');
      case BrowseMetadataSort.SeriesCount:
        return this.translocoService.translate('browse-metadata-sort-pipe.series-count');
      case BrowseMetadataSort.ChapterCount:
        return this.translocoService.translate('browse-metadata-sort-pipe.chapter-count');
    }
  }
}
