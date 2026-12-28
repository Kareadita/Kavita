import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {CollectionSort} from '../_models/collection/collection-request';

@Pipe({
  name: 'collectionSort',
})
export class CollectionSortPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform(sort: CollectionSort): string {
    switch (sort) {
      case CollectionSort.Name:
        return this.translocoService.translate('collection-sort-pipe.name');
      case CollectionSort.SeriesCount:
        return this.translocoService.translate('collection-sort-pipe.series-count');
    }
  }
}
