import {
  afterNextRender,
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  Injector,
  input,
  model,
  OnInit,
  signal
} from '@angular/core';
import {
  NgbActiveModal,
  NgbModalModule,
  NgbNav,
  NgbNavContent,
  NgbNavItem,
  NgbNavLink,
  NgbNavOutlet,
  NgbTooltip
} from '@ng-bootstrap/ng-bootstrap';
import {ToastrService} from '@openng/ngx-toastr';
import {catchError, debounceTime, distinctUntilChanged, finalize, map, of, pairwise, switchMap, tap} from 'rxjs';
import {takeUntilDestroyed, toObservable, toSignal} from "@angular/core/rxjs-interop";
import {ServerService} from "../../../_services/server.service";
import {NgTemplateOutlet} from "@angular/common";
import {SentenceCasePipe} from "../../../_pipes/sentence-case.pipe";
import {CoverImageChooserComponent} from "../../../cards/cover-image-chooser/cover-image-chooser.component";
import {
  CoverChooserConfigFactoryService,
  CoverImageChooserConfig
} from "../../../_services/cover-chooser-config-factory.service";
import {translate, TranslocoModule} from "@jsverse/transloco";
import {DefaultDatePipe} from "../../../_pipes/default-date.pipe";
import {allFileTypeGroup, FileTypeGroup} from "../../../_models/library/file-type-group.enum";
import {FileTypeGroupPipe} from "../../../_pipes/file-type-group.pipe";
import {EditListComponent} from "../../../shared/edit-list/edit-list.component";
import {WikiLink} from "../../../_models/wiki";
import {SettingItemComponent} from "../../../settings/_components/setting-item/setting-item.component";
import {SettingSwitchComponent} from "../../../settings/_components/setting-switch/setting-switch.component";
import {SettingButtonComponent} from "../../../settings/_components/setting-button/setting-button.component";
import {LibraryTypePipe} from "../../../_pipes/library-type.pipe";
import {LibraryTypeSubtitlePipe} from "../../../_pipes/library-type-subtitle.pipe";
import {TypeaheadComponent} from "../../../typeahead/_components/typeahead.component";
import {TypeaheadConfig} from "../../../typeahead/_models/typeahead-config";
import {Language} from "../../../_models/metadata/language";
import {BreakpointService} from "../../../_services/breakpoint.service";
import {ActionFactoryService} from "../../../_services/action-factory.service";
import {Action} from "../../../_models/actionables/action";
import {ActionItem} from "../../../_models/actionables/action-item";
import {modalSaved} from "../../../_models/modal/modal-result";
import {ModalService} from "../../../_services/modal.service";
import {Tabs} from "../../../_models/tabs";
import {TabTitlePipe} from "../../../_pipes/tab-title.pipe";
import {MetadataProvider} from "../../../_models/kavitaplus/metadata-provider.enum";
import {MetadataProviderTitlePipe} from "../../../_pipes/metadata-provider-title.pipe";
import {UtcToLocalTimePipe} from "../../../_pipes/utc-to-local-time.pipe";
import {UtilityService} from "../../../shared/_services/utility.service";
import {UploadService} from "../../../_services/upload.service";
import {ConfirmService} from "../../../shared/confirm.service";
import {LibraryService} from "../../../_services/library.service";
import {allLibraryTypes, Library, LibraryType} from "../../../_models/library/library";
import {
  DirectoryPickerModalComponent,
  DirectoryPickerResult
} from "../../../admin/_modals/directory-picker/directory-picker-modal.component";
import {TypeaheadConfigFactoryService} from "../../../typeahead-config-factory.service";
import {FormFieldDirective} from "../../../_directives/form-field.directive";
import {ValidationErrorsComponent} from "../../../shared/_components/validation-errors/validation-errors.component";
import {disabled, form, FormField, required, validate} from "@angular/forms/signals";
import {SettingSelectComponent} from "../../../settings/_components/setting-enum-select/setting-select.component";
import {allFolderWatchModes, FolderWatchMode} from "../../../_models/library/folder-watch-mode";
import {FolderWatchModePipe} from "../../../_pipes/folder-watch-mode.pipe";
import {FolderWatchModeDescriptionPipe} from "../../../_pipes/folder-watch-mode-description.pipe";
import {FolderWatchStatusPipe} from "../../../_pipes/folder-watch-status.pipe";
import {FolderWatchStatus} from "../../../_models/library/folder-watch-status";
import {FolderWatchMethod} from "../../../_models/library/folder-watch-method";
import {FolderWatchStatusDetailPipe} from "../../../_pipes/folder-watch-status-detail.pipe";
import {FolderWatchFallbackReasonPipe} from "../../../_pipes/folder-watch-fallback-reason.pipe";
import {TagBadgeColor, TagBadgeComponent} from "../../../shared/tag-badge/tag-badge.component";
import {LoadingComponent} from "../../../shared/loading/loading.component";
import {FolderCheck} from "../../../_models/library/folder-check";
import {LibrarySetting} from "../../../_models/library/library-setting";
import {RouterLink} from "@angular/router";
import {SettingsTabId} from "../../preference-nav/preference-nav.component";
import {folderWarnings} from "../../../_helpers/folder-warnings";
import {
  FolderCheckWarningsComponent
} from "../../../shared/_components/folder-check-warnings/folder-check-warnings.component";
import {TranslocoInjectComponent} from "../../../shared/_components/transloco-inject/transloco-inject.component";
import {TranslocoSlotDirective} from "../../../_directives/transloco-slot.directive";

/**
 * Steps of the add flow. Cover Image is only offered when editing
 */
enum StepID {
  General = 0,
  Folder = 1,
  Advanced = 2
}

const FileTypesFocusId = 'library-file-types';
const ExcludePatternsFocusId = 'library-exclude-patterns';
const ExcludePatternInputPrefix = 'library-exclude-pattern';
const LibraryTypeFocusId = 'library-type';
const FolderPickerFocusId = 'library-folder-picker';

const SettingLocations: Record<LibrarySetting, {tab: Tabs; step: StepID; focusId: string}> = {
  [LibrarySetting.FileTypes]: {tab: Tabs.General, step: StepID.General, focusId: FileTypesFocusId},
  [LibrarySetting.ExcludePatterns]: {tab: Tabs.Advanced, step: StepID.Advanced, focusId: ExcludePatternsFocusId},
  [LibrarySetting.LibraryType]: {tab: Tabs.General, step: StepID.General, focusId: LibraryTypeFocusId},
  [LibrarySetting.Folders]: {tab: Tabs.Folder, step: StepID.Folder, focusId: FolderPickerFocusId},
};

interface FormModel {
  id: number;
  name: string;
  type: LibraryType;
  folderWatchMode: FolderWatchMode;
  includeInDashboard: boolean;
  includeInRecommended: boolean;
  includeInSearch: boolean;
  manageCollections: boolean;
  manageReadingLists: boolean;
  allowScrobbling: boolean;
  allowMetadataMatching: boolean;
  collapseSeriesRelationships: boolean;
  enableMetadata: boolean;
  removePrefixForSortName: boolean;
  inheritWebLinksFromFirstChapter: boolean;
  defaultLanguage: string;
  metadataProvider: MetadataProvider;
  excludePatterns: string[];
  folders: string[];
  fileGroupTypes: FileTypeGroup[];
}

@Component({
  selector: 'app-library-settings-modal',
  imports: [RouterLink, NgbModalModule, NgbNavLink, NgbNavItem, NgbNavContent, NgbTooltip,
    SentenceCasePipe, NgbNav, NgbNavOutlet, CoverImageChooserComponent, TranslocoModule, DefaultDatePipe,
    FileTypeGroupPipe, EditListComponent, SettingItemComponent, SettingSwitchComponent, SettingButtonComponent, LibraryTypeSubtitlePipe, NgTemplateOutlet, TypeaheadComponent, TabTitlePipe, MetadataProviderTitlePipe, UtcToLocalTimePipe, FormFieldDirective, ValidationErrorsComponent, FormField, SettingSelectComponent, FolderWatchModePipe, FolderWatchModeDescriptionPipe, FolderWatchStatusPipe,
    FolderWatchStatusDetailPipe, FolderWatchFallbackReasonPipe, TagBadgeComponent, LoadingComponent, TranslocoInjectComponent, TranslocoSlotDirective, FolderCheckWarningsComponent],
  templateUrl: './library-settings-modal.component.html',
  styleUrls: ['./library-settings-modal.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LibrarySettingsModalComponent implements OnInit {

  protected readonly utilityService = inject(UtilityService);
  protected readonly modal = inject(NgbActiveModal);
  private readonly destroyRef = inject(DestroyRef);
  private readonly uploadService = inject(UploadService);
  private readonly modalService = inject(ModalService);
  private readonly confirmService = inject(ConfirmService);
  private readonly libraryService = inject(LibraryService);
  private readonly toastr = inject(ToastrService);
  private readonly cdRef = inject(ChangeDetectorRef);
  private readonly actionFactoryService = inject(ActionFactoryService);
  protected readonly breakpointService = inject(BreakpointService);
  private readonly coverChooserConfigFactory = inject(CoverChooserConfigFactoryService);
  private readonly typeaheadSettingFactoryService = inject(TypeaheadConfigFactoryService);
  private readonly serverService = inject(ServerService);
  private readonly injector = inject(Injector);

  private readonly serverInfo = toSignal(this.serverService.getServerInfo());
  private readonly isWindowsServer = computed(() => this.serverInfo()?.isWindows ?? false);
  protected readonly isDockerServer = computed(() => this.serverInfo()?.isDocker ?? false);

  protected readonly LibraryType = LibraryType;
  protected readonly Tabs = Tabs;
  protected readonly LibrarySetting = LibrarySetting;
  protected readonly WikiLink = WikiLink;
  protected readonly Action = Action;
  protected readonly libraryTypePipe = new LibraryTypePipe();

  library = model<Library>();
  /**
   * Edit mode only: the setting to open on with focus, so a "found no series" message can land the admin on the fix
   */
  readonly initialSetting = input<LibrarySetting>();

  active = Tabs.General;
  chooserConfig = signal<CoverImageChooserConfig>({});
  protected readonly excludePatternTooltip = `<span>` + translate('library-settings-modal.exclude-patterns-tooltip') +
  `<a class="ms-1" href="${WikiLink.ScannerExclude}" rel="noopener noreferrer" target="_blank">${translate('library-settings-modal.help')}</a>`;

  formModel = signal<FormModel>({
    id: 0,
    allowMetadataMatching: true,
    allowScrobbling: true,
    collapseSeriesRelationships: false,
    defaultLanguage: "",
    enableMetadata: true,
    excludePatterns: [],
    folderWatchMode: FolderWatchMode.Automatic,
    folders: [],
    includeInDashboard: true,
    includeInRecommended: true,
    includeInSearch: true,
    inheritWebLinksFromFirstChapter: false,
    fileGroupTypes: this.getLibraryFileTypes(LibraryType.Manga),
    manageCollections: false,
    manageReadingLists: false,
    metadataProvider: MetadataProvider.Mangabaka,
    name: "",
    removePrefixForSortName: false,
    type: LibraryType.Manga
  });
  formGroup = form(this.formModel, path => {
    required(path.name);
    required(path.type);
    disabled(path.allowScrobbling, { when: (ctx) => {
      const libraryType = ctx.valueOf(path.type);
      return !this.scrobbleEnabledLibraries().includes(libraryType);
    }});
    validate(path.name, (ctx) => {
      const name = ctx.valueOf(path.name);
      if (this.library()?.name == name) return null;

      if (this.libraryNames().includes(name)) {
        return {
          kind: 'duplicateName'
        };
      }

      return null;
    });
  });

  isDisabled = computed(() => {
    const hasFolder = this.formGroup.folders().value().length > 0;
    const hasFileType = this.formGroup.fileGroupTypes().value().length > 0;
    return this.formGroup().invalid() || !hasFolder || !hasFileType;
  });

  libraryNames = signal<string[]>([]);
  scrobbleEnabledLibraries = signal<LibraryType[]>([]);
  validMetadataProviders = this.libraryService.getSupportedMetadataProviders(() => this.formModel().type);

  protected readonly lacksKavitaPlusMetadata = computed(() =>
    this.validMetadataProviders.hasValue() && this.validMetadataProviders.value().length === 0);
  // Empty until the request returns, which would flash the warning for every type
  protected readonly lacksScrobbling = computed(() => this.scrobbleEnabledLibraries().length > 0
    && !this.scrobbleEnabledLibraries().includes(this.formModel().type));
  protected readonly selectedTypeName = computed(() => this.libraryTypePipe.transform(this.formModel().type));

  libraryTypes = allLibraryTypes.map(f => {
    return {title: this.libraryTypePipe.transform(f), value: f};
  }).sort((a, b) => a.title.localeCompare(b.title));

  protected readonly folderWatchModes = allFolderWatchModes;

  protected watchStatus = signal<FolderWatchStatus | null>(null);
  protected isWatchStatusLoading = signal(false);
  protected isRetryingWatch = signal(false);
  /**
   * The status describes the saved mode, so it hides while the select holds an unsaved one
   */
  protected readonly showWatchStatus = computed(() => (this.isWatchStatusLoading() || this.watchStatus() !== null)
    && this.formGroup.folderWatchMode().value() === this.library()?.folderWatchMode);
  protected readonly isWatchPolling = computed(() => {
    const status = this.watchStatus();
    return !!status?.enableFolderWatching
      && (status.method === FolderWatchMethod.Polling || status.method === FolderWatchMethod.Failed);
  });
  /**
   * Retry does nothing while the server has folder watching off, so the problem hides with it
   */
  protected readonly watchProblem = computed(() => {
    const status = this.watchStatus();
    return status?.enableFolderWatching ? status.reason : null;
  });
  protected readonly watchBadgeColor = computed<TagBadgeColor>(() => {
    const status = this.watchStatus();
    if (!status?.enableFolderWatching || status.method === FolderWatchMethod.Off) return 'secondary';
    if (status.method === FolderWatchMethod.Trial || status.method === FolderWatchMethod.FileWatcher) return 'primary';
    return 'default';
  });
  protected readonly watchBadgeFill = computed(() =>
    this.watchStatus()?.enableFolderWatching && this.watchStatus()?.method === FolderWatchMethod.FileWatcher ? 'filled' : 'outline');

  languageSettings = signal<TypeaheadConfig<Language> | null>(null);
  setupStep = signal<StepID>(StepID.General);
  isAddLibrary= signal<boolean>(true);
  protected folderChecks = signal<FolderCheck[]>([]);

  private pendingFocusId: string | null = null;
  private uncheckedSavedRoots = new Set<string>();

  protected readonly folderChecksByPath = computed(() => new Map(this.folderChecks().map(check => [check.path, check])));
  protected readonly folderWarningsAnnouncement = computed(() => {
    const readTypes = this.formGroup.fileGroupTypes().value();
    const count = this.folderChecks().filter(check => folderWarnings(check, readTypes).length > 0).length;
    return count === 0 ? '' : translate('library-settings-modal.folder-warnings-announcement', {count});
  });

  tasks: ActionItem<Library>[] = this.getTasks();

  constructor() {
    effect(() => {
      if (!this.validMetadataProviders.hasValue()) return;
      const validMetadataProviders = this.validMetadataProviders.value();
      const selectedMetadataProvider = this.formModel().metadataProvider;

      if (!validMetadataProviders.includes(selectedMetadataProvider)) {
        this.formGroup.metadataProvider().value.set(validMetadataProviders[0]);
      }
    });

    toObservable(this.formGroup.type().value).pipe(
      takeUntilDestroyed(),
      pairwise(), // The first value is the form's default, not a change
      tap(([previousType, libraryType]) => {
        // setValues lands after an HTTP call, so the saved type arrives here too and must not reset the saved settings
        const saved = this.library();
        if (saved !== undefined && saved.type === libraryType) {
          this.formGroup.fileGroupTypes().value.set(saved.libraryFileTypes);
          this.formGroup.allowScrobbling().value.set(saved.allowScrobbling);
          return;
        }

        this.formGroup.fileGroupTypes().value.set(this.getLibraryFileTypes(libraryType));

        const scrobbleTypes = this.scrobbleEnabledLibraries();
        if (!scrobbleTypes.includes(libraryType)) {
          this.formGroup.allowScrobbling().value.set(false);
        } else if (!scrobbleTypes.includes(previousType)) {
          // A saved type that can't scrobble stored a forced false, not the admin's choice
          const savedChoice = saved !== undefined && scrobbleTypes.includes(saved.type) ? saved.allowScrobbling : true;
          this.formGroup.allowScrobbling().value.set(savedChoice);
        }
      })
    ).subscribe();

    toObservable(computed(() => ({folders: this.formModel().folders, patterns: this.formModel().excludePatterns, type: this.formModel().type}))).pipe(
      debounceTime(400),
      distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
      map(({folders, patterns, type}) => ({roots: folders.filter(f => !this.uncheckedSavedRoots.has(f)), patterns, type})),
      switchMap(({roots, patterns, type}) => roots.length === 0
        ? of([])
        // An error must not end the stream, or later folder edits would never be checked again
        : this.libraryService.checkFolders(roots, patterns, type).pipe(catchError(() => of([])))),
      takeUntilDestroyed(),
    ).subscribe(checks => this.folderChecks.set(checks));
  }

  ngOnInit(): void {
    const library = this.library();
    let initialFocusId: string | null = null;
    if (library !== undefined) {
      this.isAddLibrary.set(false);
      const initialSetting = this.initialSetting();
      if (initialSetting !== undefined) {
        const {tab, focusId} = SettingLocations[initialSetting];
        this.active = tab;
        initialFocusId = focusId;
      }
      this.isWatchStatusLoading.set(true);
      this.libraryService.getWatchStatus(library.id).pipe(
        takeUntilDestroyed(this.destroyRef),
        tap(status => this.watchStatus.set(status)),
        finalize(() => this.isWatchStatusLoading.set(false))
      ).subscribe();
    }

    this.chooserConfig.set(this.coverChooserConfigFactory.forLibrary(this.library()));

    this.libraryService.getLibraries().pipe(
      tap(libs => this.libraryNames.set(libs.map(l => l.name)))
    ).subscribe();

    this.libraryService.getLibraryTypesWithScrobbleSupport().pipe(
      takeUntilDestroyed(this.destroyRef),
      tap(libraryTypes => {
        this.scrobbleEnabledLibraries.set(libraryTypes);
        // We want scrobbleEnabledLibraries to be loaded before doing this
        this.setValues();

        // setValues re-renders the Folder tab (Choose a folder becomes Browse), so focusing any earlier lands on a removed element
        if (initialFocusId !== null) {
          const focusId = initialFocusId;
          afterNextRender(() => this.focusSetting(focusId), {injector: this.injector});
        }
      })
    ).subscribe();

    this.languageSettings.set(this.typeaheadSettingFactoryService.forLanguage({id: 'language', currentSelectedLanguage: this.library()?.defaultLanguage,
      overrides: {
        showLocked: false
      }
    }));
  }

  private getLibraryFileTypes(libType: LibraryType) {
    switch (libType) {
      case LibraryType.Manga:
        return [FileTypeGroup.Archive, FileTypeGroup.Images];
      case LibraryType.Comic:
      case LibraryType.ComicVine:
        return [FileTypeGroup.Archive];
      case LibraryType.Book:
        return [FileTypeGroup.Pdf, FileTypeGroup.Epub];
      case LibraryType.Images:
        return [FileTypeGroup.Images];
      case LibraryType.LightNovel:
        return [FileTypeGroup.Epub];
    }
  }

  setValues() {
    const library = this.library();
    if (library === undefined) {
      return;
    }

    if (this.initialSetting() === undefined) {
      this.uncheckedSavedRoots = new Set(library.folders);
    }

    this.formModel.set({
      id: library.id,
      allowMetadataMatching: library.allowMetadataMatching,
      allowScrobbling: library.allowScrobbling,
      collapseSeriesRelationships: library.collapseSeriesRelationships,
      defaultLanguage: library.defaultLanguage,
      enableMetadata: library.enableMetadata,
      excludePatterns: library.excludePatterns,
      folderWatchMode: library.folderWatchMode,
      folders: library.folders,
      includeInDashboard: library.includeInDashboard,
      includeInRecommended: library.includeInRecommended,
      includeInSearch: library.includeInSearch,
      inheritWebLinksFromFirstChapter: library.inheritWebLinksFromFirstChapter,
      fileGroupTypes: library.libraryFileTypes,
      manageCollections: library.manageCollections,
      manageReadingLists: library.manageReadingLists,
      metadataProvider: library.metadataProvider,
      name: library.name,
      removePrefixForSortName: library.removePrefixForSortName,
      type: library.type,
    });
  }

  updateLanguage(languages: Array<Language>) {
    this.formGroup.defaultLanguage().value.set(languages.at(0)?.isoCode ?? '');
  }

  updateGlobs(items: Array<string>) {
    this.formGroup.excludePatterns().value.set(items);
  }

  reset() {
    this.setValues();
  }

  close() {
    this.modal.dismiss();
  }

  forceScan() {
    this.libraryService.scan(this.library()!.id, true)
      .subscribe(() => {
        this.toastr.info(translate('toasts.forced-scan-queued', {name: this.library()!.name}));
        this.close();
      });
  }

  async save() {
    if (this.formGroup().invalid()) {
      return;
    }

    const model = this.formModel();

    if (this.library() !== undefined) {
      if (model.type !== this.library()?.type) {
        if (!await this.confirmService.confirm(translate('toasts.confirm-library-type-change'))) return;
      }

      this.libraryService.update(model).subscribe((updatedLib) => {
        this.modal.close(modalSaved(updatedLib));
      });
    } else {
      this.libraryService.create(model).subscribe((lib) => {
        this.toastr.success(translate('toasts.library-created'));
        this.modal.close(modalSaved(lib));
      });
    }
  }

  nextStep() {
    this.setupStep.update(x => x + 1);
    switch(this.setupStep()) {
      case StepID.Folder:
        this.active = Tabs.Folder;
        break;
      case StepID.Advanced:
        this.active = Tabs.Advanced;
        break;
    }
    this.cdRef.markForCheck();
  }

  // A tab past the current step is disabled while adding, so the step has to move first
  protected goToSetting(setting: LibrarySetting) {
    const {tab, step, focusId} = SettingLocations[setting];
    this.setupStep.update(current => Math.max(current, step));

    if (this.active === tab) {
      afterNextRender(() => this.focusSetting(focusId), {injector: this.injector});
      return;
    }

    // The new tab's content only exists once ngbNav has shown it, see onTabShown
    this.pendingFocusId = focusId;
    this.active = tab;
    this.cdRef.markForCheck();
  }

  protected onTabShown() {
    if (this.pendingFocusId === null) return;
    this.focusSetting(this.pendingFocusId);
    this.pendingFocusId = null;
  }

  private focusSetting(focusId: string) {
    const target = document.getElementById(focusId);
    target?.scrollIntoView({block: 'center'});
    target?.focus();
  }

  applyCoverImage(coverUrl: string) {
    this.uploadService.updateLibraryCoverImage(this.library()!.id, coverUrl).subscribe();
  }

  handleCoverChanged(event: { isDirty: boolean; fileName: string }) {
    if (event.isDirty) {
      this.applyCoverImage(event.fileName);
    }
  }

  openDirectoryPicker() {
    const modalRef = this.modalService.open(DirectoryPickerModalComponent);
    modalRef.closed.subscribe((closeResult: DirectoryPickerResult) => {
      if (closeResult.success) {
        const pickedKey = this.toFolderKey(closeResult.folderPath);
        if (!this.formGroup.folders().value().some(f => this.toFolderKey(f) === pickedKey)) {
          this.formGroup.folders().value.update(x => [...x, closeResult.folderPath]);
          this.focusFolderPicker();
        }
      }
    });
  }

  // Adding the first folder or removing the last swaps "Choose a folder" for Browse, and focus would fall to the page behind the modal
  private focusFolderPicker() {
    afterNextRender(() => document.getElementById(FolderPickerFocusId)?.focus(), {injector: this.injector});
  }

  retryFolderWatch() {
    const library = this.library();
    if (library === undefined) return;

    this.isRetryingWatch.set(true);
    this.libraryService.retryFolderWatch(library.id).pipe(
      finalize(() => this.isRetryingWatch.set(false))
    ).subscribe(status => {
      this.watchStatus.set(status);
      this.toastr.success(translate('library-settings-modal.watch-status-retried', {name: library.name}));
    });
  }

  removeFolder(folder: string) {
    this.formGroup.folders().value.update(x => [...x.filter(item => item !== folder)]);
    this.uncheckedSavedRoots.delete(folder);
    this.focusFolderPicker();
  }

  // Same key as Library.FolderKey on the server, which follows the server's OS: the picker returns G:\Manga, saved roots come back as G:/Manga
  private toFolderKey(folder: string) {
    const isWindows = this.isWindowsServer();
    const path = isWindows ? folder.replace(/\\/g, '/') : folder;
    const collapsed = path.replace(/\/{2,}/g, '/');
    const key = isWindows && path.startsWith('//') ? '/' + collapsed : collapsed;
    return key.replace(/\/+$/, '');
  }

  handleFileTypeGroupChange($event: Event, group: FileTypeGroup) {
    const enabled = ($event.target as HTMLInputElement).checked;
    if (enabled) {
      this.formGroup.fileGroupTypes().value.update(x => [...x, group]);
      return;
    }

    this.formGroup.fileGroupTypes().value.update(x => [...x.filter(item => item !== group)]);
  }

  protected fileTypeInputId(group: FileTypeGroup) {
    return `file-type-${group}`;
  }

  isNextDisabled = computed(() => {
    switch (this.setupStep()) {
      case StepID.General:
        return this.formGroup().invalid() || this.formGroup.fileGroupTypes().value().length === 0;
      case StepID.Folder:
        return this.formGroup.folders().value().length === 0;
      case StepID.Advanced:
        return false;
    }
  })

  getTasks() {
    const blackList = [Action.Edit];
    return this.actionFactoryService.getActionablesForSettingsPage(this.actionFactoryService.getLibraryActions(), blackList);
  }

  runTask(task: ActionItem<Library>) {
    if (task.callback) {
      task.callback(task, this.library()!).subscribe();
    }
  }

  protected readonly StepID = StepID;
  protected readonly FileTypesFocusId = FileTypesFocusId;
  protected readonly ExcludePatternsFocusId = ExcludePatternsFocusId;
  protected readonly ExcludePatternInputPrefix = ExcludePatternInputPrefix;
  protected readonly SettingsTabId = SettingsTabId;
  protected readonly LibraryTypeFocusId = LibraryTypeFocusId;
  protected readonly FolderPickerFocusId = FolderPickerFocusId;
  protected readonly allFileTypeGroup = allFileTypeGroup;
}
