import { TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { THEME_STORAGE_KEY } from '../../../core/theme/theme-preference';
import { provideIcons } from '../../../core/icons/icons';
import { SHELL_ICONS } from '../../../core/icons/shell-icons';
import { axeViolations } from '../../../../testing/axe';
import { ThemeToggle } from './theme-toggle';

describe('ThemeToggle', () => {
  const root = document.documentElement;

  beforeEach(() => {
    localStorage.clear();
    root.removeAttribute('data-theme');
    TestBed.configureTestingModule({
      providers: [
        provideIcons(SHELL_ICONS),
        { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
      ],
    });
  });

  afterEach(() => {
    localStorage.clear();
    root.removeAttribute('data-theme');
    root.style.colorScheme = '';
  });

  async function render() {
    const fixture = TestBed.createComponent(ThemeToggle);
    await fixture.whenStable();
    const button = fixture.nativeElement.querySelector('button') as HTMLButtonElement;
    return { fixture, button };
  }

  it('is a native, focusable button with an accessible name', async () => {
    const { button } = await render();
    expect(button.tagName).toBe('BUTTON');
    expect(button.type).toBe('button');
    expect(button.tabIndex).toBe(0);
    button.focus();
    expect(document.activeElement).toBe(button);
    expect(button.getAttribute('aria-label')).toBe('Theme: System. Switch to Light');
  });

  it('cycles System → Light → Dark → System and updates <html> and storage', async () => {
    const { fixture, button } = await render();
    const seen: (string | null)[] = [];

    for (let i = 0; i < 3; i++) {
      // Enter and Space on a native <button> dispatch a click; jsdom doesn't synthesize that,
      // so the click is dispatched directly.
      button.click();
      await fixture.whenStable();
      seen.push(root.getAttribute('data-theme'));
    }

    expect(seen).toEqual(['light', 'dark', null]);
    expect(root.style.colorScheme).toBe('light dark');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBeNull();
  });

  it('labels the next step and remembers an explicit choice', async () => {
    const { fixture, button } = await render();
    button.click();
    await fixture.whenStable();
    expect(button.getAttribute('aria-label')).toBe('Theme: Light. Switch to Dark');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('light');
    expect(root.style.colorScheme).toBe('light');
  });

  it('starts from the stored preference', async () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'dark');
    const { button } = await render();
    expect(button.getAttribute('aria-label')).toBe('Theme: Dark. Switch to System');
    expect(root.getAttribute('data-theme')).toBe('dark');
  });

  it('has no axe violations', async () => {
    const { fixture } = await render();
    expect(await axeViolations(fixture.nativeElement)).toEqual([]);
  });
});
