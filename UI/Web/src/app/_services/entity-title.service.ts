import {inject, Injectable} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {DateTime} from 'luxon';
import {UtilityService} from '../shared/_services/utility.service';
import {Chapter, LooseLeafOrDefaultNumber, SpecialVolumeNumber} from '../_models/chapter';
import {hasRealVolume} from '../_helpers/group-chapters';
import {LibraryType} from '../_models/library/library';
import {StandaloneChapter} from '../_models/standalone-chapter';
import {FilterSortKey} from '../_models/metadata/v3/filter-sort-key';
import {ReadingList} from '../_models/reading-list/reading-list';
import {Series} from '../_models/series';
import {Volume} from '../_models/volume';
import {ReadTimePipe} from '../_pipes/read-time.pipe';
import {ScrobbleEventType} from '../_models/scrobbling/scrobble-event';
import {KavitaPlusScrobbleDetails} from "../_models/kavitaplus/kavita-plus-scrobble-details";

const LooseLeafOrSpecial = LooseLeafOrDefaultNumber + '';

@Injectable({ providedIn: 'root' })
export class EntityTitleService {
  private readonly translocoService = inject(TranslocoService);
  private readonly readTimePipe = new ReadTimePipe();
  private readonly utilityService = inject(UtilityService);


  /**
   * Returns the formatted label for scrobble details with no leading separator. Callers append " - " themselves.
   * Returns an empty string when there is nothing to display.
   */
  scrobbleDetailLabel(details: KavitaPlusScrobbleDetails): string {
    if (details.scrobbleEventType === ScrobbleEventType.ChapterRead) {
      const parts: string[] = [];
      if (details.volumeNumber != null && details.volumeNumber !== LooseLeafOrDefaultNumber && details.volumeNumber !== SpecialVolumeNumber) {
        parts.push(this.translocoService.translate('common.volume-num-shorthand', {num: details.volumeNumber}));
      }
      if (details.chapterNumber != null && details.chapterNumber !== LooseLeafOrDefaultNumber && details.chapterNumber !== SpecialVolumeNumber) {
        parts.push(this.translocoService.translate(this.chapterKey(details.libraryType), {num: details.chapterNumber}));
      }
      if (details.percentRead != null) {
        parts.push((parts.length > 0 ? ' - ' : '') + `${details.percentRead}%`);
      }

      return parts.join(' ');
    }
    if (details.scrobbleEventType === ScrobbleEventType.ScoreUpdated && details.rating != null) {
      return `${details.rating}/5`;
    }
    return '';
  }

  private chapterKey(libraryType: LibraryType): string {
    switch (libraryType) {
      case LibraryType.Comic:
      case LibraryType.ComicVine:
        return 'common.issue-num-shorthand';
      case LibraryType.Book:
      case LibraryType.LightNovel:
        return 'common.book-num-shorthand';
      default:
        return 'common.chapter-num-shorthand';
    }
  }

  /** The number of an issue shown away from its series: "Issue #12", "Volume 3 Chapter 14" or "Volume 3" */
  chapterResultTitle(chapter: StandaloneChapter): string {
    const isBook = chapter.libraryType === LibraryType.Book || chapter.libraryType === LibraryType.LightNovel;
    const title = this.computeTitle(chapter, chapter.libraryType, {prioritizeTitleName: isBook});
    // A Comic Vine volume is named after its year, which the series name already has
    if (chapter.isSpecial || isBook || chapter.libraryType === LibraryType.ComicVine || !hasRealVolume(chapter)) return title;

    const volume = this.translocoService.translate('entity-title.volume-num', {num: chapter.volumeTitle});
    return chapter.range === LooseLeafOrSpecial ? volume : `${volume} ${title}`;
  }

  /** Several issues of one volume: "Vol 3, Ch 12-17" */
  chapterGroupTitle(chapters: StandaloneChapter[]): string {
    const volume = this.translocoService.translate('common.volume-num-shorthand', {num: chapters[0].volumeTitle});
    const numbered = chapters.filter(c => c.minNumber !== LooseLeafOrDefaultNumber);
    if (numbered.length === 0) return volume;

    const first = Math.min(...numbered.map(c => c.minNumber));
    const last = Math.max(...numbered.map(c => c.maxNumber));
    const range = first === last ? `${first}` : `${first}-${last}`;
    return this.translocoService.translate('entity-title.volume-with-chapters', {
      volume,
      chapters: this.translocoService.translate(this.chapterKey(chapters[0].libraryType), {num: range}),
    });
  }

  /** What the list is sorted by, when the series carries it, else its library */
  seriesSubtitle(series: Series, sortField?: string, hideLibrary: boolean = false): string {
    switch (sortField) {
      case FilterSortKey.SeriesCreated:
        return this.formatDate(series.created);
      case FilterSortKey.SeriesLastChapterAdded:
        return this.formatDate(series.lastChapterAdded);
      case FilterSortKey.SeriesTimeToRead: {
        const hours = Math.round(series.avgHoursToRead);
        return this.readTimePipe.transform({...series, minHoursToRead: hours, maxHoursToRead: hours});
      }
      case FilterSortKey.SeriesReadProgress:
        return this.translocoService.translate('entity-title.percent-read',
          {percent: series.pages === 0 ? 0 : Math.floor(series.pagesRead / series.pages * 100)});
      default:
        return hideLibrary ? '' : series.libraryName;
    }
  }

  /** "Parasyte (Kiseijuu)", or only the name when both are the same */
  seriesWithLocalizedName(name: string, localizedName: string | null): string {
    return !localizedName || localizedName.toLowerCase() === name.toLowerCase() ? name : `${name} (${localizedName})`;
  }

  chapterSubtitle(chapter: Chapter, seriesName: string = ''): string {
    const title = chapter.isSpecial ? chapter.title || chapter.range : chapter.titleName;
    return !title || this.isSeriesAndNumber(title, seriesName) ? '' : title;
  }

  /** The title of the only issue in the volume, or how many it has */
  volumeSubtitle(volume: Volume, libraryType: LibraryType, seriesName: string = ''): string {
    const chapters = volume.chapters ?? [];
    if (chapters.length === 0) return '';
    if (chapters.length === 1) return this.chapterSubtitle(chapters[0], seriesName);

    const isComic = libraryType === LibraryType.Comic || libraryType === LibraryType.ComicVine;
    return this.translocoService.translate(isComic ? 'common.issue-count' : 'common.chapter-count', {num: chapters.length});
  }

  /** The years it covers, or its owner */
  readingListSubtitle(list: ReadingList): string {
    if (!list.startingYear) return list.ownedUserName;
    return list.endingYear > list.startingYear ? `${list.startingYear} - ${list.endingYear}` : `${list.startingYear}`;
  }

  /** For dates the server stores in its own time zone */
  formatDate(date: string | null): string {
    if (!date || date.startsWith('0001-01-01')) return '';
    return DateTime.fromISO(date).setLocale(navigator.language).toLocaleString(DateTime.DATE_MED);
  }

  /** Comic tags often repeat both: "Y: The Last Man #2" in the series "Y - The Last Man" */
  private isSeriesAndNumber(title: string, seriesName: string): boolean {
    const simplify = (text: string) => text.toLowerCase().replace(/[^\p{L}\p{N}]/gu, '');
    const series = simplify(seriesName);
    return series !== '' && simplify(title).startsWith(series) && /^\d*$/.test(simplify(title).slice(series.length));
  }

  formatChapterName(libraryType: LibraryType, plural: boolean = false) {
    const pluralKeyPart = plural ? '-plural' : '';

    switch(libraryType) {
      case LibraryType.Book:
      case LibraryType.LightNovel:
        return this.translocoService.translate('entity-title.book-title' + pluralKeyPart);
      case LibraryType.Comic:
      case LibraryType.ComicVine:
        return this.translocoService.translate('entity-title.issue-title' + pluralKeyPart);
      case LibraryType.Images:
      case LibraryType.Manga:
        return this.translocoService.translate('entity-title.chapter-title' + pluralKeyPart);
    }
  }

  computeTitle(entity: Volume | Chapter, libraryType: LibraryType | number,
    options?: {
      prioritizeTitleName?: boolean;
      fallbackToVolume?: boolean;
      includeChapter?: boolean;
      includeVolume?: boolean;
    }
  ): string {
    const prioritizeTitleName = options?.prioritizeTitleName ?? true;
    const fallbackToVolume = options?.fallbackToVolume ?? true;
    const includeChapter = options?.includeChapter ?? false;
    const includeVolume = options?.includeVolume ?? false;

    const isChapter = this.utilityService.isChapter(entity);

    // Special chapters always display their title directly
    if (isChapter && (entity as Chapter).isSpecial) {
      const chapter = entity as Chapter;
      return chapter.title || chapter.range || '';
    }

    // Compute titleName
    let titleName = '';
    if (isChapter) {
      titleName = (entity as Chapter).titleName || '';
    } else {
      const volume = entity as Volume;
      let title = volume.name || '';
      if (volume.chapters.length > 0 && volume.chapters[0].titleName) {
        title += ' - ' + volume.chapters[0].titleName;
      }
      titleName = title;
    }

    // Compute number (range for chapter, name for volume)
    const number = isChapter ? (entity as Chapter).range || '' : (entity as Volume).name || '';

    // Compute volumeTitle
    const volumeTitle = isChapter
      ? (entity as Chapter).volumeTitle || ''
      : (entity as Volume).name || '';

    switch (libraryType) {
      case LibraryType.Manga:
        return this.calculateMangaRenderText(titleName, prioritizeTitleName, fallbackToVolume, isChapter, number, volumeTitle, includeChapter, includeVolume);
      case LibraryType.Comic:
      case LibraryType.ComicVine:
        return this.calculateComicRenderText(titleName, prioritizeTitleName, fallbackToVolume, isChapter, number, volumeTitle, includeChapter, includeVolume);
      case LibraryType.Book:
        return this.calculateBookRenderText(titleName, prioritizeTitleName, fallbackToVolume, isChapter, number, volumeTitle);
      case LibraryType.Images:
        return this.calculateImageRenderText(isChapter, number, volumeTitle, fallbackToVolume);
      case LibraryType.LightNovel:
        return this.calculateLightNovelRenderText(titleName, prioritizeTitleName, fallbackToVolume, isChapter, number, volumeTitle);
      default:
        return '';
    }
  }

  private calculateBookRenderText(titleName: string, prioritizeTitleName: boolean, fallbackToVolume: boolean, isChapter: boolean, number: string, volumeTitle: string): string {
    let renderText = '';
    if (titleName !== '' && prioritizeTitleName) {
      renderText = titleName;
    } else if (fallbackToVolume && isChapter) {
      renderText = this.translocoService.translate('entity-title.single-volume');
    } else if (number === LooseLeafOrSpecial) {
      renderText = '';
    } else {
      renderText = this.translocoService.translate('entity-title.book-num', {num: volumeTitle});
    }
    return renderText;
  }

  private calculateLightNovelRenderText(titleName: string, prioritizeTitleName: boolean, fallbackToVolume: boolean, isChapter: boolean, number: string, volumeTitle: string): string {
    let renderText = '';
    if (titleName !== '' && prioritizeTitleName) {
      renderText = titleName;
    } else if (fallbackToVolume && isChapter) {
      renderText = this.translocoService.translate('entity-title.single-volume');
    } else if (number === LooseLeafOrSpecial) {
      renderText = '';
    } else {
      const bookNum = isChapter ? number : volumeTitle;
      renderText = this.translocoService.translate('entity-title.book-num', {num: bookNum});
    }
    return renderText;
  }

  private calculateMangaRenderText(titleName: string, prioritizeTitleName: boolean, fallbackToVolume: boolean, isChapter: boolean, number: string, volumeTitle: string, includeChapter: boolean, includeVolume: boolean): string {
    let renderText = '';

    if (titleName !== '' && prioritizeTitleName) {
      if (isChapter && includeChapter) {
        if (number === LooseLeafOrSpecial) {
          renderText = this.translocoService.translate('entity-title.chapter-title') + ' - ';
        } else {
          renderText = this.translocoService.translate('entity-title.chapter-num', {num: number}) + ' - ';
        }
      }
      renderText += titleName;
    } else {
      if (includeVolume && volumeTitle !== '') {
        if (number !== LooseLeafOrSpecial && isChapter && includeVolume) {
          renderText = volumeTitle;
        }
      }

      if (number !== LooseLeafOrSpecial) {
        if (isChapter) {
          renderText = this.translocoService.translate('entity-title.chapter-num', {num: number});
        } else {
          renderText = volumeTitle;
          if (fallbackToVolume) {
            renderText = this.translocoService.translate('entity-title.volume-num', {num: volumeTitle});
          }
        }
      } else if (fallbackToVolume && isChapter && volumeTitle) {
        renderText = this.translocoService.translate('entity-title.volume-num', {num: volumeTitle});
      } else if (fallbackToVolume && isChapter) {
        renderText = this.translocoService.translate('entity-title.single-volume');
      } else {
        renderText = this.translocoService.translate('entity-title.special');
      }
    }

    return renderText;
  }

  private calculateImageRenderText(isChapter: boolean, number: string, volumeTitle: string, fallbackToVolume: boolean): string {
    let renderText = '';

    if (number !== LooseLeafOrSpecial) {
      if (isChapter) {
        renderText = this.translocoService.translate('entity-title.chapter-num', {num: number});
      } else {
        renderText = volumeTitle;
      }
    } else {
      renderText = this.translocoService.translate('entity-title.special');
    }

    return renderText;
  }

  private calculateComicRenderText(titleName: string, prioritizeTitleName: boolean, fallbackToVolume: boolean,
                                   isChapter: boolean, number: string, volumeTitle: string, includeChapter: boolean,
                                   includeVolume: boolean): string {
    let renderText = '';

    // Specials return before this, so a placeholder range here is a volume file with no issue number (TPB)
    if (isChapter && number === LooseLeafOrSpecial) {
      const singleVolume = this.translocoService.translate('entity-title.single-volume');

      if (titleName && prioritizeTitleName) {
        return includeChapter ? `${singleVolume} - ${titleName}` : titleName;
      }

      return singleVolume;
    }

    if (titleName && prioritizeTitleName) {
      if (isChapter && includeChapter) {
        renderText = this.translocoService.translate('entity-title.issue-num', {num: number}) + ' - ';
      }
      renderText += titleName;
    } else {
      if (includeVolume && volumeTitle) {
        if (number !== LooseLeafOrSpecial) {
          renderText = isChapter ? volumeTitle : '';
        }
      }
      renderText += number !== LooseLeafOrSpecial
        ? (isChapter ? this.translocoService.translate('entity-title.issue-num', {num: number}) : volumeTitle)
        : this.translocoService.translate('entity-title.special');
    }

    return renderText;
  }
}
