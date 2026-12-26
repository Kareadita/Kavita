import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {formatMonth, formatShortNumber, noValueKey} from '../_helpers/jump-keys';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';

/** Where a mark of the jump bar leads, in words */
@Pipe({
  name: 'jumpKeyLabel',
})
export class JumpKeyLabelPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform({key, title, size, pageCount, kind}: JumpKey): string {
    if (pageCount !== undefined) return this.translocoService.translate('jump-key-label-pipe.page', {page: title, count: pageCount});
    if (key === noValueKey) return this.translate(size, 'no-value', 'no-value-one');
    if (kind === JumpKeyKind.Number) return this.translate(size, 'number', 'number-one', formatShortNumber(key));

    return this.translate(size, 'items', 'one-item', kind === JumpKeyKind.Month ? formatMonth(key) : title);
  }

  private translate(count: number, manyKey: string, oneKey: string, title: string = ''): string {
    return this.translocoService.translate(`jump-key-label-pipe.${count === 1 ? oneKey : manyKey}`, {title, count});
  }
}
