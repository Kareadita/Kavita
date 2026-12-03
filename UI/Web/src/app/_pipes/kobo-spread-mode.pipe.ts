import {Pipe, PipeTransform} from '@angular/core';
import {translate} from '@jsverse/transloco';
import {KoboSpreadMode} from '../_models/kobo/kobo-spread-mode';

@Pipe({
  name: 'koboSpreadMode'
})
export class KoboSpreadModePipe implements PipeTransform {

  transform(value: KoboSpreadMode | null | undefined): string {
    switch (value) {
      case KoboSpreadMode.Leave:
        return translate('kobo-spread-mode-pipe.leave');
      case KoboSpreadMode.Split:
        return translate('kobo-spread-mode-pipe.split');
      case KoboSpreadMode.Rotate:
        return translate('kobo-spread-mode-pipe.rotate');
      case KoboSpreadMode.SplitAndRotate:
        return translate('kobo-spread-mode-pipe.split-and-rotate');
      default:
        return '';
    }
  }

}
