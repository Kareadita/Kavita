import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {Router} from '@angular/router';
import {ToastrService} from '@openng/ngx-toastr';
import {NgbTooltip} from '@ng-bootstrap/ng-bootstrap';
import {NgTemplateOutlet} from '@angular/common';
import {SplashContainerComponent} from '../splash-container/splash-container.component';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {NavService} from "../../../_services/nav.service";
import {AccountService} from "../../../_services/account.service";
import {MemberService} from "../../../_services/member.service";
import {FormFieldDirective} from "../../../_directives/form-field.directive";
import {ValidationErrorsComponent} from "../../../shared/_components/validation-errors/validation-errors.component";
import {form, FormField, maxLength, minLength, pattern, required} from "@angular/forms/signals";
import {usernameValidator} from "../../../_validators/username.validator";

/**
 * This is exclusively used to register the first user on the server and nothing else
 */
@Component({
  selector: 'app-register',
  templateUrl: './register.component.html',
  styleUrls: ['./register.component.scss'],
  imports: [SplashContainerComponent, NgbTooltip, NgTemplateOutlet, TranslocoDirective, FormFieldDirective, ValidationErrorsComponent, FormField],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RegisterComponent {

  private readonly navService = inject(NavService);
  private readonly router = inject(Router);
  private readonly accountService = inject(AccountService);
  private readonly toastr = inject(ToastrService);
  private readonly memberService = inject(MemberService);

  private readonly formModel = signal({
    username: '',
    email: '',
    password: ''
  });
  protected readonly formGroup = form(this.formModel, path => {
    required(path.username);
    usernameValidator(path.username);
    required(path.password);
    minLength(path.password, 6);
    maxLength(path.password, 256);
    pattern(path.password, /^.{6,256}$/);
  });

  constructor() {
    this.navService.hideNavBar();
    this.navService.hideSideNav();

      this.memberService.adminExists().subscribe(adminExists => {
      if (adminExists) {
        this.router.navigateByUrl('login');
        return;
      }
    });
  }

  submit() {
    if (!this.formGroup().valid()) return;

    this.accountService.register(this.formModel()).subscribe(() => {
      this.toastr.success(translate('toasts.account-registration-complete'));
      this.navService.handleLogin();
    });
  }
}
