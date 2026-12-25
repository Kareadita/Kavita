import {ChangeDetectionStrategy, Component, computed, DestroyRef, inject, input, output} from '@angular/core';
import {toSignal} from '@angular/core/rxjs-interop';
import {TranslocoDirective} from '@jsverse/transloco';
import {EMPTY} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {countRules} from '../../_helpers/filter-tree';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {Filter, FilterSort} from '../../_models/metadata/v3/filter';
import {DrawerService, TypedOffcanvasRef} from '../../_services/drawer.service';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {FilterDrawerComponent} from '../filter-drawer/filter-drawer.component';
import {FilterSortComponent} from '../filter-sort/filter-sort.component';

/** The sort and the Filter button of a page. The page owns the filter and loads the results */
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

  filter = input.required<Filter>();
  /** Offers to switch between series and issues. The page then gets a filter for the other entity */
  canSwitchEntity = input(false);

  changed = output<Filter>();

  // The error interceptor has already shown the reason
  protected readonly catalogue = toSignal(this.filterService.getCatalogue().pipe(catchError(() => EMPTY)));
  protected readonly ruleCount = computed(() => countRules(this.filter().root));

  private drawer: TypedOffcanvasRef<FilterDrawerComponent> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.drawer?.dismiss());
  }

  protected changeSort(sort: FilterSort) {
    this.changed.emit({...this.filter(), sort});
  }

  protected openDrawer(catalogue: FieldCatalogue) {
    this.drawer = this.drawerService.open(FilterDrawerComponent, {
      position: 'end',
      panelClass: 'offcanvas-wide',
      ariaLabelledBy: 'filter-drawer-title',
    });
    this.drawer.setInput('filter', this.filter());
    this.drawer.setInput('catalogue', catalogue);
    this.drawer.setInput('canSwitchEntity', this.canSwitchEntity());
    this.drawer.closed.subscribe((filter: Filter) => this.changed.emit(filter));
  }
}
