import {ChangeDetectionStrategy, Component, computed, inject, input, output} from '@angular/core';
import {rxResource} from '@angular/core/rxjs-interop';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {ToastrService} from '@openng/ngx-toastr';
import {AccountService} from '../../../_services/account.service';
import {LibraryService} from '../../../_services/library.service';
import {ModalService} from '../../../_services/modal.service';
import {ServerService} from '../../../_services/server.service';
import {EmptyLibrary, LibraryEmptyState} from '../../../_models/library/library-empty-state';
import {LibrarySetting} from '../../../_models/library/library-setting';
import {ScanOutcome} from '../../../_models/library/scan-outcome';
import {WikiLink} from '../../../_models/wiki';
import {EmptyStateComponent} from '../../../shared/_components/empty-state/empty-state.component';
import {
  FolderCheckWarningsComponent
} from '../../../shared/_components/folder-check-warnings/folder-check-warnings.component';
import {ScanOutcomeMessagePipe} from '../../../_pipes/scan-outcome-message.pipe';
import {
  LibrarySettingsModalComponent
} from '../../../sidenav/_modals/library-settings-modal/library-settings-modal.component';
import {editModal} from '../../../_models/modal/modal-options';

type Variant = 'no-libraries' | 'not-granted' | 'no-series' | 'nothing-yet';

const RootProblems = [ScanOutcome.RootEmpty, ScanOutcome.RootUnreadable, ScanOutcome.RootMissing];

@Component({
  selector: 'app-dashboard-empty-state',
  imports: [TranslocoDirective, EmptyStateComponent, FolderCheckWarningsComponent, ScanOutcomeMessagePipe],
  templateUrl: './dashboard-empty-state.component.html',
  styleUrl: './dashboard-empty-state.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardEmptyStateComponent {
  private readonly accountService = inject(AccountService);
  private readonly libraryService = inject(LibraryService);
  private readonly modalService = inject(ModalService);
  private readonly serverService = inject(ServerService);
  private readonly toastr = inject(ToastrService);

  readonly libraryCount = input.required<number>();
  readonly state = input<LibraryEmptyState>();
  readonly changed = output<void>();

  protected readonly isAdmin = this.accountService.hasAdminRole;

  protected readonly variant = computed<Variant>(() => {
    if (this.libraryCount() === 0) {
      return this.isAdmin() ? 'no-libraries' : 'not-granted';
    }
    return this.isAdmin() ? 'no-series' : 'nothing-yet';
  });

  protected readonly libraries = computed(() => this.state()?.libraries ?? []);

  private readonly serverInfo = rxResource({
    params: () => this.isAdmin() ? true : undefined,
    stream: () => this.serverService.getServerInfo(),
  });
  protected readonly isDocker = computed(() => this.serverInfo.value()?.isDocker ?? false);

  protected readonly ScanOutcome = ScanOutcome;
  protected readonly LibrarySetting = LibrarySetting;
  protected readonly WikiLink = WikiLink;

  protected isRootProblem(library: EmptyLibrary) {
    return library.outcome !== null && RootProblems.includes(library.outcome);
  }

  protected addLibrary() {
    const modalRef = this.modalService.open(LibrarySettingsModalComponent, editModal());
    modalRef.closed.subscribe(() => this.changed.emit());
  }

  protected openSettings(libraryId: number, setting?: LibrarySetting) {
    this.libraryService.getLibrary(libraryId).subscribe(library => {
      if (!library) return;
      const modalRef = this.modalService.open(LibrarySettingsModalComponent, editModal());
      modalRef.setInput('library', library);
      if (setting !== undefined) {
        modalRef.setInput('initialSetting', setting);
      }
      modalRef.closed.subscribe(() => this.changed.emit());
    });
  }

  protected scanAgain(library: EmptyLibrary) {
    this.libraryService.scan(library.libraryId).subscribe(() => {
      this.toastr.info(translate('toasts.scan-queued', {name: library.libraryName}));
    });
  }
}
