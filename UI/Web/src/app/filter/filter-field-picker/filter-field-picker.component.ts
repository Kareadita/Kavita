import {NgTemplateOutlet} from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  linkedSignal,
  output,
  signal
} from '@angular/core';
import {translateSignal, TranslocoDirective} from '@jsverse/transloco';
import {moveFocusByArrow} from '../../_helpers/arrow-focus';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {FieldDefinition, FilterFieldCategory} from '../../_models/metadata/v3/field-definition';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {BreakpointService} from '../../_services/breakpoint.service';
import {FilterFieldComponent} from '../../shared/_components/filter-field/filter-field.component';

/** Lives in a `.picker-menu` dropdown. Fields are split by category, unless the entity has only one */
@Component({
  selector: 'app-filter-field-picker',
  imports: [NgTemplateOutlet, TranslocoDirective, FilterFieldComponent],
  templateUrl: './filter-field-picker.component.html',
  styleUrl: './filter-field-picker.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(keydown)': 'onKeydown($event)',
  },
})
export class FilterFieldPickerComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly breakpointService = inject(BreakpointService);

  catalogue = input.required<FieldCatalogue>();
  entity = input.required<FilterEntity>();
  /** Key of the rule's current field, when changing one */
  selected = input<string>();

  picked = output<FieldDefinition>();
  closed = output<void>();

  private readonly seriesLabel = translateSignal('filter-field-picker.series');

  protected query = signal('');
  /** On a phone the categories and their fields do not fit side by side */
  protected showsFields = linkedSignal(() => this.selected() !== undefined);

  protected readonly categories = computed<FieldCategory[]>(() => {
    const {categories, entities} = this.catalogue();
    const getFields = (entity: FilterEntity) => entities.find(e => e.value === entity)?.fields ?? [];
    const fields = getFields(this.entity());

    const own: FieldCategory[] = categories
      .map(category => ({...category, fields: fields.filter(field => field.category === category.value)}))
      .filter(category => category.fields.length > 0);
    if (this.entity() !== FilterEntity.Chapter) return own;

    return [...own, {
      value: FilterEntity.Series,
      label: this.seriesLabel(),
      fields: [...getFields(FilterEntity.Series)].sort((a, b) => a.label.localeCompare(b.label)),
    }];
  });

  protected activeCategory = linkedSignal(() => {
    const categories = this.categories();
    return categories.find(category => category.fields.some(field => field.key === this.selected())) ?? categories[0];
  });

  protected readonly matches = computed(() => {
    const query = this.query().trim().toLowerCase();
    if (!query) return [];

    const labelMatches = (field: FieldDefinition) => field.label.toLowerCase().includes(query);
    return this.categories()
      .flatMap(category => category.fields
        .filter(field => labelMatches(field) || category.label.toLowerCase().includes(query))
        .map(field => ({field, category: category.label})))
      .sort((a, b) => Number(labelMatches(b.field)) - Number(labelMatches(a.field)));
  });

  constructor() {
    afterNextRender(() => {
      const host = this.host.nativeElement;
      // Focusing the search box on a phone opens the keyboard over the list
      if (this.breakpointService.isMobile()) {
        host.querySelector<HTMLElement>('.option')?.focus();
      } else {
        host.querySelector('input')?.focus();
      }
      host.querySelector('.category.selected')?.scrollIntoView({block: 'nearest'});
    });
  }

  protected openCategory(category: FieldCategory) {
    this.activeCategory.set(category);
    this.showsFields.set(true);
  }

  protected onKeydown(event: KeyboardEvent) {
    const target = event.target as HTMLElement;

    if (event.key === 'Enter' && target.matches('input') && this.matches().length > 0) {
      event.preventDefault();
      this.picked.emit(this.matches()[0].field);
      return;
    }

    const isInColumns = target.closest('.categories, .fields') !== null;
    if (isInColumns && (event.key === 'ArrowRight' || event.key === 'ArrowLeft')) {
      event.preventDefault();
      this.host.nativeElement.querySelector<HTMLElement>(event.key === 'ArrowRight' ? '.fields .option' : '.category.selected')?.focus();
      return;
    }

    moveFocusByArrow(event, target.closest<HTMLElement>('.categories, .fields') ?? this.host.nativeElement, '.option');
  }

  protected readonly FilterFieldCategory = FilterFieldCategory;
}

interface FieldCategory {
  /** `series` holds every series field of an issue filter */
  value: FilterFieldCategory | FilterEntity.Series;
  label: string;
  fields: FieldDefinition[];
}
