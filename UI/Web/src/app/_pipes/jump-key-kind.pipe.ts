import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {formatMonth, formatShortMonth, formatShortNumber, noValueKey, resultsPerPageKey} from '../_helpers/jump-keys';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';

/** Explains what the marks of a jump bar show */
@Pipe({
  name: 'jumpKeyKind',
})
export class JumpKeyKindPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform(kind: JumpKeyKind, keys: JumpKey[], sort: string = ''): string {
    const text = this.explain(kind, keys, sort);
    if (!keys.some(key => key.key === noValueKey)) return text;

    return `${text}. ${this.translocoService.translate('jump-key-kind-pipe.no-value')}`;
  }

  private explain(kind: JumpKeyKind, keys: JumpKey[], sort: string): string {
    const example = keys.find(key => key.key !== noValueKey && key.key !== '0')?.key ?? '';

    switch (kind) {
      case JumpKeyKind.Letter:
        return this.translocoService.translate('jump-key-kind-pipe.letter');
      case JumpKeyKind.SeriesLetter:
        return this.translocoService.translate('jump-key-kind-pipe.series-letter');
      case JumpKeyKind.Year:
        return this.translocoService.translate('jump-key-kind-pipe.year', {sort});
      case JumpKeyKind.Month:
        return this.translocoService.translate('jump-key-kind-pipe.month', {sort, short: formatShortMonth(example), long: formatMonth(example)});
      case JumpKeyKind.Number:
        return this.translocoService.translate('jump-key-kind-pipe.number', {sort, example: formatShortNumber(example)});
      case JumpKeyKind.Page:
        return this.translocoService.translate('jump-key-kind-pipe.page', {count: resultsPerPageKey});
      case JumpKeyKind.PageInstead:
        return this.translocoService.translate('jump-key-kind-pipe.page-instead', {count: resultsPerPageKey, sort});
    }
  }
}
