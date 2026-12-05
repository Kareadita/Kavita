import {Pipe, PipeTransform} from '@angular/core';
import {translate} from '@jsverse/transloco';
import {KoboDevicePreset} from '../_models/kobo/kobo-device-preset';

@Pipe({
  name: 'koboDevicePreset'
})
export class KoboDevicePresetPipe implements PipeTransform {

  transform(value: KoboDevicePreset | null | undefined): string {
    switch (value) {
      case KoboDevicePreset.Custom:
        return translate('kobo-device-preset-pipe.custom');
      case KoboDevicePreset.LibraColour:
        return translate('kobo-device-preset-pipe.libra-colour');
      case KoboDevicePreset.ClaraColour:
        return translate('kobo-device-preset-pipe.clara-colour');
      case KoboDevicePreset.LibraTwo:
        return translate('kobo-device-preset-pipe.libra-two');
      case KoboDevicePreset.ClaraBw:
        return translate('kobo-device-preset-pipe.clara-bw');
      case KoboDevicePreset.Sage:
        return translate('kobo-device-preset-pipe.sage');
      case KoboDevicePreset.Elipsa:
        return translate('kobo-device-preset-pipe.elipsa');
      default:
        return '';
    }
  }

}
