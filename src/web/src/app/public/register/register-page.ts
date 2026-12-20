import { LiveAnnouncer } from '@angular/cdk/a11y';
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
import { MatButton } from '@angular/material/button';
import { MatError, MatFormField, MatLabel } from '@angular/material/form-field';
import { MatInput } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { Router, RouterLink } from '@angular/router';
import { homeUrl } from '../../core/auth/areas';
import { AuthService } from '../../core/auth/auth.service';
import {
  DISPLAY_NAME_MAX,
  EMAIL_MAX,
  RegistrationService,
} from '../../core/auth/registration.service';
import { retryAfterSeconds, toProblem } from '../../core/http/problem';
import { DEFAULT_PROVIDER_NAME } from '../../core/routing/page-title-strategy';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { RateLimitGate, applyServerErrors, trimmedLength } from '../form-support';
import { PublicLayout } from '../public-layout/public-layout';

type Field = 'displayName' | 'email';
const FIELD_ORDER: readonly Field[] = ['displayName', 'email'];

/** Router state P-2 hands to P-3. The email never goes in the URL. */
export interface CheckEmailState {
  readonly email: string;
}

/**
 * P-2 Create account (SCREENS §3.1, B-014): consumers only (D-014).
 *
 * - Name and email only: the password is set on the emailed link, on P-4 (D-054). Client
 *   validation mirrors the server's (name 1–100 after trimming, email ≤ 256).
 * - `400 validation` errors go on their fields and focus the first; other problems go in the
 *   focused banner (`live="off"`), `429` counts down from `Retry-After` (P-1 pattern).
 * - `202` always ends on P-3 with the email in router state, never in the URL. Registering does
 *   not sign in.
 * - A signed-in user goes to their home area: `guestGuard` when the session is already known,
 *   and this page after `/me` finds one (like P-1).
 */
@Component({
  selector: 'app-register-page',
  imports: [
    MatButton,
    MatError,
    MatFormField,
    MatInput,
    MatLabel,
    MatProgressSpinner,
    ProblemBanner,
    PublicLayout,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './register-page.html',
  styleUrl: './register-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly registration = inject(RegistrationService);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly announcer = inject(LiveAnnouncer);

  protected readonly appName = DEFAULT_PROVIDER_NAME;
  protected readonly limits = { DISPLAY_NAME_MAX, EMAIL_MAX };

  protected readonly form = new FormGroup({
    displayName: new FormControl('', {
      nonNullable: true,
      validators: [trimmedLength(DISPLAY_NAME_MAX)],
    }),
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.email, Validators.maxLength(EMAIL_MAX)],
    }),
  });

  protected readonly pending = signal(false);
  private readonly rateLimit = new RateLimitGate();
  /** Submit does nothing; the button says so with `aria-disabled` and the busy style. */
  protected readonly blocked = computed(() => this.pending() || this.rateLimit.active());
  protected readonly problem = signal<ProblemDetails | null>(null);
  protected readonly retryAfter = signal<number | null>(null);

  private readonly messages = viewChild.required<ElementRef<HTMLElement>>('messages');
  private readonly displayNameInput =
    viewChild.required<ElementRef<HTMLInputElement>>('displayNameInput');
  private readonly emailInput = viewChild.required<ElementRef<HTMLInputElement>>('emailInput');
  private readonly submitButton = viewChild.required('submitButton', { read: ElementRef });
  private leaving = false;

  constructor() {
    // A session found by `/me` (the guard doesn't wait for it) → the home area, as on P-1. A
    // failed check changes nothing here: registering doesn't need to know.
    if (!this.auth.resolved()) {
      void this.auth.load();
    }
    effect(() => {
      const user = this.auth.user();
      if (user && !this.leaving) {
        this.leaving = true;
        untracked(() => void this.router.navigateByUrl(homeUrl(user), { replaceUrl: true }));
      }
    });
  }

  protected submit(): void {
    if (this.blocked() || this.leaving) {
      return; // no double submit (the button stays focusable, aria-disabled)
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstInvalid();
      return;
    }

    const { displayName, email } = this.form.getRawValue();
    const request = { displayName: displayName.trim(), email: email.trim() };
    this.pending.set(true);
    this.problem.set(null);
    this.retryAfter.set(null);
    void this.announcer.announce('Creating your account', 'polite');
    this.registration.register(request).subscribe({
      next: () => {
        this.leaving = true;
        const state: CheckEmailState = { email: request.email };
        void this.router.navigateByUrl('/check-email', { state });
      },
      error: (error: unknown) => {
        this.pending.set(false);
        this.showError(toProblem(error), retryAfterSeconds(error));
      },
    });
  }

  /** Retry in the banner: focus the submit button first, since the banner goes away. */
  protected retrySubmit(): void {
    this.submitButton().nativeElement.focus();
    this.rateLimit.stop(); // the banner only offers Retry once the countdown is over
    this.submit();
  }

  /** The message for a server-side error on a field, if any. */
  protected serverError(field: Field): string | null {
    const error: unknown = this.form.controls[field].getError('server');
    return typeof error === 'string' ? error : null;
  }

  private showError(problem: ProblemDetails, retryAfter: number | null): void {
    // SCREENS §5: `400 validation` errors go inline, and focus moves to the first invalid field.
    if (applyServerErrors(this.form, problem).length > 0) {
      afterNextRender({ write: () => this.focusFirstInvalid() }, { injector: this.injector });
      return;
    }
    this.retryAfter.set(retryAfter);
    this.problem.set(problem);
    if (problem.code === 'rate-limited' && retryAfter !== null) {
      this.rateLimit.start(retryAfter);
    }
    afterNextRender(
      { write: () => this.messages().nativeElement.focus() },
      { injector: this.injector },
    );
  }

  private focusFirstInvalid(): void {
    const first = FIELD_ORDER.find((field) => this.form.controls[field].invalid);
    const inputs = { displayName: this.displayNameInput, email: this.emailInput };
    if (first) inputs[first]().nativeElement.focus();
  }
}
