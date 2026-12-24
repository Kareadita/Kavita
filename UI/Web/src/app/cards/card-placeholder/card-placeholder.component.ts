import {ChangeDetectionStrategy, Component, input} from '@angular/core';

/** Stands in for a card that is still loading. The card's own stylesheet keeps the two the same size */
@Component({
  selector: 'app-card-placeholder',
  templateUrl: './card-placeholder.component.html',
  styleUrls: ['../entity-card/entity-card.component.scss', './card-placeholder.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {'aria-hidden': 'true'},
})
export class CardPlaceholderComponent {
  /** Its page did not load, so nothing is on the way */
  readonly hasFailed = input(false);
}
