import {ScanOutcome} from "./scan-outcome";
import {FolderCheck} from "./folder-check";
import {FileTypeGroup} from "./file-type-group.enum";

export interface LibraryEmptyState {
  hasSeries: boolean;
  libraries: EmptyLibrary[];
}

export interface EmptyLibrary {
  libraryId: number;
  libraryName: string;
  /** Null when no scan has finished since upgrading to 0.9.2, including a library last scanned before it */
  outcome: ScanOutcome | null;
  fileTypes: FileTypeGroup[];
  /**
   * Only for CompletedEmpty, the other outcomes already name the problem
   */
  folderChecks: FolderCheck[];
  /**
   * A scan of this library is queued or running, so outcome is about to change
   */
  isScanning: boolean;
}
