import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {takeUntilDestroyed, toObservable} from '@angular/core/rxjs-interop';
import {TranslocoDirective} from '@jsverse/transloco';
import {filter, skip} from 'rxjs/operators';
import {createRule} from '../_helpers/filter-tree';
import {filteredList} from '../_helpers/filtered-list';
import {Action} from '../_models/actionables/action';
import {ActionItem} from '../_models/actionables/action-item';
import {AnnotationUpdateEvent} from '../_models/events/annotation-update-event';
import {AnnotationFieldKey} from '../_models/metadata/v3/annotation-field-key';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../_models/metadata/v3/filter-rule';
import {FilterSortKey} from '../_models/metadata/v3/filter-sort-key';
import {User} from '../_models/user/user';
import {FilterResultCountPipe} from '../_pipes/filter-result-count.pipe';
import {AccountService} from '../_services/account.service';
import {AnnotationService} from '../_services/annotation.service';
import {EVENTS, MessageHubService} from '../_services/message-hub.service';
import {
  AnnotationCardComponent
} from '../book-reader/_components/_annotations/annotation-card/annotation-card.component';
import {Annotation} from '../book-reader/_models/annotations/annotation';
import {BulkOperationsComponent} from '../cards/bulk-operations/bulk-operations.component';
import {BulkSelectionService} from '../cards/bulk-selection.service';
import {CardDetailLayoutComponent} from '../cards/card-detail-layout/card-detail-layout.component';
import {FilterBarComponent} from '../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../shared/_components/empty-state/empty-state.component';
import {
  SideNavCompanionBarComponent
} from '../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';

@Component({
  selector: 'app-all-annotations',
  imports: [SideNavCompanionBarComponent, FilterBarComponent, TranslocoDirective, CardDetailLayoutComponent, AnnotationCardComponent,
    BulkOperationsComponent, EmptyStateComponent, FilterResultCountPipe],
  templateUrl: './all-annotations.component.html',
  styleUrl: './all-annotations.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AllAnnotationsComponent {
  private readonly annotationsService = inject(AnnotationService);
  protected readonly accountService = inject(AccountService);
  protected readonly bulkSelectionService = inject(BulkSelectionService);

  protected readonly list = filteredList({
    entity: FilterEntity.Annotation,
    defaultRules: [createRule(AnnotationFieldKey.Owner, FilterRuleComparison.Contains, `${this.accountService.currentUser()!.id}`)],
    defaultSort: {field: FilterSortKey.AnnotationCreated, isAscending: false},
    selectAs: 'annotations',
    updatesInPlace: true,
  });

  protected readonly FilterEntity = FilterEntity;

  constructor() {
    this.bulkSelectionService.registerShouldRender(this.shouldRender);

    // The first value is an event from before this page opened
    toObservable(this.annotationsService.events).pipe(
      skip(1),
      filter(event => event?.type === 'delete'),
      takeUntilDestroyed(),
    ).subscribe(() => this.list.refresh());

    inject(MessageHubService).messages$.pipe(
      filter(message => message.event === EVENTS.AnnotationUpdate),
      takeUntilDestroyed(),
    ).subscribe(message => this.list.update([(message.payload as AnnotationUpdateEvent).annotation]));
  }

  protected trackByIdentity = (_: number, item: Annotation) => `${item.id}`;

  protected exportFilter() {
    this.annotationsService.exportFilter({scope: this.list.scope, filter: this.list.filter()}).subscribe();
  }

  private readonly shouldRender = (action: ActionItem<Annotation>, _: Annotation, user: User) => {
    if (action.action !== Action.Delete) return true;

    return this.bulkSelectionService.getSelectedCardsForSource('annotations')
      .every(slot => this.list.source()?.itemAt(Number(slot))?.ownerUsername === user.username);
  }
}
