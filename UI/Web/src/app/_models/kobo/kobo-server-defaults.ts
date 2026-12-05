import {KoboImageSteps} from './kobo-image-steps';

export interface KoboServerDefaults {
  /** Copied into a Kobo's profile on its first sync */
  imageSteps: KoboImageSteps;
  disableImageProcessing: boolean;
}
