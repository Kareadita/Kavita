import {ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal} from '@angular/core';
import {toSignal} from '@angular/core/rxjs-interop';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {Clipboard} from '@angular/cdk/clipboard';
import {ToastrService} from '@openng/ngx-toastr';
import {disabled, form, FormField, max, min, required, submit, validate} from '@angular/forms/signals';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {firstValueFrom} from 'rxjs';
import {HttpErrorResponse} from '@angular/common/http';
import {SettingItemComponent} from '../../../../settings/_components/setting-item/setting-item.component';
import {SettingSwitchComponent} from '../../../../settings/_components/setting-switch/setting-switch.component';
import {SettingSelectComponent} from '../../../../settings/_components/setting-enum-select/setting-select.component';
import {FormFieldDirective} from '../../../../_directives/form-field.directive';
import {BannerComponent} from '../../../../shared/_components/banner/banner.component';
import {ReadingDirection} from '../../../../_models/preferences/reading-direction';
import {allKoboDevicePresets, KoboDevicePreset} from '../../../../_models/kobo/kobo-device-preset';
import {allKoboCropModes, KoboCropMode} from '../../../../_models/kobo/kobo-crop-mode';
import {allKoboSpreadModes, KoboSpreadMode} from '../../../../_models/kobo/kobo-spread-mode';
import {KoboDeviceProfile, KoboMaxScreenSize} from '../../../../_models/kobo/kobo-device-profile';
import {KoboImageSteps, KoboMaxGamma, KoboMaxQuality, KoboMinGamma, KoboMinQuality} from '../../../../_models/kobo/kobo-image-steps';
import {KoboServerDefaults} from '../../../../_models/kobo/kobo-server-defaults';
import {SettingsService} from '../../../../admin/settings.service';
import {ClientDevice} from '../../../../_models/client-device';
import {modalSaved} from '../../../../_models/modal/modal-result';
import {KoboService} from '../../../../_services/kobo.service';
import {DeviceService} from '../../../../_services/device.service';
import {AccountService} from '../../../../_services/account.service';
import {KoboDevicePresetPipe} from '../../../../_pipes/kobo-device-preset.pipe';
import {KoboCropModePipe} from '../../../../_pipes/kobo-crop-mode.pipe';
import {KoboSpreadModePipe} from '../../../../_pipes/kobo-spread-mode.pipe';
import {ReadingDirectionOverridePipe} from '../../../../_pipes/reading-direction-override.pipe';
import {BiTruncatePipe} from '../../../../_pipes/bi-truncate.pipe';

interface FormModel {
  name: string;
  preset: KoboDevicePreset;
  width: number;
  height: number;
  isGreyscale: boolean;
  readingDirectionOverride: ReadingDirection | null;
  quality: number;
  cropMargins: KoboCropMode;
  spreads: KoboSpreadMode;
  allowUpscale: boolean;
  autoContrast: boolean;
  blackLevel: boolean;
  gammaEnabled: boolean;
  gamma: number;
  disableImageProcessing: boolean;
}

export interface EditKoboSettingsResult {
  profile: KoboDeviceProfile;
  friendlyName: string | null;
}

@Component({
  selector: 'app-edit-kobo-settings-modal',
  imports: [
    TranslocoDirective,
    SettingItemComponent,
    SettingSwitchComponent,
    SettingSelectComponent,
    FormField,
    FormFieldDirective,
    BannerComponent,
    KoboDevicePresetPipe,
    KoboCropModePipe,
    KoboSpreadModePipe,
    ReadingDirectionOverridePipe,
    BiTruncatePipe
  ],
  templateUrl: './edit-kobo-settings-modal.component.html',
  styleUrl: './edit-kobo-settings-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditKoboSettingsModalComponent {
  private readonly modal = inject(NgbActiveModal);
  private readonly koboService = inject(KoboService);
  private readonly deviceService = inject(DeviceService);
  private readonly accountService = inject(AccountService);
  private readonly clipboard = inject(Clipboard);
  private readonly toastr = inject(ToastrService);
  private readonly settingsService = inject(SettingsService);

  /** Edits the server's defaults for new Kobos (needs defaults) instead of one Kobo (needs profile and clientDevice) */
  readonly isAdminMode = input<boolean>(false);
  readonly profile = input<KoboDeviceProfile>();
  readonly clientDevice = input<ClientDevice>();
  readonly defaults = input<KoboServerDefaults>();

  protected readonly isReadOnly = this.accountService.hasReadOnlyRole;

  private readonly imageProcessing = this.settingsService.getKoboImageProcessingResource();
  protected readonly imageProcessingOff = computed(() => !this.isAdminMode() && this.imageProcessing.value() === false);

  private readonly myDevices = toSignal(this.deviceService.getMyClientDevices(), {initialValue: []});
  private readonly takenNames = computed(() => new Set(this.myDevices()
    .filter(d => d.id !== this.clientDevice()?.id)
    .map(d => d.friendlyName.trim().toLowerCase())));

  private readonly formModel = linkedSignal<FormModel>(() => {
    const profile = this.profile();
    const steps = this.isAdminMode() ? this.defaults()!.imageSteps : profile!.imageSteps;
    return {
      name: this.clientDevice()?.friendlyName ?? '',
      preset: profile?.preset ?? KoboDevicePreset.Custom,
      width: profile?.width ?? 1,
      height: profile?.height ?? 1,
      isGreyscale: profile?.isGreyscale ?? false,
      readingDirectionOverride: profile?.readingDirectionOverride ?? null,
      quality: steps.quality,
      cropMargins: steps.cropMargins,
      spreads: steps.spreads,
      allowUpscale: steps.allowUpscale,
      autoContrast: steps.autoContrast,
      blackLevel: steps.blackLevel,
      gammaEnabled: steps.gamma !== null,
      gamma: steps.gamma ?? 1,
      disableImageProcessing: this.defaults()?.disableImageProcessing ?? false,
    };
  });

  protected readonly formGroup = form(this.formModel, p => {
    disabled(p, () => this.isReadOnly());

    const deviceOnly = () => this.isAdminMode();
    disabled(p.name, deviceOnly);
    disabled(p.preset, deviceOnly);
    disabled(p.width, deviceOnly);
    disabled(p.height, deviceOnly);
    disabled(p.isGreyscale, deviceOnly);
    disabled(p.readingDirectionOverride, deviceOnly);

    // The server refuses changed image steps while processing is off (UsersController.UpdateKoboDeviceProfile)
    const stepsLocked = () => this.imageProcessingOff();
    disabled(p.quality, stepsLocked);
    disabled(p.cropMargins, stepsLocked);
    disabled(p.spreads, stepsLocked);
    disabled(p.allowUpscale, stepsLocked);
    disabled(p.autoContrast, stepsLocked);
    disabled(p.blackLevel, stepsLocked);
    disabled(p.gammaEnabled, stepsLocked);
    disabled(p.gamma, stepsLocked);

    required(p.name);
    validate(p.name, ({value}) => this.takenNames().has(value().trim().toLowerCase())
      ? {kind: 'duplicateName'}
      : null);

    required(p.width);
    min(p.width, 1);
    max(p.width, KoboMaxScreenSize);
    required(p.height);
    min(p.height, 1);
    max(p.height, KoboMaxScreenSize);

    required(p.quality);
    min(p.quality, KoboMinQuality);
    max(p.quality, KoboMaxQuality);

    disabled(p.blackLevel, {when: ({valueOf}) => !valueOf(p.autoContrast)});

    disabled(p.gamma, {when: ({valueOf}) => !valueOf(p.gammaEnabled)});
    min(p.gamma, KoboMinGamma);
    max(p.gamma, KoboMaxGamma);
  });

  protected readonly isCustomPreset = computed(() => this.formGroup.preset().value() === KoboDevicePreset.Custom);

  protected readonly allKoboDevicePresets = allKoboDevicePresets;
  protected readonly allKoboCropModes = allKoboCropModes;
  protected readonly allKoboSpreadModes = allKoboSpreadModes;
  protected readonly readingDirections = [ReadingDirection.LeftToRight, ReadingDirection.RightToLeft];

  close() {
    this.modal.dismiss();
  }

  protected copyDeviceId() {
    this.clipboard.copy(this.profile()?.koboDeviceId ?? '');
    this.toastr.info(translate('toasts.kobo-sync-point.copied'));
  }

  async save() {
    await submit(this.formGroup, async () => {
      const model = this.formModel();
      const imageSteps: KoboImageSteps = {
        quality: model.quality,
        cropMargins: model.cropMargins,
        spreads: model.spreads,
        allowUpscale: model.allowUpscale,
        autoContrast: model.autoContrast,
        blackLevel: model.autoContrast && model.blackLevel,
        gamma: model.gammaEnabled ? model.gamma : null,
      };

      if (this.isAdminMode()) {
        await this.saveDefaults({imageSteps, disableImageProcessing: model.disableImageProcessing});
        return undefined;
      }

      const current = this.profile()!;
      const profile: KoboDeviceProfile = {
        ...current,
        preset: model.preset,
        width: model.width,
        height: model.height,
        isGreyscale: model.isGreyscale,
        readingDirectionOverride: model.readingDirectionOverride,
        imageSteps,
      };

      const device = this.clientDevice()!;
      const name = model.name.trim();
      const renamed = name !== device.friendlyName;

      // Rename first, so a name taken in another tab stops the save before the profile changes
      if (renamed) {
        try {
          await firstValueFrom(this.deviceService.updateClientDeviceName(device.id, name));
        } catch (error) {
          // update-name only returns a bare 400 for a name another device already has
          if (error instanceof HttpErrorResponse && error.status === 400) {
            return [{fieldTree: this.formGroup.name, kind: 'duplicateName'}];
          }
          return undefined;
        }
      }

      try {
        const saved = await firstValueFrom(this.koboService.updateProfile(profile));
        this.modal.close(modalSaved<EditKoboSettingsResult>({profile: saved, friendlyName: renamed ? name : null}));
      } catch {
        // error.interceptor already toasted the failure
      }

      return undefined;
    });
  }

  private async saveDefaults(defaults: KoboServerDefaults) {
    try {
      const saved = await firstValueFrom(this.settingsService.updateKoboDefaults(defaults));
      this.modal.close(modalSaved<KoboServerDefaults>(saved));
    } catch {
      // error.interceptor already toasted the failure
    }
  }
}
