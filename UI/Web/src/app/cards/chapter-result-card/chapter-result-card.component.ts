import {ChangeDetectionStrategy, Component, computed, inject, input, output} from '@angular/core';
import {ChapterResultCard} from '../../_helpers/group-chapters';
import {BaseCardConfiguration} from '../../_models/card/card-configuration';
import {CardEntityFactory} from '../../_models/card/card-entity';
import {Chapter} from '../../_models/chapter';
import {StandaloneChapter} from '../../_models/standalone-chapter';
import {CardConfigFactory} from '../../_services/card-config-factory.service';
import {EntityCardComponent} from '../entity-card/entity-card.component';

/** One card of issue results: an issue, or the matching issues of one volume */
@Component({
  selector: 'app-chapter-result-card',
  imports: [EntityCardComponent],
  templateUrl: './chapter-result-card.component.html',
  styleUrl: './chapter-result-card.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChapterResultCardComponent {
  private readonly configFactory = inject(CardConfigFactory);

  card = input.required<ChapterResultCard>();
  /** Number of issues in all the results */
  maxIndex = input.required<number>();
  allowSelection = input(true);

  /** Issues whose data changed, such as their progress */
  changed = output<StandaloneChapter[]>();
  reload = output<void>();

  protected readonly isGroup = computed(() => this.card().chapters.length > 1);
  protected readonly group = computed(() => CardEntityFactory.chapterGroup(this.card().chapters));
  protected readonly chapter = computed(() => {
    const [chapter] = this.card().chapters;
    return CardEntityFactory.chapter(chapter, chapter.seriesId, chapter.libraryId, {libraryType: chapter.libraryType});
  });

  protected readonly groupConfig = computed(() => ({...this.configFactory.forChapterGroup(), allowSelection: this.allowSelection()}));
  protected readonly chapterConfig = computed<BaseCardConfiguration<Chapter>>(() =>
    ({...this.configFactory.forChapterResult(this.card().chapters[0]), allowSelection: this.allowSelection()}));

  protected updateChapter(chapter: Chapter) {
    this.changed.emit([{...this.card().chapters[0], ...chapter}]);
  }
}
