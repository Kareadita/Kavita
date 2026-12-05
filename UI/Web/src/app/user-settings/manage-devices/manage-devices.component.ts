import {ChangeDetectionStrategy, Component, DestroyRef, inject, OnInit, signal} from '@angular/core';
import {DevicePlatformPipe} from '../../_pipes/device-platform.pipe';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {SettingsService} from "../../admin/settings.service";
import {ConfirmService} from "../../shared/confirm.service";
import {EditDeviceModalComponent} from "../_modals/edit-device-modal/edit-device-modal.component";
import {AccountService} from "../../_services/account.service";
import {NgxDatatableModule} from "@siemens/ngx-datatable";
import {ClientDevice} from "../../_models/client-device";
import {ClientDeviceGroupsComponent} from "../../_single-module/client-device-groups/client-device-groups.component";
import {LoadingComponent} from "../../shared/loading/loading.component";
import {EmptyStateComponent} from "../../shared/_components/empty-state/empty-state.component";
import {ResponsiveTableComponent} from "../../shared/_components/responsive-table/responsive-table.component";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {ModalService} from "../../_services/modal.service";
import {ModalResult} from "../../_models/modal/modal-result";
import {patchSignalArray} from "../../../libs/patch";
import {Device} from "../../_models/device/device";
import {DeviceService} from "../../_services/device.service";

@Component({
  selector: 'app-manage-devices',
  templateUrl: './manage-devices.component.html',
  styleUrls: ['./manage-devices.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DevicePlatformPipe, TranslocoDirective, NgxDatatableModule, ClientDeviceGroupsComponent, LoadingComponent, EmptyStateComponent, ResponsiveTableComponent]
})
export class ManageDevicesComponent implements OnInit {

  private readonly destroyRef = inject(DestroyRef);
  private readonly deviceService = inject(DeviceService);
  private readonly settingsService = inject(SettingsService);
  private readonly confirmService = inject(ConfirmService);
  private readonly modalService = inject(ModalService);
  private readonly accountService = inject(AccountService);

  devices = signal<Device[]>([]);
  protected readonly isLoading = signal(true);
  hasEmailSetup = signal<boolean>(false);
  trackBy = (idx: number, item: Device) => `${item.name}_${item.emailAddress}_${item.platform}_${item.lastUsed}`;

  clientDevices = signal<ClientDevice[]>([]);

  isReadOnly = this.accountService.hasReadOnlyRole;

  constructor() {
    this.loadClientDevices();
  }

  ngOnInit(): void {
    this.settingsService.isEmailSetup().subscribe(res => {
      this.hasEmailSetup.set(res);
    });
    this.loadDevices();
  }

  loadClientDevices() {
    this.deviceService.getMyClientDevices().subscribe(devices => {
      this.clientDevices.set([...devices]);
    });
  }

  loadDevices() {
    this.isLoading.set(true);
    this.deviceService.getEmailDevices().pipe(takeUntilDestroyed(this.destroyRef)).subscribe(devices => {
      this.devices.set([...devices]);
      this.isLoading.set(false);
    });
  }

  async deleteDevice(device: Device) {
    if (!await this.confirmService.confirm(translate('toasts.delete-device'))) return;
    this.deviceService.deleteEmailDevice(device.id).subscribe(() => {
      const oldDevices = this.devices();
      const index = oldDevices.indexOf(device);

      oldDevices.splice(index, 1);
      this.devices.set([...oldDevices]);
    });
  }

  addDevice() {
    const ref = this.modalService.open(EditDeviceModalComponent);
    ref.setInput('device', null);

    ref.closed.subscribe((result: ModalResult<Device>) => {
      this.loadDevices();
    });
  }

  editDevice(device: Device) {
    const ref = this.modalService.open(EditDeviceModalComponent);
    ref.setInput('device', device);

    ref.closed.subscribe((result: ModalResult<Device>) => {
      patchSignalArray(this.devices, new Map([[result.data!.id, result.data!]]));
    });
  }
}
