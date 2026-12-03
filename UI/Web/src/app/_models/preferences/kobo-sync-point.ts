import {ClientDevice} from '../client-device';
import {KoboDeviceProfile} from '../kobo/kobo-device-profile';

export interface KoboSyncPoint {
  id: number;
  deviceId: string;
  clientDevice: ClientDevice | null;
  profile: KoboDeviceProfile | null;
  removedChapterCount: number;
  lastSync: string;
}
