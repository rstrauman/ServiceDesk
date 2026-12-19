import { InjectionToken } from '@angular/core';

/** Runs `callback` once after `ms` milliseconds; the returned function cancels it. */
export type ScheduleFn = (callback: () => void, ms: number) => () => void;

/**
 * One-shot timers for UI delays (the boot indicator), injectable so tests drive them
 * deterministically instead of racing the wall clock. Vitest's fake `setTimeout` would also stall
 * Angular's own scheduler, so it can't be used for this.
 */
export const SCHEDULE = new InjectionToken<ScheduleFn>('SCHEDULE', {
  providedIn: 'root',
  factory: () => (callback, ms) => {
    const id = setTimeout(callback, ms);
    return () => clearTimeout(id);
  },
});
