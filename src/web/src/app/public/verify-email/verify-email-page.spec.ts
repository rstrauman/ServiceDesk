import { LiveAnnouncer } from '@angular/cdk/a11y';
import { Location, PlatformLocation } from '@angular/common';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { axeViolations } from '../../../testing/axe';
import { ManualSchedule } from '../../../testing/manual-schedule';
import {
  USERS,
  WARM_UP_TIMEOUT,
  createAppHarness,
  el,
  setTheme,
  settle,
  warmUp,
} from '../../../testing/shell';
import { CurrentUser } from '../../core/auth/current-user';
import {
  AUTH_RESEND_VERIFICATION_URL,
  AUTH_VERIFY_EMAIL_URL,
} from '../../core/auth/registration.service';
import { VERIFIED_STATE_KEY } from './verify-email-page';
import {
  RESEND_CONFIRMATION,
  RESEND_COOLDOWN_MS,
} from '../resend-verification/resend-verification';

const USER_ID = '3f2504e0-4f89-41d3-9a0c-0305e82c3301';
const TOKEN = 'Q2ZESjhBTV9fYWJjZGVm-_x';
const LINK = `/verify-email?userId=${USER_ID}&token=${TOKEN}`;
const TRACE = '4bf92f3577b34da6a3ce929d0e0e4736';
const BANNER = '.messages .banner';
const INVALID = { status: 400, code: 'invalid-token', title: 'Invalid token.' };
const text = (e: Element | null | undefined) => e?.textContent?.replace(/\s+/g, ' ').trim();

function q<T extends Element = HTMLElement>(root: ParentNode, selector: string): T {
  const found = root.querySelector<T>(selector);
  if (!found) throw new Error(`No ${selector}`);
  return found;
}

let schedule: ManualSchedule;

async function open(url = LINK, user: CurrentUser | null = null) {
  schedule = new ManualSchedule();
  TestBed.configureTestingModule({ providers: [schedule.provider] });
  const harness = await createAppHarness(url, 'phone', { user, noWait: true });
  await settle();
  harness.fixture.detectChanges();
  return { harness, root: el(harness), http: TestBed.inject(HttpTestingController) };
}

async function answer(
  harness: RouterTestingHarness,
  body: object | null,
  status: number,
  headers: Record<string, string> = {},
) {
  const req = TestBed.inject(HttpTestingController).expectOne(AUTH_VERIFY_EMAIL_URL);
  if (status === 0) req.error(new ProgressEvent('error'), { status: 0 });
  else req.flush(body, { status, statusText: 'Status', headers });
  await harness.fixture.whenStable();
}

const heading = (root: HTMLElement) => text(root.querySelector('main h1'));

beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('P-4 VerifyEmailPage (/verify-email)', () => {
  afterEach(() => {
    setTheme(null);
    TestBed.inject(HttpTestingController).verify();
  });

  it('removes the link parameters from the address bar at once, and calls verify-email once', async () => {
    const { harness, root, http } = await open();
    // The token isn't kept in history: the entry is replaced, without a new navigation.
    expect(TestBed.inject(Location).path()).toBe('/verify-email');
    // TestBed's PlatformLocation is Angular's mock, standing in for the address bar.
    const bar = TestBed.inject(PlatformLocation);
    expect(bar.search).toBe('');
    expect(bar.href).not.toContain(TOKEN);

    const req = http.expectOne(AUTH_VERIFY_EMAIL_URL);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ userId: USER_ID, token: TOKEN });
    expect(TestBed.inject(Title).getTitle()).toBe('Verify email · ServiceDesk');

    // Verifying: busy, with a polite status, and re-renders don't send another call.
    expect(heading(root)).toBe('Verifying your email');
    expect(text(q(root, '.busy'))).toBe('Checking your link…');
    harness.fixture.detectChanges();
    await settle();
    http.expectNone(AUTH_VERIFY_EMAIL_URL);
    req.flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
    http.expectNone(AUTH_VERIFY_EMAIL_URL);
  });

  it('announces verifying politely, then the outcome', async () => {
    const announce = vi.spyOn(LiveAnnouncer.prototype, 'announce');
    try {
      const { harness } = await open();
      expect(announce).toHaveBeenCalledWith('Verifying your email', 'polite');
      await answer(harness, null, 204);
      expect(announce).toHaveBeenLastCalledWith('Email verified', 'polite');
    } finally {
      announce.mockRestore();
    }
  });

  it('after a 204 the history entry is marked verified, still without the token', async () => {
    const { harness } = await open();
    await answer(harness, null, 204);
    const loc = TestBed.inject(Location);
    expect(loc.path()).toBe('/verify-email');
    expect(TestBed.inject(PlatformLocation).href).not.toContain(TOKEN);
    const state = loc.getState() as Record<string, unknown>;
    expect(state[VERIFIED_STATE_KEY]).toBe(true);
    expect(JSON.stringify(state)).not.toContain(TOKEN);
    expect(JSON.stringify(state)).not.toContain(USER_ID);
  });

  it('Back to a verified entry (no parameters, sdVerified) → verified again, with no call', async () => {
    const { harness, http } = await open();
    await answer(harness, null, 204);
    const router = TestBed.inject(Router);
    router.setUpLocationChangeListener(); // app bootstrap does this; TestBed doesn't
    await router.navigateByUrl('/login');
    await harness.fixture.whenStable();
    expect(heading(el(harness))).toBe('Sign in');

    // The browser's Back (TestBed's PlatformLocation is Angular's mock): the entry and its
    // state are restored and `popstate` fires; the router re-creates the page, no parameters.
    TestBed.inject(PlatformLocation).back();
    await settle();
    await harness.fixture.whenStable();
    expect(router.url).toBe('/verify-email');
    http.expectNone(AUTH_VERIFY_EMAIL_URL);
    expect(TestBed.inject(Location).path()).toBe('/verify-email');
    const root = el(harness);
    expect(heading(root)).toBe('Email verified');
    expect(text(q(root, 'a.primary'))).toBe('Sign in');
  });

  it('a 400 invalid-token does not mark the entry verified', async () => {
    const { harness } = await open();
    await answer(harness, INVALID, 400);
    const state = TestBed.inject(Location).getState() as Record<string, unknown> | null;
    expect(state?.[VERIFIED_STATE_KEY]).toBeUndefined();
  });

  it('success: "Email verified" with a Sign in button to /login; nobody is signed in', async () => {
    const { harness, root } = await open();
    await answer(harness, null, 204);
    expect(heading(root)).toBe('Email verified');
    expect(q(root, '.hero').getAttribute('svgIcon')).toBe('check_circle');
    const signIn = q<HTMLAnchorElement>(root, 'a.primary');
    expect(text(signIn)).toBe('Sign in');
    expect(signIn.getAttribute('href')).toBe('/login');
    signIn.click();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/login');
  });

  it.each([
    ['invalid-token', INVALID],
    ['validation (a malformed body)', { status: 400, code: 'validation', errors: {} }],
  ])('a 400 %s shows the invalid state with a resend form', async (_case, body) => {
    const { harness, root } = await open();
    await answer(harness, body, 400);
    expect(heading(root)).toBe('This link is invalid or has expired');
    expect(root.querySelector(BANNER)).toBeNull();
    const email = q<HTMLInputElement>(root, 'app-resend-verification input');
    expect(email.getAttribute('autocomplete')).toBe('email');
    expect(text(q(root, 'button.resend'))).toBe('Resend the link');
  });

  it.each([
    ['no parameters', '/verify-email'],
    ['no token', `/verify-email?userId=${USER_ID}`],
    ['no userId', `/verify-email?token=${TOKEN}`],
    ['a userId that is not a GUID', `/verify-email?userId=42&token=${TOKEN}`],
    ['a token that is not base64url', `/verify-email?userId=${USER_ID}&token=a%20b`],
  ])('%s → the invalid state, without calling the API', async (_case, url) => {
    const { harness, root, http } = await open(url);
    await harness.fixture.whenStable();
    http.expectNone(AUTH_VERIFY_EMAIL_URL);
    expect(heading(root)).toBe('This link is invalid or has expired');
    expect(TestBed.inject(Location).path()).toBe('/verify-email');
  });

  it('resend from the invalid state works like P-3 (confirmation, 60 s cooldown)', async () => {
    const { harness, root, http } = await open();
    await answer(harness, INVALID, 400);
    const email = q<HTMLInputElement>(root, 'app-resend-verification input');
    email.value = 'riya@example.com';
    email.dispatchEvent(new Event('input'));
    const button = q<HTMLButtonElement>(root, 'button.resend');
    button.click();
    const req = http.expectOne(AUTH_RESEND_VERIFICATION_URL);
    expect(req.request.body).toEqual({ email: 'riya@example.com' });
    req.flush(null, { status: 202, statusText: 'Accepted' });
    await harness.fixture.whenStable();
    expect(text(q(root, '.confirmation'))).toBe(RESEND_CONFIRMATION);
    expect(button.getAttribute('aria-disabled')).toBe('true');
    schedule.advance(RESEND_COOLDOWN_MS);
    await harness.fixture.whenStable();
    expect(button.hasAttribute('aria-disabled')).toBe(false);
  });

  it('a server or network error: a focused banner with Retry, which calls verify-email again', async () => {
    const { harness, root, http } = await open();
    await answer(harness, { status: 500, code: 'server-error', traceId: TRACE }, 500);
    expect(heading(root)).toBe("We couldn't verify your email");
    const group = q(root, '.messages');
    expect(document.activeElement).toBe(group);
    expect(group.getAttribute('aria-label')).toBe('Problem verifying your email');
    expect(root.querySelector('[role="alert"], .messages [role="status"]')).toBeNull();
    expect(text(q(root, `${BANNER} .reference`))).toBe(`Reference: ${TRACE}`);

    // The failed state also offers sign-in, as the invalid state does.
    expect(text(q(root, '.alternate'))).toBe('Already verified? Sign in');

    const retryButton = q<HTMLButtonElement>(root, `${BANNER} button`);
    retryButton.focus();
    retryButton.click();
    await settle();
    harness.fixture.detectChanges();
    // The banner (and its button) went away; focus is on the heading, not on <body>.
    expect(root.querySelector(BANNER)).toBeNull();
    expect(document.activeElement).toBe(q(root, 'main h1'));
    expect(heading(root)).toBe('Verifying your email');
    const retry = http.expectOne(AUTH_VERIFY_EMAIL_URL); // the link was kept in memory
    expect(retry.request.body).toEqual({ userId: USER_ID, token: TOKEN });
    retry.flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
    expect(heading(root)).toBe('Email verified');
    expect(root.querySelector(BANNER)).toBeNull();
  });

  it('429: a countdown, then Retry', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    try {
      const { harness, root, http } = await open();
      await answer(harness, { status: 429, code: 'rate-limited' }, 429, { 'Retry-After': '2' });
      expect(text(q(root, `${BANNER} .tick`))).toBe('in 2 s.');
      expect(root.querySelector(`${BANNER} button`)).toBeNull();
      vi.advanceTimersByTime(2000);
      await harness.fixture.whenStable();
      q<HTMLButtonElement>(root, `${BANNER} button`).click();
      await settle();
      http.expectOne(AUTH_VERIFY_EMAIL_URL).flush(INVALID, { status: 400, statusText: 'Bad' });
      await harness.fixture.whenStable();
      expect(heading(root)).toBe('This link is invalid or has expired');
    } finally {
      vi.useRealTimers();
    }
  });

  it('is reachable signed in, and verifying leaves the session alone', async () => {
    const { harness, root } = await open(LINK, USERS.requester);
    expect(TestBed.inject(Router).url).toContain('/verify-email');
    await answer(harness, null, 204);
    expect(heading(root)).toBe('Email verified');
  });

  it.each(['light', 'dark'] as const)(
    'has no axe violations while verifying, verified, invalid and failed (%s)',
    async (theme) => {
      setTheme(theme);
      const verified = await open();
      expect(await axeViolations()).toEqual([]); // verifying
      await answer(verified.harness, null, 204);
      expect(await axeViolations()).toEqual([]); // verified
      TestBed.resetTestingModule();

      const invalid = await open();
      await answer(invalid.harness, INVALID, 400);
      expect(await axeViolations()).toEqual([]); // invalid + resend form
      TestBed.resetTestingModule();

      const failed = await open();
      await answer(failed.harness, null, 0);
      expect(failed.root.querySelector(BANNER)).not.toBeNull();
      expect(await axeViolations()).toEqual([]); // failed + banner
    },
  );
});
