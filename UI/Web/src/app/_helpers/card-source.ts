import {Signal} from '@angular/core';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {JumpKeyKind} from '../_models/jumpbar/jump-key-kind';
import {ResumePosition} from '../_models/jumpbar/resume-position';

/** What a card grid needs from a list that loads in pages. A slot is a card's position in the grid */
export interface CardSource<T> {
  readonly start: ResumePosition;
  readonly hasJumpBar: boolean;
  readonly total: Signal<number>;
  /** Undefined until they arrive */
  readonly jumpKeys: Signal<JumpKey[] | undefined>;
  readonly jumpKeyKind: Signal<JumpKeyKind>;
  readonly loadError: Signal<boolean>;

  /** Undefined while it is loading */
  itemAt(slot: number): T | undefined;
  ensureRange(from: number, to: number, direction?: 1 | -1): void;
  retry(): void;
  /** Where the card is in the results. Differs from its slot when a card holds several results */
  resultSlot(slot: number): number;
}
