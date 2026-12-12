import {inject, Injectable} from '@angular/core';
import {take} from 'rxjs/operators';
import {ConfirmDialogComponent} from './confirm-dialog/confirm-dialog.component';
import {ConfirmConfig} from './confirm-dialog/_models/confirm-config';
import {confirmModal} from "../_models/modal/modal-options";
import {ModalService} from "../_services/modal.service";
import {from} from "rxjs";


@Injectable({
  providedIn: 'root'
})
export class ConfirmService {
  private modalService = inject(ModalService);

  readonly defaultConfirm: Readonly<ConfirmConfig> = {
    ...new ConfirmConfig(),
    header: 'confirm.confirm',
    buttons: [
      {text: 'confirm.cancel', type: 'secondary'},
      {text: 'confirm.confirm', type: 'primary'},
    ],
  };

  readonly defaultAlert: Readonly<ConfirmConfig> = {
    ...new ConfirmConfig(),
    _type: 'alert',
    header: 'confirm.alert',
    buttons: [
      {text: 'confirm.ok', type: 'primary'}
    ],
  };

  readonly defaultInfo: Readonly<ConfirmConfig> = {
    ...new ConfirmConfig(),
    _type: 'info',
    header: 'confirm.info',
    buttons: [
      {text: 'confirm.ok', type: 'primary'}
    ],
  };

  readonly defaultPrompt: Readonly<ConfirmConfig> = {
    ...new ConfirmConfig(),
    _type: 'prompt',
    header: 'confirm.prompt',
    buttons: [
      {text: 'confirm.cancel', type: 'secondary'},
      {text: 'confirm.ok', type: 'primary'}
    ],
  };

  public confirm$(content?: string, config?: ConfirmConfig) {
    return from(this.confirm(content, config));
  }

  public async confirm(content?: string, config?: ConfirmConfig): Promise<boolean> {
    if (content === undefined && config === undefined) {
      console.error('Confirm must have either text or a config object passed');
      throw false;
    }

    const resolved = {...(config ?? this.defaultConfirm)};
    if (content && resolved.content === '') {
      resolved.content = content;
    }

    return this.open(resolved, false);
  }

  public async info(content: string, header?: string, config?: ConfirmConfig): Promise<boolean> {
    if (content === undefined && config === undefined) {
      console.error('Alert must have either text or a config object passed');
      throw false;
    }

    const resolved = config ?? {...this.defaultInfo, content, header: header ?? this.defaultInfo.header};
    return this.open(resolved, false);
  }

  public async alert(content?: string, config?: ConfirmConfig): Promise<boolean> {
    if (content === undefined && config === undefined) {
      console.error('Alert must have either text or a config object passed');
      throw false;
    }

    const resolved = config ?? {...this.defaultAlert, content: content!};
    return this.open(resolved, false);
  }

  public async prompt(title: string | undefined = undefined, config: ConfirmConfig | undefined = undefined): Promise<string> {
    if (title === undefined && config === undefined) {
      console.error('Confirm must have either text or a config object passed');
      throw false;
    }

    const resolved = {...(config ?? this.defaultPrompt)};
    if (title && (config === undefined || resolved.header === '')) {
      resolved.header = title;
    }

    return this.open(resolved, '');
  }

  private open<T>(config: ConfirmConfig, dismissedValue: T): Promise<T> {
    return new Promise(resolve => {
      const modalRef = this.modalService.open(ConfirmDialogComponent, confirmModal());
      modalRef.setInput('config', config);
      modalRef.closed.pipe(take(1)).subscribe(result => resolve(result));
      modalRef.dismissed.pipe(take(1)).subscribe(() => resolve(dismissedValue));
    });
  }
}
