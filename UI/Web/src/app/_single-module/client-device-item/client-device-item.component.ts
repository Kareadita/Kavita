import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  HostListener,
  inject,
  Injector,
  input,
  output,
  signal,
  viewChild
} from '@angular/core';
import {DOCUMENT} from '@angular/common';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {NgbTooltip} from '@ng-bootstrap/ng-bootstrap';
import {form, FormField, required} from '@angular/forms/signals';
import {ClientDevice} from '../../_models/client-device';
import {KoboSyncPoint} from '../../_models/preferences/kobo-sync-point';
import {ClientDeviceType, ClientInfoService} from '../../_services/client-info.service';
import {DeviceService} from '../../_services/device.service';
import {AccountService} from '../../_services/account.service';
import {Breakpoint, BreakpointService} from '../../_services/breakpoint.service';
import {ActionFactoryService} from '../../_services/action-factory.service';
import {ActionItem} from '../../_models/actionables/action-item';
import {ActionResult} from '../../_models/actionables/action-result';
import {CardActionablesComponent} from '../card-actionables/card-actionables.component';
import {ClientDeviceAuthTypePipe} from '../../_pipes/client-device-authtype.pipe';
import {ClientDevicePlatformPipe} from '../../_pipes/client-device-platform.pipe';
import {ClientDeviceClientTypePipe} from '../../_pipes/client-device-client-type.pipe';
import {UtcToLocalDatePipe} from '../../_pipes/utc-to-locale-date.pipe';
import {UtcToLocalTimePipe} from '../../_pipes/utc-to-local-time.pipe';
import {TimeDifferencePipe} from '../../_pipes/time-difference.pipe';
import {SentenceCasePipe} from '../../_pipes/sentence-case.pipe';
import {DefaultDatePipe} from '../../_pipes/default-date.pipe';

interface DeviceFormModel {
  name: string;
}

@Component({
  selector: 'app-client-device-item',
  imports: [
    TranslocoDirective,
    NgbTooltip,
    FormField,
    CardActionablesComponent,
    ClientDeviceAuthTypePipe,
    ClientDevicePlatformPipe,
    ClientDeviceClientTypePipe,
    UtcToLocalDatePipe,
    UtcToLocalTimePipe,
    TimeDifferencePipe,
    SentenceCasePipe,
    DefaultDatePipe
  ],
  templateUrl: './client-device-item.component.html',
  styleUrl: './client-device-item.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ClientDeviceItemComponent {

  private readonly actionFactoryService = inject(ActionFactoryService);
  private readonly deviceService = inject(DeviceService);
  private readonly document = inject(DOCUMENT);
  private readonly accountService = inject(AccountService);
  private readonly breakpointService = inject(BreakpointService);
  private readonly clientInfoService = inject(ClientInfoService);

  readonly clientDevice = input.required<ClientDevice>();
  readonly showOwner = input<boolean>(false);
  readonly koboSyncPoint = input<KoboSyncPoint | null>(null);

  protected actions = signal<ActionItem<ClientDevice>[]>([]);
  protected isEditMode = signal(false);
  private readonly nameInput = viewChild<ElementRef<HTMLInputElement>>('nameInput');
  private readonly injector = inject(Injector);

  readonly deviceDeleted = output<number>();
  readonly refresh = output<number>();
  readonly configure = output<KoboSyncPoint>();

  private readonly deviceFormModel = signal<DeviceFormModel>({name: ''});
  protected readonly deviceForm = form(this.deviceFormModel, p => {
    required(p.name);
  });

  protected readonly currentUserId = computed(() => this.accountService.currentUser()?.id);
  protected readonly isCurrentDevice = computed(() => this.clientDevice().uiFingerprint === this.clientInfoService.getDeviceId());
  protected readonly inputId = computed(() => 'client-device-' + this.clientDevice().id);

  protected readonly canConfigure = computed(() => {
    const point = this.koboSyncPoint();
    return !!point?.profile && !!point.clientDevice;
  });

  protected readonly subtitleParts = computed(() => {
    const info = this.clientDevice().currentClientInfo;
    switch (info.clientType) {
      case ClientDeviceType.Tooling:
      case ClientDeviceType.Unknown:
        return info.userAgent ? [info.userAgent] : [];
      case ClientDeviceType.Kobo: {
        const model = this.koboSyncPoint()?.profile?.koboModelId;
        return model ? [model] : [];
      }
      default: {
        const parts: string[] = [];
        if (info.browser) {
          parts.push(`${info.browser} ${info.browserVersion ?? ''}`.trim());
        }
        if (info.screenWidth && info.screenHeight) {
          parts.push(`${info.screenWidth}×${info.screenHeight}`);
        }
        if (info.appVersion && info.appVersion !== 'null') {
          parts.push(translate('client-device-item.app-version', {version: info.appVersion}));
        }
        return parts;
      }
    }
  });

  protected readonly clientTypeBadgeClass = computed(() => {
    const clientType = this.clientDevice().currentClientInfo.clientType;
    if (clientType === ClientDeviceType.WebApp || clientType === ClientDeviceType.WebBrowser) return 'badge bg-primary';
    if ([ClientDeviceType.OpdsClient, ClientDeviceType.Librera].includes(clientType)) return 'badge bg-info';
    return 'badge bg-secondary';
  });

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.isEditMode()) return;
    if (this.deviceForm.name().invalid()) return;

    const editElem = this.document.querySelector(`#${this.inputId()}-edit`);
    if (!editElem?.contains(event.target as Node)) {
      this.isEditMode.set(false);
    }
  }

  constructor() {
    if (!this.accountService.hasReadOnlyRole()) {
      this.actions.set(this.actionFactoryService.getClientDeviceActions(this.shouldRenderAction.bind(this)));
    }
  }

  private shouldRenderAction(_: ActionItem<ClientDevice>, entity: ClientDevice) {
    return entity.ownerUserId === this.accountService.currentUser()?.id;
  }

  protected handleActionCallback(event: ActionResult<ClientDevice>) {
    switch (event.effect) {
      case 'update':
        // Edit is encoded as an Update; the actionable modal on phones needs time to close first
        if (this.breakpointService.activeBreakpoint() < Breakpoint.Tablet) {
          setTimeout(() => this.toggleEdit(), 100);
        } else {
          this.toggleEdit();
        }
        break;
      case 'remove':
        this.deviceDeleted.emit(event.entity.id);
        break;
      case 'reload':
      case 'none':
        break;
    }
  }

  protected saveName() {
    const newName = this.deviceForm.name().value()?.trim() ?? '';
    if (newName.length === 0) return;

    this.deviceService.updateClientDeviceName(this.clientDevice().id, newName).subscribe(() => {
      this.endEdit();
      this.refresh.emit(this.clientDevice().id);
    });
  }

  protected cancelEdit() {
    this.endEdit();
  }

  private endEdit() {
    this.isEditMode.set(false);
    this.document.getElementById('actions-' + this.inputId())?.focus();
  }

  protected openConfigure() {
    const point = this.koboSyncPoint();
    if (point) {
      this.configure.emit(point);
    }
  }

  private toggleEdit() {
    this.deviceForm.name().value.set(this.clientDevice().friendlyName);
    this.isEditMode.update(x => !x);

    if (this.isEditMode()) {
      // The menu item that started the edit is gone, so focus would otherwise drop to the page
      afterNextRender(() => this.nameInput()?.nativeElement.focus(), {injector: this.injector});
    }
  }
}
