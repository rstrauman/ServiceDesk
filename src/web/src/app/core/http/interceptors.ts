import {
  HttpContext,
  HttpErrorResponse,
  HttpEventType,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
  HttpXsrfTokenExtractor,
} from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { Observable, catchError, concatMap, filter, of, take, throwError } from 'rxjs';
import { AUTH_ME_URL, AuthService } from '../auth/auth.service';
import { SKIP_AUTH_REDIRECT, XSRF_HEADER_NAME, XSRF_RETRIED } from './http-context';
import { problemCode } from './problem';

/** Only calls to our own API are handled; anything else passes straight through. */
function isApiCall(req: HttpRequest<unknown>): boolean {
  return req.url.startsWith('/api/');
}

/**
 * `401` from any API call → forget the user and go to `/login?returnUrl=<current URL>`
 * (SCREENS §5). Calls that expect a 401 (the `/me` bootstrap, login, logout) opt out with
 * `SKIP_AUTH_REDIRECT`. The error still reaches the caller.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isApiCall(req) || req.context.get(SKIP_AUTH_REDIRECT)) {
    return next(req);
  }
  // Resolved lazily: the error arrives outside the injection context.
  const injector = inject(Injector);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        injector.get(AuthService).handleUnauthenticated();
      }
      return throwError(() => error);
    }),
  );
};

/**
 * `400 antiforgery-failed` → fetch a fresh XSRF token, then retry the request **exactly once**
 * (API_CONTRACTS §1.2; #12 carry-over from the #5 review). The token is bound to the user and
 * reissued after login and logout, so a tab can hold a stale one.
 *
 * - The fresh cookie comes from `GET /api/auth/me`: the Host reissues `XSRF-TOKEN` on GETs. Its
 *   outcome doesn't matter (a `401` just means signed out), only the cookie it brings.
 * - Angular's XSRF interceptor runs before this one and has already set the old header, so the
 *   retry sets the header itself from the (now fresh) cookie.
 * - The retry is marked `XSRF_RETRIED` and is sent past this interceptor, so a second failure
 *   goes back to the caller. There is never a second retry and never a loop.
 */
export const antiforgeryRetryInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isApiCall(req) || req.context.get(XSRF_RETRIED)) {
    return next(req);
  }
  const tokens = inject(HttpXsrfTokenExtractor);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 400) {
        return throwError(() => error);
      }
      if (problemCode(error) !== 'antiforgery-failed') {
        return throwError(() => error);
      }
      return refreshToken(next).pipe(concatMap(() => next(withFreshToken(req, tokens.getToken()))));
    }),
  );
};

/** Any response to `GET /me` carries the reissued cookie; only a network failure ends here. */
function refreshToken(next: HttpHandlerFn): Observable<unknown> {
  const context = new HttpContext().set(SKIP_AUTH_REDIRECT, true).set(XSRF_RETRIED, true);
  const refresh = new HttpRequest('GET', AUTH_ME_URL, { context });
  return next(refresh).pipe(
    // Wait for the response itself, not just the "sent" event.
    filter((event) => event.type === HttpEventType.Response),
    take(1),
    catchError((error: unknown) =>
      error instanceof HttpErrorResponse && error.status !== 0 ? of(null) : throwError(() => error),
    ),
  );
}

function withFreshToken(req: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> {
  // A copy: HttpContext.set mutates, and the caller may resubscribe to the original request.
  const context = new HttpContext();
  for (const key of req.context.keys()) {
    context.set(key, req.context.get(key));
  }
  context.set(XSRF_RETRIED, true);
  return token === null
    ? req.clone({ context, headers: req.headers.delete(XSRF_HEADER_NAME) })
    : req.clone({ context, setHeaders: { [XSRF_HEADER_NAME]: token } });
}
