import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { SKIP_AUTH_REDIRECT } from '../http/http-context';
import { RegisterRequest, ResendVerificationRequest, VerifyEmailRequest } from './registration';

export const AUTH_REGISTER_URL = '/api/auth/register';
export const AUTH_VERIFY_EMAIL_URL = '/api/auth/verify-email';
export const AUTH_RESEND_VERIFICATION_URL = '/api/auth/resend-verification';

/** The server's input rules (B-014 AC 1, D-015), mirrored by the forms. */
export const DISPLAY_NAME_MAX = 100;
export const EMAIL_MAX = 256;
export const PASSWORD_MIN = 12;
export const PASSWORD_MAX = 128;

/**
 * Consumer self-registration and email verification (B-014). All three calls are anonymous, go
 * through the antiforgery interceptor like any unsafe call, and never sign the user in, so the
 * `AuthService` state is not touched. Errors are left to the caller (the pages show them).
 */
@Injectable({ providedIn: 'root' })
export class RegistrationService {
  private readonly http = inject(HttpClient);

  /** `202` for every valid input, new or existing email alike (no enumeration). */
  register(request: RegisterRequest): Observable<void> {
    return this.post(AUTH_REGISTER_URL, request);
  }

  /**
   * Sets the password from the emailed link: `204` (doesn't sign in); `400 invalid-token` for any
   * bad, expired, used or unknown link; `400 validation` for the password.
   */
  verifyEmail(request: VerifyEmailRequest): Observable<void> {
    return this.post(AUTH_VERIFY_EMAIL_URL, request);
  }

  /** Always `202`, whether or not a link was sent. */
  resendVerification(request: ResendVerificationRequest): Observable<void> {
    return this.post(AUTH_RESEND_VERIFICATION_URL, request);
  }

  private post(url: string, body: object): Observable<void> {
    // A 401 here can't mean "session expired" (anonymous endpoints), so no sign-in redirect.
    const context = new HttpContext().set(SKIP_AUTH_REDIRECT, true);
    // JSON response type (an empty 202/204 body parses to null), so error bodies stay Problem
    // Details objects for `toProblem`.
    return this.http.post<unknown>(url, body, { context }).pipe(map(() => undefined));
  }
}
