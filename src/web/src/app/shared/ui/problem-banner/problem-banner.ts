import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  output,
  signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import error from '@material-symbols/svg-400/rounded/error.svg';
import hourglassTop from '@material-symbols/svg-400/rounded/hourglass_top.svg';
import warning from '@material-symbols/svg-400/rounded/warning.svg';
import wifiOff from '@material-symbols/svg-400/rounded/wifi_off.svg';
import { IconSet, registerIcons } from '../../../core/icons/icons';
import { ProblemDetails } from '../ticket-types';
import { describeProblem, problemKey } from './problem-messages';

const ICONS: IconSet = { error, hourglass_top: hourglassTop, warning, wifi_off: wifiOff };

/**
 * Problem banner (DESIGN_SYSTEM §5.2, SCREENS §5): turns an API Problem Details object into a
 * plain message and, where it helps, one action. `role="alert"` by default, so it is announced
 * when shown.
 *
 * - `server-error`, network failures (`status: 0`) and unknown codes show "Reference: {traceId}"
 *   and Retry (`retry` output).
 * - `concurrency-conflict` (and other stale-data cases) offer Reload (`reload` output).
 * - `rate-limited` counts down from `retryAfter` (the `Retry-After` header, in seconds), then
 *   offers Retry.
 * - `invalid-transition` is **not** a banner case: per SCREENS §5, screens show an error snackbar
 *   with the server's `detail` (`problemMessage(problem, subject)`) and then refetch the ticket.
 *   The banner still renders it (without an action) as a fallback.
 *
 * Announcements: an assertive alert competes with route focus (SCREENS §7), which reads the new
 * page `h1`. For errors that are part of a page's load state, render the banner before route
 * focus runs (in the first render), or set `live="polite"` (`role="status"`), so the heading isn't
 * talked over. Keep the default for errors caused by a user action, or use `live="off"` when the
 * screen moves focus to the banner (P-1), so it is read once, through focus.
 *
 * Wiring it to HTTP errors (interceptor) is a later story.
 */
@Component({
  selector: 'sd-problem-banner',
  imports: [MatButton, MatIcon],
  template: `
    @if (view(); as v) {
      <div class="banner" [class.warning]="v.tone === 'warning'" [attr.role]="role()">
        <mat-icon class="icon" [svgIcon]="v.icon" aria-hidden="true" />
        <div class="body">
          @if (countdown(); as c) {
            @if (c.remaining > 0) {
              <!-- The ticking seconds are hidden from screen readers so the alert isn't re-read
                   every second. They get a static, still-true time instead, then
                   "You can try again now". -->
              <p class="message">
                Too many attempts. Try again
                <span class="tick" aria-hidden="true">in {{ c.remaining }}&nbsp;s.</span
                ><span class="sd-visually-hidden">after {{ c.until }}</span>
              </p>
            } @else {
              <p class="message">You can try again now.</p>
            }
          } @else {
            <p class="message">{{ v.message }}</p>
          }
          @if (v.reference && problem()?.traceId; as traceId) {
            <p class="reference">
              Reference: <code>{{ traceId }}</code>
            </p>
          }
        </div>
        @if (action(); as a) {
          <button matButton="outlined" type="button" class="action" (click)="act(a)">
            {{ a === 'retry' ? 'Retry' : 'Reload' }}
          </button>
        }
      </div>
    }
  `,
  styleUrl: './problem-banner.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProblemBanner {
  /** The error to show; `null` shows nothing. */
  readonly problem = input<ProblemDetails | null>(null);
  /** `Retry-After` in seconds, for `rate-limited`. */
  readonly retryAfter = input<number | null>(null);
  /** The thing the screen is about, used in messages ("This ticket was updated…"). */
  readonly subject = input('ticket');
  /**
   * `assertive` → `role="alert"`; `polite` → `role="status"` (page-load states, see above);
   * `off` → no live role, for screens that move focus to the banner themselves (a live region
   * that also receives focus would be read twice).
   */
  readonly live = input<'assertive' | 'polite' | 'off'>('assertive');

  protected readonly role = computed(() => {
    const live = this.live();
    return live === 'off' ? null : live === 'polite' ? 'status' : 'alert';
  });

  readonly retry = output<void>();
  readonly reload = output<void>();

  protected readonly view = computed(() => {
    const problem = this.problem();
    return problem ? describeProblem(problem, this.subject()) : null;
  });

  private readonly remaining = signal(0);
  private readonly deadline = signal<number | null>(null);
  private readonly timeFormat = new Intl.DateTimeFormat(undefined, {
    hour: 'numeric',
    minute: '2-digit',
  });

  /** Countdown state for `rate-limited` with a usable `Retry-After`, else `null`. */
  protected readonly countdown = computed(() => {
    const deadline = this.deadline();
    if (this.countdownTotal() === null || deadline === null) return null;
    return {
      remaining: this.remaining(),
      // Local time, hours and minutes, rounded up so "after" stays true.
      until: this.timeFormat.format(new Date(Math.ceil(deadline / 60_000) * 60_000)),
    };
  });

  private readonly countdownTotal = computed(() => {
    const problem = this.problem();
    const seconds = this.retryAfter();
    if (!problem || problemKey(problem) !== 'rate-limited') return null;
    if (seconds === null || !Number.isFinite(seconds) || seconds <= 0) return null;
    return Math.ceil(seconds);
  });

  protected readonly action = computed(() => {
    const countdown = this.countdown();
    if (countdown) return countdown.remaining > 0 ? null : 'retry';
    return this.view()?.action ?? null;
  });

  constructor() {
    registerIcons(ICONS);

    // A deadline, not a decrement, so a throttled background tab still shows the right time.
    effect((onCleanup) => {
      const total = this.countdownTotal();
      if (total === null) return;
      const deadline = Date.now() + total * 1000;
      this.deadline.set(deadline);
      const tick = () => {
        const left = Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
        this.remaining.set(left);
        if (left === 0) clearInterval(timer);
      };
      const timer = setInterval(tick, 1000);
      tick();
      onCleanup(() => clearInterval(timer));
    });
  }

  protected act(action: 'retry' | 'reload'): void {
    if (action === 'retry') this.retry.emit();
    else this.reload.emit();
  }
}
