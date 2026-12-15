/**
 * Theme preference storage and application (DESIGN_SYSTEM §3.1).
 *
 * Framework-free on purpose: `main.ts` calls {@link applyStoredThemePreference} before Angular
 * bootstraps, so an explicit Light/Dark choice is on `<html>` before any component renders.
 * The "System" default needs no JS at all: `_tokens.scss` follows `prefers-color-scheme`.
 *
 * `localStorage` holds only this non-sensitive preference — the one allowed web-storage use.
 */
export type ThemePreference = 'system' | 'light' | 'dark';

/** Cycle order of the toggle: System → Light → Dark → System. */
export const THEME_CYCLE: readonly ThemePreference[] = ['system', 'light', 'dark'];

export const THEME_STORAGE_KEY = 'sd-theme';

export function isThemePreference(value: unknown): value is ThemePreference {
  return value === 'system' || value === 'light' || value === 'dark';
}

export function nextThemePreference(current: ThemePreference): ThemePreference {
  return THEME_CYCLE[(THEME_CYCLE.indexOf(current) + 1) % THEME_CYCLE.length];
}

/** Reads the stored choice; anything missing, invalid or unreadable means "system". */
export function readThemePreference(storage: Storage | null | undefined): ThemePreference {
  try {
    const value = storage?.getItem(THEME_STORAGE_KEY);
    return isThemePreference(value) ? value : 'system';
  } catch {
    return 'system';
  }
}

export function writeThemePreference(
  storage: Storage | null | undefined,
  preference: ThemePreference,
): void {
  try {
    if (preference === 'system') {
      storage?.removeItem(THEME_STORAGE_KEY);
    } else {
      storage?.setItem(THEME_STORAGE_KEY, preference);
    }
  } catch {
    // Storage disabled (private mode, policy): the choice simply isn't remembered.
  }
}

/** Sets `data-theme` and `color-scheme` on `<html>`; "system" removes the override. */
export function applyThemePreference(root: HTMLElement, preference: ThemePreference): void {
  if (preference === 'system') {
    root.removeAttribute('data-theme');
    root.style.colorScheme = 'light dark';
  } else {
    root.setAttribute('data-theme', preference);
    root.style.colorScheme = preference;
  }
}

/** Safe accessor: `window.localStorage` can throw when storage is blocked. */
export function getLocalStorage(win: Window | null | undefined): Storage | null {
  try {
    return win?.localStorage ?? null;
  } catch {
    return null;
  }
}

/** Called from main.ts before bootstrap so a stored Light/Dark choice never flashes. */
export function applyStoredThemePreference(doc: Document = document): ThemePreference {
  const preference = readThemePreference(getLocalStorage(doc.defaultView));
  applyThemePreference(doc.documentElement, preference);
  return preference;
}
