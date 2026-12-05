import {FileTypeGroup} from './file-type-group.enum';

export interface FileTypeCount {
  fileTypeGroup: FileTypeGroup;
  count: number;
  /**
   * Of count, how many an exclude pattern skips
   */
  excluded: number;
}

/**
 * What the server sees in a library root
 */
export interface FolderCheck {
  path: string;
  exists: boolean;
  readable: boolean;
  isEmpty: boolean;
  /**
   * Supported files sit directly in the root, where the scanner never looks
   */
  hasFilesAtRoot: boolean;
  /**
   * Supported files below the root, whether or not the library reads that type
   */
  fileCounts: FileTypeCount[];
  /**
   * Counting stopped early, so fileCounts are a floor
   */
  countCapped: boolean;
}
