import {LooseLeafOrDefaultNumber, SpecialVolumeNumber} from '../_models/chapter';
import {StandaloneChapter} from '../_models/standalone-chapter';

/** One card of issue results: a single issue, or neighbouring issues of one volume */
export interface ChapterResultCard {
  /** Position in the results of the first issue. The others follow it directly */
  slot: number;
  chapters: StandaloneChapter[];
}

// Every loose issue or special of a series sits in one hidden volume with one of these names
const hiddenVolumes = [`${LooseLeafOrDefaultNumber}`, `${SpecialVolumeNumber}`];

export function hasRealVolume(chapter: StandaloneChapter): boolean {
  return !!chapter.volumeTitle && !hiddenVolumes.includes(chapter.volumeTitle);
}
