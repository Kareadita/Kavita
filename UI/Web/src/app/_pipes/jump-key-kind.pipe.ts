import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {resultsPerPageKey} from '../_helpers/jump-keys';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';

@Pipe({
  name: 'jumpKeyKind',
})
export class JumpKeyKindPipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform(kind: JumpKeyKind): string {
    switch (kind) {
      case JumpKeyKind.Letter:
        return this.translocoService.translate('jump-key-kind-pipe.letter');
      case JumpKeyKind.Year:
        return this.translocoService.translate('jump-key-kind-pipe.year');
      case JumpKeyKind.Page:
        return this.translocoService.translate('jump-key-kind-pipe.page', {count: resultsPerPageKey});
      case JumpKeyKind.PageInsteadOfYear:
        return this.translocoService.translate('jump-key-kind-pipe.page-instead-of-year', {count: resultsPerPageKey});
    }
  }
}
