import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input
} from '@angular/core';
import {Location, TitleCasePipe} from '@angular/common';
import {MemberInfo} from "../../../_models/user/member-info";
import {TranslocoDirective} from "@jsverse/transloco";
import {ImageService} from "../../../_services/image.service";
import {NgbNav, NgbNavContent, NgbNavItem, NgbNavLink, NgbNavOutlet} from "@ng-bootstrap/ng-bootstrap";
import {tap} from "rxjs";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {ActivatedRoute} from "@angular/router";
import {StatisticsService} from "../../../_services/statistics.service";
import {UtcToLocalDatePipe} from "../../../_pipes/utc-to-locale-date.pipe";
import {ProfileImageComponent} from "../profile-image/profile-image.component";
import {LicenseService} from "../../../_services/license.service";
import {LoadingComponent} from "../../../shared/loading/loading.component";
import {NgxStarsModule} from "ngx-stars";
import {ProfileReviewListComponent} from "../profile-review-list/profile-review-list.component";
import {ProfileOverviewComponent} from "../profile-overview/profile-overview.component";
import {CompactNumberPipe} from "../../../_pipes/compact-number.pipe";
import {ProfileStatsComponent} from "../profile-stats/profile-stats.component";
import {SentenceCasePipe} from "../../../_pipes/sentence-case.pipe";
import {TimeDurationPipe} from "../../../_pipes/time-duration.pipe";
import {NavTabUrlDirective} from "../../../_directives/nav-tab-url.directive";
import {AccountService} from "../../../_services/account.service";
import {ProfileActivityComponent} from "../profile-activity/profile-activity.component";
import {KavitaTitleStrategy} from "../../../_services/kavita-title.strategy";
import {Tabs} from "../../../_models/tabs";
import {TabTitlePipe} from "../../../_pipes/tab-title.pipe";
import {TimeDifferencePipe} from "../../../_pipes/time-difference.pipe";


@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [
    TranslocoDirective,
    NgbNav,
    NgbNavContent,
    NgbNavLink,
    NgbNavItem,
    NgbNavOutlet,
    TitleCasePipe,
    UtcToLocalDatePipe,
    ProfileImageComponent,
    LoadingComponent,
    NgxStarsModule,
    ProfileReviewListComponent,
    ProfileOverviewComponent,
    CompactNumberPipe,
    ProfileStatsComponent,
    SentenceCasePipe,
    TimeDurationPipe,
    NavTabUrlDirective,
    ProfileActivityComponent,
    TabTitlePipe,
    TimeDifferencePipe,
  ],
  templateUrl: './profile.component.html',
  styleUrl: './profile.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ProfileComponent {

  private readonly location = inject(Location);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly imageService = inject(ImageService);
  private readonly statsService = inject(StatisticsService);
  protected readonly licenseService = inject(LicenseService);
  private readonly kavitaTitleStrategy = inject(KavitaTitleStrategy);
  protected readonly accountService = inject(AccountService);
  private readonly cdRef = inject(ChangeDetectorRef);


  // Set by angular from the resolver
  memberInfo = input.required<MemberInfo>();
  userId = computed(() => this.memberInfo().id);


  protected readonly totalReadsResource = this.statsService.getTotalReads(() => this.userId());
  protected readonly userStatsResource = this.statsService.getUserStatisticsResource(() => this.userId());


  activeTabId = Tabs.Overview;


  totalReads = computed(() => {
    if (!this.totalReadsResource.hasValue()) {
      return 0;
    }

    return this.totalReadsResource.value();
  });

  protected readonly backgroundImage = computed(() => {
    const m = this.memberInfo();
    if (!m) return '';

    try {
      return this.imageService.getUserCoverImage(this.userId());
    } catch {
      return '';
    }
  });

  constructor() {
    const initialFragment = this.route.snapshot.fragment;
    if (initialFragment) {
      this.activeTabId = initialFragment as Tabs;
      this.cdRef.markForCheck();
    }

    // TODO: If ngBootstrap ever supports signal-based activeTabId, we can move this into syncUrlFragment directive
    this.route.fragment.pipe(tap(frag => {
      const fragId = frag as Tabs;
      if (frag !== null && this.activeTabId !== fragId) {
        this.selectTab(fragId);
      }
    }), takeUntilDestroyed(this.destroyRef)).subscribe();

    effect(() => {
      const info = this.memberInfo();
      if (info) {
        this.kavitaTitleStrategy.setTranslatedTitle('title.profile', {username: info.username});
      }
    });

    effect(() => {
      if (!this.visibleTabs().includes(this.activeTabId)) {
        this.selectTab(Tabs.Overview);
      }
    });
  }

  private readonly visibleTabs = computed(() => {
    const tabs = [Tabs.Overview, Tabs.Stats, Tabs.Reviews];
    if (this.accountService.userId() === this.memberInfo().id) {
      tabs.push(Tabs.Activity);
    }
    return tabs;
  });

  private selectTab(tab: Tabs) {
    const visible = this.visibleTabs().includes(tab) ? tab : Tabs.Overview;
    this.updateUrl(visible);
    this.activeTabId = visible;
    this.cdRef.markForCheck();
  }


  updateUrl(activeTab: Tabs) {
    const tokens = this.location.path().split('#');
    const newUrl = `${tokens[0]}#${activeTab}`;
    this.location.replaceState(newUrl)
  }




  protected readonly Tabs = Tabs;
  protected readonly window = window;

}
