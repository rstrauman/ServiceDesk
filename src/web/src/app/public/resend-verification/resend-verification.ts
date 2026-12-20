import { LiveAnnouncer } from '@angular/cdk/a11y';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatError, MatFormField, MatLabel } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { EMAIL_MAX, RegistrationService } from '../../core/auth/registration.service';
import { retryAfterSeconds, toProblem } from '../../core/http/problem';
import { SCHEDULE } from '../../core/time/timer';
import { ProblemBanner } from '../../shared/ui/problem-banner/problem-banner';
import { ProblemDetails } from '../../shared/ui/ticket-types';
import { RateLimitGate } from '../form-support';

/** Client cooldown between resends (B-014 AC 10). */
export const RESEND_COOLDOWN_MS = 60_000;

export const RESEND_CONFIRMATION = "If that address is waiting for a password, we've sent a new link.";

/**
 * "Resend the link" (P-3, and P-4's invalid-link state). Calls `resend-verification`, which is
 * always `202`, then shows one neutral confirmation whatever the account's state (no enumeration).
 *
 * - With a known `email` it is a single button; without one it asks for the email first.
 * - After a send, the button is blocked for 60 s (through `SCHEDULE`, so tests control time),
 *   with a visible hint linked to it.
 * - The confirmation is shown without a live role and announced politely (`LiveAnnouncer`).
 *   Problems go in the focused banner (`live="off"`), `429` counts down (P-1 pattern), and a
 *   `400 validation` on `email` shows on the field.
 */
@Component({
  selector: 'app-resend-verification',
  imports: [
    MatButton,
    MatError,
    MatFormField,
    MatIcon,
    MatInput,
    MatLabel,
    MatProgressSpinner,
    ProblemBanner,
    ReactiveFormsModule,
  ],
  templateUrl: './resend-verification.html',
  styleUrl: './resend-verification.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResendVerification {
  private readonly registration = inject(RegistrationService);
  private readonly announcer = inject(LiveAnnouncer);
  private readonly injector = inject(Injector);
  private readonly schedule = inject(SCHEDULE);

  protected readonly confirmation = RESEND_CONFIRMATION;

  /** The address to resend to; `null` asks for it. */
  readonly email = input<string | null>(null);

  protected readonly emailControl = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.email, Validators.maxLength(EMAIL_MAX)],
  });
  /** Only for `ngSubmit`; with a known `email` the field isn't rendered or checked. */
  protected readonly form = new FormGroup({ email: this.emailControl });

  protected readonly pending = signal(false);
  protected readonly coolingDown = signal(false);
  protected readonly sent = signal(false);
  private readonly rateLimit = new RateLimitGate();
  protected readonly blocked = computed(
    () => this.pending() || this.coolingDown() || this.rateLimit.active(),
  );
  protected readonly problem = signal<ProblemDetails | null>(null);
  protected readonly retryAfter = signal<number | null>(null);

  private readonly messages = viewChild.required<ElementRef<HTMLElement>>('messages');
  private readonly emailInput = viewChild<ElementRef<HTMLInputElement>>('emailInput');
  private readonly button = viewChild.required('resendButton', { read: ElementRef });
  private cancelCooldown: (() => void) | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.cancelCooldown?.());
  }

  /** A server-side message on the email field (`400 validation`); it goes on the next edit. */
  protected serverError(): string | null {
    const error: unknown = this.emailControl.getError('server');
    return typeof error === 'string' ? error : null;
  }

  protected resend(): void {
    if (this.blocked()) {
      return; // the button stays focusable (aria-disabled); the hint says why
    }
    let email = this.email();
    if (email === null) {
      if (this.emailControl.invalid) {
        this.emailControl.markAsTouched();
        this.emailInput()?.nativeElement.focus();
        return;
      }
      email = this.emailControl.value.trim();
    }

    this.pending.set(true);
    this.sent.set(false); // an old confirmation never sits next to a new outcome
    this.problem.set(null);
    this.retryAfter.set(null);
    void this.announcer.announce('Sending a new link', 'polite');
    this.registration.resendVerification({ email }).subscribe({
      next: () => {
        this.pending.set(false);
        this.sent.set(true);
        this.startCooldown();
        void this.announcer.announce(RESEND_CONFIRMATION, 'polite');
      },
      error: (error: unknown) => {
        this.pending.set(false);
        this.showError(toProblem(error), retryAfterSeconds(error));
      },
    });
  }

  /** Retry in the banner: focus the button first, since the banner goes away. */
  protected retry(): void {
    this.button().nativeElement.focus();
    this.rateLimit.stop();
    this.resend();
  }

  private startCooldown(): void {
    this.cancelCooldown?.();
    this.coolingDown.set(true);
    this.cancelCooldown = this.schedule(() => {
      this.cancelCooldown = undefined;
      this.coolingDown.set(false);
    }, RESEND_COOLDOWN_MS);
  }

  private showError(problem: ProblemDetails, retryAfter: number | null): void {
    const fieldError = problem.code === 'validation' ? emailError(problem) : null;
    if (fieldError && this.email() === null) {
      this.emailControl.setErrors({ ...this.emailControl.errors, server: fieldError });
      this.emailControl.markAsTouched();
      afterNextRender(
        { write: () => this.emailInput()?.nativeElement.focus() },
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
      { write: () => this.messages().nativeElement.focus() },
      { injector: this.injector },
    );
  }
}

function emailError(problem: ProblemDetails): string | null {
  const entry = Object.entries(problem.errors ?? {}).find(([key]) => key.toLowerCase() === 'email');
  return entry?.[1].find((m) => m.trim()) ?? null;
}
