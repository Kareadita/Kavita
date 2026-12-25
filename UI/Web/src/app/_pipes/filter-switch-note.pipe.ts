import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {ConvertedFilter} from '../_helpers/filter-tree';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';

/** What switching a filter between series and issues did to its rules. Empty when nothing changed */
@Pipe({
  name: 'filterSwitchNote',
})
export class FilterSwitchNotePipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform({filter, moved, unusable}: ConvertedFilter): string {
    return [this.movedNote(moved, filter.entity), this.unusableNote(unusable)].filter(note => note !== '').join(' ');
  }

  private movedNote(count: number, entity: FilterEntity): string {
    if (count === 0) return '';
    if (entity === FilterEntity.Chapter) {
      return this.translocoService.translate(count === 1 ? 'filter-switch-note-pipe.issue-rule' : 'filter-switch-note-pipe.issue-rules', {count});
    }
    return this.translocoService.translate(count === 1 ? 'filter-switch-note-pipe.series-rule' : 'filter-switch-note-pipe.series-rules', {count});
  }

  // An issue filter can use every series field, so this only happens towards series
  private unusableNote(count: number): string {
    if (count === 0) return '';
    return this.translocoService.translate(count === 1 ? 'filter-switch-note-pipe.unusable-rule' : 'filter-switch-note-pipe.unusable-rules', {count});
  }
}
