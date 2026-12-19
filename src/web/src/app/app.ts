import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import {
  NavigationCancel,
  NavigationCancellationCode,
  NavigationEnd,
  NavigationError,
  NavigationSkipped,
  Router,
  RouterOutlet,
} from '@angular/router';
import { filter, take } from 'rxjs';
import { SCHEDULE } from './core/time/timer';

/** Loads faster than this show nothing, so the indicator never flashes. */
export const BOOT_INDICATOR_DELAY_MS = 300;

/**
 * App root. Until the first navigation settles (an area guard may be waiting for
 * `GET /api/auth/me`), it shows a boot indicator after a short delay, so the first load is never
 * a blank screen for long (SCREENS §5).
 *
 * The `role="status"` region exists from the start and the text is inserted later, so screen
 * readers announce it (politely). The spinner is CSS only (no Material in the initial bundle) and
 * stops under reduced motion, where the text alone remains.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  template: `
    @if (booting()) {
      <div class="boot" role="status">
        @if (showIndicator()) {
          <span class="spinner" aria-hidden="true"></span>
          <span class="label">Loading ServiceDesk…</span>
        }
      </div>
    }
    <router-outlet />
  `,
  styles: `
    .boot {
      position: fixed;
      inset: 0;
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: var(--sd-sys-space-4);
      pointer-events: none;
      color: var(--sd-sys-on-surface-muted);
      font: var(--sd-sys-type-body-md);
    }

    .spinner {
      width: var(--sd-sys-space-7);
      height: var(--sd-sys-space-7);
      border: var(--sd-sys-indicator-width) solid var(--sd-sys-border);
      border-block-start-color: var(--sd-sys-brand);
      border-radius: var(--sd-sys-radius-full);
      animation: sd-boot-spin 0.9s linear infinite;
    }

    @keyframes sd-boot-spin {
      to {
        transform: rotate(1turn);
      }
    }

    @media (prefers-reduced-motion: reduce) {
      .spinner {
        animation: none;
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly booting = signal(true);
  protected readonly showIndicator = signal(false);

  constructor() {
    const cancelTimer = inject(SCHEDULE)(
      () => this.showIndicator.set(true),
      BOOT_INDICATOR_DELAY_MS,
    );
    const subscription = inject(Router)
      .events.pipe(
        filter(
          (e) =>
            e instanceof NavigationEnd ||
            // A guard redirect cancels with code Redirect and starts the next navigation.
            (e instanceof NavigationCancel && e.code !== NavigationCancellationCode.Redirect) ||
            e instanceof NavigationError ||
            e instanceof NavigationSkipped,
        ),
        take(1),
      )
      .subscribe(() => {
        cancelTimer();
        this.booting.set(false);
        this.showIndicator.set(false);
      });
    inject(DestroyRef).onDestroy(() => {
      cancelTimer();
      subscription.unsubscribe();
    });
  }
}
