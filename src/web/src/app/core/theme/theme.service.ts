import { DOCUMENT, Injectable, computed, inject, signal } from '@angular/core';
import {
  ThemePreference,
  applyThemePreference,
  getLocalStorage,
  nextThemePreference,
  readThemePreference,
  writeThemePreference,
} from './theme-preference';

const LABELS: Record<ThemePreference, string> = {
  system: 'System',
  light: 'Light',
  dark: 'Dark',
};

/** Current theme preference as a signal; the toggle and Account screen both use it. */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly storage = getLocalStorage(this.document.defaultView);

  private readonly current = signal<ThemePreference>(readThemePreference(this.storage));

  readonly preference = this.current.asReadonly();
  readonly label = computed(() => LABELS[this.current()]);
  readonly next = computed(() => nextThemePreference(this.current()));
  readonly nextLabel = computed(() => LABELS[this.next()]);

  constructor() {
    applyThemePreference(this.document.documentElement, this.current());
  }

  set(preference: ThemePreference): void {
    this.current.set(preference);
    applyThemePreference(this.document.documentElement, preference);
    writeThemePreference(this.storage, preference);
  }

  /** System → Light → Dark → System. */
  cycle(): ThemePreference {
    const next = this.next();
    this.set(next);
    return next;
  }
}
