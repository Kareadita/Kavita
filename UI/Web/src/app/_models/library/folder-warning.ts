import {FileTypeGroup} from './file-type-group.enum';

export type FolderWarning =
  | {kind: 'missing' | 'unreadable' | 'empty' | 'filesAtRoot' | 'noSupportedFiles'}
  | {kind: 'wrongTypes'; found: string; reads: string; firstSkipped: FileTypeGroup}
  | {kind: 'someSkipped'; read: number; skipped: string; firstSkipped: FileTypeGroup}
  | {kind: 'allExcluded'; count: number};
