import {Pipe, PipeTransform} from '@angular/core';
import {translate} from '@jsverse/transloco';
import {KoboCropMode} from '../_models/kobo/kobo-crop-mode';

@Pipe({
  name: 'koboCropMode'
})
export class KoboCropModePipe implements PipeTransform {

  transform(value: KoboCropMode | null | undefined): string {
    switch (value) {
      case KoboCropMode.Off:
        return translate('kobo-crop-mode-pipe.off');
      case KoboCropMode.Margins:
        return translate('kobo-crop-mode-pipe.margins');
      case KoboCropMode.MarginsAndPageNumbers:
        return translate('kobo-crop-mode-pipe.margins-and-page-numbers');
      default:
        return '';
    }
  }

}
