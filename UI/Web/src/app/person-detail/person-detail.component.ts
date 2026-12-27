import {ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal} from '@angular/core';
import {ActivatedRoute, Router} from "@angular/router";
import {PersonService} from "../_services/person.service";
import {Observable} from "rxjs";
import {Person, PersonRole} from "../_models/metadata/person";
import {AsyncPipe} from "@angular/common";
import {ImageComponent} from "../shared/image/image.component";
import {ImageService} from "../_services/image.service";
import {
  SideNavCompanionBarComponent
} from "../sidenav/_components/side-nav-companion-bar/side-nav-companion-bar.component";
import {ReadMoreComponent} from "../shared/read-more/read-more.component";
import {PersonRolePipe} from "../_pipes/person-role.pipe";
import {CarouselReelComponent} from "../carousel/_components/carousel-reel/carousel-reel.component";
import {FilterRuleComparison} from "../_models/metadata/v3/filter-rule";
import {FilterV3Service} from "../_services/filter-v3.service";
import {FilterEntity} from "../_models/metadata/v3/filter-entity";
import {seriesFieldKeyForRole} from "../_models/metadata/v3/series-field-key";
import {Series} from "../_models/series";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {FilterOperator} from "../_models/metadata/v3/filter-group";
import {createFilter, createGroup, createRule} from "../_helpers/filter-tree";
import {AccountService} from "../_services/account.service";
import {CardActionablesComponent} from "../_single-module/card-actionables/card-actionables.component";
import {ActionFactoryService} from "../_services/action-factory.service";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {ChapterCardComponent} from "../cards/chapter-card/chapter-card.component";
import {ColorscapeService} from "../_services/colorscape.service";
import {ColorScapeKind} from "../_models/theme/colorscape";
import {LicenseService} from "../_services/license.service";
import {SafeUrlPipe} from "../_pipes/safe-url.pipe";
import {EVENTS, MessageHubService} from "../_services/message-hub.service";
import {BadgeExpanderComponent} from "../shared/badge-expander/badge-expander.component";
import {SeriesCardComponent} from "../cards/series-card/series-card.component";
import {ActionResult} from "../_models/actionables/action-result";
import {getWritableResolvedData} from "../../libs/route-util";
import {StandaloneChapter} from "../_models/standalone-chapter";

interface PersonMergeEvent {
  srcId: number,
  dstId: number,
  dstName: number,
}


@Component({
  selector: 'app-person-detail',
  imports: [
    AsyncPipe,
    ImageComponent,
    SideNavCompanionBarComponent,
    ReadMoreComponent,
    PersonRolePipe,
    CarouselReelComponent,
    CardActionablesComponent,
    TranslocoDirective,
    ChapterCardComponent,
    SafeUrlPipe,
    BadgeExpanderComponent,
    SeriesCardComponent
  ],
  templateUrl: './person-detail.component.html',
  styleUrl: './person-detail.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PersonDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly filterService = inject(FilterV3Service);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly personService = inject(PersonService);
  private readonly actionService = inject(ActionFactoryService);
  protected readonly imageService = inject(ImageService);
  protected readonly accountService = inject(AccountService);
  protected readonly licenseService = inject(LicenseService);
  private readonly colorScapeService = inject(ColorscapeService);
  private readonly messageHubService = inject(MessageHubService)

  person = getWritableResolvedData(this.route, 'person');
  personName = computed(() => this.person().name);
  works = signal<Series[]>([]);
  hasCoverImage = computed(() => this.person().hasCoverImage);
  personActions = this.actionService.getPersonActions();

  chaptersByRole = computed(() => {
    const p = this.person();
    if (!p?.roles) return {} as Record<number, Observable<StandaloneChapter[]>>;
    const result: Record<number, Observable<StandaloneChapter[]>> = {};
    p.roles.forEach(role => {
      result[role] = this.personService.getChaptersByRole(p.id, role);
    });
    return result;
  });



  constructor() {
    this.messageHubService.messages$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(message => {
      if (message.event !== EVENTS.PersonMerged) return;

      const event = message.payload as PersonMergeEvent;
      if (event.srcId !== this.person().id) return;

      this.router.navigate(['person', event.dstName]);
    });

    this.setPerson(this.person());
  }

  private setPerson(person: Person) {
    this.person.set(person);
    this.colorScapeService.loadColorScape(ColorScapeKind.Person, person.id).subscribe();

    // Fetch series known for this person
    this.personService.getSeriesMostKnownFor(person.id).subscribe(series => this.works.set(series));
  }

  loadFilterByPerson() {
    const {name, roles} = this.person();
    this.openSeriesByRoles(roles ?? [], translate('person-detail.browse-person-title', {name}));
  }

  loadFilterByRole(role: PersonRole) {
    const roleName = new PersonRolePipe().transform(role);
    this.openSeriesByRoles([role], translate('person-detail.browse-person-by-role-title', {name: this.person().name, role: roleName}));
  }

  private openSeriesByRoles(roles: PersonRole[], title: string) {
    const rules = roles.map(role => createRule(seriesFieldKeyForRole[role], FilterRuleComparison.Contains, `${this.person().id}`));
    const root = createGroup(FilterOperator.Or, rules);
    this.filterService.openFilter({...createFilter(FilterEntity.Series), root}, {title}).subscribe();
  }

  handleActionCallback(event: ActionResult<Person>) {
    const result = event as unknown as ActionResult<Person>;

    switch (result.effect) {
      case 'update':
      case 'reload':
        const oldName = this.personName();

        // Reload person as the web links (and roles) may have changed
        this.personService.get(result.entity.name).subscribe(person => {
          this.setPerson(person!);

          // Update the url to reflect the new name change
          if (oldName !== person!.name) {
            const baseUrl = window.location.href.split('/').slice(0, -1).join('/');
            window.history.replaceState({}, '', `${baseUrl}/${encodeURIComponent(person!.name)}`);
          }
        });
        break;
      case 'remove':
      case 'none':
        break;
    }
  }
}
