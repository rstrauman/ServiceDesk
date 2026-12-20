import { LiveAnnouncer } from '@angular/cdk/a11y';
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
  untracked,
  viewChild,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatCheckbox } from '@angular/material/checkbox';
import { MatError, MatFormField, MatLabel, MatSuffix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatTooltip } from '@angular/material/tooltip';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { postLoginUrl } from '../../core/auth/areas';
import { AuthService } from '../../core/auth/auth.service';
import { CurrentUser } from '../../core/auth/current-user';
import { retryAfterSeconds, toProblem } from '../../core/http/problem';
import { DEFAULT_PROVIDER_NAME } from '../../core/routing/page-title-strategy';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import {
  SESSION_CHECK_FAILED,
  problemMessage,
} from '../../shared/ui/problem-banner/problem-messages';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { PublicLayout } from '../public-layout/public-layout';

const SESSION_EXPIRED: ProblemDetails = { status: 401, code: 'unauthenticated' };

/**
 * P-1 Sign in (SCREENS §3.1). Public, mobile-first, one column.
 *
 * - Sign-in errors go in the problem banner and focus moves to it (a named group; the banner has
 *   no live role, so it is read once, through focus). Every sign-in failure is the same
 *   `invalid-credentials` message; `429` counts down from `Retry-After` and blocks submit until
 *   it ends.
 * - Page-state notices (session expired, session check failed) are shown without a live role and
 *   announced politely through `LiveAnnouncer`, after route focus has read the heading.
 * - Submit is blocked while a request is pending (no double submit); the button stays focusable.
 * - After sign-in: the `returnUrl` if it is safe and in an area the user can open, else the home
 *   area, or `/no-access` for a user without one (SCREENS §1, D-051).
 */
@Component({
  selector: 'app-login-page',
  imports: [
    MatButton,
    MatCheckbox,
    MatError,
    MatFormField,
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
    RouterLink,
  ],
  templateUrl: './login-page.html',
  styleUrl: './login-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly announcer = inject(LiveAnnouncer);
  private readonly returnUrl = inject(ActivatedRoute).snapshot.queryParamMap.get('returnUrl');

  protected readonly appName = DEFAULT_PROVIDER_NAME;

  protected readonly form = new FormGroup({
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.email],
    }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    rememberMe: new FormControl(false, { nonNullable: true }),
  });

  protected readonly pending = signal(false);
  /** A `429` countdown from `Retry-After` is running. */
  protected readonly rateLimited = signal(false);
  /** Submit does nothing; the button says so with `aria-disabled` and the busy style. */
  protected readonly blocked = computed(() => this.pending() || this.rateLimited());
  protected readonly showPassword = signal(false);
  protected readonly problem = signal<ProblemDetails | null>(null);
  protected readonly retryAfter = signal<number | null>(null);
  private readonly submitted = signal(false);

  /**
   * A page-state notice while there is no sign-in error: the session check failed (N7), or the
   * session expired (SCREENS §5).
   */
  protected readonly notice = computed<ProblemDetails | null>(() => {
    // Once the user submits, the sign-in outcome is what matters; the notice stays gone.
    if (this.problem() || this.submitted()) return null;
    const failure = this.auth.sessionCheckFailure();
    if (failure) return { ...failure, code: SESSION_CHECK_FAILED };
    return this.auth.sessionExpired() ? SESSION_EXPIRED : null;
  });

  private readonly messages = viewChild.required<ElementRef<HTMLElement>>('messages');
  private readonly emailInput = viewChild.required<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput =
    viewChild.required<ElementRef<HTMLInputElement>>('passwordInput');
  private readonly submitButton = viewChild.required('submitButton', { read: ElementRef });
  private leaving = false;
  private rateLimitTimer: ReturnType<typeof setInterval> | undefined;

  constructor() {
    // Don't make the form wait for `/me`; if it finds a session, leave for the home area. If a
    // guard's check just failed, don't ask again on our own: the banner offers Retry.
    if (!this.auth.resolved() && !this.auth.sessionCheckFailure()) {
      void this.auth.load();
    }
    effect(() => {
      const user = this.auth.user();
      if (user && untracked(this.pending) === false) {
        untracked(() => this.leave(user));
      }
    });

    // Announce each new notice politely once it is on screen. On arrival from a 401 redirect,
    // route focus reads the h1 first; the polite message follows it rather than interrupting.
    effect(() => {
      const notice = this.notice();
      if (notice) {
        const message = problemMessage(notice);
        afterNextRender(
          { read: () => void this.announcer.announce(message, 'polite') },
          { injector: this.injector },
        );
      }
    });

    inject(DestroyRef).onDestroy(() => clearInterval(this.rateLimitTimer));
  }

  protected submit(): void {
    if (this.blocked() || this.leaving) {
      return; // no double submit (the button stays focusable, aria-disabled)
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      // SCREENS §5: focus moves to the first invalid field; its error is linked to it.
      const first = this.form.controls.email.invalid ? this.emailInput() : this.passwordInput();
      first.nativeElement.focus();
      return;
    }

    this.pending.set(true);
    this.submitted.set(true);
    this.problem.set(null);
    this.retryAfter.set(null);
    void this.announcer.announce('Signing in', 'polite');
    this.auth.login(this.form.getRawValue()).subscribe({
      next: (user) => this.leave(user),
      error: (error: unknown) => {
        this.pending.set(false);
        this.showError(toProblem(error), retryAfterSeconds(error));
      },
    });
  }

  /**
   * Retry in the sign-in error banner. The banner (and its button) goes away, so focus moves to
   * the submit button first instead of falling to `<body>`.
   */
  protected retrySubmit(): void {
    this.submitButton().nativeElement.focus();
    this.rateLimited.set(false); // the banner only offers Retry once the countdown is over
    this.submit();
  }

  /** Retry in the "couldn't reach ServiceDesk" banner: ask `/me` again, then continue. */
  protected retrySessionCheck(): void {
    this.emailInput().nativeElement.focus();
    void this.auth.load().then((user) => {
      if (user) this.leave(user);
    });
  }

  protected togglePassword(): void {
    this.showPassword.update((shown) => !shown);
  }

  private leave(user: CurrentUser): void {
    this.leaving = true;
    void this.router.navigateByUrl(postLoginUrl(user, this.returnUrl), { replaceUrl: true });
  }

  /** Shows the banner, then moves focus to it so keyboard and screen-reader users land on it. */
  private showError(problem: ProblemDetails, retryAfter: number | null): void {
    this.retryAfter.set(retryAfter);
    this.problem.set(problem);
    clearInterval(this.rateLimitTimer);
    if (problem.code === 'rate-limited' && retryAfter !== null) {
      this.rateLimited.set(true);
      // A deadline checked every second, like the banner's countdown, so both end together and a
      // throttled background tab still unblocks on time.
      const deadline = Date.now() + retryAfter * 1000;
      this.rateLimitTimer = setInterval(() => {
        if (Date.now() >= deadline) {
          clearInterval(this.rateLimitTimer);
          this.rateLimited.set(false);
        }
      }, 1000);
    }
    afterNextRender(
      { write: () => this.messages().nativeElement.focus() },
      { injector: this.injector },
    );
  }
}
