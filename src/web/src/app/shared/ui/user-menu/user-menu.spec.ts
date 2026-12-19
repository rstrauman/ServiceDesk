import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { axeViolations } from '../../../../testing/axe';
import {
  USERS,
  createAppHarness,
  el,
  settle,
  WARM_UP_TIMEOUT,
  warmUp,
} from '../../../../testing/shell';
import { AuthService } from '../../../core/auth/auth.service';
import { CurrentUser } from '../../../core/auth/current-user';

const text = (e: Element | null | undefined) => e?.textContent?.replace(/\s+/g, ' ').trim();

async function openMenu(harness: RouterTestingHarness): Promise<HTMLElement[]> {
  q<HTMLButtonElement>(el(harness), 'button[aria-label="User menu"]').click();
  await harness.fixture.whenStable();
  return [...document.querySelectorAll<HTMLElement>('.sd-user-menu [role="menuitem"]')];
}

function q<T extends Element = HTMLElement>(root: ParentNode, selector: string): T {
  const found = root.querySelector<T>(selector);
  if (!found) throw new Error(`No ${selector}`);
  return found;
}

async function inArea(url: string, user: CurrentUser) {
  const harness = await createAppHarness(url, 'full', { user });
  return { harness, items: await openMenu(harness) };
}

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('UserMenu (B-012)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('shows the display name and email, and names the user on the trigger', async () => {
    const { harness } = await inArea('/workspace', USERS.agentAdmin);
    const panel = q(document, '.sd-user-menu');
    expect(text(panel.querySelector('.identity .name'))).toBe('Sam Both');
    expect(text(panel.querySelector('.identity .email'))).toBe('sam@example.com');

    const trigger = q(el(harness), 'button[aria-label="User menu"]');
    const description = document.getElementById(trigger.getAttribute('aria-describedby') ?? '');
    expect(text(description)).toBe('Signed in as Sam Both');
  });

  it('Agent + Admin: an area switcher to the other area (D-009)', async () => {
    const { harness, items } = await inArea('/workspace', USERS.agentAdmin);
    expect(items.map((i) => text(i))).toEqual(['Go to Admin', 'Account', 'Sign out']);
    // N6: the switcher is its own group, labelled "Switch area", set apart by dividers.
    const group = q(document, '.sd-user-menu [role="group"]');
    const label = document.getElementById(group.getAttribute('aria-labelledby') ?? '');
    expect(text(label)).toBe('Switch area');
    expect([...group.querySelectorAll('[role="menuitem"]')].map((i) => text(i))).toEqual([
      'Go to Admin',
    ]);
    expect(group.previousElementSibling?.getAttribute('role')).toBe('separator');
    expect(group.nextElementSibling?.getAttribute('role')).toBe('separator');

    items[0].click();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/admin');

    const again = await openMenu(harness);
    expect(again.map((i) => text(i))).toEqual(['Go to Workspace', 'Sign out']);
  });

  it.each([
    ['Agent', '/workspace', USERS.agent],
    ['Team Lead', '/workspace', USERS.teamLead],
    ['Admin only', '/admin', USERS.admin],
    ['requester', '/portal', USERS.requester],
  ])('%s: one area, so no switcher', async (_name, url, user) => {
    const { items } = await inArea(url, user);
    expect(items.some((i) => text(i)?.startsWith('Go to'))).toBe(false);
    expect(text(items.at(-1))).toBe('Sign out');
  });

  it('Sign out posts logout, clears the user and lands on /login with focus on its h1', async () => {
    const { harness, items } = await inArea('/workspace/incidents', USERS.agent);
    const signOut = items.at(-1) as HTMLButtonElement;
    expect(signOut.disabled).toBe(false);
    signOut.click();

    const req = TestBed.inject(HttpTestingController).expectOne('/api/auth/logout');
    expect(req.request.method).toBe('POST');
    req.flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
    await settle();

    expect(TestBed.inject(AuthService).user()).toBeNull();
    expect(TestBed.inject(Router).url).toBe('/login');
    const h1 = el(harness).querySelector('main h1');
    expect(text(h1)).toBe('Sign in');
    expect(document.activeElement).toBe(h1);
  });

  it('keeps the user signed in and says so if sign-out fails', async () => {
    const { harness, items } = await inArea('/workspace', USERS.agent);
    items.at(-1)?.click();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/auth/logout')
      .error(new ProgressEvent('error'), { status: 0 });
    await harness.fixture.whenStable();

    expect(TestBed.inject(AuthService).user()).toEqual(USERS.agent);
    expect(TestBed.inject(Router).url).toBe('/workspace');
    expect(text(document.querySelector('mat-snack-bar-container'))).toContain(
      "Couldn't sign out. Can't reach ServiceDesk. Check your connection and try again.",
    );
  });

  it('has no axe violations with the switcher open', async () => {
    await inArea('/workspace', USERS.agentAdmin);
    const panel = q<HTMLElement>(document, '.cdk-overlay-container');
    // As in the portal shell spec: the overlay sits outside the landmarks by design.
    expect(await axeViolations(panel, ['region'])).toEqual([]);
    expect(await axeViolations({ exclude: [['.cdk-overlay-container']] })).toEqual([]);
  });
});
