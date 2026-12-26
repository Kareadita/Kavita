import {Pipe, PipeTransform} from '@angular/core';
import {formatShortMonth, formatShortNumber, noValueKey} from '../_helpers/jump-keys';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';

/** The text on a mark of the jump bar */
@Pipe({
  name: 'jumpKeyTitle',
})
export class JumpKeyTitlePipe implements PipeTransform {
  transform({key, title, kind}: JumpKey): string {
    if (key === noValueKey) return title;
    if (kind === JumpKeyKind.Month) return formatShortMonth(key);

    return kind === JumpKeyKind.Number ? formatShortNumber(key) : title;
  }
}
