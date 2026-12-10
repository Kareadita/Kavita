import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {AccountService} from "../../../_services/account.service";
import {EditExternalSourceItemComponent} from "../edit-external-source-item/edit-external-source-item.component";
import {ExternalSource} from "../../../_models/sidenav/external-source";
import {ExternalSourceService} from "../../../_services/external-source.service";
import {WikiLink} from "../../../_models/wiki";
import {EmptyStateComponent} from "../../../shared/_components/empty-state/empty-state.component";
import {FilterFieldComponent} from "../../../shared/_components/filter-field/filter-field.component";
import {filteredBy} from "../../../_helpers/filtered";

@Component({
    selector: 'app-manage-external-sources',
  imports: [TranslocoDirective, EditExternalSourceItemComponent, EmptyStateComponent, FilterFieldComponent],
    templateUrl: './manage-external-sources.component.html',
    styleUrls: ['./manage-external-sources.component.scss'],
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class ManageExternalSourcesComponent {
  protected readonly accountService = inject(AccountService);
  private readonly externalSourceService = inject(ExternalSourceService);

  filterQuery = signal('');
  externalSources = signal<ExternalSource[]>([]);

  filteredExternalSources = filteredBy(this.externalSources, this.filterQuery, 'name', 'host');

  constructor() {
    this.externalSourceService.getExternalSources().subscribe(data => {
      this.externalSources.set(data);
    });
  }

  resetFilter() {
    this.filterQuery.set('');
  }

  addNewExternalSource() {
    this.resetFilter();
    if (this.externalSources().some(s => s.id === 0)) return;

    this.externalSources.update(sources => [
      {id: 0, name: '', host: '', apiKey: ''},
      ...sources
    ]);
  }

  updateSource(original: ExternalSource, updatedSource: ExternalSource) {
    this.externalSources.update(sources =>
      sources.map(source => source === original ? updatedSource : source)
    );
  }

  deleteSource(original: ExternalSource) {
    this.externalSources.update(sources =>
      sources.filter(source => source !== original)
    );
  }

  protected readonly WikiLink = WikiLink;
}
