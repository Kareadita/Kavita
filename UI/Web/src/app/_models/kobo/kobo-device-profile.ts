import {KoboDevicePreset} from './kobo-device-preset';
import {ReadingDirection} from '../preferences/reading-direction';
import {KoboImageSteps} from './kobo-image-steps';

// Mirrors KoboDeviceProfile.MaxScreenSize on the server
export const KoboMaxScreenSize = 4096;

export interface KoboDeviceProfile {
  id: number;
  preset: KoboDevicePreset;
  width: number;
  height: number;
  isGreyscale: boolean;
  /** Null uses the series' reading profile */
  readingDirectionOverride: ReadingDirection | null;
  koboDeviceId: string;
  koboModelId: string;
  imageSteps: KoboImageSteps;
}
