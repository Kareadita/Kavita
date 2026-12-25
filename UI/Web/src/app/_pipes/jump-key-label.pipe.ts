import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {JumpKey} from '../_models/jumpbar/jump-key';

/** The server's key for results without a date */
const noDate = '?';

/** Where a mark of the jump bar leads, in words */
@Pipe({
  name: 'jumpKeyLabel',
})
export class JumpKeyLabelPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform({key, title, size, pageCount}: JumpKey): string {
    if (pageCount !== undefined) return this.translocoService.translate('jump-key-label-pipe.page', {page: title, count: pageCount});
    if (key === noDate) return this.translocoService.translate(size === 1 ? 'jump-key-label-pipe.no-date-one' : 'jump-key-label-pipe.no-date', {count: size});

    return this.translocoService.translate(size === 1 ? 'jump-key-label-pipe.one-item' : 'jump-key-label-pipe.items', {title, count: size});
  }
}
