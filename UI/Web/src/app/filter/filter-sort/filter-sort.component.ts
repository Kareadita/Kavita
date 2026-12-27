import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {FilterSort} from '../../_models/metadata/v3/filter';

@Component({
  selector: 'app-filter-sort',
  imports: [TranslocoDirective],
  templateUrl: './filter-sort.component.html',
  styleUrl: './filter-sort.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterSortComponent {
  sort = input.required<FilterSort>();
  options = input.required<{value: string, label: string}[]>();

  changed = output<FilterSort>();

  protected changeField(event: Event) {
    this.changed.emit({...this.sort(), field: (event.target as HTMLSelectElement).value});
  }

  protected flipDirection() {
    this.changed.emit({...this.sort(), isAscending: !this.sort().isAscending});
  }
}
