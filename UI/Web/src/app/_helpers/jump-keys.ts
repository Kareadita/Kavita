import {JumpKey} from '../_models/jumpbar/jump-key';

export const minJumpKeys = 4;
/** How many results a page number stands for */
export const resultsPerPageKey = 100;

/** Whether the keys split the list well enough to find something: at least a few, and none with more than half of it */
export function hasGoodSpread(keys: JumpKey[]): boolean {
  const total = keys.reduce((sum, key) => sum + key.size, 0);
  return keys.length >= minJumpKeys && keys.every(key => key.size <= total / 2);
}

export function pageJumpKeys(total: number): JumpKey[] {
  const pageCount = Math.ceil(total / resultsPerPageKey);
  return Array.from({length: pageCount}, (_, page) => ({
    key: `${page + 1}`,
    title: `${page + 1}`,
    size: Math.min(resultsPerPageKey, total - page * resultsPerPageKey),
    startIndex: page * resultsPerPageKey,
    pageCount,
  }));
}
