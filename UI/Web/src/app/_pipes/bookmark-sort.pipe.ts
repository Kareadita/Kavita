import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {BookmarkSort} from '../_models/readers/bookmark-sort';

@Pipe({
  name: 'bookmarkSort',
})
export class BookmarkSortPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform(sort: BookmarkSort): string {
    switch (sort) {
      case BookmarkSort.Name:
        return this.translocoService.translate('bookmark-sort-pipe.name');
      case BookmarkSort.LastRead:
        return this.translocoService.translate('bookmark-sort-pipe.last-read');
      case BookmarkSort.Bookmarked:
        return this.translocoService.translate('bookmark-sort-pipe.bookmarked');
    }
  }
}
