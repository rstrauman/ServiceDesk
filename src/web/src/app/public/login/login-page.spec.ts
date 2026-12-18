import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { axeViolations } from '../../../testing/axe';
import { USERS, Viewport, createAppHarness, el, setTheme, settle } from '../../../testing/shell';
import { AuthService } from '../../core/auth/auth.service';

const TRACE = '4bf92f3577b34da6a3ce929d0e0e4736';
const INVALID = {
  type: '/problems/invalid-credentials',
  title: 'Sign-in failed.',
  status: 401,
  code: 'invalid-credentials',
  traceId: TRACE,
};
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
    button.click();
    await settle();
    harness.fixture.detectChanges();

    // Pending: still focusable (aria-disabled), labelled as busy, and inert.
    expect(button.getAttribute('aria-disabled')).toBe('true');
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

  it('shows one generic message for invalid-credentials, announced, with focus moved to it', async () => {
    const { harness, root } = await open();
    await failWith(harness, INVALID, 401);

    const alert = q(root, '[role="alert"]');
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
    const alert = q(root, '[role="alert"]');
    expect(text(alert.querySelector('.tick'))).toBe('in 30 s.');
    expect(text(alert.querySelector('.message'))).toMatch(
      /^Too many attempts\. Try again in 30 s\./,
    );
    expect(document.activeElement).toBe(q(root, '.messages'));
  });

  it('429 without Retry-After: a generic "wait a moment" message', async () => {
    const { harness, root } = await open();
    await failWith(harness, { status: 429, code: 'rate-limited' }, 429);
    expect(text(root.querySelector('[role="alert"] .message'))).toBe(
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
    expect(text(root.querySelector('[role="alert"] .message'))).toBe(message);
  });

  it('Retry in the banner submits again', async () => {
    const { harness, root, http } = await open();
    await failWith(harness, { status: 500, code: 'server-error', traceId: TRACE }, 500);
    expect(text(root.querySelector('[role="alert"] .reference'))).toBe(`Reference: ${TRACE}`);
    q<HTMLButtonElement>(root, '[role="alert"] button').click();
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

    it('a staff account with no role stays on the page with a message', async () => {
      const { harness, root, http } = await open();
      fill(root);
      await submit(harness);
      http.expectOne('/api/auth/login').flush(USERS.noRole);
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe('/login');
      expect(text(root.querySelector('[role="alert"] .message'))).toBe(
        "You don't have permission to do that.",
      );
    });
  });

  it('says "Your session expired" after a 401 redirect, politely', async () => {
    const harness = await createAppHarness('/workspace', 'drawer');
    TestBed.inject(AuthService).handleUnauthenticated();
    await harness.fixture.whenStable();
    const root = el(harness);
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fworkspace');
    const notice = q(root, '[role="status"]');
    expect(text(notice.querySelector('.message'))).toBe(
      'Your session expired. Sign in again to continue.',
    );
    expect(root.querySelector('[role="alert"]')).toBeNull();
  });

  it('has a show-password toggle (WCAG 3.3.8)', async () => {
    const { harness, root } = await open();
    const toggle = q<HTMLButtonElement>(root, 'button[aria-label="Show password"]');
    const password = q<HTMLInputElement>(root, 'input[autocomplete="current-password"]');
    expect(toggle.type).toBe('button');
    expect(toggle.getAttribute('aria-pressed')).toBe('false');
    toggle.click();
    await harness.fixture.whenStable();
    expect(password.type).toBe('text');
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it.each(['phone', 'full'] as const)(
      'no violations by default and with an error (%s)',
      async (viewport) => {
        setTheme(theme);
        const { harness } = await open('/login', viewport);
        expect(await axeViolations()).toEqual([]);
        await submit(harness); // inline errors
        expect(await axeViolations()).toEqual([]);
        await failWith(harness, INVALID, 401); // banner
        expect(await axeViolations()).toEqual([]);
      },
    );
  });
});
