import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import {
  createAppHarness,
  el,
  settle,
  USERS,
  WARM_UP_TIMEOUT,
  warmUp,
} from '../../../testing/shell';
import { CurrentUser } from './current-user';

const url = () => TestBed.inject(Router).url;

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

/**
 * Route guards (SCREENS §1), through the real app routes. Guards only improve the UX; the API
 * enforces access.
 */
describe('route guards', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  describe('signed out', () => {
    it.each([
      ['/portal', '/login?returnUrl=%2Fportal'],
      ['/portal/tickets/new', '/login?returnUrl=%2Fportal%2Ftickets%2Fnew'],
      [
        '/workspace/queues/mine?status=open',
        '/login?returnUrl=%2Fworkspace%2Fqueues%2Fmine%3Fstatus%3Dopen',
      ],
      ['/admin/users', '/login?returnUrl=%2Fadmin%2Fusers'],
    ])('%s → %s, without rendering the shell', async (target, expected) => {
      const harness = await createAppHarness(target, 'full', { user: null });
      expect(url()).toBe(expected);
      expect(el(harness).querySelector('app-portal-shell, app-sidebar-shell')).toBeNull();
      expect(el(harness).querySelector('main h1')?.textContent).toBe('Sign in');
    });

    it("'' → /login", async () => {
      await createAppHarness('/', 'full', { user: null });
      expect(url()).toBe('/login');
    });

    it('/login stays on the sign-in page', async () => {
      await createAppHarness('/login?returnUrl=%2Fportal', 'full', { user: null });
      expect(url()).toBe('/login?returnUrl=%2Fportal');
    });
  });

  describe('signed in: each role and kind against each area', () => {
    // [user, /portal, /workspace, /admin] → where each lands.
    const MATRIX: [string, CurrentUser, string, string, string][] = [
      ['requester', USERS.requester, '/portal', '/portal', '/portal'],
      ['Agent', USERS.agent, '/workspace', '/workspace', '/workspace'],
      ['Team Lead', USERS.teamLead, '/workspace', '/workspace', '/workspace'],
      ['Admin only', USERS.admin, '/admin', '/admin', '/admin'],
      ['Agent + Admin', USERS.agentAdmin, '/workspace', '/workspace', '/admin'],
    ];

    for (const [name, user, portal, workspace, admin] of MATRIX) {
      it.each([
        ['/portal', portal],
        ['/workspace', workspace],
        ['/admin', admin],
      ])(`${name}: %s → %s`, async (target, expected) => {
        await createAppHarness(target, 'full', { user });
        expect(url()).toBe(expected);
      });
    }

    it.each([
      ['requester', USERS.requester, '/portal'],
      ['Agent', USERS.agent, '/workspace'],
      ['Team Lead', USERS.teamLead, '/workspace'],
      ['Admin only', USERS.admin, '/admin'],
      ['Agent + Admin', USERS.agentAdmin, '/workspace'],
    ])("%s: '' → the home area %s", async (_name, user, home) => {
      await createAppHarness('/', 'full', { user });
      expect(url()).toBe(home);
    });

    it.each([
      ['requester', USERS.requester, '/login', '/portal'],
      ['Admin only', USERS.admin, '/login', '/admin'],
      [
        'Agent with a valid returnUrl',
        USERS.agent,
        '/login?returnUrl=%2Fworkspace%2Fincidents',
        '/workspace/incidents',
      ],
      ['Agent with an admin returnUrl', USERS.agent, '/login?returnUrl=%2Fadmin', '/workspace'],
      ['requester with //evil.com', USERS.requester, '/login?returnUrl=%2F%2Fevil.com', '/portal'],
    ])('%s visiting %s → %s', async (_name, user, target, expected) => {
      await createAppHarness(target, 'full', { user });
      expect(url()).toBe(expected);
    });

    it.each(['/workspace', '/admin/users', '/portal', '/', '/login?returnUrl=%2Fworkspace'])(
      'staff with no role: %s → /no-access (D-051)',
      async (target) => {
        const harness = await createAppHarness(target, 'full', { user: USERS.noRole });
        expect(url()).toBe('/no-access');
        expect(el(harness).querySelector('main h1')?.textContent).toBe('No access yet');
      },
    );

    it('keeps the deep link when the area is allowed', async () => {
      await createAppHarness('/admin/audit-log', 'full', { user: USERS.agentAdmin });
      expect(url()).toBe('/admin/audit-log');
    });
  });

  describe('/no-access (P-8, D-051)', () => {
    it('opens for a signed-in user with no area', async () => {
      await createAppHarness('/no-access', 'full', { user: USERS.noRole });
      expect(url()).toBe('/no-access');
    });

    it('sends a signed-out user to /login', async () => {
      await createAppHarness('/no-access', 'full', { user: null });
      expect(url()).toBe('/login');
    });

    it.each([
      ['requester', USERS.requester, '/portal'],
      ['Agent', USERS.agent, '/workspace'],
      ['Admin only', USERS.admin, '/admin'],
    ])('sends a %s to their home area %s', async (_name, user, home) => {
      await createAppHarness('/no-access', 'full', { user });
      expect(url()).toBe(home);
    });

    it('waits for /me when the user is not known yet', async () => {
      const harness = await createAppHarness('/no-access', 'full', {
        user: 'unknown',
        noWait: true,
      });
      await settle();
      TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(USERS.noRole);
      await harness.fixture.whenStable();
      expect(url()).toBe('/no-access');
    });
  });

  describe('user not known yet', () => {
    it('waits for one /me call before showing the area, so no shell flashes', async () => {
      const harness = await createAppHarness('/workspace', 'full', {
        user: 'unknown',
        noWait: true,
      });
      await settle();
      const http = TestBed.inject(HttpTestingController);
      const me = http.expectOne('/api/auth/me');
      expect(el(harness).querySelector('app-sidebar-shell')).toBeNull();

      me.flush(USERS.agent);
      await harness.fixture.whenStable();
      expect(url()).toBe('/workspace');
      expect(el(harness).querySelector('app-sidebar-shell')).not.toBeNull();

      // Known now: moving between areas doesn't ask again.
      await harness.navigateByUrl('/admin');
      expect(url()).toBe('/workspace');
      http.expectNone('/api/auth/me');
    });

    it('renders /login without waiting for /me, then leaves if a session turns up', async () => {
      const harness = await createAppHarness('/login?returnUrl=%2Fadmin%2Fusers', 'full', {
        user: 'unknown',
        noWait: true,
      });
      await settle();
      harness.fixture.detectChanges();
      expect(el(harness).querySelector('main h1')?.textContent).toBe('Sign in');

      TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(USERS.admin);
      await settle();
      await harness.fixture.whenStable();
      expect(url()).toBe('/admin/users');
    });
  });
});
