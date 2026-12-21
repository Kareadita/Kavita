import {ChangeDetectionStrategy, Component, computed, effect, input, OnInit, output, signal, untracked} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {applyEach, form, FormField, validate, validateAsync, ValidationResult} from "@angular/forms/signals";
import {ValidationErrorsComponent} from "../_components/validation-errors/validation-errors.component";
import {Observable, of} from "rxjs";
import {rxResource} from "@angular/core/rxjs-interop";
import {generateUniqueId} from "../../_helpers/random";

interface EditListFormModel {
  items: string[];
}

@Component({
  selector: 'app-edit-list',
  imports: [TranslocoDirective, FormField, ValidationErrorsComponent],
  templateUrl: './edit-list.component.html',
  styleUrl: './edit-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditListComponent implements OnInit {

  items = input.required<string[]>();
  label = input<string>('');
  /**
   * Each row's input gets the id {idPrefix}-{index}, so a host label can point at row 0
   */
  idPrefix = input<string>(generateUniqueId());
  itemValidator = input<((value: string) => ValidationResult | null) | null>(null);
  asyncItemValidator = input<((value: string) => Observable<ValidationResult> | null) | null>(null);
  messages = input<Record<string, string>>({});
  /** Only emits non-empty items */
  readonly updateItems = output<Array<string>>();

  private readonly formModel = signal<EditListFormModel>({
    items: [],
  });
  formGroup = form(this.formModel, (path) => {
    applyEach(path.items, (item) => {
      validate(item, (ctx) => this.itemValidator()?.(ctx.value()) ?? []);

      validateAsync(item, {
        params: (ctx) => {
          const value = ctx.value();
          if (!this.asyncItemValidator() || value.trim().length === 0) { return undefined; }
          return value;
        },
        debounce: 300,
        factory: (params) => rxResource({
          params,
          stream: ({params: value}) =>  this.asyncItemValidator()?.(value) ?? of(null)
        }),
        onSuccess: (result) => result,
        onError: () => []
      });
    });
  });

  hasOneItem = computed(() => {
    return this.formGroup.items().value().length === 1;
  });

  disableRemove = computed(() => {
    const items = this.formGroup.items().value();
    return (items.length === 1 && items[0] === '');
  });

  private readonly nonEmptyItems = computed(
    () => this.formGroup.items().value().filter(value => value !== null && value.trim() !== ''),
    {equal: (a, b) => a.length === b.length && a.every((v, i) => v === b[i])}
  );

  private initialized = false;

  constructor() {
    let firstRun = true;
    effect(() => {
      const items = this.nonEmptyItems();
      if (!this.initialized) return;

      if (firstRun) {
        firstRun = false;
        return;
      }

      untracked(() => this.updateItems.emit(items));
    });
  }

  ngOnInit() {
    // Don't mutate parent
    const items = [...this.items()];
    if (items.length === 0) {
      items.push('');
    }
    this.formGroup.items().value.set(items);
    this.initialized = true;
  }


  add() {
    this.formGroup.items().value.update(x => [...x, '']);
  }

  remove(index: number) {
    // If it's the last item, just clear its value
    if (this.hasOneItem()) {
      this.formGroup.items().value.set(['']);
      return;
    }

    this.formGroup.items().value.update(x => {
      x.splice(index, 1);
      return [...x];
    });
  }
}
