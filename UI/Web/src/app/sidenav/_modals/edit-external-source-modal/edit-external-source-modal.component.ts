import {ChangeDetectionStrategy, Component, computed, inject, input, OnInit, signal} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {form, FormField, required, validate} from "@angular/forms/signals";
import {url} from "../../../_validators/url.validator";
import {ExternalSource} from "../../../_models/sidenav/external-source";
import {ExternalSourceService} from "../../../_services/external-source.service";
import {modalSaved} from "../../../_models/modal/modal-result";
import {FormFieldDirective} from "../../../_directives/form-field.directive";
import {ValidationErrorsComponent} from "../../../shared/_components/validation-errors/validation-errors.component";

@Component({
  selector: 'app-edit-external-source-modal',
  imports: [TranslocoDirective, FormField, FormFieldDirective, ValidationErrorsComponent],
  templateUrl: './edit-external-source-modal.component.html',
  styleUrl: './edit-external-source-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditExternalSourceModalComponent implements OnInit {
  private readonly modal = inject(NgbActiveModal);
  private readonly externalSourceService = inject(ExternalSourceService);

  readonly source = input<ExternalSource | null>(null);
  readonly otherSources = input<ExternalSource[]>([]);

  protected readonly isNew = computed(() => (this.source()?.id ?? 0) === 0);
  protected isSaving = signal(false);

  private readonly formModel = signal<ExternalSource>({id: 0, name: '', host: '', apiKey: ''});
  protected readonly formGroup = form(this.formModel, path => {
    required(path.name);
    required(path.host);
    url(path.host, {requireTls: false});
    validate(path.name, ctx => {
      const name = ctx.value().trim().toLowerCase();
      return this.otherSources().some(s => s.name.trim().toLowerCase() === name) ? {kind: 'notUnique'} : null;
    });
    validate(path.host, ctx => {
      const host = normalizeHost(ctx.value());
      return this.otherSources().some(s => normalizeHost(s.host) === host) ? {kind: 'notUnique'} : null;
    });
  });

  ngOnInit() {
    const source = this.source();
    if (source) {
      this.formModel.set({...source});
    }
  }

  close() {
    this.modal.dismiss();
  }

  save() {
    const model = this.formModel();
    const request = this.isNew()
      ? this.externalSourceService.createSource(model)
      : this.externalSourceService.updateSource(model);

    this.isSaving.set(true);
    request.subscribe({
      next: saved => this.modal.close(modalSaved(saved)),
      error: () => this.isSaving.set(false),
    });
  }
}

// Mirrors the server's clean-up in StreamService so the inline check agrees with it
function normalizeHost(host: string) {
  let value = host.trim().toLowerCase();
  if (!value.startsWith('http://') && !value.startsWith('https://')) {
    value = 'http://' + value;
  }
  return value.endsWith('/') ? value : value + '/';
}
