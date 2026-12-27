import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {Router} from '@angular/router';
import {TranslocoDirective} from '@jsverse/transloco';
import {createRule} from '../../_helpers/filter-tree';
import {filteredList} from '../../_helpers/filtered-list';
import {BrowsePerson} from '../../_models/metadata/browse/browse-person';
import {PersonRole} from '../../_models/metadata/person';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../../_models/metadata/v3/filter-rule';
import {PersonFieldKey} from '../../_models/metadata/v3/person-field-key';
import {CompactNumberPipe} from '../../_pipes/compact-number.pipe';
import {FilterResultCountPipe} from '../../_pipes/filter-result-count.pipe';
import {ImageService} from '../../_services/image.service';
import {CardDetailLayoutComponent} from '../../cards/card-detail-layout/card-detail-layout.component';
import {PersonCardComponent} from '../../cards/person-card/person-card.component';
import {FilterBarComponent} from '../../filter/filter-bar/filter-bar.component';
import {EmptyStateComponent} from '../../shared/_components/empty-state/empty-state.component';
import {
  SideNavCompanionBarComponent
} from '../../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component';

@Component({
  selector: 'app-browse-people',
  imports: [SideNavCompanionBarComponent, FilterBarComponent, TranslocoDirective, CardDetailLayoutComponent, PersonCardComponent,
    CompactNumberPipe, FilterResultCountPipe, EmptyStateComponent],
  templateUrl: './browse-people.component.html',
  styleUrl: './browse-people.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BrowsePeopleComponent {
  private readonly router = inject(Router);
  protected readonly imageService = inject(ImageService);

  protected readonly list = filteredList({
    entity: FilterEntity.Person,
    defaultRules: [createRule(PersonFieldKey.Role, FilterRuleComparison.Contains, `${PersonRole.CoverArtist},${PersonRole.Writer}`)],
  });

  protected readonly FilterEntity = FilterEntity;

  protected trackByIdentity = (_: number, item: BrowsePerson) => `${item.id}`;

  protected goToPerson(person: BrowsePerson) {
    this.router.navigate(['person', person.name]);
  }
}
