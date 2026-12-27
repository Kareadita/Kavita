import {ChangeDetectionStrategy, Component, computed, DestroyRef, inject, input, signal} from '@angular/core';
import {toSignal} from '@angular/core/rxjs-interop';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {ToastrService} from '@openng/ngx-toastr';
import {EMPTY} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {countRules, getSort, getUsableSorts} from '../../_helpers/filter-tree';
import {FilteredList} from '../../_helpers/filtered-list';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {FilterSort} from '../../_models/metadata/v3/filter';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {OpenSavedFilter} from '../../_models/metadata/v3/saved-filter';
import {AccountService} from '../../_services/account.service';
import {BreakpointService} from '../../_services/breakpoint.service';
import {DrawerService,TypedOffcanvasRef} from '../../_services/drawer.service';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {FilterDrawerComponent, FilterDrawerResult} from '../filter-drawer/filter-drawer.component';
import {FilterSortComponent} from '../filter-sort/filter-sort.component';

/** The sort, the Filter button and the save buttons of a page. The list owns the filter and loads the results */
@Component({
  selector: 'app-filter-bar',
  imports: [TranslocoDirective, FilterSortComponent],
  templateUrl: './filter-bar.component.html',
  styleUrl: './filter-bar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterBarComponent {
  private readonly drawerService = inject(DrawerService);
  private readonly filterService = inject(FilterV3Service);
  private readonly accountService = inject(AccountService);
  private readonly toastr = inject(ToastrService);
  protected readonly breakpointService = inject(BreakpointService);

  list = input.required<FilteredList<FilterEntity>>();
  /** Offers to switch between series and issues. The page then gets a filter for the other entity */
  canSwitchEntity = input(false);

  // The error interceptor has already shown the reason
  protected readonly catalogue = toSignal(this.filterService.getCatalogue().pipe(catchError(() => EMPTY)));
  protected readonly sort = computed(() => getSort(this.list().filter()));
  protected readonly sorts = computed(() => {
    const catalogue = this.catalogue();
    return catalogue ? getUsableSorts(this.list().filter(), catalogue) : [];
  });
  /** A library page always has its own rule, and counting that would say it is filtered */
  protected readonly ruleCount = computed(() => this.list().hasDefaultRules() ? 0 : countRules(this.list().filter().root));
  protected readonly canSave = computed(() => !this.accountService.hasReadOnlyRole());
  protected readonly changedFilter = computed(() => {
    const open = this.list().savedFilter();
    return open && this.canSave() && this.list().isSavedFilterEdited() && this.filterService.isOwn(open.saved) ? open : undefined;
  });
  protected isSaving = signal(false);

  private drawer: TypedOffcanvasRef<FilterDrawerComponent> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.drawer?.dismiss());
  }

  protected changeSort(sort: FilterSort) {
    this.list().apply({...this.list().filter(), sort});
  }

  protected saveChanges(open: OpenSavedFilter) {
    const list = this.list();

    this.isSaving.set(true);
    this.filterService.updateSaved(open, list.filter(), list.scope).subscribe({
      next: updated => {
        this.isSaving.set(false);
        this.toastr.success(translate('toasts.smart-filter-changes-saved', {name: updated.saved.name}));
        list.markSaved(updated);
      },
      error: () => this.isSaving.set(false),
    });
  }

  protected openDrawer(catalogue: FieldCatalogue, startsSaving = false) {
    this.drawer = this.drawerService.open(FilterDrawerComponent, {
      position: 'end',
      panelClass: 'offcanvas-wide',
      ariaLabelledBy: 'filter-drawer-title',
    });
    this.drawer.setInput('filter', this.list().filter());
    this.drawer.setInput('catalogue', catalogue);
    this.drawer.setInput('canSwitchEntity', this.canSwitchEntity());
    this.drawer.setInput('scopes', this.list().scopes);
    this.drawer.setInput('savedFilter', this.list().savedFilter());
    this.drawer.setInput('startsSaving', startsSaving);
    this.drawer.closed.subscribe(({filter, savedFilter}: FilterDrawerResult) => this.list().apply(filter, savedFilter));
  }
}
