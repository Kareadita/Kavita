import {PageLayoutMode} from '../page-layout-mode';
import {SiteTheme} from './site-theme';
import {HighlightSlot} from "../../book-reader/_models/annotations/highlight-slot";
import {AgeRating} from "../metadata/age-rating";
import {KeyCode} from "../../_services/key-bind.service";

export interface Preferences {

  // Global
  theme: SiteTheme;
  globalPageLayoutMode: PageLayoutMode;
  blurUnreadSummaries: boolean;
  promptForDownloadSize: boolean;
  noTransitions: boolean;
  collapseSeriesRelationships: boolean;
  showSeriesItemCount: boolean;
  locale: string;
  bookReaderHighlightSlots: HighlightSlot[];
  colorScapeEnabled: boolean;
  dataSaver: boolean;
  promptForRereadsAfter: number;
  onDeckProgressDays: number;
  onDeckUpdateDays: number;
  customKeyBinds: Partial<Record<KeyBindTarget, KeyBind[]>>;

  // Kavita+
  aniListScrobblingEnabled: boolean;
  wantToReadSync: boolean;

  // Social
  socialPreferences: SocialPreferences;

  opdsPreferences: OpdsPreferences;
  koboSyncPreferences: KoboSyncPreferences;
}

export interface SocialPreferences {
  shareReviews: boolean;
  shareAnnotations: boolean;
  viewOtherAnnotations: boolean;
  socialLibraries: number[];
  socialMaxAgeRating: AgeRating;
  socialIncludeUnknowns: boolean;
  shareProfile: boolean;
}

export interface OpdsPreferences {
  embedProgressIndicator: boolean;
  includeContinueFrom: boolean;
}

export interface KoboSyncPreferences {
  syncItemLimit: number;
  forwardToKoboStore: boolean;
  createOnDeckCollection: boolean;
  librarySyncEnabled: boolean;
  syncLibraries: number[];
  readingListSyncEnabled: boolean;
  syncReadingLists: number[];
  collectionSyncEnabled: boolean;
  syncCollections: number[];
  managedCollection: number;
}

export interface KeyBind {
  meta?: boolean;
  control?: boolean;
  alt?: boolean;
  shift?: boolean;
  controllerSequence?: readonly string[];
  key: KeyCode;
}

export enum KeyBindTarget {
  NavigateToSettings = 'NavigateToSettings',
  OpenSearch = 'OpenSearch',
  NavigateToScrobbling = 'NavigateToScrobbling',
  OpenEventWidget = 'OpenEventWidget',

  ToggleFullScreen = 'ToggleFullScreen',
  BookmarkPage = 'BookmarkPage',
  OpenHelp = 'OpenHelp',
  GoTo = "GoTo",
  ToggleMenu = 'ToggleMenu',
  PageLeft = 'PageLeft',
  PageRight = 'PageRight',
  Escape = 'Escape',
  PageUp = 'PageUp',
  PageDown = 'PageDown',
  OffsetDoublePage = 'OffsetDoublePage',
  NextChapter = 'NextChapter',
  PreviousChapter = 'PreviousChapter',
  FirstPage = 'FirstPage',
  LastPage = 'LastPage',
  NavigateHome = 'NavigateHome',
}

export interface OpdsPreferences {
  embedProgressIndicator: boolean;
  includeContinueFrom: boolean;
}

