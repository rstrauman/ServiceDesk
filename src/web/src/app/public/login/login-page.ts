import {
  ChangeDetectionStrategy,
  Component,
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
import { ActivatedRoute, Router } from '@angular/router';
import { postLoginUrl } from '../../core/auth/areas';
import { AuthService } from '../../core/auth/auth.service';
import { CurrentUser } from '../../core/auth/current-user';
import { retryAfterSeconds, toProblem } from '../../core/http/problem';
import { DEFAULT_PROVIDER_NAME } from '../../core/routing/page-title-strategy';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { SkipLink } from '../../shared/ui/skip-link/skip-link';
import { ThemeToggle } from '../../shared/ui/theme-toggle/theme-toggle';
import { ProblemDetails } from '../../shared/ui/ticket-types';

/** A staff account with no role has no area to land in. */
const NO_AREA: ProblemDetails = { status: 403, code: 'forbidden' };

/**
 * P-1 Sign in (SCREENS §3.1). Public, mobile-first, one column.
 *
 * - Errors go in the problem banner (announced as an alert) and focus moves to it. Every sign-in
 *   failure is the same `invalid-credentials` message; `429` counts down from `Retry-After`.
 * - Submit is blocked while a request is pending (no double submit).
 * - After sign-in: the `returnUrl` if it is safe and in an area the user can open, else the home
 *   area (SCREENS §1).
 * - Branding (logo, provider name) comes with the Configuration story; until then the app name
 *   and the default theme are used.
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
    ProblemBanner,
    ReactiveFormsModule,
    SkipLink,
    ThemeToggle,
  ],
  templateUrl: './login-page.html',
  styleUrl: './login-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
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
  protected readonly showPassword = signal(false);
  protected readonly problem = signal<ProblemDetails | null>(null);
  protected readonly retryAfter = signal<number | null>(null);
  /** "Your session expired" after a 401 redirect (SCREENS §5), until another message replaces it. */
  protected readonly notice = computed<ProblemDetails | null>(() =>
    this.auth.sessionExpired() && !this.problem() ? { status: 401, code: 'unauthenticated' } : null,
  );

  private readonly messages = viewChild.required<ElementRef<HTMLElement>>('messages');
  private readonly emailInput = viewChild.required<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput =
    viewChild.required<ElementRef<HTMLInputElement>>('passwordInput');
  private leaving = false;

  constructor() {
    // Don't make the form wait for `/me`; if it finds a session, leave for the home area.
    if (!this.auth.resolved()) {
      void this.auth.load();
    }
    effect(() => {
      const user = this.auth.user();
      if (user && untracked(this.pending) === false) {
        untracked(() => this.leave(user));
      }
    });
  }

  protected submit(): void {
    if (this.pending() || this.leaving) {
      return; // no double submit (the button stays focusable while pending, aria-disabled)
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      // SCREENS §5: focus moves to the first invalid field; its error is linked to it.
      const first = this.form.controls.email.invalid ? this.emailInput() : this.passwordInput();
      first.nativeElement.focus();
      return;
    }

    this.pending.set(true);
    this.problem.set(null);
    this.retryAfter.set(null);
    this.auth.login(this.form.getRawValue()).subscribe({
      next: (user) => this.leave(user),
      error: (error: unknown) => {
        this.pending.set(false);
        this.showError(toProblem(error), retryAfterSeconds(error));
      },
    });
  }

  protected togglePassword(): void {
    this.showPassword.update((shown) => !shown);
  }

  private leave(user: CurrentUser): void {
    const target = postLoginUrl(user, this.returnUrl);
    if (!target) {
      this.pending.set(false);
      this.showError(NO_AREA, null);
      return;
    }
    this.leaving = true;
    void this.router.navigateByUrl(target, { replaceUrl: true });
  }

  /** Shows the banner, then moves focus to it so keyboard and screen-reader users land on it. */
  private showError(problem: ProblemDetails, retryAfter: number | null): void {
    this.retryAfter.set(retryAfter);
    this.problem.set(problem);
    afterNextRender(
      { write: () => this.messages().nativeElement.focus() },
      { injector: this.injector },
    );
  }
}
