import { LiveAnnouncer } from '@angular/cdk/a11y';
import { PlatformLocation } from '@angular/common';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { axeViolations } from '../../../testing/axe';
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
import { AUTH_REGISTER_URL } from '../../core/auth/registration.service';

const TRACE = '4bf92f3577b34da6a3ce929d0e0e4736';
const BANNER = '.messages .banner';
const PASSWORD = 'correct horse battery';
const text = (e: Element | null | undefined) => e?.textContent?.replace(/\s+/g, ' ').trim();

async function open() {
  const harness = await createAppHarness('/register', 'phone', { user: null });
  return { harness, root: el(harness), http: TestBed.inject(HttpTestingController) };
}

function q<T extends Element = HTMLElement>(root: ParentNode, selector: string): T {
  const found = root.querySelector<T>(selector);
  if (!found) throw new Error(`No ${selector}`);
  return found;
}

const nameInput = (root: HTMLElement) => q<HTMLInputElement>(root, 'input[autocomplete="name"]');
const emailInput = (root: HTMLElement) => q<HTMLInputElement>(root, 'input[autocomplete="email"]');
const passwordInput = (root: HTMLElement) =>
  q<HTMLInputElement>(root, 'input[autocomplete="new-password"]');

function type(input: HTMLInputElement, value: string): void {
  input.value = value;
  input.dispatchEvent(new Event('input'));
}

function fill(root: HTMLElement, name = 'Riya Requester', email = 'riya@example.com') {
  type(nameInput(root), name);
  type(emailInput(root), email);
  type(passwordInput(root), PASSWORD);
}

/** The messages linked to an input through aria-describedby (hints and errors). */
function describedBy(input: HTMLInputElement): string {
  return (input.getAttribute('aria-describedby') ?? '')
    .split(' ')
    .map((id) => text(document.getElementById(id)))
    .join(' | ');
}

/** Fills the form, submits, and answers the register call with an error. */
async function failWith(
  harness: RouterTestingHarness,
  body: object | null,
  status: number,
  headers: Record<string, string> = {},
) {
  fill(el(harness));
  q<HTMLButtonElement>(el(harness), 'button[type="submit"]').click();
  const req = TestBed.inject(HttpTestingController).expectOne(AUTH_REGISTER_URL);
  if (status === 0) req.error(new ProgressEvent('error'), { status: 0 });
  else req.flush(body, { status, statusText: 'Error', headers });
  await harness.fixture.whenStable();
}

// Cold start (lazy chunks, axe) is paid here, not in the first test: see warmUp().
beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('P-2 RegisterPage (/register)', () => {
  afterEach(() => {
    setTheme(null);
    TestBed.inject(HttpTestingController).verify();
  });

  it('has an h1, title, the three labelled fields with the right autocomplete, and links', async () => {
    const { root } = await open();
    expect(text(root.querySelector('main h1'))).toBe('Create account');
    expect(TestBed.inject(Title).getTitle()).toBe('Create account · ServiceDesk');

    const name = nameInput(root);
    expect(name.type).toBe('text');
    expect(text(name.labels?.[0])).toContain('Name');
    expect(name.required).toBe(true);

    const email = emailInput(root);
    expect(email.type).toBe('email');
    expect(text(email.labels?.[0])).toContain('Email');

    const password = passwordInput(root);
    expect(password.type).toBe('password');
    expect(text(password.labels?.[0])).toContain('Password');
    expect(password.hasAttribute('maxlength')).toBe(false); // a pasted password is never cut
    expect(q(root, 'button[aria-label="Show password"]').getAttribute('aria-pressed')).toBe(
      'false',
    );

    expect(text(q(root, 'button[type="submit"]'))).toBe('Create account');
    const signIn = q<HTMLAnchorElement>(root, '.alternate a');
    expect(text(q(root, '.alternate'))).toBe('Already have an account? Sign in');
    expect(signIn.getAttribute('href')).toBe('/login');
  });

  it('shows a live length hint with a count, announced only when validity changes', async () => {
    const { harness, root } = await open();
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    const password = passwordInput(root);
    expect(describedBy(password)).toContain('12–128 characters');
    expect(text(q(root, '.length-count'))).toBe('0 characters, length not OK yet');
    expect(describedBy(password)).toContain('0 characters');

    type(password, 'short');
    await harness.fixture.whenStable();
    expect(text(q(root, '.length-count'))).toBe('5 characters, length not OK yet');
    expect(describedBy(password)).toContain('5 characters');
    type(password, 'still short');
    await harness.fixture.whenStable();
    expect(announce).not.toHaveBeenCalled(); // no announcement per keystroke

    type(password, 'twelve chars');
    await harness.fixture.whenStable();
    expect(text(q(root, '.length-count'))).toBe('12 characters, length OK'); // not by icon and colour alone
    expect(describedBy(password)).toContain('12 characters');
    expect(q(root, '.length-hint').classList).toContain('ok');
    expect(q(root, '.length-hint mat-icon').getAttribute('svgIcon')).toBe('check_circle');
    expect(announce).toHaveBeenCalledExactlyOnceWith('Password length is OK.', 'polite');

    type(password, 'twelve chars and more');
    await harness.fixture.whenStable();
    expect(announce).toHaveBeenCalledTimes(1); // still valid: nothing new

    type(password, 'x'.repeat(129));
    await harness.fixture.whenStable();
    expect(announce).toHaveBeenLastCalledWith('Password must be 12 to 128 characters.', 'polite');
    expect(announce).toHaveBeenCalledTimes(2);
  });

  it('validates like the server and focuses the first invalid field instead of submitting', async () => {
    const { harness, root, http } = await open();
    q<HTMLButtonElement>(root, 'button[type="submit"]').click();
    await harness.fixture.whenStable();
    http.expectNone(AUTH_REGISTER_URL);
    expect(document.activeElement).toBe(nameInput(root));
    expect(describedBy(nameInput(root))).toContain('Enter your name.');
    expect(describedBy(emailInput(root))).toContain('Enter your email address.');
    expect(describedBy(passwordInput(root))).toContain('Enter a password of 12–128 characters.');

    // Display name: 1–100 after trimming.
    type(nameInput(root), '   ');
    await harness.fixture.whenStable();
    expect(describedBy(nameInput(root))).toContain('Enter your name.');
    type(nameInput(root), 'x'.repeat(101));
    await harness.fixture.whenStable();
    expect(describedBy(nameInput(root))).toContain('Use 100 characters or fewer.');
    type(nameInput(root), `  ${'x'.repeat(100)}  `);
    await harness.fixture.whenStable();
    expect(nameInput(root).getAttribute('aria-invalid')).toBe('false');

    // Email: a valid address of at most 256 characters.
    type(emailInput(root), 'not-an-email');
    await harness.fixture.whenStable();
    expect(describedBy(emailInput(root))).toContain(
      'Enter an email address like name@example.com.',
    );
    type(emailInput(root), `${'a'.repeat(245)}@example.com`); // 257
    await harness.fixture.whenStable();
    expect(describedBy(emailInput(root))).toContain('Use 256 characters or fewer.');
    type(emailInput(root), 'riya@example.com');

    // Password: 12–128 (D-015), with the count in the message.
    type(passwordInput(root), 'x'.repeat(11));
    await harness.fixture.whenStable();
    expect(describedBy(passwordInput(root))).toContain('Use at least 12 characters (you have 11).');
    type(passwordInput(root), 'x'.repeat(129));
    await harness.fixture.whenStable();
    expect(describedBy(passwordInput(root))).toContain(
      'Use 128 characters or fewer (you have 129).',
    );

    q<HTMLButtonElement>(root, 'button[type="submit"]').click();
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(passwordInput(root));
    http.expectNone(AUTH_REGISTER_URL);

    type(passwordInput(root), 'x'.repeat(128));
    q<HTMLButtonElement>(root, 'button[type="submit"]').click();
    http.expectOne(AUTH_REGISTER_URL).flush(null, { status: 202, statusText: 'Accepted' });
    await harness.fixture.whenStable();
  });

  it('posts once, blocks a second submit while pending, then goes to P-3 with the email in router state only', async () => {
    const { harness, root, http } = await open();
    fill(root, '  Riya Requester ', ' riya@example.com');
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    const button = q<HTMLButtonElement>(root, 'button[type="submit"]');
    button.click();
    await settle();
    harness.fixture.detectChanges();

    expect(button.getAttribute('aria-disabled')).toBe('true');
    expect(button.disabled).toBe(false);
    expect(button.classList).toContain('busy');
    expect(text(button)).toBe('Creating account…');
    expect(announce).toHaveBeenCalledWith('Creating your account', 'polite');
    button.click();

    const req = http.expectOne(AUTH_REGISTER_URL); // exactly one
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      displayName: 'Riya Requester',
      email: 'riya@example.com',
      password: PASSWORD,
    });
    req.flush(null, { status: 202, statusText: 'Accepted' });
    await harness.fixture.whenStable();

    const router = TestBed.inject(Router);
    expect(router.url).toBe('/check-email'); // no email in the URL
    expect(TestBed.inject(PlatformLocation).href).not.toContain('riya'); // the mock address bar
    expect(text(q(el(harness), '.intro'))).toContain('riya@example.com');
    // Registering never signs in.
    expect(TestBed.inject(AuthService).user()).toBeNull();
  });

  it('maps 400 validation errors to their fields and focuses the first', async () => {
    const { harness, root } = await open();
    await failWith(
      harness,
      {
        status: 400,
        code: 'validation',
        errors: { Email: ['Enter a valid email address.'], password: ['Too short.'] },
      },
      400,
    );
    expect(root.querySelector(BANNER)).toBeNull();
    expect(document.activeElement).toBe(emailInput(root));
    expect(emailInput(root).getAttribute('aria-invalid')).toBe('true');
    expect(describedBy(emailInput(root))).toContain('Enter a valid email address.');
    expect(describedBy(passwordInput(root))).toContain('Too short.');

    // An edit clears the server message.
    type(emailInput(root), 'riya2@example.com');
    await harness.fixture.whenStable();
    expect(emailInput(root).getAttribute('aria-invalid')).toBe('false');
  });

  it('shows a 400 validation without known fields in the focused banner', async () => {
    const { harness, root } = await open();
    await failWith(harness, { status: 400, code: 'validation', errors: { other: ['No.'] } }, 400);
    expect(text(q(root, `${BANNER} .message`))).toBe(
      'Some fields need attention. Fix them and try again.',
    );
    expect(document.activeElement).toBe(q(root, '.messages'));
  });

  it('429: the countdown banner gets focus, and submit is blocked until it ends (P-1 pattern)', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    try {
      const { harness, root, http } = await open();
      await failWith(harness, { status: 429, code: 'rate-limited' }, 429, { 'Retry-After': '2' });
      const group = q(root, '.messages');
      expect(group.getAttribute('role')).toBe('group');
      expect(group.getAttribute('aria-label')).toBe('Problem creating your account');
      expect(root.querySelector('[role="alert"], .messages [role="status"]')).toBeNull();
      expect(document.activeElement).toBe(group);
      expect(text(q(root, `${BANNER} .tick`))).toBe('in 2 s.');

      const button = q<HTMLButtonElement>(root, 'button[type="submit"]');
      expect(button.getAttribute('aria-disabled')).toBe('true');
      button.click();
      http.expectNone(AUTH_REGISTER_URL);

      vi.advanceTimersByTime(2000);
      await harness.fixture.whenStable();
      expect(button.hasAttribute('aria-disabled')).toBe(false);
      expect(text(q(root, `${BANNER} .message`))).toBe('You can try again now.');
      q<HTMLButtonElement>(root, `${BANNER} button`).click();
      expect(document.activeElement).toBe(button);
      http.expectOne(AUTH_REGISTER_URL).flush(null, { status: 202, statusText: 'Accepted' });
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe('/check-email');
    } finally {
      vi.useRealTimers();
    }
  });

  it('a server error shows the reference and Retry', async () => {
    const { harness, root } = await open();
    await failWith(harness, { status: 500, code: 'server-error', traceId: TRACE }, 500);
    expect(text(q(root, `${BANNER} .message`))).toBe(
      'Something went wrong on our side. Try again in a moment.',
    );
    expect(text(q(root, `${BANNER} .reference`))).toBe(`Reference: ${TRACE}`);
    expect(document.activeElement).toBe(q(root, '.messages'));
  });

  describe('signed in (B-014 AC 9)', () => {
    it('a known session goes straight to the home area', async () => {
      const harness = await createAppHarness('/register', 'phone', { user: USERS.requester });
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe('/portal');
    });

    it('a session found by /me after the page rendered also goes home', async () => {
      const harness = await createAppHarness('/register', 'phone', {
        user: 'unknown',
        noWait: true,
      });
      await settle();
      TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(USERS.agent);
      await settle();
      await harness.fixture.whenStable();
      expect(TestBed.inject(Router).url).toBe('/workspace');
    });
  });

  it('P-1 links to it with "Create account"', async () => {
    const harness = await createAppHarness('/login', 'phone', { user: null });
    const link = q<HTMLAnchorElement>(el(harness), '.alternate a');
    expect(text(link)).toBe('Create account');
    link.click();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/register');
    expect(document.activeElement).toBe(q(el(harness), 'main h1')); // route focus
  });

  // One axe pass per state and theme; the DOM is the same at every width (CSS-only changes).
  it.each(['light', 'dark'] as const)(
    'has no axe violations by default, with inline errors and with the banner (%s)',
    async (theme) => {
      setTheme(theme);
      const { harness, root } = await open();
      expect(await axeViolations()).toEqual([]);
      q<HTMLButtonElement>(root, 'button[type="submit"]').click();
      await harness.fixture.whenStable();
      expect(await axeViolations()).toEqual([]);
      await failWith(harness, { status: 500, code: 'server-error', traceId: TRACE }, 500);
      expect(await axeViolations()).toEqual([]);
    },
  );
});
