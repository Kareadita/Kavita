import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  output,
  signal
} from '@angular/core';
import {RouterLink} from '@angular/router';
import {TranslocoDirective} from '@jsverse/transloco';
import {moveFocusByArrow} from '../../_helpers/arrow-focus';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {SavedFilter} from '../../_models/metadata/v3/saved-filter';
import {BreakpointService} from '../../_services/breakpoint.service';
import {FilterFieldComponent} from '../../shared/_components/filter-field/filter-field.component';
import {PromotedIconComponent} from '../../shared/_components/promoted-icon/promoted-icon.component';

const filtersBeforeSearch = 10;

/** Lives in a `.picker-menu` dropdown */
@Component({
  selector: 'app-saved-filter-menu',
  imports: [TranslocoDirective, RouterLink, FilterFieldComponent, PromotedIconComponent],
  templateUrl: './saved-filter-menu.component.html',
  styleUrl: './saved-filter-menu.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(keydown)': 'onKeydown($event)',
  },
})
export class SavedFilterMenuComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly breakpointService = inject(BreakpointService);

  filters = input.required<SavedFilter[]>();
  selectedId = input<number>();

  picked = output<SavedFilter>();
  closed = output<void>();

  protected query = signal('');
  protected readonly showsSearch = computed(() => this.filters().length > filtersBeforeSearch);
  protected readonly matches = computed(() => {
    const query = this.query().trim().toLowerCase();
    return this.filters().filter(filter => filter.name.toLowerCase().includes(query));
  });

  constructor() {
    afterNextRender(() => {
      const host = this.host.nativeElement;
      const option = host.querySelector<HTMLElement>('.option.selected') ?? host.querySelector<HTMLElement>('.option');
      // Focusing the search box on a phone opens the keyboard over the list
      const search = this.breakpointService.isMobile() ? null : host.querySelector('input');
      option?.scrollIntoView({block: 'nearest'});
      (search ?? option)?.focus();
    });
  }

  protected onKeydown(event: KeyboardEvent) {
    if (event.key === 'Enter' && (event.target as HTMLElement).matches('input') && this.matches().length > 0) {
      event.preventDefault();
      this.picked.emit(this.matches()[0]);
      return;
    }

    moveFocusByArrow(event, this.host.nativeElement, '.option');
  }

  protected readonly FilterEntity = FilterEntity;
}
