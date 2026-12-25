import {computed} from '@angular/core';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {StandaloneChapter} from '../_models/standalone-chapter';
import {CardSource} from './card-source';
import {ChapterResultCard} from './group-chapters';
import {hasGoodSpread, pageJumpKeys} from './jump-keys';
import {PagedSource} from './paged-source';

/** The cards of issue results, where the neighbouring issues of a volume share one */
export class ChapterCardSource implements CardSource<ChapterResultCard> {
  private readonly results: PagedSource<StandaloneChapter>;
  private readonly volumeCards = computed(() => {
    let joined = 0;
    return this.results.volumeGroups().map(({startIndex, size}): VolumeCard => {
      const card = startIndex - joined;
      joined += size - 1;
      return {card, slot: startIndex, size};
    });
  });
  /** A card keeps its object until one of its issues changes, or it would draw again on every check */
  private readonly drawn = new Map<number, ChapterResultCard>();

  readonly start: ResumePosition;
  readonly hasJumpBar = true;
  readonly total = computed(() => this.results.total() - this.volumeCards().reduce((sum, volume) => sum + volume.size - 1, 0));
  readonly loadError = computed(() => this.results.loadError());

  private readonly spreadKeys = computed(() => {
    const keys = this.results.jumpKeys();
    return keys && hasGoodSpread(keys) ? keys : undefined;
  });
  private readonly isWaitingForKeys = computed(() => this.results.hasJumpBar && this.results.jumpKeys() === undefined);
  readonly jumpKeyKind = computed(() => {
    const kind = this.results.jumpKeyKind();
    if (this.isWaitingForKeys() || this.spreadKeys()) return kind;

    return kind === JumpKeyKind.Year ? JumpKeyKind.PageInsteadOfYear : JumpKeyKind.Page;
  });
  readonly jumpKeys = computed(() => {
    if (this.isWaitingForKeys()) return undefined;

    const keys = this.spreadKeys() ?? pageJumpKeys(this.results.total());
    // Several pages can lie inside one long volume, and only the first of them leads somewhere new
    return keys.map(key => ({...key, startIndex: this.cardAt(key.startIndex ?? 0)}))
      .filter((key, i, all) => i === 0 || key.startIndex !== all[i - 1].startIndex);
  });

  constructor(results: PagedSource<StandaloneChapter>) {
    this.results = results;
    this.start = {...results.start, slot: this.cardAt(results.start.slot)};
  }

  itemAt(card: number): ChapterResultCard | undefined {
    const {slot, size} = this.resultsOf(card);
    const chapters: StandaloneChapter[] = [];
    for (let i = slot; i < slot + size; i++) {
      const chapter = this.results.itemAt(i);
      if (chapter === undefined) return undefined;
      chapters.push(chapter);
    }

    const drawn = this.drawn.get(card);
    if (drawn?.slot === slot && drawn.chapters.length === size && drawn.chapters.every((chapter, i) => chapter === chapters[i])) return drawn;

    const item = {slot, chapters};
    this.drawn.set(card, item);
    return item;
  }

  resultSlot(card: number): number {
    return this.resultsOf(card).slot;
  }

  ensureRange(from: number, to: number, direction: 1 | -1 = 1) {
    const last = this.resultsOf(to);
    this.results.ensureRange(this.resultSlot(from), last.slot + last.size - 1, direction);
  }

  retry() {
    this.results.retry();
  }

  private resultsOf(card: number): {slot: number; size: number} {
    const before = this.lastVolume(volume => volume.card <= card);
    if (!before) return {slot: card, size: 1};
    if (before.card === card) return before;

    return {slot: before.slot + before.size + card - before.card - 1, size: 1};
  }

  private cardAt(slot: number): number {
    const before = this.lastVolume(volume => volume.slot <= slot);
    if (!before) return slot;

    return before.card + Math.max(slot - before.slot - before.size + 1, 0);
  }

  /** The last volume card that starts at or before a position. A large server has 20,000 of them, and every card on screen asks */
  private lastVolume(startsBefore: (volume: VolumeCard) => boolean): VolumeCard | undefined {
    const volumes = this.volumeCards();
    let low = 0;
    let high = volumes.length;
    while (low < high) {
      const middle = Math.floor((low + high) / 2);
      if (startsBefore(volumes[middle])) {
        low = middle + 1;
      } else {
        high = middle;
      }
    }
    return volumes[low - 1];
  }
}

interface VolumeCard {
  card: number;
  /** Position in the results of its first issue */
  slot: number;
  size: number;
}
