import { LiveAnnouncer } from '@angular/cdk/a11y';
import { Location } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { MatAnchor } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { VerifyEmailRequest } from '../../core/auth/registration';
import { RegistrationService } from '../../core/auth/registration.service';
import { retryAfterSeconds, toProblem } from '../../core/http/problem';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { PublicLayout } from '../public-layout/public-layout';
import { ResendVerification } from '../resend-verification/resend-verification';

type VerifyState = 'verifying' | 'verified' | 'invalid' | 'failed';

const HEADINGS: Record<VerifyState, string> = {
  verifying: 'Verifying your email',
  verified: 'Email verified',
  invalid: 'This link is invalid or has expired',
  failed: "We couldn't verify your email",
};

const VERIFY_EMAIL_PATH = '/verify-email';
/** History-state flag for an entry whose link was verified (holds no token). */
export const VERIFIED_STATE_KEY = 'sdVerified';

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const BASE64URL = /^[A-Za-z0-9_-]+={0,2}$/;

/**
 * P-4 `/verify-email?userId&token` (SCREENS §3.1, B-014), the link from the `VerifyEmail` email.
 * Reachable signed in or not; verifying never signs in.
 *
 * - The parameters are read once, then removed from the address bar at once with
 *   `Location.replaceState`, so the token isn't kept in history or shown on a refresh. That
 *   doesn't trigger a navigation, so the page isn't re-created and route focus doesn't run again.
 * - `verify-email` is called once per page instance (a flag guards it); only a user's Retry after
 *   a network/server error or `429` calls it again, with the same link kept in memory.
 * - Missing or malformed parameters, and any `400` (`invalid-token`), show the invalid state with
 *   a resend form that works like P-3's.
 * - After a `204` the history entry is marked verified (`sdVerified`, no token), so Back, Forward
 *   or a reload shows the success state again without a call.
 * - One `h1` element whose text follows the state, so focus on it is never lost; each outcome is
 *   announced politely. Problems go in the focused banner (`live="off"`).
 */
@Component({
  selector: 'app-verify-email-page',
  imports: [
    MatAnchor,
    MatIcon,
    MatProgressSpinner,
    ProblemBanner,
    PublicLayout,
    ResendVerification,
    RouterLink,
  ],
  templateUrl: './verify-email-page.html',
  styleUrl: './verify-email-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VerifyEmailPage {
  private readonly registration = inject(RegistrationService);
  private readonly announcer = inject(LiveAnnouncer);
  private readonly injector = inject(Injector);

  protected readonly state = signal<VerifyState>('verifying');
  protected readonly heading = computed(() => HEADINGS[this.state()]);
  protected readonly problem = signal<ProblemDetails | null>(null);
  protected readonly retryAfter = signal<number | null>(null);

  private readonly messages = viewChild<ElementRef<HTMLElement>>('messages');
  private readonly headingElement = viewChild.required<ElementRef<HTMLElement>>('headingRef');
  private readonly location = inject(Location);
  private readonly link: VerifyEmailRequest | null;
  private started = false;

  constructor() {
    this.link = readLink(inject(ActivatedRoute).snapshot.queryParamMap);
    stripQuery(this.location);

    if (this.link) {
      this.verify();
    } else if (isVerifiedEntry(this.location.getState())) {
      // Back, Forward or a reload of an entry already verified: show the outcome again,
      // without a token and without calling the API.
      this.finish('verified');
    } else {
      this.finish('invalid');
    }
  }

  /**
   * Retry in the banner (after a network/server error or the `429` countdown). The banner and
   * its button go away, so focus moves to the heading first (it then reads "Verifying your
   * email") instead of falling to `<body>`.
   */
  protected retry(): void {
    this.headingElement().nativeElement.focus();
    this.started = false;
    this.verify();
  }

  private verify(): void {
    if (this.started || !this.link) {
      return; // exactly one call per page; a re-render never sends another
    }
    this.started = true;
    this.state.set('verifying');
    this.problem.set(null);
    this.retryAfter.set(null);
    this.announceAfterRender('Verifying your email');
    this.registration.verifyEmail(this.link).subscribe({
      next: () => {
        this.rememberVerified();
        this.finish('verified');
      },
      error: (error: unknown) => {
        const problem = toProblem(error);
        if (problem.status === 400 && problem.code !== 'antiforgery-failed') {
          this.finish('invalid'); // `invalid-token` (or a malformed body): one answer for all
          return;
        }
        this.retryAfter.set(retryAfterSeconds(error));
        this.problem.set(problem);
        this.state.set('failed');
        afterNextRender(
          { write: () => this.messages()?.nativeElement.focus() },
          { injector: this.injector },
        );
      },
    });
  }

  /**
   * Marks the current history entry (already without its query string) as verified, so Back,
   * Forward or a reload shows "Email verified" instead of "invalid". Only the outcome is stored,
   * never the token. Skipped if the user has already navigated elsewhere.
   */
  private rememberVerified(): void {
    const path = this.location.path(false);
    if (path !== VERIFY_EMAIL_PATH) return;
    const state: unknown = this.location.getState();
    const current = state !== null && typeof state === 'object' ? state : {};
    this.location.replaceState(path, '', { ...current, [VERIFIED_STATE_KEY]: true });
  }

  private finish(state: 'verified' | 'invalid'): void {
    this.state.set(state);
    this.announceAfterRender(HEADINGS[state]);
  }

  /** Polite, after the render, so route focus reading the heading isn't talked over. */
  private announceAfterRender(message: string): void {
    afterNextRender(
      { read: () => void this.announcer.announce(message, 'polite') },
      { injector: this.injector },
    );
  }
}

function isVerifiedEntry(state: unknown): boolean {
  return (
    state !== null &&
    typeof state === 'object' &&
    (state as Record<string, unknown>)[VERIFIED_STATE_KEY] === true
  );
}

function readLink(params: { get(name: string): string | null }): VerifyEmailRequest | null {
  const userId = params.get('userId')?.trim() ?? '';
  const token = params.get('token')?.trim() ?? '';
  return GUID.test(userId) && BASE64URL.test(token) ? { userId, token } : null;
}

/**
 * Replaces the current history entry with the same path minus its query string, keeping the
 * router's history state (its navigation id) so Back and Forward still work.
 */
function stripQuery(location: Location): void {
  const path = location.path(false).split('?')[0];
  if (path !== location.path(false)) {
    location.replaceState(path, '', location.getState());
  }
}
