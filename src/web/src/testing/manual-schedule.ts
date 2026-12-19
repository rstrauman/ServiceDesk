import { Provider } from '@angular/core';
import { SCHEDULE } from '../app/core/time/timer';

interface Scheduled {
  readonly callback: () => void;
  readonly ms: number;
  cancelled: boolean;
  ran: boolean;
}

/** A `SCHEDULE` that never fires on its own: tests decide when time "passes". */
export class ManualSchedule {
  readonly scheduled: Scheduled[] = [];

  readonly provider: Provider = {
    provide: SCHEDULE,
    useValue: (callback: () => void, ms: number) => {
      const entry: Scheduled = { callback, ms, cancelled: false, ran: false };
      this.scheduled.push(entry);
      return () => (entry.cancelled = true);
    },
  };

  /** Fires every pending (not cancelled, not yet run) timer due within `ms`. */
  advance(ms: number): void {
    for (const entry of this.scheduled) {
      if (!entry.cancelled && !entry.ran && entry.ms <= ms) {
        entry.ran = true;
        entry.callback();
      }
    }
  }
}
