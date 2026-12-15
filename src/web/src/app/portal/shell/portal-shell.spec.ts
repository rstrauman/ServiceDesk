import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { axeViolations } from '../../../testing/axe';
import { createAppHarness, el, setTheme } from '../../../testing/shell';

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

  it('opens a placeholder user menu with the collapsed phone items', async () => {
    const harness = await createAppHarness('/portal');
    el(harness).querySelector<HTMLButtonElement>('button[aria-label="User menu"]')?.click();
    await harness.fixture.whenStable();

    const items = [...document.querySelectorAll<HTMLElement>('[role="menuitem"]')];
    expect(items.map((i) => i.textContent?.trim())).toEqual([
      'My tickets',
      'Theme: System',
      'Account',
      'Sign out',
    ]);
    expect(items[0].classList).toContain('compact-only');
    expect((items[3] as HTMLButtonElement).disabled).toBe(true);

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
