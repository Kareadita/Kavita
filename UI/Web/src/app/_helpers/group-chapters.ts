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

/**
 * Joins neighbours of the same volume into one card
 * @param isComplete False while more results follow. The last volume is then left out, since the next page can add to it
 */
export function groupChapters(results: StandaloneChapter[], isComplete: boolean): ChapterResultCard[] {
  const cards: ChapterResultCard[] = [];
  const seen = new Set<number>();

  results.forEach((chapter, slot) => {
    // A scan between two page loads can push an issue onto the next page as well
    if (seen.has(chapter.id)) return;
    seen.add(chapter.id);

    const previous = cards[cards.length - 1];
    if (previous && isNeighbour(previous, chapter, slot)) {
      previous.chapters.push(chapter);
    } else {
      cards.push({slot, chapters: [chapter]});
    }
  });

  const last = cards[cards.length - 1];
  if (!isComplete && last && hasRealVolume(last.chapters[0])) {
    cards.pop();
  }

  return cards;
}

function isNeighbour(card: ChapterResultCard, chapter: StandaloneChapter, slot: number): boolean {
  return card.slot + card.chapters.length === slot
    && card.chapters[0].volumeId === chapter.volumeId
    && hasRealVolume(chapter);
}
