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
import {takeUntilDestroyed, toObservable} from '@angular/core/rxjs-interop';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveOffcanvas} from '@ng-bootstrap/ng-bootstrap';
import {connect, map, merge, Observable, of, switchMap, takeUntil, timer} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {ConvertedFilter, convertEntity, dropUnusableRules, dropUnusableSort, isSameFilter} from '../../_helpers/filter-tree';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {Filter, FilterSort} from '../../_models/metadata/v3/filter';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterGroup, FilterOperator} from '../../_models/metadata/v3/filter-group';
import {FilterNodeType} from '../../_models/metadata/v3/filter-node-type';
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
import {FilterGroupComponent, GroupEdit} from '../filter-group/filter-group.component';
import {FilterSortComponent} from '../filter-sort/filter-sort.component';

const countDebounceMs = 500;
const slowCountMs = 1000;
const undoMs = 8000;
// The server reads the limit as a 32 bit number
const maxLimit = 2147483647;

/** Edits a copy of the filter. Closes with the new filter, or is dismissed with no change */
@Component({
  selector: 'app-filter-drawer',
  imports: [TranslocoDirective, OffCanvasResizeComponent, FilterGroupComponent, FilterSortComponent, FilterResultCountPipe, FilterSwitchNotePipe],
  templateUrl: './filter-drawer.component.html',
  styleUrl: './filter-drawer.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterDrawerComponent {
  private readonly activeOffcanvas = inject(NgbActiveOffcanvas);
  private readonly filterService = inject(FilterV3Service);
  private readonly accountService = inject(AccountService);
  protected readonly breakpointService = inject(BreakpointService);

  filter = input.required<Filter>();
  catalogue = input.required<FieldCatalogue>();
  /** Offers to switch between series and issues */
  canSwitchEntity = input(false);

  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');

  protected readonly maxWidth = computed(() => Math.round(this.breakpointService.currentWidth() * 0.95));

  protected draft = linkedSignal(() => this.filter());
  protected readonly hasRules = computed(() => this.draft().root.children.length > 0);
  protected readonly collapsesRelated = computed(() =>
    this.draft().collapseSeriesRelationships ?? this.accountService.currentUser()?.preferences.collapseSeriesRelationships ?? false);

  protected undo = signal<UndoStep | null>(null);
  /** The last switch, until its rules are edited */
  protected switched = signal<EntitySwitch | null>(null);
  protected isApplying = signal(false);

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
    const filter = dropUnusableSort(dropUnusableRules(this.draft(), this.catalogue()), this.catalogue());

    // Encoding also validates, so a filter the server refuses keeps the drawer and its edits open
    this.isApplying.set(true);
    this.filterService.encode(filter).subscribe({
      next: () => this.activeOffcanvas.close(filter),
      error: () => this.isApplying.set(false),
    });
  }

  private changeRules(root: FilterGroup, undo: UndoStep | null) {
    this.undo.set(undo);
    this.switched.set(null);
    this.draft.update(draft => dropUnusableSort({...draft, root}, this.catalogue()));
  }

  private restoreEntity(before: Filter) {
    this.draft.update(draft => ({...before, limit: draft.limit}));
    this.switched.set(null);
  }

  private loadCount(filter: Filter): Observable<number | undefined> {
    return this.filterService.getCount({scope: [], filter}).pipe(
      catchError(() => of(undefined)),
      connect(count$ => merge(count$, timer(slowCountMs).pipe(map(() => undefined), takeUntil(count$)))),
    );
  }

  protected readonly ResizeMode = ResizeMode;
  protected readonly DrawerSizeKey = DrawerSizeKey;
  protected readonly FilterEntity = FilterEntity;
  protected readonly FilterNodeType = FilterNodeType;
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
