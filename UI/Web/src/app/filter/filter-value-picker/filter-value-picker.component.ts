import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  input,
  OnInit,
  output,
  signal
} from '@angular/core';
import {takeUntilDestroyed, toObservable} from '@angular/core/rxjs-interop';
import {TranslocoDirective} from '@jsverse/transloco';
import {debounce, distinctUntilChanged, EMPTY, exhaustMap, map, startWith, Subject, switchMap, tap, timer} from 'rxjs';
import {catchError} from 'rxjs/operators';
import {moveFocusByArrow} from '../../_helpers/arrow-focus';
import {generateUniqueId} from '../../_helpers/random';
import {FieldDefinition, FilterOptionSource} from '../../_models/metadata/v3/field-definition';
import {FilterOption} from '../../_models/metadata/v3/filter-option';
import {BreakpointService} from '../../_services/breakpoint.service';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {FilterFieldComponent} from '../../shared/_components/filter-field/filter-field.component';

const pageSize = 50;
const searchDebounceMs = 250;
/** Fewer fixed options than this fit without a search box */
const inlineOptionsBeforeSearch = 10;

/** Lives in a `.picker-menu` dropdown */
@Component({
  selector: 'app-filter-value-picker',
  imports: [TranslocoDirective, FilterFieldComponent],
  templateUrl: './filter-value-picker.component.html',
  styleUrl: './filter-value-picker.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(keydown)': 'onKeydown($event)',
  },
})
export class FilterValuePickerComponent implements OnInit {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly filterService = inject(FilterV3Service);
  protected readonly breakpointService = inject(BreakpointService);

  field = input.required<FieldDefinition>();
  values = input.required<string[]>();
  /** Names of the chosen values. Null for a value that is gone or hidden from this user */
  labels = input.required<ReadonlyMap<string, string | null>>();
  isSingle = input(false);

  toggled = output<FilterOption>();
  closed = output<void>();

  protected readonly groupName = generateUniqueId();
  protected query = signal('');
  protected loaded = signal<FilterOption[]>([]);
  protected hasMore = signal(false);
  protected isLoading = signal(false);
  private readonly loadMore$ = new Subject<void>();

  /** The values that were chosen on opening come first, and stay there when unchecked */
  private pinnedValues: string[] = [];

  protected readonly isSearched = computed(() => this.field().options.source === FilterOptionSource.Search);
  protected readonly showsSearch = computed(() => this.isSearched() || this.field().options.values.length > inlineOptionsBeforeSearch);

  protected readonly options = computed<PickerOption[]>(() => {
    const query = this.query().trim().toLowerCase();

    if (!this.isSearched()) {
      return this.field().options.values.filter(option => option.label.toLowerCase().includes(query));
    }
    if (query) return this.loaded();

    const pinned = this.pinnedValues.map(value => ({value, label: this.labels().get(value) ?? null}));
    return [...pinned, ...this.loaded().filter(option => !this.pinnedValues.includes(option.value))];
  });

  constructor() {
    afterNextRender(() => {
      const target = this.showsSearch() && !this.breakpointService.isMobile() ? 'input[type=text]' : '.option input, .btn';
      this.host.nativeElement.querySelector<HTMLElement>(target)?.focus();
    });

    toObservable(this.query).pipe(
      map(query => query.trim()),
      distinctUntilChanged(),
      debounce(query => timer(query === '' ? 0 : searchDebounceMs)),
      switchMap(query => this.loadPages(query)),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe();
  }

  ngOnInit() {
    this.pinnedValues = this.values();
  }

  protected loadMore() {
    this.loadMore$.next();
  }

  protected toggle(option: PickerOption) {
    this.toggled.emit({value: option.value, label: option.label ?? ''});
  }

  protected onKeydown(event: KeyboardEvent) {
    if (event.key === 'Enter' && (event.target as HTMLElement).matches('.option input')) {
      event.preventDefault();
      (event.target as HTMLElement).click();
      return;
    }

    moveFocusByArrow(event, this.host.nativeElement, '.option input');
  }

  private focusOption(index: number) {
    afterNextRender(() => {
      this.host.nativeElement.querySelectorAll<HTMLElement>('.option input')[index]?.focus();
    }, {injector: this.injector});
  }

  private loadPages(query: string) {
    if (!this.isSearched()) return EMPTY;

    return this.loadMore$.pipe(
      startWith(undefined),
      exhaustMap((_, index) => {
        this.isLoading.set(true);
        const request = {field: this.field().key, query: query || undefined, pageNumber: index + 1, pageSize};

        return this.filterService.getOptions(request).pipe(
          tap(page => {
            const shownBefore = this.options().length;
            this.loaded.update(loaded => index === 0 ? page.result : [...loaded, ...page.result]);
            this.hasMore.set(page.pagination.currentPage < page.pagination.totalPages);
            this.isLoading.set(false);
            if (index > 0) {
              this.focusOption(shownBefore);
            }
          }),
          catchError(() => {
            this.isLoading.set(false);
            return EMPTY;
          }),
        );
      }),
    );
  }
}

interface PickerOption {
  value: string;
  label: string | null;
}
