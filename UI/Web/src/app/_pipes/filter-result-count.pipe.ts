import {formatNumber} from '@angular/common';
import {inject, LOCALE_ID, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';

/** 1808 series -> "1,808 series" */
@Pipe({
  name: 'filterResultCount',
})
export class FilterResultCountPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);
  private readonly locale = inject(LOCALE_ID);

  transform(count: number, entity: FilterEntity): string {
    const params = {count: formatNumber(count, this.locale)};
    const isOne = count === 1;

    switch (entity) {
      case FilterEntity.Series:
        return this.translocoService.translate('filter-result-count-pipe.series', params);
      case FilterEntity.Chapter:
        return this.translocoService.translate(isOne ? 'filter-result-count-pipe.issue' : 'filter-result-count-pipe.issues', params);
      case FilterEntity.ReadingList:
        return this.translocoService.translate(isOne ? 'filter-result-count-pipe.reading-list' : 'filter-result-count-pipe.reading-lists', params);
      case FilterEntity.Person:
        return this.translocoService.translate(isOne ? 'filter-result-count-pipe.person' : 'filter-result-count-pipe.people', params);
      case FilterEntity.Annotation:
        return this.translocoService.translate(isOne ? 'filter-result-count-pipe.annotation' : 'filter-result-count-pipe.annotations', params);
    }
  }

}
