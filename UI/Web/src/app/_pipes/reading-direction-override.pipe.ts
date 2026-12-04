import {Pipe, PipeTransform} from '@angular/core';
import {translate} from '@jsverse/transloco';
import {ReadingDirection} from '../_models/preferences/reading-direction';

@Pipe({
  name: 'readingDirectionOverride'
})
export class ReadingDirectionOverridePipe implements PipeTransform {

  transform(value: ReadingDirection | null | undefined): string {
    switch (value) {
      case ReadingDirection.LeftToRight:
        return translate('reading-direction-override-pipe.left-to-right');
      case ReadingDirection.RightToLeft:
        return translate('reading-direction-override-pipe.right-to-left');
      default:
        return translate('reading-direction-override-pipe.use-reading-profile');
    }
  }

}
