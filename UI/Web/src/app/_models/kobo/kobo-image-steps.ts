import {KoboCropMode} from './kobo-crop-mode';
import {KoboSpreadMode} from './kobo-spread-mode';

// Mirrors KoboImageStep.MinQuality/MaxQuality/DefaultQuality on the server
export const KoboMinQuality = 70;
export const KoboMaxQuality = 100;
export const KoboDefaultQuality = 80;

// KCC's gamma slider range, which the server enforces
export const KoboMinGamma = 0.1;
export const KoboMaxGamma = 2.5;

export interface KoboImageSteps {
  quality: number;
  allowUpscale: boolean;
  autoContrast: boolean;
  blackLevel: boolean;
  /** Null adds no gamma step */
  gamma: number | null;
  cropMargins: KoboCropMode;
  spreads: KoboSpreadMode;
}
