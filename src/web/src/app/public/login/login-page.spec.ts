import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { axeViolations } from '../../../testing/axe';
import {
  USERS,
  Viewport,
  createAppHarness,
  el,
  setTheme,
  settle,
  WARM_UP_TIMEOUT,
  warmUp,
} from '../../../testing/shell';
import { LiveAnnouncer } from '@angular/cdk/a11y';
import { AuthService } from '../../core/auth/auth.service';

const TRACE = '4bf92f3577b34da6a3ce929d0e0e4736';
const INVALID = {
  type: '/problems/invalid-credentials',
  title: 'Sign-in failed.',
  status: 401,
  code: 'invalid-credentials',
  traceId: TRACE,
};
/** The sign-in error banner (S1: no live role; read through focus on its named group). */
const BANNER = '.messages .banner';
const text = (e: Element | null | undefined) => e?.textContent?.replace(/\s+/g, ' ').trim();

async function open(url = '/login', viewport: Viewport = 'drawer') {
  const harness = await createAppHarness(url, viewport, { user: null });
  return { harness, root: el(harness), http: TestBed.inject(HttpTestingController) };
}

function q<T extends Element = HTMLElement>(root: HTMLElement, selector: string): T {
  const found = root.querySelector<T>(selector);
  if (!found) throw new Error(`No ${selector}`);
  return found;
}

function type(input: HTMLInputElement, value: string): void {
  input.value = value;
  input.dispatchEvent(new Event('input'));
}

function fill(root: HTMLElement, email = 'ada@example.com', password = 'correct horse battery') {
  type(q<HTMLInputElement>(root, 'input[type="email"]'), email);
  type(q<HTMLInputElement>(root, 'input[autocomplete="current-password"]'), password);
}

async function submit(harness: RouterTestingHarness): Promise<void> {
  q<HTMLButtonElement>(el(harness), 'button[type="submit"]').click();
  await harness.fixture.whenStable().catch(() => undefined);
}

/** Submits and answers the login call with an error. */
async function failWith(
  harness: RouterTestingHarness,
  body: object | null,
  status: number,
  headers: Record<string, string> = {},
) {
  fill(el(harness));
  q<HTMLButtonElement>(el(harness), 'button[type="submit"]').click();
  const req = TestBed.inject(HttpTestingController).expectOne('/api/auth/login');
  if (status === 0) {
    req.error(new ProgressEvent('error'), { status: 0 });
  } else {
    req.flush(body, { status, statusText: 'Error', headers });
  }
  await harness.fixture.whenStable();
}

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('P-1 LoginPage (/login)', () => {
  afterEach(() => {
    setTheme(null);
    TestBed.inject(HttpTestingController).verify();
  });

  it('has an h1, title, landmarks and the three fields with the right autocomplete', async () => {
    const { root } = await open();
    expect(text(root.querySelector('main h1'))).toBe('Sign in');
    expect(TestBed.inject(Title).getTitle()).toBe('Sign in · ServiceDesk');
    expect(root.querySelector('header')?.textContent).toContain('ServiceDesk');
    expect(root.querySelector('a.sd-skip-link')).not.toBeNull();

    const email = q<HTMLInputElement>(root, 'input[type="email"]');
    expect(email.getAttribute('autocomplete')).toBe('username');
    expect(text(email.labels?.[0])).toContain('Email');
    expect(email.required).toBe(true);

    const password = q<HTMLInputElement>(root, 'input[autocomplete="current-password"]');
    expect(password.type).toBe('password');
    expect(text(password.labels?.[0])).toContain('Password');

    const remember = q<HTMLInputElement>(root, 'input[type="checkbox"]');
    expect(text(remember.labels?.[0])).toBe('Remember me');
    expect(remember.checked).toBe(false);

    expect(text(root.querySelector('button[type="submit"]'))).toBe('Sign in');
    expect(root.querySelector('[role="alert"]')).toBeNull();
  });

  it('shows inline errors and focuses the first invalid field instead of submitting', async () => {
    const { harness, root, http } = await open();
    await submit(harness);
    http.expectNone('/api/auth/login');

    const email = q<HTMLInputElement>(root, 'input[type="email"]');
    expect(document.activeElement).toBe(email);
    // The error is linked to the field (DESIGN_SYSTEM §7, 3.3.1). Material leaves aria-invalid
    // off for an empty required field, which aria-required already conveys.
    const describedBy = () =>
      (email.getAttribute('aria-describedby') ?? '')
        .split(' ')
        .map((id) => text(document.getElementById(id)))
        .join(' | ');
    expect(describedBy()).toContain('Enter your email address.');
    expect(text(root.querySelectorAll('mat-error')[1])).toBe('Enter your password.');

    type(email, 'not-an-email');
    await harness.fixture.whenStable();
    expect(email.getAttribute('aria-invalid')).toBe('true');
    expect(describedBy()).toContain('Enter an email address like name@example.com.');
    type(email, 'ada@example.com');
    await submit(harness);
    expect(document.activeElement).toBe(q(root, 'input[autocomplete="current-password"]'));
    http.expectNone('/api/auth/login');
  });

  it('posts the form once, and blocks a second submit while pending', async () => {
    const { harness, root, http } = await open();
    fill(root);
    q<HTMLInputElement>(root, 'input[type="checkbox"]').click();
    const button = q<HTMLButtonElement>(root, 'button[type="submit"]');
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    button.click();
    await settle();
    harness.fixture.detectChanges();

    // Pending: still focusable (aria-disabled, not disabled), labelled as busy, and inert.
    expect(button.getAttribute('aria-disabled')).toBe('true');
    expect(button.disabled).toBe(false);
    // N1: keeps the filled style, muted through --sd-sys-brand-busy, and says so politely.
    expect(button.classList).toContain('busy');
    expect(button.classList).not.toContain('mat-mdc-button-disabled');
    expect(announce).toHaveBeenCalledWith('Signing in', 'polite');
    expect(text(button)).toBe('Signing in…');
    expect(root.querySelector('form')?.getAttribute('aria-busy')).toBe('true');
    button.click();
    root.querySelector('form')?.dispatchEvent(new Event('submit'));

    const req = http.expectOne('/api/auth/login'); // exactly one
    expect(req.request.body).toEqual({
      email: 'ada@example.com',
      password: 'correct horse battery',
      rememberMe: true,
    });
    req.flush(USERS.agent);
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/workspace');
  });

  it('shows one generic message for invalid-credentials, with focus moved to it', async () => {
    const { harness, root } = await open();
    await failWith(harness, INVALID, 401);

    const alert = q(root, BANNER);
    // S1: read once, through focus on a named group; the banner itself is not a live region.
    expect(root.querySelector('[role="alert"], .messages [role="status"]')).toBeNull();
    const group = q(root, '.messages');
    expect(group.getAttribute('role')).toBe('group');
    expect(group.getAttribute('aria-label')).toBe('Sign-in problem');
    expect(text(alert.querySelector('.message'))).toBe(
      "We couldn't sign you in with that email and password. Check them and try again.",
    );
    // No hint about which part was wrong, and no reference or retry button.
    expect(alert.querySelector('.reference')).toBeNull();
    expect(alert.querySelector('button')).toBeNull();
    expect(document.activeElement).toBe(q(root, '.messages'));
    expect(document.activeElement?.contains(alert)).toBe(true);

    // The form works again.
    const button = q<HTMLButtonElement>(root, 'button[type="submit"]');
    expect(button.getAttribute('aria-disabled')).not.toBe('true');
    expect(TestBed.inject(Router).url).toBe('/login');
    expect(TestBed.inject(AuthService).user()).toBeNull();
  });

  it('429 with Retry-After: a generic message with a countdown hint', async () => {
    const { harness, root } = await open();
    await failWith(harness, { status: 429, code: 'rate-limited', traceId: TRACE }, 429, {
      'Retry-After': '30',
    });
    const alert = q(root, BANNER);
    expect(text(alert.querySelector('.tick'))).toBe('in 30 s.');
    expect(text(alert.querySelector('.message'))).toMatch(
      /^Too many attempts\. Try again in 30 s\./,
    );
    expect(document.activeElement).toBe(q(root, '.messages'));
  });

  it('429: Sign in is aria-disabled while the countdown runs, and works again after (N3)', async () => {
    // Only the countdown's clock is faked (as in the banner spec); Angular's scheduler keeps its
    // real setTimeout, so whenStable() still settles. No real waiting happens.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    try {
      const { harness, root, http } = await open();
      await failWith(harness, { status: 429, code: 'rate-limited' }, 429, { 'Retry-After': '2' });
      const button = q<HTMLButtonElement>(root, 'button[type="submit"]');
      expect(button.getAttribute('aria-disabled')).toBe('true');
      expect(button.classList).toContain('busy');
      button.click();
      http.expectNone('/api/auth/login'); // blocked while counting down

      vi.advanceTimersByTime(1000);
      await harness.fixture.whenStable();
      expect(button.getAttribute('aria-disabled')).toBe('true'); // 1 s left

      vi.advanceTimersByTime(1000);
      await harness.fixture.whenStable();
      expect(button.hasAttribute('aria-disabled')).toBe(false);
      expect(text(root.querySelector(`${BANNER} .message`))).toBe('You can try again now.');
      button.click();
      http.expectOne('/api/auth/login').flush(USERS.agent);
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe('/workspace');
    } finally {
      vi.useRealTimers();
    }
  });

  it('429 without Retry-After: a generic "wait a moment" message', async () => {
    const { harness, root } = await open();
    await failWith(harness, { status: 429, code: 'rate-limited' }, 429);
    expect(text(root.querySelector(`${BANNER} .message`))).toBe(
      'Too many attempts. Wait a moment, then try again.',
    );
  });

  it.each([
    [
      'a server error',
      { status: 500, code: 'server-error', traceId: TRACE },
      500,
      'Something went wrong on our side. Try again in a moment.',
    ],
    ['a network failure', null, 0, "Can't reach ServiceDesk. Check your connection and try again."],
    [
      'antiforgery-failed after the one retry',
      { status: 400, code: 'antiforgery-failed' },
      400,
      "Your request couldn't be verified. Try again.",
    ],
  ])('anything else uses problemMessage(): %s', async (_case, body, status, message) => {
    const { harness, root, http } = await open();
    if (status === 400) {
      // The interceptor retries once; let the retry fail the same way.
      fill(root);
      q<HTMLButtonElement>(root, 'button[type="submit"]').click();
      http.expectOne('/api/auth/login').flush(body, { status, statusText: 'Bad' });
      http.expectOne('/api/auth/me').flush({ status: 401 }, { status: 401, statusText: 'No' });
      http.expectOne('/api/auth/login').flush(body, { status, statusText: 'Bad' });
      await harness.fixture.whenStable();
    } else {
      await failWith(harness, body, status);
    }
    expect(text(root.querySelector(`${BANNER} .message`))).toBe(message);
  });

  it('Retry in the banner submits again, keeping focus on the submit button (N2)', async () => {
    const { harness, root, http } = await open();
    await failWith(harness, { status: 500, code: 'server-error', traceId: TRACE }, 500);
    expect(text(root.querySelector(`${BANNER} .reference`))).toBe(`Reference: ${TRACE}`);
    const retry = q<HTMLButtonElement>(root, `${BANNER} button`);
    retry.focus();
    retry.click();
    await settle();
    harness.fixture.detectChanges();
    expect(root.querySelector(BANNER)).toBeNull(); // the Retry button is gone…
    expect(document.activeElement).toBe(q(root, 'button[type="submit"]')); // …focus is not lost
    http.expectOne('/api/auth/login').flush(USERS.requester);
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/portal');
  });

  describe('after sign-in (SCREENS §1)', () => {
    it.each([
      [
        'a safe returnUrl in an allowed area',
        '/login?returnUrl=%2Fworkspace%2Fincidents',
        USERS.agent,
        '/workspace/incidents',
      ],
      ['no returnUrl: requester home', '/login', USERS.requester, '/portal'],
      ['no returnUrl: Admin-only home', '/login', USERS.admin, '/admin'],
      [
        'a returnUrl in an area the user cannot open',
        '/login?returnUrl=%2Fadmin%2Fusers',
        USERS.agent,
        '/workspace',
      ],
      ['//evil.com', '/login?returnUrl=%2F%2Fevil.com', USERS.requester, '/portal'],
      ['/\\evil.com', '/login?returnUrl=%2F%5Cevil.com', USERS.requester, '/portal'],
      ['https://evil.com', '/login?returnUrl=https%3A%2F%2Fevil.com', USERS.agent, '/workspace'],
      ['javascript:', '/login?returnUrl=javascript%3Aalert(1)', USERS.agent, '/workspace'],
      ['%2F%2Fevil.com', '/login?returnUrl=%252F%252Fevil.com', USERS.agent, '/workspace'],
    ])('%s → %s', async (_case, url, user, expected) => {
      const { harness, root, http } = await open(url);
      fill(root);
      await submit(harness);
      http.expectOne('/api/auth/login').flush(user);
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe(expected);
      expect(TestBed.inject(AuthService).user()).toEqual(user);
    });

    it('a staff account with no role lands on /no-access (D-051), even with a returnUrl', async () => {
      const { harness, root, http } = await open('/login?returnUrl=%2Fworkspace');
      fill(root);
      await submit(harness);
      http.expectOne('/api/auth/login').flush(USERS.noRole);
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe('/no-access');
      expect(text(el(harness).querySelector('main h1'))).toBe('No access yet');
      expect(root.querySelector(BANNER)).toBeNull();
    });
  });

  it('says "Your session expired" after a 401 redirect, announced politely after render (N4)', async () => {
    const harness = await createAppHarness('/workspace', 'drawer');
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    TestBed.inject(AuthService).handleUnauthenticated();
    await harness.fixture.whenStable();
    const root = el(harness);
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fworkspace');
    const message = 'Your session expired. Sign in again to continue.';
    expect(text(root.querySelector('.messages .message'))).toBe(message);
    // Shown without a live role (a region inserted with its text may not be read); announced
    // through LiveAnnouncer instead, once, after the page rendered.
    expect(root.querySelector('[role="alert"], .messages [role="status"]')).toBeNull();
    expect(announce).toHaveBeenCalledWith(message, 'polite');
    expect(announce.mock.calls.filter(([m]) => m === message)).toHaveLength(1);

    // Gone once the user submits; the sign-in outcome takes over.
    fill(root);
    await submit(harness);
    expect(root.querySelector('.messages .message')).toBeNull();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/login').flush(USERS.agent);
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/workspace');
  });

  describe('session check fails (N7: /me gets a network error or a 5xx)', () => {
    it.each([
      ['a network error', 0],
      ['a 503', 503],
    ])(
      'says ServiceDesk could not be reached on %s; Retry continues to the returnUrl',
      async (_case, status) => {
        const harness = await createAppHarness('/workspace/incidents', 'drawer', {
          user: 'unknown',
          noWait: true,
        });
        await settle();
        const http = TestBed.inject(HttpTestingController);
        const me = http.expectOne('/api/auth/me');
        if (status === 0) me.error(new ProgressEvent('error'), { status: 0 });
        else
          me.flush({ status, code: 'server-error', traceId: TRACE }, { status, statusText: 'No' });
        await harness.fixture.whenStable();

        const root = el(harness);
        expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fworkspace%2Fincidents');
        expect(text(root.querySelector('.messages .message'))).toBe(
          "We couldn't reach ServiceDesk. Check your connection and try again.",
        );
        expect(await axeViolations()).toEqual([]);

        q<HTMLButtonElement>(root, '.messages button').click();
        await settle();
        // Focus moves to the email field rather than falling to <body> with the banner gone.
        expect(document.activeElement).toBe(q(root, 'input[type="email"]'));
        http.expectOne('/api/auth/me').flush(USERS.agent);
        await settle();
        await harness.fixture.whenStable();
        expect(TestBed.inject(Router).url).toBe('/workspace/incidents');
      },
    );

    it('shows the form normally if the retry finds no session', async () => {
      const harness = await createAppHarness('/login', 'drawer', { user: 'unknown', noWait: true });
      await settle();
      const http = TestBed.inject(HttpTestingController);
      http.expectOne('/api/auth/me').error(new ProgressEvent('error'), { status: 0 });
      await settle();
      await harness.fixture.whenStable();
      const root = el(harness);
      expect(root.querySelector('.messages .message')).not.toBeNull();

      q<HTMLButtonElement>(root, '.messages button').click();
      http.expectOne('/api/auth/me').flush({ status: 401 }, { status: 401, statusText: 'No' });
      await settle();
      await harness.fixture.whenStable();
      expect(root.querySelector('.messages .message')).toBeNull();
      expect(TestBed.inject(Router).url).toBe('/login');
    });
  });

  it('has a show-password toggle (WCAG 3.3.8)', async () => {
    const { harness, root } = await open();
    const toggle = q<HTMLButtonElement>(root, 'button[aria-label="Show password"]');
    const password = q<HTMLInputElement>(root, 'input[autocomplete="current-password"]');
    expect(toggle.type).toBe('button');
    // N5: a tooltip like the shell's icon buttons; it repeats the aria-label, so Material doesn't
    // add it as a duplicate description.
    expect(toggle.classList).toContain('mat-mdc-tooltip-trigger');
    expect(toggle.hasAttribute('aria-describedby')).toBe(false);
    expect(toggle.getAttribute('aria-pressed')).toBe('false');
    toggle.click();
    await harness.fixture.whenStable();
    expect(password.type).toBe('text');
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
  });

  // One axe pass per state and theme. P-1 renders the same DOM at every width (no
  // breakpoint-dependent markup; only CSS changes), so a second viewport would repeat the scan.
  it.each(['light', 'dark'] as const)(
    'has no axe violations by default, with inline errors and with the banner (%s)',
    async (theme) => {
      setTheme(theme);
      const { harness } = await open('/login', 'phone');
      expect(await axeViolations()).toEqual([]);
      await submit(harness); // inline errors
      expect(await axeViolations()).toEqual([]);
      await failWith(harness, INVALID, 401); // banner
      expect(await axeViolations()).toEqual([]);
    },
  );
});
