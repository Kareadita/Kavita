import {FactoryProvider} from '@angular/core';
import {NgbDropdownConfig} from '@ng-bootstrap/ng-bootstrap';

/** For components inside the filter drawer. The drawer body scrolls and would cut off a menu that is positioned the default way */
export const filterDropdownConfig: FactoryProvider = {
  provide: NgbDropdownConfig,
  useFactory: () => {
    const config = new NgbDropdownConfig();
    config.placement = ['bottom-start', 'top-start', 'bottom-end', 'top-end'];
    config.popperOptions = options => ({...options, strategy: 'fixed'});
    return config;
  },
};
