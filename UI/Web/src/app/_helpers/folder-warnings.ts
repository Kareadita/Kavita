import {translate} from '@jsverse/transloco';
import {FolderCheck} from '../_models/library/folder-check';
import {FolderWarning} from '../_models/library/folder-warning';
import {FileTypeGroup} from '../_models/library/file-type-group.enum';
import {FileTypeGroupPipe} from '../_pipes/file-type-group.pipe';

const fileTypeGroupPipe = new FileTypeGroupPipe();

/**
 * What is wrong with a library root, judged against the file types the library reads
 */
export function folderWarnings(check: FolderCheck, readTypes: FileTypeGroup[]): FolderWarning[] {
  if (!check.exists) return [{kind: 'missing'}];
  if (!check.readable) return [{kind: 'unreadable'}];
  if (check.isEmpty) return [{kind: 'empty'}];

  const warnings: FolderWarning[] = check.hasFilesAtRoot ? [{kind: 'filesAtRoot'}] : [];
  if (check.timedOut) {
    warnings.push({kind: 'timedOut'});
  }
  if (check.unreadableFolderCount > 0) {
    warnings.push({kind: 'unreadableFolders', count: check.unreadableFolderCount});
  }

  const read = check.fileCounts.filter(c => readTypes.includes(c.fileTypeGroup));
  const skipped = check.fileCounts.filter(c => !readTypes.includes(c.fileTypeGroup));
  const readCount = read.reduce((total, c) => total + c.count, 0);
  const readAfterExcludes = read.reduce((total, c) => total + c.count - c.excluded, 0);

  if (check.fileCounts.length === 0) {
    if (!check.hasFilesAtRoot && !check.timedOut && check.unreadableFolderCount === 0) {
      warnings.push({kind: 'noSupportedFiles'});
    }
  } else if (readCount === 0) {
    warnings.push({
      kind: 'wrongTypes',
      found: describeCounts(skipped, check.countCapped),
      reads: [...readTypes].sort((a, b) => a - b).map(t => fileTypeGroupPipe.transform(t)).join(', '),
      firstSkipped: skipped[0].fileTypeGroup,
    });
  } else if (readAfterExcludes === 0) {
    warnings.push({kind: 'allExcluded', count: readCount});
  } else if (skipped.length > 0) {
    warnings.push({
      kind: 'someSkipped',
      read: readAfterExcludes,
      skipped: describeCounts(skipped, check.countCapped),
      firstSkipped: skipped[0].fileTypeGroup,
    });
  }

  return warnings;
}

function describeCounts(counts: FolderCheck['fileCounts'], capped: boolean) {
  const key = capped ? 'folder-check-warnings.file-type-count-capped' : 'folder-check-warnings.file-type-count';
  return counts
    .map(c => translate(key, {count: c.count, type: fileTypeGroupPipe.transform(c.fileTypeGroup)}))
    .join(', ');
}
