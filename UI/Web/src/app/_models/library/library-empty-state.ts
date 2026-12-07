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
  /** Null indicates that it hasn't been scanned */
  outcome: ScanOutcome | null;
  fileTypes: FileTypeGroup[];
  /**
   * Only for CompletedEmpty, the other outcomes already name the problem
   */
  folderChecks: FolderCheck[];
}
