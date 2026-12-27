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
  signal,
  viewChild
} from '@angular/core';
import {toSignal} from '@angular/core/rxjs-interop';
import {RouterLink} from '@angular/router';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {ToastrService} from '@openng/ngx-toastr';
import {concat, forkJoin, Observable, of, switchMap} from 'rxjs';
import {catchError, endWith, ignoreElements, map} from 'rxjs/operators';
import {Filter} from '../../_models/metadata/v3/filter';
import {SavedFilter} from '../../_models/metadata/v3/saved-filter';
import {DashboardService} from '../../_services/dashboard.service';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {NavService} from '../../_services/nav.service';

/** Names a filter, saves it, and puts it on the dashboard and the side nav */
@Component({
  selector: 'app-filter-save-form',
  imports: [TranslocoDirective, RouterLink],
  templateUrl: './filter-save-form.component.html',
  styleUrl: './filter-save-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterSaveFormComponent {
  private readonly filterService = inject(FilterV3Service);
  private readonly dashboardService = inject(DashboardService);
  private readonly navService = inject(NavService);
  private readonly toastr = inject(ToastrService);

  /** What gets saved, without rules that cannot be used */
  filter = input.required<Filter>();
  suggestedName = input('');
  savedFilters = input.required<SavedFilter[]>();

  saved = output<SavedFilter>();
  cancelled = output<void>();

  private readonly nameInput = viewChild.required<ElementRef<HTMLInputElement>>('nameInput');

  protected name = linkedSignal(() => this.suggestedName());
  protected readonly trimmedName = computed(() => this.name().trim());
  /** The server replaces the user's own filter with the same name, and does not look at letter case */
  protected readonly replaced = computed(() => {
    const name = this.trimmedName().toLowerCase();
    return this.savedFilters().find(saved => this.filterService.isOwn(saved) && saved.name.toLowerCase() === name);
  });

  private readonly pins = toSignal(forkJoin({
    dashboard: this.dashboardService.getDashboardStreams(false),
    sideNav: this.navService.getSideNavStreams(false),
  }).pipe(
    map(({dashboard, sideNav}) => ({
      dashboard: new Set(dashboard.map(stream => stream.smartFilterId)),
      sideNav: new Set(sideNav.map(stream => stream.smartFilterId)),
    })),
    catchError(() => of(noPins)),
  ), {initialValue: noPins});
  protected readonly isOnDashboard = computed(() => this.isPinned(this.pins().dashboard));
  protected readonly isInSideNav = computed(() => this.isPinned(this.pins().sideNav));

  protected addsToDashboard = signal(true);
  protected addsToSideNav = signal(false);
  protected isSaving = signal(false);

  constructor() {
    afterNextRender(() => {
      this.nameInput().nativeElement.focus();
      this.nameInput().nativeElement.select();
    });
  }

  protected save(event: Event) {
    event.preventDefault();
    if (!this.trimmedName() || this.isSaving()) return;

    const addsToDashboard = this.addsToDashboard() && !this.isOnDashboard();
    const addsToSideNav = this.addsToSideNav() && !this.isInSideNav();

    this.isSaving.set(true);
    this.filterService.save({...this.filter(), name: this.replaced()?.name ?? this.trimmedName()}).pipe(
      switchMap(saved => this.pin(saved, addsToDashboard, addsToSideNav)),
    ).subscribe({
      next: saved => {
        this.toastr.success(translate('toasts.smart-filter-saved', {name: saved.name}));
        this.saved.emit(saved);
      },
      error: () => this.isSaving.set(false),
    });
  }

  protected cancel(event?: Event) {
    // Escape would close the whole drawer
    event?.stopPropagation();
    this.cancelled.emit();
  }

  private isPinned(filterIds: Set<number>) {
    const replaced = this.replaced();
    return replaced !== undefined && filterIds.has(replaced.id);
  }

  /** One after the other, because both write to the same user */
  private pin(saved: SavedFilter, addsToDashboard: boolean, addsToSideNav: boolean): Observable<SavedFilter> {
    const requests: Observable<unknown>[] = [];
    if (addsToDashboard) {
      requests.push(this.dashboardService.createDashboardStream(saved.id, true).pipe(
        catchError(() => of(this.toastr.error(translate('toasts.smart-filter-dashboard-failed', {name: saved.name}))))));
    }
    if (addsToSideNav) {
      requests.push(this.navService.createSideNavStream(saved.id, true).pipe(
        catchError(() => of(this.toastr.error(translate('toasts.smart-filter-side-nav-failed', {name: saved.name}))))));
    }

    return concat(...requests).pipe(ignoreElements(), endWith(saved));
  }
}

const noPins = {dashboard: new Set<number>(), sideNav: new Set<number>()};
