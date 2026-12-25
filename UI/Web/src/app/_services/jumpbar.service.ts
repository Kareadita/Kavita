import {Injectable} from '@angular/core';
import {JumpKey} from '../_models/jumpbar/jump-key';
import {ResumePosition} from '../_models/jumpbar/resume-position';

export const keySize = 25; // Height of the JumpBar button

@Injectable({
  providedIn: 'root'
})
export class JumpbarService {

  resumeKeys: {[key: string]: string} = {};
  // Used for custom filtered urls
  resumeScroll: {[key: string]: number} = {};
  private readonly resumePositions = new Map<string, ResumePosition>();

  getResumeKey(key: string) {
    const k = key.toUpperCase();
    if (this.resumeKeys.hasOwnProperty(k)) return this.resumeKeys[k];
    return '';
  }

  getResumePosition(url: string) {
    if (this.resumeScroll.hasOwnProperty(url)) return this.resumeScroll[url];
    return 0;
  }

  saveResumeKey(key: string, value: string) {
    const k = key.toUpperCase();
    this.resumeKeys[k] = value;
  }

  saveResumePosition(url: string, value: number) {
    this.resumeScroll[url] = value;
  }

  getResume(url: string): ResumePosition | undefined {
    return this.resumePositions.get(url);
  }

  saveResume(url: string, position: ResumePosition) {
    this.resumePositions.set(url, position);
  }

  /** The next visit to this address starts at the top */
  forget(url: string) {
    this.resumePositions.delete(url);
    delete this.resumeScroll[url];
    delete this.resumeKeys[url.toUpperCase()];
  }

  /** The keys that fit, in list order: the first, the last, and the largest of the others */
  generateJumpBar(jumpBarKeys: Array<JumpKey>, currentSize: number) {
    const fits = Math.max(Math.floor(currentSize / keySize), 2);
    if (jumpBarKeys.length <= fits) return [...jumpBarKeys];

    const last = jumpBarKeys.length - 1;
    const largest = jumpBarKeys.slice(1, last).sort((a, b) => b.size - a.size).slice(0, fits - 2);
    const shown = new Set([jumpBarKeys[0], ...largest, jumpBarKeys[last]]);

    return jumpBarKeys.filter(key => shown.has(key));
  }

  /** The page numbers that fit, evenly spaced from the first to the last */
  generatePageBar(pageKeys: Array<JumpKey>, currentSize: number) {
    const fits = Math.max(Math.floor(currentSize / keySize), 2);
    if (pageKeys.length <= fits) return [...pageKeys];

    return Array.from({length: fits}, (_, i) => pageKeys[Math.round(i * (pageKeys.length - 1) / (fits - 1))]);
  }

  /**
   *
   * @param data An array of objects
   * @param keySelector A method to fetch a string from the object, which is used to classify the JumpKey
   * @returns
   */
   getJumpKeys(data :Array<any>, keySelector: (data: any) => string) {
    const keys: {[key: string]: number} = {};
    data.forEach(obj => {
      try {
        let ch = keySelector(obj).charAt(0).toUpperCase();
        if (!/\p{L}/u.test(ch)) {
          ch = '#';
        }
        if (!keys.hasOwnProperty(ch)) {
          keys[ch] = 0;
        }
        keys[ch] += 1;
      } catch (e) {
        console.error('Failed to calculate jump key for ', obj, e);
      }
    });
    return Object.keys(keys).map(k => {
      k = k.toUpperCase();
      return {
        key: k,
        size: keys[k],
        title: k
      }
    }).sort((a, b) => {
      if (a.key < b.key) return -1;
      if (a.key > b.key) return 1;
      return 0;
    });
  }
}
