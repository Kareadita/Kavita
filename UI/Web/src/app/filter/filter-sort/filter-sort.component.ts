import {ChangeDetectionStrategy, Component, computed, input, output} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {getSort} from '../../_helpers/filter-tree';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {Filter, FilterSort} from '../../_models/metadata/v3/filter';

@Component({
  selector: 'app-filter-sort',
  imports: [TranslocoDirective],
  templateUrl: './filter-sort.component.html',
  styleUrl: './filter-sort.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterSortComponent {
  filter = input.required<Filter>();
  catalogue = input.required<FieldCatalogue>();

  changed = output<FilterSort>();

  protected readonly sort = computed(() => getSort(this.filter()));
  protected readonly sorts = computed(() => this.catalogue().entities.find(e => e.value === this.filter().entity)?.sorts ?? []);

  protected changeField(event: Event) {
    this.changed.emit({...this.sort(), field: (event.target as HTMLSelectElement).value});
  }

  protected flipDirection() {
    this.changed.emit({...this.sort(), isAscending: !this.sort().isAscending});
  }
}
