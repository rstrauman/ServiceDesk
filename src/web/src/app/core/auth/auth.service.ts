import { HttpClient, HttpContext, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, firstValueFrom, map, of, tap, throwError } from 'rxjs';
import { SKIP_AUTH_REDIRECT } from '../http/http-context';
import { toProblem } from '../http/problem';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { Area, areaOfUrl, areasOf, homeUrl } from './areas';
import { CurrentUser, LoginRequest } from './current-user';

export const AUTH_ME_URL = '/api/auth/me';
export const AUTH_LOGIN_URL = '/api/auth/login';
export const AUTH_LOGOUT_URL = '/api/auth/logout';

/**
 * Who is signed in (B-012), as signals.
 *
 * The user is loaded lazily from `GET /api/auth/me`, by the first area guard or by the sign-in
 * page, not at app start: public pages render without waiting for it, and area guards wait, so
 * no shell is shown before the user is known. A `401` from `/me` means signed out.
 *
 * Nothing is kept in web storage: the session is the `HttpOnly` cookie, and this state lives in
 * memory only (SECURITY §1).
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  /** `undefined` until known; `null` when signed out. */
  private readonly state = signal<CurrentUser | null | undefined>(undefined);
  private readonly expired = signal(false);
  private readonly checkFailed = signal<ProblemDetails | null>(null);
  /** Bumped on every explicit change, so a slower in-flight `/me` can't overwrite it. */
  private generation = 0;
  private inFlight: Promise<CurrentUser | null> | null = null;

  /** The signed-in user, or `null` (signed out, or not known yet). */
  readonly user = computed(() => this.state() ?? null);
  /** Whether `/me` has answered (or login/logout has settled the state). */
  readonly resolved = computed(() => this.state() !== undefined);
  readonly areas = computed<Area[]>(() => {
    const user = this.user();
    return user ? areasOf(user) : [];
  });
  readonly homeUrl = computed(() => {
    const user = this.user();
    return user ? homeUrl(user) : null;
  });
  /** Set when an API call got `401`; the sign-in page shows "Your session expired" (SCREENS §5). */
  readonly sessionExpired = this.expired.asReadonly();
  /**
   * The last `/me` failure that wasn't a `401` (network, 5xx): whether a session exists is
   * unknown, so the sign-in page says the server couldn't be reached instead of just showing the
   * form. Cleared when `/me` answers or the state is set.
   */
  readonly sessionCheckFailure = this.checkFailed.asReadonly();

  /**
   * Resolves the current user, calling `/me` at most once at a time. Concurrent callers share
   * the request. `401` settles the state as signed out; other failures (network, 5xx) resolve
   * `null` without settling it, so the next guard asks again.
   */
  load(): Promise<CurrentUser | null> {
    const known = this.state();
    if (known !== undefined) {
      return Promise.resolve(known);
    }
    if (this.inFlight) {
      return this.inFlight;
    }
    const generation = this.generation;
    this.checkFailed.set(null);
    const request = firstValueFrom(
      this.http.get<CurrentUser>(AUTH_ME_URL, { context: skipAuthRedirect() }),
    ).then(
      (user) => {
        if (generation === this.generation) this.state.set(user);
        return this.state() ?? null;
      },
      (error: unknown) => {
        if (generation === this.generation) {
          if (error instanceof HttpErrorResponse && error.status === 401) {
            this.state.set(null);
          } else {
            this.checkFailed.set(toProblem(error));
          }
        }
        return this.state() ?? null;
      },
    );
    this.inFlight = request;
    // `request` never rejects (both branches above return), so this chain can't either.
    void request.finally(() => {
      if (this.inFlight === request) this.inFlight = null;
    });
    return request;
  }

  /** `POST /api/auth/login`. Errors are left to the caller (P-1 shows them in its banner). */
  login(request: LoginRequest): Observable<CurrentUser> {
    return this.http
      .post<CurrentUser>(AUTH_LOGIN_URL, request, { context: skipAuthRedirect() })
      .pipe(
        tap((user) => {
          this.set(user);
          this.expired.set(false);
        }),
      );
  }

  /**
   * `POST /api/auth/logout`, then clears the user and goes to `/login`. A `401` means the session
   * had already ended, which is the outcome asked for. Other failures are rethrown and the user
   * stays signed in here, because the session cookie may still be valid on the server.
   */
  signOut(): Observable<void> {
    return this.http.post<void>(AUTH_LOGOUT_URL, null, { context: skipAuthRedirect() }).pipe(
      map(() => undefined),
      catchError((error: unknown) =>
        error instanceof HttpErrorResponse && error.status === 401
          ? of(undefined)
          : throwError(() => error),
      ),
      tap(() => {
        this.set(null);
        this.expired.set(false);
        void this.router.navigateByUrl('/login');
      }),
    );
  }

  /**
   * A call outside the auth endpoints got `401` (session expired, password changed elsewhere,
   * deactivated): forget the user and go to sign-in, coming back here afterwards.
   */
  handleUnauthenticated(): void {
    const wasSignedIn = this.state() !== null;
    this.set(null);
    const current = this.router.url;
    if (areaOfUrl(current) === null) {
      return; // on a public page (sign-in itself) or before the first navigation finished
    }
    if (wasSignedIn) {
      this.expired.set(true);
    }
    void this.router.navigate(['/login'], { queryParams: { returnUrl: current } });
  }

  /** Sets the user directly (after login, and in tests). */
  set(user: CurrentUser | null): void {
    this.generation++;
    this.checkFailed.set(null);
    this.state.set(user);
  }
}

function skipAuthRedirect(): HttpContext {
  return new HttpContext().set(SKIP_AUTH_REDIRECT, true);
}
