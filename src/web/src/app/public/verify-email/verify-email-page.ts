import { LiveAnnouncer } from '@angular/cdk/a11y';
import { Location } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatAnchor, MatButton, MatIconButton } from '@angular/material/button';
import { MatError, MatFormField, MatHint, MatLabel, MatSuffix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatTooltip } from '@angular/material/tooltip';
import { ActivatedRoute, RouterLink } from '@angular/router';
import {
  PASSWORD_MAX,
  PASSWORD_MIN,
  RegistrationService,
} from '../../core/auth/registration.service';
import { retryAfterSeconds, toProblem } from '../../core/http/problem';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { RateLimitGate, applyServerErrors } from '../form-support';
import { PublicLayout } from '../public-layout/public-layout';
import { ResendVerification } from '../resend-verification/resend-verification';

type PageState = 'form' | 'verified' | 'invalid';
/** Where the password's length stands, for the live hint. */
export type LengthState = 'short' | 'ok' | 'long';

const HEADINGS: Record<PageState, string> = {
  form: 'Set your password',
  verified: 'Your account is ready',
  invalid: 'This link is invalid, expired or already used',
};

/** Hidden after the visible count, so the hint's meaning isn't only in its icon and colour. */
const LENGTH_SUFFIX: Record<LengthState, string> = {
  short: ', too short',
  ok: ', length OK',
  long: ', too long',
};

/** Said politely when the length state changes (not on every keystroke). */
export const LENGTH_ANNOUNCEMENTS: Record<LengthState, string> = {
  short: `Password is too short. Use at least ${PASSWORD_MIN} characters.`,
  ok: 'Password length is OK.',
  long: `Password is too long. Use ${PASSWORD_MAX} characters or fewer.`,
};

const VERIFY_EMAIL_PATH = '/verify-email';
/** History-state flag for an entry whose password was set (holds no token). */
export const VERIFIED_STATE_KEY = 'sdVerified';

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const BASE64URL = /^[A-Za-z0-9_-]+={0,2}$/;

interface Link {
  readonly userId: string;
  readonly token: string;
}

/**
 * P-4 `/verify-email?userId&token` "Set your password" (SCREENS §3.1, D-054): the link from the
 * `VerifyEmail` email. The password is chosen here; `verify-email` sets it, confirms the email
 * and ends every other link in one step. It never signs in. Reachable signed in or not.
 *
 * - On load the parameters are read, kept **in memory only**, and removed from the address bar
 *   at once (`Location.replaceState`, no new navigation), so the token isn't kept in history.
 *   Nothing is called on load. A reload before submitting therefore has no link: the invalid
 *   state, with a resend form.
 * - The password has the live length hint with a count; its state change (too short, OK, too
 *   long) is announced politely, not every keystroke. Client validation: 12–128, not only
 *   whitespace, never trimmed.
 * - `204` → "Your account is ready", and the history entry is marked `sdVerified` (no token) so
 *   Back, Forward or a reload shows it again without a call. `400 invalid-token` → the invalid
 *   state. `400 validation` → on the field. `429`, 5xx, network → the focused banner with Retry,
 *   keeping the typed password.
 * - The request is tied to the page's `DestroyRef`: after the page is destroyed nothing runs (no
 *   callbacks, focus, announcements or history marking).
 * - One `h1` whose text follows the state; after a submit outcome, focus moves to it.
 */
@Component({
  selector: 'app-verify-email-page',
  imports: [
    MatAnchor,
    MatButton,
    MatError,
    MatFormField,
    MatHint,
    MatIcon,
    MatIconButton,
    MatInput,
    MatLabel,
    MatProgressSpinner,
    MatSuffix,
    MatTooltip,
    ProblemBanner,
    PublicLayout,
    ReactiveFormsModule,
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
  private readonly destroyRef = inject(DestroyRef);
  private readonly location = inject(Location);

  protected readonly limits = { PASSWORD_MIN, PASSWORD_MAX };

  protected readonly form = new FormGroup({
    password: new FormControl('', {
      nonNullable: true,
      validators: [
        Validators.required,
        Validators.minLength(PASSWORD_MIN),
        Validators.maxLength(PASSWORD_MAX),
        notOnlyWhitespace,
      ],
    }),
  });

  private readonly password = toSignal(this.form.controls.password.valueChanges, {
    initialValue: '',
  });
  /** Characters typed so far, for the live hint. */
  protected readonly passwordLength = computed(() => this.password().length);
  protected readonly lengthState = computed<LengthState>(() => {
    const length = this.passwordLength();
    return length < PASSWORD_MIN ? 'short' : length > PASSWORD_MAX ? 'long' : 'ok';
  });
  protected readonly lengthSuffix = computed(() => LENGTH_SUFFIX[this.lengthState()]);

  protected readonly state = signal<PageState>('form');
  protected readonly heading = computed(() => HEADINGS[this.state()]);
  /** The page opened without a usable link (a reload, or a link cut short). */
  protected readonly noLink: boolean;
  protected readonly pending = signal(false);
  private readonly rateLimit = new RateLimitGate();
  protected readonly blocked = computed(() => this.pending() || this.rateLimit.active());
  protected readonly showPassword = signal(false);
  protected readonly problem = signal<ProblemDetails | null>(null);
  protected readonly retryAfter = signal<number | null>(null);

  private readonly messages = viewChild<ElementRef<HTMLElement>>('messages');
  private readonly headingElement = viewChild.required<ElementRef<HTMLElement>>('headingRef');
  private readonly passwordInput = viewChild<ElementRef<HTMLInputElement>>('passwordInput');
  private readonly submitButton = viewChild<string, ElementRef<HTMLElement>>('submitButton', {
    read: ElementRef,
  });
  private readonly link: Link | null;
  /** The router's id for the history entry this page started on. */
  private readonly entryId: unknown;

  constructor() {
    this.link = readLink(inject(ActivatedRoute).snapshot.queryParamMap);
    stripQuery(this.location);
    this.entryId = navigationId(this.location.getState());
    this.noLink = this.link === null;

    if (!this.link) {
      // Back, Forward or a reload of an entry whose password was set: show that again, with no
      // call. Anything else without a link is the invalid state.
      this.state.set(isVerifiedEntry(this.location.getState()) ? 'verified' : 'invalid');
    }

    // The hint is visible all the time; only a change of its state is announced.
    let previous = this.lengthState();
    effect(() => {
      const current = this.lengthState();
      if (current === previous) return;
      previous = current;
      void this.announcer.announce(LENGTH_ANNOUNCEMENTS[current], 'polite');
    });
  }

  protected submit(): void {
    const link = this.link;
    if (this.blocked() || !link || this.state() !== 'form') {
      return; // no double submit (the button stays focusable, aria-disabled)
    }
    const control = this.form.controls.password;
    if (control.invalid) {
      control.markAsTouched();
      this.passwordInput()?.nativeElement.focus();
      return;
    }

    this.pending.set(true);
    this.problem.set(null);
    this.retryAfter.set(null);
    void this.announcer.announce('Setting your password', 'polite');
    this.registration
      .verifyEmail({ ...link, password: control.value }) // never trimmed
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.pending.set(false);
          this.rememberVerified();
          this.showOutcome('verified');
        },
        error: (error: unknown) => {
          this.pending.set(false);
          this.showError(toProblem(error), retryAfterSeconds(error));
        },
      });
  }

  /** Retry in the banner: the banner goes away, so focus moves to the submit button first. */
  protected retry(): void {
    this.submitButton()?.nativeElement.focus();
    this.rateLimit.stop(); // the banner only offers Retry once the countdown is over
    this.submit();
  }

  protected togglePassword(): void {
    this.showPassword.update((shown) => !shown);
  }

  protected serverError(): string | null {
    const error: unknown = this.form.controls.password.getError('server');
    return typeof error === 'string' ? error : null;
  }

  private showError(problem: ProblemDetails, retryAfter: number | null): void {
    if (problem.status === 400 && problem.code === 'invalid-token') {
      this.showOutcome('invalid');
      return;
    }
    if (applyServerErrors(this.form, problem).length > 0) {
      afterNextRender(
        { write: () => this.passwordInput()?.nativeElement.focus() },
        { injector: this.injector },
      );
      return;
    }
    this.retryAfter.set(retryAfter);
    this.problem.set(problem);
    if (problem.code === 'rate-limited' && retryAfter !== null) {
      this.rateLimit.start(retryAfter);
    }
    afterNextRender(
      { write: () => this.messages()?.nativeElement.focus() },
      { injector: this.injector },
    );
  }

  /** The form goes away, so focus moves to the heading, which now names the outcome. */
  private showOutcome(state: 'verified' | 'invalid'): void {
    this.state.set(state);
    afterNextRender(
      { write: () => this.headingElement().nativeElement.focus() },
      { injector: this.injector },
    );
  }

  /**
   * Marks the history entry (already without its query string) as verified, so Back, Forward or
   * a reload shows the success state. Only the outcome is stored, never the token. Only when the
   * current entry is still the one this page started on.
   */
  private rememberVerified(): void {
    const path = this.location.path(false);
    const state: unknown = this.location.getState();
    if (path !== VERIFY_EMAIL_PATH || navigationId(state) !== this.entryId) return;
    const current = state !== null && typeof state === 'object' ? state : {};
    this.location.replaceState(path, '', { ...current, [VERIFIED_STATE_KEY]: true });
  }
}

function notOnlyWhitespace(control: AbstractControl): ValidationErrors | null {
  const value: unknown = control.value;
  return typeof value === 'string' && value.length > 0 && value.trim().length === 0
    ? { whitespace: true }
    : null;
}

function navigationId(state: unknown): unknown {
  return state !== null && typeof state === 'object'
    ? (state as Record<string, unknown>)['navigationId']
    : undefined;
}

function isVerifiedEntry(state: unknown): boolean {
  return (
    state !== null &&
    typeof state === 'object' &&
    (state as Record<string, unknown>)[VERIFIED_STATE_KEY] === true
  );
}

function readLink(params: { get(name: string): string | null }): Link | null {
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
