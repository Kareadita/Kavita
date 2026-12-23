import {inject} from '@angular/core';
import {HttpContextToken, HttpEvent, HttpHandlerFn, HttpInterceptorFn, HttpRequest} from '@angular/common/http';
import {EMPTY, Observable, switchMap, throwError} from 'rxjs';
import {ToastrService} from '@openng/ngx-toastr';
import {catchError} from 'rxjs/operators';
import {AccountService} from '../_services/account.service';
import {translate} from "@jsverse/transloco";
import {AUTH_URL_KEY} from "../_guards/auth.guard";
import {APP_BASE_HREF} from "@angular/common";

const REFRESH_URL_FRAGMENT = '/api/account/refresh-token';

/** Set on a request whose caller handles failure itself, so the user sees no toast. A 401 is still handled here */
export const SKIP_ERROR_TOAST = new HttpContextToken<boolean>(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toastr = inject(ToastrService);
  const accountService = inject(AccountService);
  const baseURL = inject(APP_BASE_HREF);

  const handleError = (req: HttpRequest<unknown>, error: any, next: HttpHandlerFn, allowRefresh: boolean): Observable<HttpEvent<unknown>> => {
    if (error === undefined || error === null) {
      return throwError(() => error);
    }

    if (error.status !== 401 && req.context.get(SKIP_ERROR_TOAST)) {
      return throwError(() => error);
    }

    switch (error.status) {
      case 400:
        handleValidationError(error, toastr);
        break;
      case 401:
        if (allowRefresh && !req.url.endsWith(REFRESH_URL_FRAGMENT) && accountService.currentUser()?.token) {
          return accountService.refreshToken().pipe(
            switchMap(tokens => {
              if (!tokens.token) {
                handleAuthError(req, error, accountService, toastr, baseURL);
                return throwError(() => error);
              }

              const retryRequest = req.clone({
                setHeaders: {
                  Authorization: `Bearer ${tokens.token}`
                }
              });

              return next(retryRequest).pipe(
                catchError(err => handleError(retryRequest, err, next, false))
              );
            })
          )
        }

        handleAuthError(req, error, accountService, toastr, baseURL);
        break;
      case 403:
        handleForbiddenError(error, toastr);
        break;
      case 404:
        handleNotFound(toastr);
        break;
      case 500:
        handleServerException(error, toastr);
        break;
      case 413:
        handlePayloadTooLargeException(toastr);
        break;
      default:
        const genericError = translate('errors.generic');
        if (toastr.previousToastMessage !== 'Something unexpected went wrong.' &&
          toastr.previousToastMessage !== genericError) {
          toast(genericError, toastr);
        }
        console.error(error);
        break;
    }
    return throwError(() => error);
  }

  return next(req).pipe(
    catchError(err => handleError(req, err, next, true))
  );
};

function handleValidationError(error: any, toastr: ToastrService) {
  if (Array.isArray(error.error)) {
    const modalStateErrors: any[] = [];
    if (error.error.length > 0 && error.error[0].hasOwnProperty('message')) {
      if (error.error[0].details === null) {
        error.error.forEach((issue: {status: string, details: string, message: string}) => {
          modalStateErrors.push(issue.message);
        });
      } else {
        error.error.forEach((issue: {status: string, details: string, message: string}) => {
          modalStateErrors.push(issue.details);
        });
      }
    } else {
      error.error.forEach((issue: {code: string, description: string}) => {
        modalStateErrors.push(issue.description);
      });
    }
    throw modalStateErrors.flat();
  } else if (error.error && error.error.errors) {
    const modalStateErrors = [];
    for (const key in error.error.errors) {
      if (error.error.errors[key]) {
        modalStateErrors.push(error.error.errors[key]);
      }
    }
    throw modalStateErrors.flat();
  } else {
    console.error('error:', error);
    if (error.statusText === 'Bad Request') {
      if (error.error instanceof Blob) {
        toast('errors.download', toastr, error.status);
        return;
      }
      toast(extractMessage(error.error), toastr,
        translate('errors.error-code', {num: error.status}));
    } else {
      toast(error.statusText === 'OK' ? extractMessage(error.error) : error.statusText,
        toastr,
        translate('errors.error-code', {num: error.status}));
    }
  }
}


function extractMessage(body: any): string {
  if (typeof body === 'string') return body;
  const msg = body?.message ?? body?.detail ?? body?.title;
  return typeof msg === 'string' && msg.trim() !== '' ? msg : translate('errors.generic');
}

function handleForbiddenError(error: any, toastr: ToastrService) {
  const msg = error.error?.message ?? error.error;
  if (typeof msg === 'string' && msg.trim() !== '') {
    toast(msg, toastr);
    return;
  }
  toast('errors.generic', toastr);
}

function handleNotFound(toastr: ToastrService) {
  toast('errors.not-found', toastr);
}

function handlePayloadTooLargeException(toastr: ToastrService) {
  toast('errors.upload-too-large', toastr);
}

function handleServerException(error: any, toastr: ToastrService) {
  const err = error.error;
  if (err.hasOwnProperty('message') && err.message.trim() !== '') {
    if (err.message !== 'User is not authenticated' && error.message !== 'errors.user-not-auth') {
      console.error('500 error: ', error);
    }
    toast(err.message, toastr);
    return;
  }
  if (error.hasOwnProperty('message') && error.message.trim() !== '') {
    if (error.message !== 'User is not authenticated' && error.message !== 'errors.user-not-auth') {
      console.error('500 error: ', error);
    }
    return;
  }

  toast('errors.unknown-crit', toastr);
  console.error('500 error:', error);
}

function handleAuthError(
  req: HttpRequest<unknown>,
  error: any,
  accountService: AccountService,
  toastr: ToastrService,
  baseURL: string
) {
  if (location.href.includes('/registration/confirm-email?token=')) {
    return;
  }

  const path = window.location.pathname;
  if (path !== '/login' && !path.startsWith(baseURL + "registration") && path !== '') {
    localStorage.setItem(AUTH_URL_KEY, path);
  }

  const hadSession = !!accountService.currentUser();
  const authMsg = typeof error.error === 'string' ? error.error : error.error?.message;
  if (hadSession && typeof authMsg === 'string' && authMsg.trim() !== '' && authMsg !== 'Unauthorized') {
    toast(authMsg, toastr);
  }

  accountService.logout(req.method === 'GET' && req.url.endsWith('/api/account'));
}

function toast(message: string, toastr: ToastrService, title?: string | number) {
  const titleStr = typeof title === 'number' ? title.toString() : title;
  if ((message + '').startsWith('errors.')) {
    toastr.error(translate(message), titleStr);
  } else {
    toastr.error(message, titleStr);
  }
}
