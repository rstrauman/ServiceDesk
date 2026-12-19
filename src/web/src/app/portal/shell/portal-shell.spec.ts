import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { axeViolations } from '../../../testing/axe';
import { RouterTestingHarness } from '@angular/router/testing';
import {
  createAppHarness,
  el,
  key,
  setTheme,
  WARM_UP_TIMEOUT,
  warmUp,
} from '../../../testing/shell';

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('PortalShell', () => {
  afterEach(() => setTheme(null));

  it('has a skip link to main, and header, nav and main landmarks', async () => {
    const root = el(await createAppHarness('/portal'));

    const skip = root.querySelector<HTMLAnchorElement>('a.sd-skip-link');
    expect(skip?.textContent?.trim()).toBe('Skip to main content');
    expect(skip?.getAttribute('href')).toBe('#main-content');

    const main = root.querySelector('main#main-content');
    expect(main).not.toBeNull();
    expect(root.querySelector('header')).not.toBeNull();
    expect(root.querySelector('nav[aria-label="Portal"]')).not.toBeNull();

    // The skip link moves focus to <main> instead of reloading via <base href>.
    skip?.click();
    expect(document.activeElement).toBe(main);
  });

  it('shows provider name, My tickets, New ticket and the user menu', async () => {
    const root = el(await createAppHarness('/portal'));
    const header = root.querySelector('header') as HTMLElement;

    expect(header.querySelector('.provider')?.textContent).toBe('ServiceDesk');
    const links = [...header.querySelectorAll('nav a')].map((a) => [
      a.textContent?.trim(),
      a.getAttribute('href'),
    ]);
    expect(links).toEqual([
      ['My tickets', '/portal/tickets'],
      ['New ticket', '/portal/tickets/new'],
    ]);
    expect(header.querySelector('button[aria-label="User menu"]')).not.toBeNull();
    expect(header.querySelector('app-theme-toggle button')).not.toBeNull();
  });

  it('collapses My tickets and the theme toggle on phones, keeping New ticket visible', async () => {
    const root = el(await createAppHarness('/portal'));
    // Media queries don't evaluate in jsdom; this checks the hooks the CSS relies on.
    expect(root.querySelector('nav a[href="/portal/tickets"]')?.classList).toContain('wide-only');
    expect(root.querySelector('app-theme-toggle')?.classList).toContain('wide-only');
    expect(root.querySelector('nav a[href="/portal/tickets/new"]')?.classList).not.toContain(
      'wide-only',
    );
  });

  it('marks the current nav item and sets the title', async () => {
    const root = el(await createAppHarness('/portal/tickets'));
    expect(root.querySelector('a[aria-current="page"]')?.textContent?.trim()).toBe('My tickets');
    expect(TestBed.inject(Title).getTitle()).toBe('My tickets · Portal · ServiceDesk');
  });

  it('uses 960 px content for lists and 720 px for forms', async () => {
    const harness = await createAppHarness('/portal/tickets');
    expect(el(harness).querySelector('.content')?.classList).not.toContain('form');
    await harness.navigateByUrl('/portal/tickets/new');
    expect(el(harness).querySelector('.content')?.classList).toContain('form');
  });

  /** Opens the user menu the way a keyboard user does: focus, Enter (→ click on a button). */
  async function openUserMenuByKeyboard(harness: RouterTestingHarness): Promise<HTMLElement[]> {
    const trigger = el(harness).querySelector<HTMLButtonElement>(
      'button[aria-label="User menu"]',
    ) as HTMLButtonElement;
    trigger.focus();
    trigger.dispatchEvent(key('keydown', 'Enter', 13));
    trigger.click(); // what a browser dispatches for Enter on a <button>; jsdom doesn't
    await harness.fixture.whenStable();
    return [...document.querySelectorAll<HTMLElement>('[role="menuitem"]')];
  }

  it('≥ 600 px: the menu has only Account and Sign out, and focus lands on Account', async () => {
    const harness = await createAppHarness('/portal', 'drawer'); // 800 px
    const items = await openUserMenuByKeyboard(harness);

    expect(items.map((i) => i.textContent?.trim())).toEqual(['Account', 'Sign out']);
    expect((items[1] as HTMLButtonElement).disabled).toBe(false);
    // A requester has one area, so there is no area switcher (D-009).
    expect(document.querySelector('.sd-user-menu a.switch')).toBeNull();
    // The first *visible* item gets focus; nothing hidden is in the menu to land on.
    expect(document.activeElement).toBe(items[0]);
    expect(document.activeElement?.textContent?.trim()).toBe('Account');
  });

  it('< 600 px: My tickets and the theme item move into the menu', async () => {
    const harness = await createAppHarness('/portal', 'phone'); // 360 px
    const items = await openUserMenuByKeyboard(harness);

    expect(items.map((i) => i.textContent?.trim())).toEqual([
      'My tickets',
      'Theme: System. Switch to Light',
      'Account',
      'Sign out',
    ]);
    expect(document.activeElement).toBe(items[0]);
    expect(items[1].querySelector('mat-icon')?.getAttribute('data-mat-icon-name')).toBe(
      'brightness_auto',
    );

    // Arrow keys walk the visible items.
    items[0].dispatchEvent(key('keydown', 'ArrowDown', 40));
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(items[1]);
  });

  it('has no axe violations with the user menu open', async () => {
    const harness = await createAppHarness('/portal', 'phone');
    await openUserMenuByKeyboard(harness);

    // CDK renders popups in an overlay container at the end of <body>, outside the landmarks,
    // by design; `region` is therefore off for the open menu panel only.
    const panel = document.querySelector('.cdk-overlay-container') as HTMLElement;
    expect(await axeViolations(panel, ['region'])).toEqual([]);
    expect(await axeViolations({ exclude: [['.cdk-overlay-container']] })).toEqual([]);
  });

  it.each(['light', 'dark'] as const)('has no axe violations in %s theme', async (theme) => {
    setTheme(theme);
    await createAppHarness('/portal');
    expect(await axeViolations()).toEqual([]);
  });
});
