import {Pipe, PipeTransform} from '@angular/core';
import {formatShortMonth, noValueKey} from '../_helpers/jump-keys';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';

/** The text on a mark of the jump bar */
@Pipe({
  name: 'jumpKeyTitle',
})
export class JumpKeyTitlePipe implements PipeTransform {
  transform({key, title, kind}: JumpKey): string {
    return kind === JumpKeyKind.Month && key !== noValueKey ? formatShortMonth(key) : title;
  }
}
