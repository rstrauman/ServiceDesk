import { DestroyRef, inject, signal } from '@angular/core';
import { AbstractControl, FormGroup, ValidationErrors, ValidatorFn } from '@angular/forms';
import { ProblemDetails } from '../shared/ui/ticket-types';

/**
 * P-1's `429` pattern for the other public forms: while a `Retry-After` countdown runs, the
 * submit button is `aria-disabled` and does nothing. A deadline checked every second, like the
 * problem banner's countdown, so both end together and a throttled background tab still unblocks
 * on time. Create it in an injection context (a field initializer); it stops itself on destroy.
 */
export class RateLimitGate {
  private readonly blocked = signal(false);
  private timer: ReturnType<typeof setInterval> | undefined;

  /** `true` while the countdown runs. */
  readonly active = this.blocked.asReadonly();

  constructor() {
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  /** Starts blocking for `seconds` (from `Retry-After`). */
  start(seconds: number): void {
    this.stop();
    this.blocked.set(true);
    const deadline = Date.now() + seconds * 1000;
    this.timer = setInterval(() => {
      if (Date.now() >= deadline) this.stop();
    }, 1000);
  }

  stop(): void {
    clearInterval(this.timer);
    this.timer = undefined;
    this.blocked.set(false);
  }
}

/** A required text whose trimmed length is 1–`max` (`required` / `maxlength` errors). */
export function trimmedLength(max: number): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = typeof control.value === 'string' ? control.value.trim() : '';
    if (value.length === 0) return { required: true };
    return value.length > max
      ? { maxlength: { requiredLength: max, actualLength: value.length } }
      : null;
  };
}

/**
 * Puts the messages of a `400 validation` response on the matching form controls, as a
 * `server` error, so they show inline (SCREENS §5). Keys match case-insensitively
 * (`displayName`, `DisplayName`). A server error goes away on the next edit of its field, when the
 * control's own validators run again.
 *
 * Returns the names of the controls that got an error, in form order; empty when none matched
 * (the caller then shows the problem banner instead).
 */
export function applyServerErrors(form: FormGroup, problem: ProblemDetails): string[] {
  const errors = problem.errors;
  if (problem.code !== 'validation' || !errors) return [];
  const byKey = new Map(Object.entries(errors).map(([key, list]) => [key.toLowerCase(), list]));
  const hit: string[] = [];
  for (const [name, control] of Object.entries(form.controls)) {
    const message = byKey.get(name.toLowerCase())?.find((m) => m.trim());
    if (!message) continue;
    control.setErrors({ ...control.errors, server: message });
    control.markAsTouched();
    hit.push(name);
  }
  return hit;
}
