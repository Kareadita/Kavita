import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from "@jsverse/transloco";
import {ScanOutcome} from "../_models/library/scan-outcome";

/**
 * Why a library shows no series, from its last scan's outcome. Null means no outcome is recorded: no scan has finished since upgrading to 0.9.2, which includes a library scanned only before it
 */
@Pipe({
  name: 'scanOutcomeMessage',
})
export class ScanOutcomeMessagePipe implements PipeTransform {
  private readonly translocoService = inject(TranslocoService);

  transform(value: ScanOutcome | null): string {
    if (value === null) return this.t('not-scanned');

    switch (value) {
      case ScanOutcome.Completed:
        return this.t('completed');
      case ScanOutcome.CompletedEmpty:
        return this.t('completed-empty');
      case ScanOutcome.RootEmpty:
        return this.t('root-empty');
      case ScanOutcome.RootUnreadable:
        return this.t('root-unreadable');
      case ScanOutcome.RootMissing:
        return this.t('root-missing');
      case ScanOutcome.Failed:
        return this.t('failed');
    }
  }

  private t(key: string) {
    return this.translocoService.translate('scan-outcome-message-pipe.' + key);
  }
}
