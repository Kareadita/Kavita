export interface ServerInfoSlim {
  kavitaVersion: string;
  installId: string;
  isDocker: boolean;
  isWindows: boolean;
  firstInstallVersion?: string;
  firstInstallDate?: string;
}
