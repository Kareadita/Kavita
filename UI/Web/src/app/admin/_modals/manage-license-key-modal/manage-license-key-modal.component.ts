import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {EditLicenseKeyComponent, LicenseFormEvent} from "../../kavita-plus/edit-license-key/edit-license-key.component";
import {LicenseService} from "../../../_services/license.service";
import {ConfirmService} from "../../../shared/confirm.service";
import {ToastrService} from '@openng/ngx-toastr';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {KavitaPlusRegistrationErrorCode} from "../../../_models/kavitaplus/registration/kavita-plus-registration-error-code";
import {KavitaPlusRegistrationErrorCodePipe} from "../../../_pipes/registration-error-code.pipe";

@Component({
  selector: 'app-manage-license-key-modal',
  imports: [
    EditLicenseKeyComponent,
    TranslocoDirective,
    KavitaPlusRegistrationErrorCodePipe
  ],
  templateUrl: './manage-license-key-modal.component.html',
  styleUrl: './manage-license-key-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ManageLicenseKeyModalComponent {

  protected readonly modal = inject(NgbActiveModal);
  protected readonly licenseService = inject(LicenseService);
  protected readonly confirmService = inject(ConfirmService);
  protected readonly toastr = inject(ToastrService);

  protected readonly formIsValid = signal<boolean>(false);
  protected errorCode = signal<KavitaPlusRegistrationErrorCode | null>(null);

  private formData: LicenseFormEvent | null = null;

  updateFormData(data: LicenseFormEvent) {
    this.formData = data;
    this.formIsValid.set(data.isValid);
  }

  async deleteLicense() {
    if (!await this.confirmService.confirm(translate('toasts.k+-delete-key'))) {
      return;
    }

    this.licenseService.deleteLicense().subscribe(() => {
      this.modal.close();
    });
  }

  async resetLicense() {
    if (!await this.confirmService.confirm(translate('toasts.k+-reset-key'))) {
      return;
    }

    if (!this.formData) return;

    this.licenseService.resetLicense(this.formData.licenseKey.trim(), this.formData.email.trim()).subscribe(() => {
      this.toastr.success(translate('toasts.k+-reset-key-success'));
    });
  }

  save() {
    if (!this.formData?.isValid) return;

    // NOTE: We removed the ability to update discordId in the registration as the OAuth connect is much easier
    this.errorCode.set(null);
    this.licenseService.updateUserLicense(this.formData.licenseKey, this.formData.email, undefined).subscribe(result => {
      if (!result.success) {
        this.errorCode.set(result.errorCode ?? KavitaPlusRegistrationErrorCode.InternalError);
        return;
      }

      this.modal.close();
    });
  }
}
