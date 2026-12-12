import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {forkJoin, switchMap} from "rxjs";
import {filter} from "rxjs/operators";
import {ExternalSource} from "../../../_models/sidenav/external-source";
import {ExternalSourceService} from "../../../_services/external-source.service";
import {NavService} from "../../../_services/nav.service";
import {ModalService} from "../../../_services/modal.service";
import {ConfirmService} from "../../../shared/confirm.service";
import {WikiLink} from "../../../_models/wiki";
import {EmptyStateComponent} from "../../../shared/_components/empty-state/empty-state.component";
import {FilterFieldComponent} from "../../../shared/_components/filter-field/filter-field.component";
import {filteredBy} from "../../../_helpers/filtered";
import {ModalResult} from "../../../_models/modal/modal-result";
import {EditExternalSourceModalComponent} from "../../_modals/edit-external-source-modal/edit-external-source-modal.component";

@Component({
  selector: 'app-manage-external-sources',
  imports: [TranslocoDirective, EmptyStateComponent, FilterFieldComponent],
  templateUrl: './manage-external-sources.component.html',
  styleUrls: ['./manage-external-sources.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ManageExternalSourcesComponent {
  private readonly externalSourceService = inject(ExternalSourceService);
  private readonly navService = inject(NavService);
  private readonly modalService = inject(ModalService);
  private readonly confirmService = inject(ConfirmService);

  filterQuery = signal('');
  externalSources = signal<ExternalSource[]>([]);
  protected inSideNavIds = signal<Set<number>>(new Set());

  filteredExternalSources = filteredBy(this.externalSources, this.filterQuery, 'name', 'host');

  constructor() {
    this.loadData();
  }

  addSource() {
    this.openEditor(null);
  }

  editSource(source: ExternalSource) {
    this.openEditor(source);
  }

  deleteSource(source: ExternalSource) {
    const message = this.inSideNavIds().has(source.id)
      ? translate('manage-external-sources.confirm-delete-in-side-nav', {name: source.name})
      : translate('manage-external-sources.confirm-delete', {name: source.name});

    this.confirmService.confirm$(message).pipe(
      filter(confirmed => confirmed),
      switchMap(() => this.externalSourceService.deleteSource(source.id)),
    ).subscribe(() => this.loadData());
  }

  private openEditor(source: ExternalSource | null) {
    const ref = this.modalService.open(EditExternalSourceModalComponent);
    ref.setInput('source', source);
    ref.setInput('otherSources', this.externalSources().filter(s => s.id !== source?.id));

    ref.closed.subscribe((result: ModalResult<ExternalSource>) => {
      if (result.success) {
        this.loadData();
      }
    });
  }

  private loadData() {
    forkJoin([this.externalSourceService.getExternalSources(), this.navService.getSideNavStreams(false)])
      .subscribe(([sources, streams]) => {
        this.externalSources.set(sources);
        this.inSideNavIds.set(new Set(streams.filter(s => s.externalSource).map(s => s.externalSource!.id)));
      });
  }

  protected readonly WikiLink = WikiLink;
}
