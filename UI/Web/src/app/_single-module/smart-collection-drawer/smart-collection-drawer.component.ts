import {ChangeDetectionStrategy, Component, computed, inject, input} from '@angular/core';
import {toObservable, toSignal} from '@angular/core/rxjs-interop';
import {EMPTY, Observable, switchMap} from 'rxjs';
import {catchError, map} from 'rxjs/operators';
import {createFilter, createRule} from '../../_helpers/filter-tree';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../../_models/metadata/v3/filter-rule';
import {SeriesFieldKey} from '../../_models/metadata/v3/series-field-key';
import {FilterV3Service} from '../../_services/filter-v3.service';
import {NgbActiveOffcanvas} from "@ng-bootstrap/ng-bootstrap";
import {UserCollection} from "../../_models/collection-tag";
import {DecimalPipe} from "@angular/common";
import {TranslocoDirective} from "@jsverse/transloco";
import {Series} from "../../_models/series";
import {SafeHtmlPipe} from "../../_pipes/safe-html.pipe";
import {RouterLink} from "@angular/router";
import {DefaultDatePipe} from "../../_pipes/default-date.pipe";
import {UtcToLocalTimePipe} from "../../_pipes/utc-to-local-time.pipe";
import {SettingItemComponent} from "../../settings/_components/setting-item/setting-item.component";
import {
  DrawerSizeKey,
  OffCanvasResizeComponent,
  ResizeMode
} from "../../shared/_components/off-canvas-resize/off-canvas-resize.component";
import {BreakpointService} from "../../_services/breakpoint.service";

@Component({
  selector: 'app-smart-collection-drawer',
  imports: [
    TranslocoDirective,
    SafeHtmlPipe,
    RouterLink,
    DefaultDatePipe,
    UtcToLocalTimePipe,
    SettingItemComponent,
    DecimalPipe,
    OffCanvasResizeComponent
  ],
  templateUrl: './smart-collection-drawer.component.html',
  styleUrl: './smart-collection-drawer.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SmartCollectionDrawerComponent {
  private readonly activeOffcanvas = inject(NgbActiveOffcanvas);
  private readonly filterService = inject(FilterV3Service);
  protected readonly breakpointService = inject(BreakpointService);

  collection = input.required<UserCollection>();

  private readonly collectionId = computed(() => this.collection().id);
  /** Every matched series, whatever the page behind has loaded or filtered. Undefined while loading */
  protected readonly series = toSignal(toObservable(this.collectionId).pipe(switchMap(id => this.loadSeries(id))));

  close() {
    this.activeOffcanvas.close();
  }

  private loadSeries(collectionId: number): Observable<Series[]> {
    const scope = [createRule(SeriesFieldKey.CollectionTags, FilterRuleComparison.Contains, `${collectionId}`)];
    const filter = {...createFilter(FilterEntity.Series), collapseSeriesRelationships: false};

    return this.filterService.getPage({scope, filter}).pipe(
      map(page => page.result),
      // The error interceptor has already shown the reason
      catchError(() => EMPTY),
    );
  }

  protected readonly ResizeMode = ResizeMode;
  protected readonly DrawerSizeKey = DrawerSizeKey;
  protected readonly window = window;
}
