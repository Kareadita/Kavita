import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  linkedSignal,
  output,
  viewChild
} from '@angular/core';
import {takeUntilDestroyed, toObservable} from '@angular/core/rxjs-interop';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbDropdown, NgbDropdownItem, NgbDropdownMenu, NgbDropdownToggle} from '@ng-bootstrap/ng-bootstrap';
import {EMPTY, filter, mergeMap} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {getListValues, getUsableFields, isComplete, needsValue, sharesLabelWithIssueField, takesManyValues} from '../../_helpers/filter-tree';
import {generateUniqueId} from '../../_helpers/random';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {FieldDefinition, FilterOptionSource, FilterValueType} from '../../_models/metadata/v3/field-definition';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterOption} from '../../_models/metadata/v3/filter-option';
import {FilterRule, FilterRuleComparison} from '../../_models/metadata/v3/filter-rule';
import {BreakpointService} from '../../_services/breakpoint.service';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {filterDropdownConfig} from '../filter-dropdown-config';
import {FilterFieldPickerComponent} from '../filter-field-picker/filter-field-picker.component';
import {FilterValuePickerComponent} from '../filter-value-picker/filter-value-picker.component';

enum RuleControl {
  List = 'list',
  Choice = 'choice',
  Text = 'text',
  Number = 'number',
  Date = 'date',
  FileSize = 'fileSize',
}

const controls: Record<FilterValueType, RuleControl> = {
  [FilterValueType.Text]: RuleControl.Text,
  [FilterValueType.Number]: RuleControl.Number,
  [FilterValueType.Year]: RuleControl.Number,
  [FilterValueType.Days]: RuleControl.Number,
  [FilterValueType.Date]: RuleControl.Date,
  [FilterValueType.Boolean]: RuleControl.Choice,
  [FilterValueType.FileSize]: RuleControl.FileSize,
  [FilterValueType.IdList]: RuleControl.List,
  [FilterValueType.EnumList]: RuleControl.List,
  [FilterValueType.TextList]: RuleControl.List,
  [FilterValueType.FieldList]: RuleControl.List,
};

const relativeComparisons: FilterRuleComparison[] = [FilterRuleComparison.IsInLast, FilterRuleComparison.IsNotInLast];
const defaultSizeUnit = 'MB';
const maxShownNames = 5;

@Component({
  selector: 'app-filter-rule',
  imports: [TranslocoDirective, NgbDropdown, NgbDropdownToggle, NgbDropdownMenu, NgbDropdownItem, FilterFieldPickerComponent,
    FilterValuePickerComponent],
  providers: [filterDropdownConfig],
  templateUrl: './filter-rule.component.html',
  styleUrl: './filter-rule.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterRuleComponent {
  private readonly injector = inject(Injector);
  private readonly filterService = inject(FilterV3Service);
  protected readonly breakpointService = inject(BreakpointService);

  rule = input.required<FilterRule>();
  catalogue = input.required<FieldCatalogue>();
  entity = input.required<FilterEntity>();
  canGroup = input(true);
  /** Set on a rule the user just added, so they can go straight on to its value */
  autoFocus = input(false);

  changed = output<FilterRule>();
  duplicated = output<void>();
  grouped = output<void>();
  removed = output<void>();

  private readonly valueControl = viewChild<ElementRef<HTMLElement>>('valueControl');
  private readonly valueDropdown = viewChild('valueDropdown', {read: NgbDropdown});
  private readonly typedInput = viewChild<ElementRef<HTMLInputElement>>('typedInput');

  protected readonly unitId = generateUniqueId();
  protected readonly sizeUnits = ['B', 'KB', 'MB', 'GB', 'TB'];

  /** Missing when the field is gone, or only for admins */
  protected readonly field = computed(() => getUsableFields(this.catalogue(), this.entity()).get(this.rule().field));
  /** An issue field in a series filter, left behind by a switch */
  protected readonly issueOnlyField = computed(() => this.field() ? undefined : getUsableFields(this.catalogue(), FilterEntity.Chapter).get(this.rule().field));
  protected readonly needsSeriesLabel = computed(() => {
    const field = this.field();
    return this.entity() === FilterEntity.Chapter && !!field && sharesLabelWithIssueField(this.catalogue(), field);
  });
  protected readonly control = computed(() => {
    const field = this.field();
    if (field?.valueType === FilterValueType.Date && this.isRelative()) return RuleControl.Number;
    return field && controls[field.valueType];
  });
  protected readonly needsValue = computed(() => needsValue(this.rule().comparison));
  protected readonly isComplete = computed(() => isComplete(this.rule()));
  protected readonly takesManyValues = computed(() => takesManyValues(this.rule().comparison));

  /** The value is a number of years or days, not a year or a date */
  protected readonly isRelative = computed(() => relativeComparisons.includes(this.rule().comparison));

  protected readonly listValues = computed(() => this.control() === RuleControl.List ? getListValues(this.rule()) : []);
  /** Names of values seen so far. Null for a value the server gave no name for: it is gone, or hidden from this user */
  protected labels = linkedSignal<string | undefined, ReadonlyMap<string, string | null>>({
    source: () => this.field()?.key,
    computation: () => new Map(this.field()?.options.values.map(option => [option.value, option.label])),
  });
  protected readonly chosenLabels = computed(() => this.listValues()
    .map(value => this.labels().get(value))
    .filter(label => typeof label === 'string'));
  protected readonly shownLabels = computed(() => this.chosenLabels().slice(0, maxShownNames));
  protected readonly unavailableCount = computed(() => this.listValues().filter(value => this.labels().get(value) === null).length);
  private readonly unnamedValues = computed(() => this.listValues().filter(value => !this.labels().has(value)),
    {equal: (a, b) => a.join() === b.join()});
  protected readonly isNaming = computed(() => this.unnamedValues().length > 0);

  protected readonly sizeAmount = computed(() => this.rule().value.match(/^[\d.]+/)?.[0] ?? '');
  /** Kept while the amount is empty, when the rule itself holds nothing */
  protected sizeUnit = linkedSignal<string, string>({
    source: () => this.rule().value,
    computation: (value, previous) => value.match(/[a-z]+$/i)?.[0].toUpperCase() ?? previous?.value ?? defaultSizeUnit,
  });

  constructor() {
    toObservable(this.unnamedValues).pipe(
      filter(values => values.length > 0),
      mergeMap(values => this.loadLabels(values)),
      takeUntilDestroyed(),
    ).subscribe();

    // While typing, the input can hold text that has no value yet, such as "3." on the way to 3.5. Writing the value back would erase it
    effect(() => {
      const value = this.control() === RuleControl.FileSize ? this.sizeAmount() : this.rule().value;
      const element = this.typedInput()?.nativeElement;
      if (element && element !== document.activeElement) {
        element.value = value;
      }
    });

    afterNextRender(() => {
      if (this.autoFocus()) {
        this.focusValue();
      }
    });
  }

  protected pickField(field: FieldDefinition, dropdown: NgbDropdown) {
    dropdown.close();

    const rule = this.rule();
    const previous = this.field();
    const isOffered = field.comparisons.some(c => c.value === rule.comparison);
    const comparison = isOffered ? rule.comparison : field.comparisons[0].value;
    const keepsValue = previous?.key === field.key
      || (previous?.valueType === field.valueType && field.options.source === FilterOptionSource.None
        && relativeComparisons.includes(comparison) === this.isRelative());

    this.changed.emit({
      ...rule,
      field: field.key,
      comparison,
      value: keepsValue ? rule.value : getInitialValue(field),
    });
    afterNextRender(() => this.focusValue(), {injector: this.injector});
  }

  protected changeComparison(event: Event) {
    const comparison = (event.target as HTMLSelectElement).value as FilterRuleComparison;
    const rule = this.rule();
    let value = rule.value;

    if (this.control() === RuleControl.List && needsValue(comparison) && !takesManyValues(comparison)) {
      value = this.listValues()[0] ?? '';
    }
    // 2004 is a year, but "in the last 2004 years" is not what anyone meant
    if (relativeComparisons.includes(comparison) !== this.isRelative()) {
      value = '';
    }

    this.changed.emit({...rule, comparison, value});
  }

  protected changeValue(value: string) {
    this.changed.emit({...this.rule(), value});
  }

  protected typeNumber(event: Event) {
    const input = event.target as HTMLInputElement;
    if (input.validity.badInput) return;

    // The server reads these as whole numbers
    const isWhole = this.field()?.valueType !== FilterValueType.Number;
    this.changeValue(isWhole ? input.value.split('.')[0] : input.value);
  }

  protected typeSize(event: Event) {
    const input = event.target as HTMLInputElement;
    if (input.validity.badInput) return;

    this.changeSize(input.value, this.sizeUnit());
  }

  protected changeSizeUnit(event: Event) {
    const unit = (event.target as HTMLSelectElement).value;
    this.sizeUnit.set(unit);
    this.changeSize(this.sizeAmount(), unit);
  }

  protected toggleValue(option: FilterOption, dropdown: NgbDropdown) {
    if (!this.labels().has(option.value)) {
      this.labels.update(labels => new Map(labels).set(option.value, option.label));
    }

    const values = this.listValues();
    if (values.includes(option.value)) {
      this.changeValue(values.filter(value => value !== option.value).join());
      return;
    }

    this.changeValue(this.takesManyValues() ? [...values, option.value].join() : option.value);
    if (!this.takesManyValues()) {
      this.closeValues(dropdown);
    }
  }

  protected closeValues(dropdown: NgbDropdown) {
    dropdown.close();
    this.valueControl()?.nativeElement.focus();
  }

  private changeSize(amount: string, unit: string) {
    this.changeValue(amount === '' ? '' : `${amount} ${unit}`);
  }

  private focusValue() {
    const dropdown = this.valueDropdown();
    if (dropdown && this.listValues().length === 0) {
      dropdown.open();
      return;
    }

    (this.valueControl() ?? this.typedInput())?.nativeElement.focus();
  }

  private loadLabels(ids: string[]) {
    const field = this.rule().field;

    return this.filterService.getOptions({field, ids}).pipe(
      // The error interceptor has already shown the reason
      catchError(() => EMPTY),
      filter(() => this.rule().field === field),
      mergeMap(page => {
        const names = new Map(page.result.map(option => [option.value, option.label]));
        this.labels.update(labels => new Map([...labels, ...ids.map(id => [id, names.get(id) ?? null] as const)]));
        return EMPTY;
      }),
    );
  }

  protected readonly RuleControl = RuleControl;
  protected readonly FilterValueType = FilterValueType;
}

export function getInitialValue(field: FieldDefinition): string {
  return field.valueType === FilterValueType.Boolean ? field.options.values[0].value : '';
}
