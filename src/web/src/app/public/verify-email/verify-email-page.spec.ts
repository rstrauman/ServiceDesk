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
import { AuthService } from '../../core/auth/auth.service';
import { CurrentUser } from '../../core/auth/current-user';
import {
  AUTH_RESEND_VERIFICATION_URL,
  AUTH_VERIFY_EMAIL_URL,
} from '../../core/auth/registration.service';
import {
  RESEND_CONFIRMATION,
  RESEND_COOLDOWN_MS,
} from '../resend-verification/resend-verification';
import { LENGTH_ANNOUNCEMENTS, VERIFIED_STATE_KEY } from './verify-email-page';

const USER_ID = '3f2504e0-4f89-41d3-9a0c-0305e82c3301';
const TOKEN = 'Q2ZESjhBTV9fYWJjZGVm-_x';
const LINK = `/verify-email?userId=${USER_ID}&token=${TOKEN}`;
/** Leading and trailing spaces on purpose: the password is never trimmed. */
const PASSWORD = ' correct horse battery ';
const TRACE = '4bf92f3577b34da6a3ce929d0e0e4736';
const BANNER = '.messages .banner';
const INVALID = { status: 400, code: 'invalid-token', title: 'Invalid token.' };
const text = (e: Element | null | undefined) => e?.textContent?.replace(/\s+/g, ' ').trim();

function q<T extends Element = HTMLElement>(root: ParentNode, selector: string): T {
  const found = root.querySelector<T>(selector);
  if (!found) throw new Error(`No ${selector}`);
  return found;
}

function type(input: HTMLInputElement, value: string): void {
  input.value = value;
  input.dispatchEvent(new Event('input'));
}

let schedule: ManualSchedule;

async function open(url = LINK, user: CurrentUser | null = null) {
  schedule = new ManualSchedule();
  TestBed.configureTestingModule({ providers: [schedule.provider] });
  const harness = await createAppHarness(url, 'phone', { user });
  return { harness, root: el(harness), http: TestBed.inject(HttpTestingController) };
}

const heading = (root: HTMLElement) => text(root.querySelector('main h1'));
const passwordInput = (root: HTMLElement) =>
  q<HTMLInputElement>(root, 'input[autocomplete="new-password"]');
const submitButton = (root: HTMLElement) => q<HTMLButtonElement>(root, 'button[type="submit"]');

function describedBy(input: HTMLInputElement): string {
  return (input.getAttribute('aria-describedby') ?? '')
    .split(' ')
    .map((id) => text(document.getElementById(id)))
    .join(' | ');
}

/** Types the password, submits, and answers the call. */
async function submitWith(
  harness: RouterTestingHarness,
  body: object | null,
  status: number,
  headers: Record<string, string> = {},
) {
  type(passwordInput(el(harness)), PASSWORD);
  submitButton(el(harness)).click();
  const req = TestBed.inject(HttpTestingController).expectOne(AUTH_VERIFY_EMAIL_URL);
  if (status === 0) req.error(new ProgressEvent('error'), { status: 0 });
  else req.flush(body, { status, statusText: 'Status', headers });
  await harness.fixture.whenStable();
}

const entryState = () =>
  (TestBed.inject(Location).getState() ?? {}) as Readonly<Record<string, unknown>>;

beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('P-4 VerifyEmailPage "Set your password" (/verify-email)', () => {
  afterEach(() => {
    setTheme(null);
    TestBed.inject(HttpTestingController).verify();
  });

  it('on load: strips the link from the address bar, calls nothing, and shows the password form', async () => {
    const { root, http } = await open();
    // TestBed's PlatformLocation is Angular's mock, standing in for the address bar.
    const bar = TestBed.inject(PlatformLocation);
    expect(TestBed.inject(Location).path()).toBe('/verify-email');
    expect(bar.search).toBe('');
    expect(bar.href).not.toContain(TOKEN);
    expect(JSON.stringify(entryState())).not.toContain(TOKEN);
    http.expectNone(AUTH_VERIFY_EMAIL_URL); // no call until the user submits

    expect(heading(root)).toBe('Set your password');
    expect(TestBed.inject(Title).getTitle()).toBe('Set your password · ServiceDesk');
    const password = passwordInput(root);
    expect(password.type).toBe('password');
    expect(text(password.labels?.[0])).toContain('Password');
    expect(password.required).toBe(true);
    expect(password.hasAttribute('maxlength')).toBe(false); // a pasted password is never cut
    expect(text(submitButton(root))).toBe('Set password');
    // A way out for someone who reopens an already used link.
    const signIn = q(root, '.alternate a');
    expect(text(q(root, '.alternate'))).toBe('Already set your password? Sign in');
    expect(signIn.getAttribute('href')).toBe('/login');
  });

  it('has a show-password toggle (WCAG 3.3.8)', async () => {
    const { harness, root } = await open();
    const toggle = q<HTMLButtonElement>(root, 'button[aria-label="Show password"]');
    expect(toggle.type).toBe('button');
    expect(toggle.getAttribute('aria-pressed')).toBe('false');
    toggle.click();
    await harness.fixture.whenStable();
    expect(passwordInput(root).type).toBe('text');
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
  });

  it('shows a live length hint with a self-describing count, announced only when its state changes', async () => {
    const { harness, root } = await open();
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    const password = passwordInput(root);
    const count = () => text(q(root, '.length-count'));
    expect(describedBy(password)).toContain('12–128 characters');
    expect(count()).toBe('0 characters, too short');

    type(password, 'short');
    await harness.fixture.whenStable();
    expect(count()).toBe('5 characters, too short');
    type(password, 'still short');
    await harness.fixture.whenStable();
    expect(announce).not.toHaveBeenCalled(); // no announcement per keystroke

    type(password, 'twelve chars');
    await harness.fixture.whenStable();
    expect(count()).toBe('12 characters, length OK');
    expect(describedBy(password)).toContain('12 characters, length OK');
    expect(q(root, '.length-hint').classList).toContain('ok');
    expect(q(root, '.length-hint mat-icon').getAttribute('svgIcon')).toBe('check_circle');
    expect(announce).toHaveBeenCalledExactlyOnceWith(LENGTH_ANNOUNCEMENTS.ok, 'polite');

    type(password, 'twelve chars and more');
    await harness.fixture.whenStable();
    expect(announce).toHaveBeenCalledTimes(1); // still OK: nothing new

    type(password, 'x'.repeat(129));
    await harness.fixture.whenStable();
    expect(count()).toBe('129 characters, too long');
    expect(announce).toHaveBeenLastCalledWith(LENGTH_ANNOUNCEMENTS.long, 'polite');

    type(password, 'x');
    await harness.fixture.whenStable();
    expect(count()).toBe('1 character, too short');
    expect(announce).toHaveBeenLastCalledWith(LENGTH_ANNOUNCEMENTS.short, 'polite');
    expect(announce).toHaveBeenCalledTimes(3);
  });

  it('validates 12–128, not only whitespace, and focuses the field instead of submitting', async () => {
    const { harness, root, http } = await open();
    const password = passwordInput(root);
    const tryIt = async (value: string | null, message: string) => {
      if (value !== null) type(password, value);
      submitButton(root).click();
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(password);
      expect(describedBy(password)).toContain(message);
      http.expectNone(AUTH_VERIFY_EMAIL_URL);
    };
    await tryIt(null, 'Enter a password of 12–128 characters.');
    await tryIt('x'.repeat(11), 'Use at least 12 characters (you have 11).');
    await tryIt('x'.repeat(129), 'Use 128 characters or fewer (you have 129).');
    await tryIt(' '.repeat(12), 'Use more than just spaces.');

    type(password, 'x'.repeat(128));
    submitButton(root).click();
    http.expectOne(AUTH_VERIFY_EMAIL_URL).flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
  });

  it('submits once with the untrimmed password; 204 → "Your account is ready", focus on it, entry marked', async () => {
    const { harness, root, http } = await open();
    type(passwordInput(root), PASSWORD);
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    const button = submitButton(root);
    button.click();
    await settle();
    harness.fixture.detectChanges();
    expect(button.getAttribute('aria-disabled')).toBe('true');
    expect(button.disabled).toBe(false);
    expect(button.classList).toContain('busy');
    expect(text(button)).toBe('Setting password…');
    expect(announce).toHaveBeenCalledWith('Setting your password', 'polite');
    button.click();

    const req = http.expectOne(AUTH_VERIFY_EMAIL_URL); // exactly one
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ userId: USER_ID, token: TOKEN, password: PASSWORD });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();

    expect(heading(root)).toBe('Your account is ready');
    expect(document.activeElement).toBe(q(root, 'main h1'));
    expect(q(root, '.hero').getAttribute('svgIcon')).toBe('check_circle');
    const signIn = q<HTMLAnchorElement>(root, 'a.primary');
    expect(text(signIn)).toBe('Sign in');
    expect(signIn.getAttribute('href')).toBe('/login');
    expect(TestBed.inject(AuthService).user()).toBeNull(); // never signs in

    // The entry is marked verified: no token, no userId, no password.
    expect(TestBed.inject(Location).path()).toBe('/verify-email');
    expect(entryState()[VERIFIED_STATE_KEY]).toBe(true);
    const json = JSON.stringify(entryState());
    expect(json).not.toContain(TOKEN);
    expect(json).not.toContain(USER_ID);
    expect(json).not.toContain(PASSWORD.trim());

    signIn.click();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/login');
  });

  it('Back to a verified entry (no parameters, sdVerified) → "Your account is ready", with no call', async () => {
    const { harness, http } = await open();
    await submitWith(harness, null, 204);
    const router = TestBed.inject(Router);
    router.setUpLocationChangeListener(); // app bootstrap does this; TestBed doesn't
    await router.navigateByUrl('/login');
    await harness.fixture.whenStable();
    expect(heading(el(harness))).toBe('Sign in');

    // The browser's Back: the entry and its state are restored and `popstate` fires; the router
    // re-creates the page with no query parameters.
    TestBed.inject(PlatformLocation).back();
    await settle();
    await harness.fixture.whenStable();
    expect(router.url).toBe('/verify-email');
    http.expectNone(AUTH_VERIFY_EMAIL_URL);
    expect(heading(el(harness))).toBe('Your account is ready');
  });

  it('a 400 invalid-token → the invalid state with resend, focus on the heading, entry not marked', async () => {
    const { harness, root } = await open();
    await submitWith(harness, INVALID, 400);
    expect(heading(root)).toBe('This link is invalid, expired or already used');
    expect(document.activeElement).toBe(q(root, 'main h1'));
    expect(text(q(root, '.intro'))).toBe(
      "Links work once and expire after 24 hours. Enter your email and we'll send you a new one.",
    );
    expect(root.querySelector(BANNER)).toBeNull();
    expect(root.querySelector('input[autocomplete="new-password"]')).toBeNull();
    expect(q(root, 'app-resend-verification input').getAttribute('autocomplete')).toBe('email');
    expect(text(q(root, '.alternate'))).toBe('Already set your password? Sign in');
    expect(entryState()[VERIFIED_STATE_KEY]).toBeUndefined();
  });

  it('a 400 validation keyed password shows on the field and focuses it', async () => {
    const { harness, root } = await open();
    await submitWith(
      harness,
      { status: 400, code: 'validation', errors: { password: ['Choose a longer password.'] } },
      400,
    );
    const password = passwordInput(root);
    expect(heading(root)).toBe('Set your password');
    expect(document.activeElement).toBe(password);
    expect(password.getAttribute('aria-invalid')).toBe('true');
    expect(describedBy(password)).toContain('Choose a longer password.');
    expect(password.value).toBe(PASSWORD);
    expect(root.querySelector(BANNER)).toBeNull();
  });

  it.each([
    ['a server error', { status: 500, code: 'server-error', traceId: TRACE }, 500],
    ['a network failure', null, 0],
  ])(
    '%s: the focused banner; Retry keeps the password and focuses the submit button',
    async (_case, body, status) => {
      const { harness, root, http } = await open();
      await submitWith(harness, body, status);
      expect(heading(root)).toBe('Set your password');
      const group = q(root, '.messages');
      expect(document.activeElement).toBe(group);
      expect(group.getAttribute('role')).toBe('group');
      expect(group.getAttribute('aria-label')).toBe('Problem setting your password');
      expect(root.querySelector('[role="alert"], .messages [role="status"]')).toBeNull();
      expect(passwordInput(root).value).toBe(PASSWORD);

      q<HTMLButtonElement>(root, `${BANNER} button`).click();
      await settle();
      harness.fixture.detectChanges();
      expect(root.querySelector(BANNER)).toBeNull();
      expect(document.activeElement).toBe(submitButton(root)); // not <body>
      const retry = http.expectOne(AUTH_VERIFY_EMAIL_URL);
      expect(retry.request.body).toEqual({ userId: USER_ID, token: TOKEN, password: PASSWORD });
      retry.flush(null, { status: 204, statusText: 'No Content' });
      await harness.fixture.whenStable();
      expect(heading(root)).toBe('Your account is ready');
    },
  );

  it('429: a countdown banner, submit blocked until it ends, then Retry', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    try {
      const { harness, root, http } = await open();
      await submitWith(harness, { status: 429, code: 'rate-limited' }, 429, {
        'Retry-After': '2',
      });
      expect(document.activeElement).toBe(q(root, '.messages'));
      expect(text(q(root, `${BANNER} .tick`))).toBe('in 2 s.');
      const button = submitButton(root);
      expect(button.getAttribute('aria-disabled')).toBe('true');
      button.click();
      http.expectNone(AUTH_VERIFY_EMAIL_URL);

      vi.advanceTimersByTime(2000);
      await harness.fixture.whenStable();
      expect(button.hasAttribute('aria-disabled')).toBe(false);
      q<HTMLButtonElement>(root, `${BANNER} button`).click();
      expect(document.activeElement).toBe(button);
      http.expectOne(AUTH_VERIFY_EMAIL_URL).flush(INVALID, { status: 400, statusText: 'Bad' });
      await harness.fixture.whenStable();
      expect(heading(root)).toBe('This link is invalid, expired or already used');
    } finally {
      vi.useRealTimers();
    }
  });

  it.each([
    ['no parameters (a reload before submitting: the link was only in memory)', '/verify-email'],
    ['no token', `/verify-email?userId=${USER_ID}`],
    ['no userId', `/verify-email?token=${TOKEN}`],
    ['a userId that is not a GUID', `/verify-email?userId=42&token=${TOKEN}`],
    ['a token that is not base64url', `/verify-email?userId=${USER_ID}&token=a%20b`],
  ])('%s → the invalid state, telling the user to open the link again', async (_case, url) => {
    const { root, http } = await open(url);
    http.expectNone(AUTH_VERIFY_EMAIL_URL);
    expect(heading(root)).toBe('This link is invalid, expired or already used');
    expect(text(q(root, '.intro'))).toBe(
      "Open the link from your email again, or enter your email and we'll send you a new one.",
    );
    expect(root.querySelector('input[autocomplete="new-password"]')).toBeNull();
    expect(TestBed.inject(Location).path()).toBe('/verify-email');
  });

  it('destroyed mid-request: the request is cancelled; no mark, no focus, no errors', async () => {
    const { harness, root, http } = await open();
    type(passwordInput(root), PASSWORD);
    submitButton(root).click();
    const req = http.expectOne(AUTH_VERIFY_EMAIL_URL);
    await TestBed.inject(Router).navigateByUrl('/login');
    await harness.fixture.whenStable();
    expect(req.cancelled).toBe(true); // tied to the page's DestroyRef
    expect(entryState()[VERIFIED_STATE_KEY]).toBeUndefined();
    expect(heading(el(harness))).toBe('Sign in');
  });

  it('marks only the history entry the page started on', async () => {
    const { harness, root, http } = await open();
    type(passwordInput(root), PASSWORD);
    submitButton(root).click();
    const req = http.expectOne(AUTH_VERIFY_EMAIL_URL);
    // Something else replaced the entry meanwhile (a different router navigation id).
    TestBed.inject(Location).replaceState('/verify-email', '', { navigationId: 999 });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await harness.fixture.whenStable();
    expect(heading(root)).toBe('Your account is ready');
    expect(entryState()[VERIFIED_STATE_KEY]).toBeUndefined();
  });

  it('resend from the invalid state works like P-3 (confirmation, 60 s cooldown)', async () => {
    const { harness, root, http } = await open('/verify-email');
    type(q<HTMLInputElement>(root, 'app-resend-verification input'), 'riya@example.com');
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

  it('is reachable signed in, and setting the password leaves the session alone', async () => {
    const { harness, root } = await open(LINK, USERS.requester);
    expect(TestBed.inject(Router).url).toContain('/verify-email');
    await submitWith(harness, null, 204);
    expect(heading(root)).toBe('Your account is ready');
    expect(TestBed.inject(AuthService).user()).toEqual(USERS.requester);
  });

  // One axe pass per state and theme; the DOM is the same at every width (CSS-only changes).
  it.each(['light', 'dark'] as const)(
    'has no axe violations: form, inline error, banner, ready and invalid (%s)',
    async (theme) => {
      setTheme(theme);
      const form = await open();
      expect(await axeViolations()).toEqual([]); // form
      submitButton(form.root).click();
      await form.harness.fixture.whenStable();
      expect(await axeViolations()).toEqual([]); // inline error
      await submitWith(form.harness, { status: 500, code: 'server-error', traceId: TRACE }, 500);
      expect(form.root.querySelector(BANNER)).not.toBeNull();
      expect(await axeViolations()).toEqual([]); // banner
      submitButton(form.root).click(); // Retry through the button
      form.http
        .expectOne(AUTH_VERIFY_EMAIL_URL)
        .flush(null, { status: 204, statusText: 'No Content' });
      await form.harness.fixture.whenStable();
      expect(heading(form.root)).toBe('Your account is ready');
      expect(await axeViolations()).toEqual([]); // ready
      TestBed.resetTestingModule();

      const invalid = await open('/verify-email');
      expect(heading(invalid.root)).toBe('This link is invalid, expired or already used');
      expect(await axeViolations()).toEqual([]); // invalid + resend form
    },
  );
});
