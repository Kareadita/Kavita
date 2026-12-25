import {ChangeDetectionStrategy, Component, computed, effect, inject, untracked} from '@angular/core';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {ChapterCardSource} from '../../_helpers/chapter-card-source';
import {filteredList} from '../../_helpers/filtered-list';
import {ChapterResultCard} from '../../_helpers/group-chapters';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterResultCountPipe} from '../../_pipes/filter-result-count.pipe';
import {KavitaTitleStrategy} from '../../_services/kavita-title.strategy';
import {EVENTS} from '../../_services/message-hub.service';
import {BulkOperationsComponent} from '../../cards/bulk-operations/bulk-operations.component';
import {CardDetailLayoutComponent} from '../../cards/card-detail-layout/card-detail-layout.component';
import {ChapterResultCardComponent} from '../../cards/chapter-result-card/chapter-result-card.component';
import {FilterBarComponent} from '../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../shared/_components/empty-state/empty-state.component';
import {
  SideNavCompanionBarComponent
} from '../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';

const refreshEvents: string[] = [EVENTS.SeriesAdded, EVENTS.SeriesRemoved, EVENTS.VolumeRemoved, EVENTS.ChapterRemoved];

@Component({
  selector: 'app-browse-issues',
  imports: [TranslocoDirective, SideNavCompanionBarComponent, FilterBarComponent, CardDetailLayoutComponent, BulkOperationsComponent,
    ChapterResultCardComponent, EmptyStateComponent, FilterResultCountPipe],
  templateUrl: './browse-issues.component.html',
  styleUrl: './browse-issues.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BrowseIssuesComponent {
  private readonly kavitaTitleStrategy = inject(KavitaTitleStrategy);

  protected readonly list = filteredList({
    entity: FilterEntity.Chapter,
    selectAs: 'chapterResult',
    refreshOn: message => refreshEvents.includes(message.event),
    loadsFromTop: true,
    updatesInPlace: true,
  });

  protected readonly cards = computed(() => {
    const results = this.list.source();
    // The cards change with every page, and only a new list may replace the source
    return results ? untracked(() => new ChapterCardSource(results)) : undefined;
  });
  protected readonly title = computed(() => this.list.linkTitle() || this.list.filter().name || translate('browse-issues.title'));

  constructor() {
    effect(() => {
      const title = this.title();
      untracked(() => this.kavitaTitleStrategy.setFormattedTitle(title));
    });

    // A page can add no card at all when one long volume fills it, and then the grid has no reason to ask for the next
    effect(() => {
      const cards = this.cards();
      this.list.source()?.loadedFromTop();
      untracked(() => cards?.loadWanted());
    });
  }

  protected trackByIdentity = (_: number, card: ChapterResultCard) => card.chapters[0].id;

  protected readonly FilterEntity = FilterEntity;
}
