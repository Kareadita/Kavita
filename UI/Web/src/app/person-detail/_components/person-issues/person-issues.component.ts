import {ChangeDetectionStrategy, Component, computed, inject, untracked} from '@angular/core';
import {ActivatedRoute} from '@angular/router';
import {TranslocoDirective} from '@jsverse/transloco';
import {ChapterCardSource} from '../../../_helpers/chapter-card-source';
import {filteredList} from '../../../_helpers/filtered-list';
import {ChapterResultCard} from '../../../_helpers/group-chapters';
import {FilterEntity} from '../../../_models/metadata/v3/filter-entity';
import {Person} from '../../../_models/metadata/person';
import {FilterResultCountPipe} from '../../../_pipes/filter-result-count.pipe';
import {EVENTS} from '../../../_services/message-hub.service';
import {BulkOperationsComponent} from '../../../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../../../cards/card-detail-layout/card-detail-layout.component';
import {ChapterResultCardComponent} from '../../../cards/chapter-result-card/chapter-result-card.component';
import {FilterBarComponent} from '../../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {personScopes} from '../../_helpers/person-scopes';

const refreshEvents: string[] = [EVENTS.SeriesAdded, EVENTS.SeriesRemoved, EVENTS.VolumeRemoved, EVENTS.ChapterRemoved];

/** The Issues tab of a person's page */
@Component({
  selector: 'app-person-issues',
  imports: [TranslocoDirective, FilterBarComponent, FilterResultCountPipe, CardDetailLayoutComponent, BulkOperationsComponent, ChapterResultCardComponent,
    EmptyStateComponent],
  templateUrl: './person-issues.component.html',
  styleUrl: './person-issues.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PersonIssuesComponent {
  private readonly scopes = personScopes((inject(ActivatedRoute).snapshot.data['person'] as Person).id);

  protected readonly list = filteredList({
    entity: FilterEntity.Chapter,
    scope: this.scopes[FilterEntity.Chapter],
    siblingScopes: this.scopes,
    selectAs: 'chapterResult',
    refreshOn: message => refreshEvents.includes(message.event),
    groupsVolumes: true,
    updatesInPlace: true,
  });

  protected readonly cards = computed(() => {
    const results = this.list.source();
    // The volume groups change with a refresh, and only a new list may replace the source
    return results ? untracked(() => new ChapterCardSource(results)) : undefined;
  });

  protected trackByIdentity = (_: number, card: ChapterResultCard) => card.chapters[0].id;

  protected readonly FilterEntity = FilterEntity;
}
