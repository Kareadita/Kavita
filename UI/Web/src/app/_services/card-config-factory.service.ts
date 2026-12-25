import {inject, Injectable, TemplateRef} from "@angular/core";
import {ImageService} from "./image.service";
import {ReaderService} from "./reader.service";
import {ActionableEntity, ActionFactoryService} from "./action-factory.service";
import {DownloadService} from "../shared/_services/download.service";
import {Router} from "@angular/router";
import {RecommendationSourcePipe} from "../_pipes/recommendation-source.pipe";
import {RelationshipPipe} from "../_pipes/relationship.pipe";
import {Series} from "../_models/series";
import {CardEntity, ChapterCardEntity, ChapterGroup, SeriesCardEntity} from "../_models/card/card-entity";
import {StandaloneChapter} from "../_models/standalone-chapter";
import {EntityTitleService} from "./entity-title.service";
import {
  ActionableCardConfiguration,
  BaseCardConfiguration,
  BaseCardConfigurationOverrides,
  CardConfigurationOverrides
} from "../_models/card/card-configuration";
import {Chapter, LooseLeafOrDefaultNumber} from "../_models/chapter";

import {Volume} from "../_models/volume";
import {UserCollection} from "../_models/collection-tag";
import {ReadingList} from "../_models/reading-list/reading-list";
import {MangaFormat} from "../_models/manga-format";
import {User} from "../_models/user/user";
import {PageBookmark} from "../_models/readers/page-bookmark";
import {RelatedSeriesPair} from "../_single-module/related-tab/related-tab.component";
import {ActionItem} from "../_models/actionables/action-item";
import {SeriesGroup} from "../_models/series-group";
import {AccountService} from "./account.service";
import {Action} from "../_models/actionables/action";

export interface ConfigCardFactoryBaseParameters<T> {
  shouldRenderAction?: (action: ActionItem<T>, entity: T, user: User) => boolean,
  titleRef?: TemplateRef<{ $implicit: CardEntity }> | undefined,
  subtitleRef?: TemplateRef<{ $implicit: CardEntity }> | undefined,
  overrides?: BaseCardConfigurationOverrides<T>,
}

export interface ConfigCardFactoryActionableParameters<T extends ActionableEntity> {
  shouldRenderAction?: (action: ActionItem<T>, entity: T, user: User) => boolean,
  titleRef?: TemplateRef<{ $implicit: CardEntity }> | undefined,
  subtitleRef?: TemplateRef<{ $implicit: CardEntity }> | undefined,
  overrides?: CardConfigurationOverrides<T>,
}

export interface ConfigCardFactoryChapterVolumeParameters<T extends ActionableEntity> extends ConfigCardFactoryActionableParameters<T> {
  seriesId: number;
  libraryId: number;
  libraryType: number;
  seriesName?: string;
}

export interface ConfigCardFactorySeriesParameters extends ConfigCardFactoryActionableParameters<Series> {
  /** Sort of the list the card is in. The subtitle shows its value */
  sortField?: string;
  /** For a list that only holds series of one library */
  hideLibrary?: boolean;
}


/**
 * Factory service that creates CardConfiguration objects for each entity type.
 * Provides sensible defaults that can be overridden at call sites.
 *
 * Usage:
 *   // In component
 *   private configFactory = inject(CardConfigFactory);
 *
 *   config = computed(() => this.configFactory.forSeries({
 *     allowSelection: true,
 *     actionables: this.customActions
 *   }));
 */
@Injectable({ providedIn: 'root' })
export class CardConfigFactory {
  private readonly imageService = inject(ImageService);
  private readonly readerService = inject(ReaderService);
  private readonly actionFactory = inject(ActionFactoryService);
  private readonly downloadService = inject(DownloadService);
  private readonly router = inject(Router);
  private readonly relationshipPipe = new RelationshipPipe();
  private readonly recommendationSourcePipe = new RecommendationSourcePipe();
  private readonly entityTitleService = inject(EntityTitleService);
  private readonly accountService = inject(AccountService);

  /**
   * Creates configuration for Series cards
   */
  forSeries(
    params?: ConfigCardFactorySeriesParameters,
    onDeck: boolean = false,
  ): ActionableCardConfiguration<Series> {
    const defaults: ActionableCardConfiguration<Series> = {
      allowSelection: false,
      selectionType: 'series',
      suppressArchiveWarning: false,

      coverFunc: (s) => this.imageService.getSeriesCoverImage(s.id),
      titleFunc: (s) => s.name,
      titleRouteFunc: (s) => `/library/${s.libraryId}/series/${s.id}`,
      subtitleFunc: (s, wrapper) => {
        const {relation, recommendationSource} = wrapper as SeriesCardEntity;
        if (relation) return this.relationshipPipe.transform(relation);
        if (recommendationSource) return this.recommendationSourcePipe.transform(recommendationSource);

        return this.entityTitleService.seriesSubtitle(s, params?.sortField, params?.hideLibrary);
      },
      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,
      tooltipFunc: (s) => this.entityTitleService.seriesWithLocalizedName(s.name, s.localizedName),
      progressFunc: (s) => ({ pages: s.pages, pagesRead: s.pagesRead }),

      formatBadgeFunc: (s) => s.format,
      countFunc: () => 0,
      showErrorFunc: (s) => s.pages === 0,
      ariaLabelFunc: (s) => s.name,

      actionableFunc: (s) => this.actionFactory.getSeriesActions(undefined, onDeck),
      readFunc: (s) => this.readerService.readSeries(s, false),
      clickFunc: (s) => this.router.navigate(['library', s.libraryId, 'series', s.id]),

      downloadItemFunc: (s) => this.downloadService.getItemForEntity(s, true),

      progressUpdateStrategy: {
        getMatchCriteria: (s) => ({ seriesId: s.id }),
        // Series cards don't contain chapter/volume details
        // Signal that parent needs to refetch. Return unmodified series so we don't get NPE's
        applyUpdate: (s, _) => s
      }
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  forRelationship(
    params?: ConfigCardFactoryBaseParameters<RelatedSeriesPair>
  ): BaseCardConfiguration<RelatedSeriesPair> {
    const defaults: BaseCardConfiguration<RelatedSeriesPair> = {
      allowSelection: false,
      selectionType: 'series',
      suppressArchiveWarning: false,

      coverFunc: (s) => this.imageService.getSeriesCoverImage(s.series.id),
      titleFunc: (s) => s.series.name,
      titleRouteFunc: (s) => `/library/${s.series.libraryId}/series/${s.series.id}`,
      subtitleFunc: (s) => this.relationshipPipe.transform(s.relation),
      tooltipFunc: (s) => this.entityTitleService.seriesWithLocalizedName(s.series.name, s.series.localizedName),
      progressFunc: (s) => ({ pages: s.series.pages, pagesRead: s.series.pagesRead }),

      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,

      formatBadgeFunc: (s) => s.series.format,
      countFunc: () => 0,
      showErrorFunc: (s) => s.series.pages === 0,
      ariaLabelFunc: (s) => s.series.name,

      readFunc: (s) => this.readerService.readSeries(s.series, false),
      clickFunc: (s) => this.router.navigate(['library', s.series.libraryId, 'series', s.series.id]),

      downloadItemFunc: (s) => this.downloadService.getItemForEntity(s.series, true)
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  forBookmark(
    params?: ConfigCardFactoryActionableParameters<PageBookmark>
  ): ActionableCardConfiguration<PageBookmark> {
    const defaults: ActionableCardConfiguration<PageBookmark> = {
      allowSelection: true,
      selectionType: 'bookmark',
      suppressArchiveWarning: true,

      coverFunc: (s) => this.imageService.getSeriesCoverImage(s.series!.id),
      titleFunc: (s) => s.series!.name,
      titleRouteFunc: (s) => `/library/${s.series!.libraryId}/series/${s.seriesId}`,
      titleRouteParamsFunc: (s) => {return { bookmarkMode: true }},
      subtitleFunc: () => '',
      tooltipFunc: (s) => s.series!.name,
      progressFunc: (s) => ({ pages: s.series!.pages, pagesRead: s.series!.pagesRead }),

      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,

      formatBadgeFunc: (s) => s.series!.format,
      countFunc: () => 0,
      showErrorFunc: (s) => false,
      ariaLabelFunc: (s) => s.series!.name,


      actionableFunc: (s) => this.actionFactory.getBookmarkActions(() => ({seriesId: s.series!.id, libraryId: s.series!.libraryId, seriesName: s.series!.name}), params?.shouldRenderAction),

      readFunc: (s) => this.router.navigate(['library', s.series!.libraryId, 'series', s.seriesId, 'manga', s.chapterId], {queryParams: {incognitoMode: false, bookmarkMode: true}}),
      clickFunc: (s) => this.router.navigate(['library', s.series!.libraryId, 'series', s.seriesId, 'manga', s.chapterId], {queryParams: {incognitoMode: false, bookmarkMode: true}}),

      downloadItemFunc: () => null
    };

    return this.mergeConfig(defaults, params?.overrides);
  }


  /**
   * Creates configuration for Chapter cards
   */
  forChapter(params: ConfigCardFactoryChapterVolumeParameters<Chapter>): ActionableCardConfiguration<Chapter> {
    const defaults: ActionableCardConfiguration<Chapter> = {
      allowSelection: true,
      selectionType: 'chapter',
      suppressArchiveWarning: false,

      coverFunc: (c) => this.imageService.getChapterCoverImage(c.id),
      titleFunc: (c) => this.entityTitleService.computeTitle(c, params.libraryType, { prioritizeTitleName: false }),
      titleRouteFunc: (c) => `/library/${params.libraryId}/series/${params.seriesId}/chapter/${c.id}`,
      subtitleFunc: (c) => this.entityTitleService.chapterSubtitle(c, params.seriesName),
      tooltipFunc: (c) => c.titleName || c.title || (c.range === (LooseLeafOrDefaultNumber + '') ? '' : c.range),
      progressFunc: (c) => ({ pages: c.pages, pagesRead: c.pagesRead }),
      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,

      formatBadgeFunc: () => null,
      countFunc: (c) => c.files?.length > 1 && c.files[0].format !== MangaFormat.IMAGE ? c.files.length : 0,
      showErrorFunc: (c) => {
        const wrapper = params?.overrides as unknown as ChapterCardEntity;
        return c.pages === 0 && !wrapper?.suppressArchiveWarning;
      },
      ariaLabelFunc: (c) => c.titleName || c.title || (c.range === (LooseLeafOrDefaultNumber + '') ? '' : c.range),

      actionableFunc: (c) => this.actionFactory.getChapterActions(params.seriesId, params.libraryId, params.libraryType, params?.shouldRenderAction),
      readFunc: (c) => this.readerService.readChapter(params.libraryId, params.seriesId, c, false),
      clickFunc: (c) => this.router.navigate(['library', params.libraryId, 'series', params.seriesId, 'chapter', c.id]),

      downloadItemFunc: (c) => this.downloadService.getItemForEntity(c, true),

      progressUpdateStrategy: {
        getMatchCriteria: (c) => ({ chapterId: c.id }),
        applyUpdate: (c, event) => ({
          ...c,
          pagesRead: event.pagesRead
        })
      }
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  /**
   * Creates configuration for an issue shown away from its series, such as in filter results
   */
  forChapterResult(chapter: StandaloneChapter): ActionableCardConfiguration<Chapter> {
    const {seriesId, libraryId, libraryType, seriesName} = chapter;
    const title = this.entityTitleService.chapterResultTitle(chapter);

    return this.forChapter({
      seriesId, libraryId, libraryType,
      overrides: {
        selectionType: 'chapterResult',
        titleFunc: () => title,
        subtitleFunc: () => seriesName,
        tooltipFunc: (c) => c.titleName || title,
        countFunc: () => 0,
        ariaLabelFunc: () => `${seriesName} ${title}`,
      }
    });
  }

  /**
   * Creates configuration for issue results that share a volume
   */
  forChapterGroup(): BaseCardConfiguration<ChapterGroup> {
    const volumeName = (g: ChapterGroup) => this.entityTitleService.chapterGroupTitle(g.chapters);

    return {
      allowSelection: true,
      selectionType: 'chapterResult',
      stacked: true,
      suppressArchiveWarning: false,

      coverFunc: (g) => this.imageService.getVolumeCoverImage(g.volumeId),
      titleFunc: volumeName,
      titleRouteFunc: (g) => `/library/${g.libraryId}/series/${g.seriesId}/volume/${g.volumeId}`,
      subtitleFunc: (g) => g.seriesName,
      tooltipFunc: volumeName,
      progressFunc: (g) => ({
        pages: g.chapters.reduce((sum, c) => sum + c.pages, 0),
        pagesRead: g.chapters.reduce((sum, c) => sum + c.pagesRead, 0),
      }),

      countFunc: (g) => g.chapters.length,
      ariaLabelFunc: (g) => `${g.seriesName} ${volumeName(g)}`,

      readFunc: null,
      clickFunc: (g) => this.router.navigate(['library', g.libraryId, 'series', g.seriesId, 'volume', g.volumeId]),

      progressUpdateStrategy: {
        getMatchCriteria: (g) => ({volumeId: g.volumeId}),
        applyUpdate: (g, event) => ({
          ...g,
          chapters: g.chapters.map(c => c.id === event.chapterId ? {...c, pagesRead: event.pagesRead} : c),
        }),
      },
    };
  }

  /**
   * Creates configuration for Volume cards
   */
  forVolume(
    params: ConfigCardFactoryChapterVolumeParameters<Volume>
  ): ActionableCardConfiguration<Volume> {
    const defaults: ActionableCardConfiguration<Volume> = {
      allowSelection: true,
      selectionType: 'volume',
      suppressArchiveWarning: false,

      coverFunc: (v) => this.imageService.getVolumeCoverImage(v.id),
      titleFunc: (v) => v.name,
      titleRouteFunc: (v) => `/library/${params.libraryId}/series/${params.seriesId}/volume/${v.id}`,
      subtitleFunc: (v) => this.entityTitleService.volumeSubtitle(v, params.libraryType, params.seriesName),
      tooltipFunc: (v) => v.name,
      progressFunc: (v) => ({ pages: v.pages, pagesRead: v.pagesRead }),

      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,

      formatBadgeFunc: () => null,
      // Show file count if there are duplicate files for volume, not just chapter count
      countFunc: (v) => (v?.chapters || [])
        .filter(c => c.minNumber === LooseLeafOrDefaultNumber)
        .flatMap(c => c.files)
        .length,
      showErrorFunc: (v) => v.pages === 0,
      ariaLabelFunc: (v) => v.name,

      actionableFunc: (v) => this.actionFactory.getVolumeActions(params.seriesId, params.libraryId, params.libraryType, params?.shouldRenderAction),
      readFunc: (v) => {
        this.readerService.readVolume(params.libraryId, params.seriesId, v, false);
      },
      clickFunc: (v) => this.router.navigate(['library', params.libraryId, 'series', params.seriesId, 'volume', v.id]),

      downloadItemFunc: (v) => this.downloadService.getItemForEntity(v, true),

      progressUpdateStrategy: {
        getMatchCriteria: (v) => ({volumeId: v.id}),
        applyUpdate: (v, event) => {
          // Find and update the specific chapter
          const chapterIndex = v.chapters.findIndex(c => c.id === event.chapterId);
          if (chapterIndex === -1) return v; // Chapter not in this volume

          const updatedChapters = [...v.chapters];
          updatedChapters[chapterIndex] = {
            ...updatedChapters[chapterIndex],
            pagesRead: event.pagesRead
          };

          return {
            ...v,
            chapters: updatedChapters,
            pagesRead: updatedChapters.reduce((sum, c) => sum + c.pagesRead, 0)
          };
        }
      }
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  /**
   * Creates configuration for Collection cards
   */
  forCollection(params?: ConfigCardFactoryActionableParameters<UserCollection>): ActionableCardConfiguration<UserCollection> {
    const defaults: ActionableCardConfiguration<UserCollection> = {
      allowSelection: true,
      selectionType: 'collection',
      suppressArchiveWarning: true,

      coverFunc: (c) => this.imageService.getCollectionCoverImage(c.id),
      titleFunc: (c) => c.title,
      titleRouteFunc: (c) => `/collections/${c.id}`,
      subtitleFunc: (c) => c.owner,
      tooltipFunc: (c) => c.title,
      progressFunc: () => ({ pages: 0, pagesRead: 0 }),

      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,

      formatBadgeFunc: () => null,
      countFunc: (c) => c.itemCount,
      showErrorFunc: () => false,
      ariaLabelFunc: (c) => c.title,

      actionableFunc: (c) => this.actionFactory.getCollectionTagActions(params?.shouldRenderAction),
      readFunc: null,
      clickFunc: (c) => this.router.navigate(['collections', c.id]),
      downloadItemFunc: (c) => this.downloadService.getItemForEntity(c, true),
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  /**
   * Creates configuration for ReadingList cards
   */
  forReadingList(params?: ConfigCardFactoryActionableParameters<ReadingList>): ActionableCardConfiguration<ReadingList> {
    const defaultShouldRenderAction = (action: ActionItem<ReadingList>, entity: ReadingList, user: User) => {
      switch (action.action) {
        case Action.RefreshMetadata:
          return entity.ownedUserName === this.accountService.currentUser()?.username;
      }

      return true;
    }

    const defaults: ActionableCardConfiguration<ReadingList> = {
      allowSelection: true,
      selectionType: 'readingList',
      suppressArchiveWarning: true,

      coverFunc: (r) => this.imageService.getReadingListCoverImage(r.id),
      titleFunc: (r) => r.title,
      titleRouteFunc: (r) => `/lists/${r.id}`,
      subtitleFunc: (r) => this.entityTitleService.readingListSubtitle(r),
      tooltipFunc: (r) => r.title,
      progressFunc: () => ({ pages: 0, pagesRead: 0 }),

      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,

      formatBadgeFunc: () => null,
      countFunc: (r) => r.itemCount,
      showErrorFunc: () => false,
      ariaLabelFunc: (r) => r.title,

      actionableFunc: (r) => this.actionFactory
        .getReadingListActions(params?.shouldRenderAction ?? defaultShouldRenderAction),
      readFunc: null,
      clickFunc: (r) => this.router.navigate(['lists', r.id]),
      downloadItemFunc: (r) => this.downloadService.getItemForEntity(r, true),
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  /**
   * Creates configuration for Recently cards
   */
  forRecentlyUpdated(
    params?: ConfigCardFactoryBaseParameters<SeriesGroup>
  ): BaseCardConfiguration<SeriesGroup> {
    const defaults: BaseCardConfiguration<SeriesGroup> = {
      allowSelection: false,
      selectionType: 'series',
      suppressArchiveWarning: false,

      coverFunc: (s) => this.imageService.getSeriesCoverImage(s.seriesId),
      titleFunc: (s) => s.seriesName,
      titleRouteFunc: (s) => `/library/${s.libraryId}/series/${s.seriesId}`,
      subtitleFunc: (s) => this.entityTitleService.formatDate(s.created),
      titleTemplate: params?.titleRef,
      subtitleTemplate: params?.subtitleRef,
      tooltipFunc: (s) => this.entityTitleService.seriesWithLocalizedName(s.seriesName, s.localizedSeriesName),
      progressFunc: (s) => ({ pages: 0, pagesRead: 0 }),

      formatBadgeFunc: (s) => s.format,
      countFunc: (s) => s.count,
      showErrorFunc: (s) => false,
      ariaLabelFunc: (s) => s.seriesName,

      readFunc: null,
      clickFunc: (s) => this.router.navigate(['library', s.libraryId, 'series', s.seriesId]),
    };

    return this.mergeConfig(defaults, params?.overrides);
  }

  /**
   * Merges default configuration with overrides.
   * Overrides take precedence.
   */
  private mergeConfig<C extends BaseCardConfiguration<any>>(
    defaults: C,
    overrides?: Partial<C>
  ): C {
    if (!overrides) return defaults;
    return { ...defaults, ...overrides } as C;
  }
}
