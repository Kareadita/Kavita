import {DateTime} from 'luxon';
import {JumpKey} from '../_models/jumpbar/jump-key';

export const minJumpKeys = 4;
/** The server's key for results without a date, rating or other value */
export const noValueKey = '?';
/** How many results a page number stands for */
export const resultsPerPageKey = 100;

/**
 * Whether the keys split the results well enough to find something: at least a few, and none with more than half of them.
 * Results without a value don't count, as most of a list can be unread or unrated
 */
export function hasGoodSpread(keys: JumpKey[]): boolean {
  const withValue = keys.filter(key => key.key !== noValueKey);
  const total = withValue.reduce((sum, key) => sum + key.size, 0);
  return withValue.length >= minJumpKeys && withValue.every(key => key.size <= total / 2);
}

/** 2024-04 as April 2024 */
export function formatMonth(month: string): string {
  return toLocaleMonth(month, {month: 'long', year: 'numeric'});
}

/** 2024-04 as 4/24 */
export function formatShortMonth(month: string): string {
  return toLocaleMonth(month, {month: 'numeric', year: '2-digit'});
}

/** 100000 as 100K */
export function formatShortNumber(number: string): string {
  return new Intl.NumberFormat(navigator.language, {notation: 'compact'}).format(Number(number));
}

function toLocaleMonth(month: string, format: Intl.DateTimeFormatOptions): string {
  return DateTime.fromISO(month).setLocale(navigator.language).toLocaleString(format);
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
