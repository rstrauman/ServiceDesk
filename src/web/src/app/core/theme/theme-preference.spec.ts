import {
  THEME_STORAGE_KEY,
  applyStoredThemePreference,
  applyThemePreference,
  nextThemePreference,
  readThemePreference,
  writeThemePreference,
} from './theme-preference';

describe('theme preference', () => {
  const root = document.documentElement;

  afterEach(() => {
    localStorage.clear();
    root.removeAttribute('data-theme');
    root.style.colorScheme = '';
  });

  it('cycles System → Light → Dark → System', () => {
    expect(nextThemePreference('system')).toBe('light');
    expect(nextThemePreference('light')).toBe('dark');
    expect(nextThemePreference('dark')).toBe('system');
  });

  it('defaults to system when nothing (or garbage) is stored', () => {
    expect(readThemePreference(localStorage)).toBe('system');
    localStorage.setItem(THEME_STORAGE_KEY, 'purple');
    expect(readThemePreference(localStorage)).toBe('system');
    expect(readThemePreference(null)).toBe('system');
  });

  it('falls back to system when storage throws', () => {
    const throwing = {
      getItem: () => {
        throw new Error('blocked');
      },
    } as unknown as Storage;
    expect(readThemePreference(throwing)).toBe('system');
  });

  it('stores light/dark and clears the key for system', () => {
    writeThemePreference(localStorage, 'dark');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
    writeThemePreference(localStorage, 'system');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBeNull();
  });

  it('sets data-theme and color-scheme on <html>', () => {
    applyThemePreference(root, 'dark');
    expect(root.getAttribute('data-theme')).toBe('dark');
    expect(root.style.colorScheme).toBe('dark');

    applyThemePreference(root, 'system');
    expect(root.hasAttribute('data-theme')).toBe(false);
    expect(root.style.colorScheme).toBe('light dark');
  });

  it('applies a stored choice before bootstrap (no flash)', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'light');
    expect(applyStoredThemePreference(document)).toBe('light');
    expect(root.getAttribute('data-theme')).toBe('light');
  });
});
