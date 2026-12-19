import { TestBed } from '@angular/core/testing';
import { MatSidenav } from '@angular/material/sidenav';
import { By } from '@angular/platform-browser';
import { Title } from '@angular/platform-browser';
import { ADMIN_NAV } from '../../../admin/shell/admin-shell';
import { WORKSPACE_NAV } from '../../../workspace/shell/workspace-shell';
import { axeViolations } from '../../../../testing/axe';
import { createAppHarness, el, setTheme, WARM_UP_TIMEOUT, warmUp } from '../../../../testing/shell';
import { NavEntry, NavItem } from './sidebar-shell';

function flatten(nav: readonly NavEntry[]): NavItem[] {
  return nav.flatMap((e) => ('group' in e ? e.items : [e]));
}

const AREAS = [
  {
    area: 'Workspace',
    url: '/workspace',
    nav: WORKSPACE_NAV,
    labels: [
      'Dashboard',
      'My tickets',
      'Unassigned in my teams',
      'Urgent',
      'Incidents',
      'My requests',
      'New ticket',
    ],
  },
  {
    area: 'Admin',
    url: '/admin',
    nav: ADMIN_NAV,
    labels: [
      'Dashboard',
      'Users',
      'Invitations',
      'Organizations',
      'Teams',
      'Categories',
      'Priorities',
      'Settings & branding',
      'Audit log',
    ],
  },
];

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe.each(AREAS)('$area shell', ({ area, url, nav, labels }) => {
  afterEach(() => setTheme(null));

  it('has a skip link, header, nav and main landmarks', async () => {
    const root = el(await createAppHarness(url, 'full'));
    expect(root.querySelector('a.sd-skip-link')?.getAttribute('href')).toBe('#main-content');
    expect(root.querySelector('header')).not.toBeNull();
    expect(root.querySelector(`nav[aria-label="${area}"]`)).not.toBeNull();
    expect(root.querySelector('main#main-content')).not.toBeNull();
  });

  it('lists the SCREENS §2 nav items, each reaching a page with an h1', async () => {
    const harness = await createAppHarness(url, 'full');
    const links = [...el(harness).querySelectorAll<HTMLAnchorElement>('nav a.nav-link')];
    expect(links.map((a) => a.textContent?.trim())).toEqual(labels);

    for (const item of flatten(nav)) {
      await harness.navigateByUrl(item.link);
      expect(el(harness).querySelector('main h1')?.textContent).toBe(item.label);
      expect(TestBed.inject(Title).getTitle()).toBe(`${item.label} · ${area} · ServiceDesk`);
      expect(el(harness).querySelector('a[aria-current="page"]')?.textContent?.trim()).toBe(
        item.label,
      );
    }
  });

  it('has a search box, theme toggle and user menu in the top bar', async () => {
    const header = el(await createAppHarness(url, 'full')).querySelector('header') as HTMLElement;
    const input = header.querySelector<HTMLInputElement>('form[role="search"] input');
    // The accessible name starts with the visible placeholder (WCAG 2.5.3); the hint explains it.
    expect(input?.labels?.[0]?.textContent).toBe('Search or #number');
    expect(input?.placeholder).toBe('Search or #number');
    const hint = header.querySelector(`#${input?.getAttribute('aria-describedby')}`);
    expect(hint?.textContent).toBe('Search tickets, or type a ticket number to jump to it');
    expect(header.querySelector('app-theme-toggle button')).not.toBeNull();
    expect(header.querySelector('button[aria-label="User menu"]')).not.toBeNull();
  });

  it('≥ 1440 px: full sidebar with visible labels, no drawer button', async () => {
    const harness = await createAppHarness(url, 'full');
    const sidenav = harness.fixture.debugElement.query(By.directive(MatSidenav))
      .componentInstance as MatSidenav;
    expect(sidenav.mode).toBe('side');
    expect(sidenav.opened).toBe(true);
    expect(el(harness).querySelector('.sidebar')?.classList).not.toContain('rail');
    expect(el(harness).querySelector('.nav-link span')?.classList).not.toContain(
      'sd-visually-hidden',
    );
    expect(el(harness).querySelector('button[aria-label="Open navigation"]')).toBeNull();
  });

  it('1024–1439 px: icon rail whose labels stay available to screen readers', async () => {
    const harness = await createAppHarness(url, 'rail');
    const sidenav = harness.fixture.debugElement.query(By.directive(MatSidenav))
      .componentInstance as MatSidenav;
    expect(sidenav.mode).toBe('side');
    expect(el(harness).querySelector('.sidebar')?.classList).toContain('rail');
    const label = el(harness).querySelector('.nav-link span') as HTMLElement;
    expect(label.classList).toContain('sd-visually-hidden');
    expect(label.textContent).toBe('Dashboard');

    // The tooltip repeats the name, so the link carries it as aria-label and Material skips
    // adding the tooltip as a duplicate aria-describedby.
    const link = el(harness).querySelector('.nav-link') as HTMLElement;
    expect(link.getAttribute('aria-label')).toBe('Dashboard');
    expect(link.hasAttribute('aria-describedby')).toBe(false);
  });

  it('< 1024 px: drawer opened by a button, closed by Escape and by navigating', async () => {
    const harness = await createAppHarness(url, 'drawer');
    const sidenav = harness.fixture.debugElement.query(By.directive(MatSidenav))
      .componentInstance as MatSidenav;
    expect(sidenav.mode).toBe('over');
    expect(sidenav.opened).toBe(false);

    const openButton = el(harness).querySelector<HTMLButtonElement>(
      'button[aria-label="Open navigation"]',
    );
    openButton?.click();
    await harness.fixture.whenStable();
    expect(sidenav.opened).toBe(true);

    const drawer = el(harness).querySelector('mat-sidenav') as HTMLElement;
    const escape = new KeyboardEvent('keydown', { key: 'Escape', bubbles: true });
    Object.defineProperty(escape, 'keyCode', { get: () => 27 }); // MatDrawer reads keyCode
    drawer.dispatchEvent(escape);
    await harness.fixture.whenStable();
    expect(sidenav.opened).toBe(false);

    openButton?.click();
    await harness.fixture.whenStable();
    el(harness).querySelectorAll<HTMLAnchorElement>('nav a.nav-link')[1].click();
    await harness.fixture.whenStable();
    expect(sidenav.opened).toBe(false);
  });

  it('resets the content scroller to the top on navigation, then focuses the h1', async () => {
    const harness = await createAppHarness(url, 'full');
    const scrollerEl = el(harness).querySelector('mat-sidenav-content') as HTMLElement;
    scrollerEl.scrollTop = 500;

    const target = flatten(nav)[1];
    await harness.navigateByUrl(target.link);
    await harness.fixture.whenStable();

    expect(scrollerEl.scrollTop).toBe(0);
    expect(document.activeElement?.textContent).toBe(target.label);
  });

  it('uses compact (-2) Material density', async () => {
    const root = el(await createAppHarness(url, 'full'));
    expect(root.querySelector('app-sidebar-shell')?.classList).toContain('sd-density-compact');
  });

  for (const layout of ['full', 'rail', 'drawer'] as const) {
    it.each(['light', 'dark'] as const)(
      `has no axe violations (${layout}, %s theme)`,
      async (theme) => {
        setTheme(theme);
        await createAppHarness(url, layout);
        expect(await axeViolations()).toEqual([]);
      },
    );
  }
});
