import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild
} from '@angular/core';
import {takeUntilDestroyed, toObservable, toSignal} from '@angular/core/rxjs-interop';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveOffcanvas, NgbDropdown, NgbDropdownMenu, NgbDropdownToggle} from '@ng-bootstrap/ng-bootstrap';
import {ToastrService} from '@openng/ngx-toastr';
import {connect, map, merge, Observable, of, switchMap, takeUntil, timer} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {ConvertedFilter, convertEntity, dropUnusableRules, dropUnusableSort, getSort, getUsableSorts, isSameFilter, withScope} from '../../_helpers/filter-tree';
import {FilterScopes} from '../../_helpers/page-filter';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {Filter, FilterSort} from '../../_models/metadata/v3/filter';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterGroup, FilterOperator} from '../../_models/metadata/v3/filter-group';
import {FilterNodeType} from '../../_models/metadata/v3/filter-node-type';
import {FilterRule} from '../../_models/metadata/v3/filter-rule';
import {OpenSavedFilter, SavedFilter} from '../../_models/metadata/v3/saved-filter';
import {FilterResultCountPipe} from '../../_pipes/filter-result-count.pipe';
import {FilterSwitchNotePipe} from '../../_pipes/filter-switch-note.pipe';
import {AccountService} from '../../_services/account.service';
import {BreakpointService} from '../../_services/breakpoint.service';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {
  DrawerSizeKey,
  OffCanvasResizeComponent,
  ResizeMode
} from '../../shared/_components/off-canvas-resize/off-canvas-resize.component';
import {filterDropdownConfig} from '../filter-dropdown-config';
import {FilterGroupComponent, GroupEdit} from '../filter-group/filter-group.component';
import {FilterSaveFormComponent} from '../filter-save-form/filter-save-form.component';
import {FilterSortComponent} from '../filter-sort/filter-sort.component';
import {SavedFilterMenuComponent} from '../saved-filter-menu/saved-filter-menu.component';

const countDebounceMs = 500;
const slowCountMs = 1000;
const undoMs = 8000;
// The server reads the limit as a 32 bit number
const maxLimit = 2147483647;

/** Edits a copy of the filter. Closes with a FilterDrawerResult, or is dismissed with no change to the page */
@Component({
  selector: 'app-filter-drawer',
  imports: [TranslocoDirective, OffCanvasResizeComponent, FilterGroupComponent, FilterSortComponent, FilterResultCountPipe, FilterSwitchNotePipe,
    FilterSaveFormComponent, SavedFilterMenuComponent, NgbDropdown, NgbDropdownMenu, NgbDropdownToggle],
  templateUrl: './filter-drawer.component.html',
  styleUrl: './filter-drawer.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [filterDropdownConfig],
})
export class FilterDrawerComponent {
  private readonly activeOffcanvas = inject(NgbActiveOffcanvas);
  private readonly filterService = inject(FilterV3Service);
  private readonly accountService = inject(AccountService);
  private readonly toastr = inject(ToastrService);
  protected readonly breakpointService = inject(BreakpointService);

  filter = input.required<Filter>();
  catalogue = input.required<FieldCatalogue>();
  /** Offers to switch between series and issues */
  canSwitchEntity = input(false);
  /** Rules the page applies itself. They count and are saved with the filter, but are never shown */
  scopes = input<FilterScopes>({});
  /** The smart filter the page has open */
  savedFilter = input<OpenSavedFilter | null>(null);
  /** Opens on the save step */
  startsSaving = input(false);

  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private readonly saveAsButton = viewChild<ElementRef<HTMLElement>>('saveAsButton');

  protected readonly maxWidth = computed(() => Math.round(this.breakpointService.currentWidth() * 0.95));

  protected draft = linkedSignal(() => this.filter());
  /** An opened smart filter can be for people, lists or annotations, which have no such switch */
  protected readonly showsEntitySwitch = computed(() =>
    this.canSwitchEntity() && [FilterEntity.Series, FilterEntity.Chapter].includes(this.draft().entity));
  private readonly draftScope = computed(() => this.scopeFor(this.draft().entity));
  protected readonly sort = computed(() => getSort(this.draft(), this.draftScope()));
  protected readonly sorts = computed(() => getUsableSorts(this.draft(), this.catalogue(), this.draftScope()));
  protected readonly hasRules = computed(() => this.draft().root.children.length > 0);
  protected readonly collapsesRelated = computed(() =>
    this.draft().collapseSeriesRelationships ?? this.accountService.currentUser()?.preferences.collapseSeriesRelationships ?? false);

  protected undo = signal<UndoStep | null>(null);
  /** The last switch, until its rules are edited */
  protected switched = signal<EntitySwitch | null>(null);
  protected isBusy = signal(false);

  protected openFilter = linkedSignal(() => this.savedFilter());
  protected readonly isEdited = computed(() => {
    const open = this.openFilter();
    return open !== null && !isSameFilter(open.stored, this.draft(), this.draftScope());
  });
  protected readonly canSave = computed(() => !this.accountService.hasReadOnlyRole());
  protected readonly updatableFilter = computed(() => {
    const open = this.openFilter();
    return open && this.canSave() && this.filterService.isOwn(open.saved) ? open : undefined;
  });
  protected isNaming = linkedSignal(() => this.startsSaving());
  protected readonly suggestedName = computed(() => {
    const name = this.openFilter()?.saved.name;
    return name ? translate('filter-drawer.copy-name', {name}) : '';
  });
  protected readonly savedFilters = toSignal(this.filterService.getSavedFilters().pipe(catchError(() => of([]))), {initialValue: []});
  protected readonly openableFilters = computed(() => this.savedFilters().filter(saved => saved.filter !== null));
  protected readonly usableDraft = computed(() => dropUnusableSort(dropUnusableRules(this.draft(), this.catalogue()), this.catalogue(), this.draftScope()));
  protected readonly filterToSave = computed(() => withScope(this.usableDraft(), this.draftScope()));

  /** Undefined when it is not known, so the button does not promise a number */
  protected count = signal<number | undefined>(undefined);
  private readonly countedFilter = computed<Filter>(() => ({...dropUnusableRules(this.draft(), this.catalogue()), sort: null}),
    {equal: isSameFilter});

  constructor() {
    toObservable(this.countedFilter).pipe(
      switchMap((filter, index) => timer(index === 0 ? 0 : countDebounceMs).pipe(switchMap(() => this.loadCount(filter)))),
      takeUntilDestroyed(),
    ).subscribe(count => this.count.set(count));

    effect(onCleanup => {
      if (this.undo() === null) return;

      const timeout = setTimeout(() => this.undo.set(null), undoMs);
      onCleanup(() => clearTimeout(timeout));
    });
  }

  protected edit({group, removed}: GroupEdit) {
    this.changeRules(group, removed ? {removed, root: this.draft().root} : null);
  }

  protected clear() {
    this.changeRules({...this.draft().root, op: FilterOperator.And, children: []}, {root: this.draft().root});
    this.heading().nativeElement.focus();
  }

  protected undoRemoval(step: UndoStep) {
    this.draft.update(draft => ({...draft, root: step.root}));
    this.undo.set(null);
    this.heading().nativeElement.focus();
  }

  protected switchEntity(entity: FilterEntity.Series | FilterEntity.Chapter) {
    const draft = this.draft();
    if (draft.entity === entity) return;

    this.undo.set(null);
    this.count.set(undefined);
    const before = this.switched()?.before;
    if (before) {
      this.restoreEntity(before);
      return;
    }

    const converted = convertEntity(draft, entity, this.catalogue());
    this.draft.set(converted.filter);
    this.switched.set({converted, before: draft});
  }

  protected undoSwitch(before: Filter) {
    this.count.set(undefined);
    this.restoreEntity(before);
    this.heading().nativeElement.focus();
  }

  protected changeSort(sort: FilterSort) {
    this.draft.update(draft => ({...draft, sort}));
  }

  protected changeLimit(event: Event) {
    const limit = Math.trunc((event.target as HTMLInputElement).valueAsNumber || 0);
    this.draft.update(draft => ({...draft, limit: Math.max(0, Math.min(limit, maxLimit))}));
  }

  protected changeCollapse(event: Event) {
    const collapseSeriesRelationships = (event.target as HTMLInputElement).checked;
    this.draft.update(draft => ({...draft, collapseSeriesRelationships}));
  }

  protected close() {
    this.activeOffcanvas.dismiss();
  }

  protected apply() {
    const filter = this.usableDraft();

    // Encoding also validates, so a filter the server refuses keeps the drawer and its edits open
    this.isBusy.set(true);
    this.filterService.encodeForPage(filter, this.draftScope()).subscribe({
      next: () => this.closeWith({filter, savedFilter: this.openFilter()}),
      error: () => this.isBusy.set(false),
    });
  }

  protected openSaved(saved: SavedFilter, dropdown: NgbDropdown) {
    dropdown.close();
    this.heading().nativeElement.focus();

    this.filterService.openSaved(saved, this.scopeFor(saved.entity)).subscribe(open => {
      this.undo.set(null);
      this.switched.set(null);
      this.count.set(undefined);
      this.isNaming.set(false);
      this.openFilter.set(open);
      this.draft.set(open.stored);
    });
  }

  protected saveChanges(open: OpenSavedFilter) {
    this.isBusy.set(true);
    this.filterService.updateSaved(open, this.usableDraft(), this.draftScope()).subscribe({
      next: savedFilter => {
        this.toastr.success(translate('toasts.smart-filter-changes-saved', {name: savedFilter.saved.name}));
        this.closeWith({filter: savedFilter.stored, savedFilter});
      },
      error: () => this.isBusy.set(false),
    });
  }

  protected onSaved(saved: SavedFilter) {
    const stored = {...this.usableDraft(), name: saved.name};
    this.closeWith({filter: stored, savedFilter: {saved, stored, includesScope: true}});
  }

  protected cancelNaming() {
    this.isNaming.set(false);
    setTimeout(() => this.saveAsButton()?.nativeElement.focus());
  }

  private closeWith(result: FilterDrawerResult) {
    this.activeOffcanvas.close(result);
  }

  private changeRules(root: FilterGroup, undo: UndoStep | null) {
    this.undo.set(undo);
    this.switched.set(null);
    this.draft.update(draft => dropUnusableSort({...draft, root}, this.catalogue(), this.scopeFor(draft.entity)));
  }

  private restoreEntity(before: Filter) {
    this.draft.update(draft => ({...before, limit: draft.limit}));
    this.switched.set(null);
  }

  /** Empty for an entity this page has no list of. That filter opens on the entity's own page */
  private scopeFor(entity: FilterEntity): FilterRule[] {
    return this.scopes()[entity] ?? [];
  }

  private loadCount(filter: Filter): Observable<number | undefined> {
    return this.filterService.getCount({scope: this.scopeFor(filter.entity), filter}).pipe(
      catchError(() => of(undefined)),
      connect(count$ => merge(count$, timer(slowCountMs).pipe(map(() => undefined), takeUntil(count$)))),
    );
  }

  protected readonly ResizeMode = ResizeMode;
  protected readonly DrawerSizeKey = DrawerSizeKey;
  protected readonly FilterEntity = FilterEntity;
  protected readonly FilterNodeType = FilterNodeType;
}

export interface FilterDrawerResult {
  filter: Filter;
  /** The smart filter the result was opened from or saved as */
  savedFilter: OpenSavedFilter | null;
}

interface EntitySwitch {
  converted: ConvertedFilter;
  before: Filter;
}

interface UndoStep {
  /** Empty when all rules were cleared */
  removed?: FilterNodeType;
  /** The rules as they were before */
  root: FilterGroup;
}
