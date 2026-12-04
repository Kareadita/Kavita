import {ChangeDetectionStrategy, Component, computed, DestroyRef, inject, input, output, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {patchEntitySignal} from '../../../libs/patch';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbAccordionModule} from '@ng-bootstrap/ng-bootstrap';
import {catchError, of} from 'rxjs';
import {ClientDevice} from '../../_models/client-device';
import {KoboSyncPoint} from '../../_models/preferences/kobo-sync-point';
import {ModalResult} from '../../_models/modal/modal-result';
import {ClientDeviceType, ClientInfoService} from '../../_services/client-info.service';
import {KoboService} from '../../_services/kobo.service';
import {ModalService} from '../../_services/modal.service';
import {ClientDeviceItemComponent} from '../client-device-item/client-device-item.component';
import {
  EditKoboSettingsModalComponent,
  EditKoboSettingsResult
} from '../../user-settings/manage-kobo/_components/edit-kobo-settings-modal/edit-kobo-settings-modal.component';

interface GroupDefinition {
  id: string;
  titleKey: string;
  hintKey: string;
  icon: string;
  types: ClientDeviceType[];
  openByDefault: boolean;
}

interface DeviceGroup {
  definition: GroupDefinition;
  devices: ClientDevice[];
  collapsed: boolean;
}

const groupDefinitions: GroupDefinition[] = [
  {
    id: 'e-readers', titleKey: 'e-readers-title', hintKey: 'e-readers-hint', icon: 'fa-solid fa-tablet-screen-button',
    types: [ClientDeviceType.Kobo], openByDefault: true
  },
  {
    id: 'browsers', titleKey: 'browsers-title', hintKey: 'browsers-hint', icon: 'fa-solid fa-display',
    types: [ClientDeviceType.WebBrowser, ClientDeviceType.WebApp], openByDefault: true
  },
  {
    id: 'reading-apps', titleKey: 'reading-apps-title', hintKey: 'reading-apps-hint', icon: 'fa-solid fa-mobile-screen',
    types: [ClientDeviceType.KoReader, ClientDeviceType.Panels, ClientDeviceType.Librera, ClientDeviceType.OpdsClient],
    openByDefault: false
  },
  {
    id: 'tooling', titleKey: 'tooling-title', hintKey: 'tooling-hint', icon: 'fa-solid fa-terminal',
    types: [ClientDeviceType.Tooling], openByDefault: false
  },
  {
    id: 'unknown', titleKey: 'unknown-title', hintKey: 'unknown-hint', icon: 'fa-solid fa-circle-question',
    types: [ClientDeviceType.Unknown], openByDefault: false
  },
];

@Component({
  selector: 'app-client-device-groups',
  imports: [
    TranslocoDirective,
    NgbAccordionModule,
    ClientDeviceItemComponent
  ],
  templateUrl: './client-device-groups.component.html',
  styleUrl: './client-device-groups.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ClientDeviceGroupsComponent {

  private readonly koboService = inject(KoboService);
  private readonly modalService = inject(ModalService);
  private readonly clientInfoService = inject(ClientInfoService);
  private readonly destroyRef = inject(DestroyRef);

  readonly devices = input.required<ClientDevice[]>();
  readonly showOwner = input<boolean>(false);

  readonly deviceDeleted = output<number>();
  readonly refresh = output<void>();

  // Only the viewer's own sync points come back, so another user's Kobo gets no Configure
  private syncPoints = signal<KoboSyncPoint[]>([]);

  private readonly syncPointByDeviceId = computed(() => new Map(this.syncPoints()
    .filter(p => p.clientDevice !== null)
    .map(p => [p.clientDevice!.id, p])));

  protected readonly groups = computed<DeviceGroup[]>(() => {
    const currentFingerprint = this.clientInfoService.getDeviceId();
    const devices = [...this.devices()]
      .sort((a, b) => new Date(b.lastSeenUtc).getTime() - new Date(a.lastSeenUtc).getTime());

    return groupDefinitions
      .map(definition => {
        const groupDevices = devices.filter(d => this.groupOf(d) === definition);
        const holdsCurrent = groupDevices.some(d => d.uiFingerprint === currentFingerprint);
        return {definition, devices: groupDevices, collapsed: !(definition.openByDefault || holdsCurrent)};
      })
      .filter(g => g.devices.length > 0);
  });

  constructor() {
    this.koboService.getSyncPoints().pipe(
      takeUntilDestroyed(this.destroyRef),
      catchError(() => of([] as KoboSyncPoint[]))
    ).subscribe(points => this.syncPoints.set(points));
  }

  protected syncPointFor(device: ClientDevice) {
    return this.syncPointByDeviceId().get(device.id) ?? null;
  }

  protected openConfigure(point: KoboSyncPoint) {
    if (!point.profile || !point.clientDevice) return;

    // The sync points load once; an inline rename only refreshes devices()
    const stored = point.clientDevice;
    const clientDevice = this.devices().find(d => d.id === stored.id) ?? stored;

    const ref = this.modalService.open(EditKoboSettingsModalComponent, {size: 'lg'});
    ref.setInput('profile', point.profile);
    ref.setInput('clientDevice', clientDevice);

    ref.closed.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result: ModalResult<EditKoboSettingsResult>) => {
      if (!result.success || !result.data) return;

      const {profile, friendlyName} = result.data;
      patchEntitySignal(this.syncPoints, {
        ...point,
        profile,
        clientDevice: friendlyName && point.clientDevice
          ? {...point.clientDevice, friendlyName}
          : point.clientDevice
      });

      if (friendlyName) {
        this.refresh.emit();
      }
    });
  }

  private groupOf(device: ClientDevice) {
    const type = device.currentClientInfo?.clientType ?? ClientDeviceType.Unknown;
    return groupDefinitions.find(g => g.types.includes(type)) ?? groupDefinitions[groupDefinitions.length - 1];
  }
}
