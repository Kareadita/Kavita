import {computed, signal} from '@angular/core';
import {ResumePosition} from '../_models/jumpbar/resume-position';
import {StandaloneChapter} from '../_models/standalone-chapter';
import {CardSource} from './card-source';
import {ChapterResultCard, groupChapters} from './group-chapters';
import {PagedSource} from './paged-source';

/** The cards of issue results. Pages load in order, because the number of cards is only known for loaded results */
export class ChapterCardSource implements CardSource<ChapterResultCard> {
  private readonly results: PagedSource<StandaloneChapter>;
  private readonly cards = computed(() => groupChapters(this.results.loadedFromTop(), this.results.isFullyLoaded()));
  private lastWanted = 0;

  readonly start: ResumePosition;
  readonly hasLetters = false;
  readonly jumpKeys = signal(undefined).asReadonly();
  readonly total = computed(() => this.cards().length);
  readonly loadError = computed(() => this.results.loadError());
  /** Results are in, but they can't be shown before the next page */
  readonly isWaiting = computed(() => this.total() === 0 && !this.results.isFullyLoaded() && !this.loadError());

  constructor(results: PagedSource<StandaloneChapter>) {
    this.results = results;
    this.start = {...results.start, slot: this.cardAt(results.start.slot)};
  }

  itemAt(slot: number): ChapterResultCard | undefined {
    return this.cards()[slot];
  }

  resultSlot(slot: number): number {
    return this.cards()[slot]?.slot ?? 0;
  }

  ensureRange(_: number, to: number) {
    this.lastWanted = to;
    this.loadWanted();
  }

  /** Loads the results behind the last card in view, and the page after them */
  loadWanted() {
    const next = this.cards()[this.lastWanted + 1];
    const lastResult = next ? next.slot - 1 : this.results.loadedFromTop().length - 1;
    this.results.ensureRange(0, Math.max(lastResult, 0));
  }

  retry() {
    this.results.retry();
  }

  private cardAt(resultSlot: number): number {
    const next = this.cards().findIndex(card => card.slot > resultSlot);
    return Math.max((next === -1 ? this.total() : next) - 1, 0);
  }
}
