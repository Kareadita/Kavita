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

/** Puts neighbouring issues of a volume on one card. Results loaded a page at a time use ChapterCardSource instead */
export function groupChapters(chapters: StandaloneChapter[]): ChapterResultCard[] {
  const cards: ChapterResultCard[] = [];
  chapters.forEach((chapter, slot) => {
    const last = cards.at(-1);
    if (last && hasRealVolume(chapter) && last.chapters[0].volumeId === chapter.volumeId) {
      last.chapters.push(chapter);
    } else {
      cards.push({slot, chapters: [chapter]});
    }
  });
  return cards;
}
