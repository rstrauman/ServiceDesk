import { LiveAnnouncer } from '@angular/cdk/a11y';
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
  warmUp,
} from '../../../testing/shell';
import { AUTH_RESEND_VERIFICATION_URL } from '../../core/auth/registration.service';
import {
  RESEND_CONFIRMATION,
  RESEND_COOLDOWN_MS,
} from '../resend-verification/resend-verification';

const BANNER = '.messages .banner';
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

/** P-3 as P-2 opens it (email in router state), or opened directly / refreshed (no state). */
async function open(email?: string): Promise<{
  harness: RouterTestingHarness;
  root: HTMLElement;
  http: HttpTestingController;
}> {
  schedule = new ManualSchedule();
  TestBed.configureTestingModule({ providers: [schedule.provider] });
  let harness: RouterTestingHarness;
  if (email === undefined) {
    harness = await createAppHarness('/check-email', 'phone', { user: null });
  } else {
    harness = await createAppHarness('/register', 'phone', { user: null });
    await TestBed.inject(Router).navigateByUrl('/check-email', { state: { email } });
    await harness.fixture.whenStable();
  }
  return { harness, root: el(harness), http: TestBed.inject(HttpTestingController) };
}

const resendButton = (root: HTMLElement) => q<HTMLButtonElement>(root, 'button.resend');

async function resendOk(harness: RouterTestingHarness): Promise<void> {
  resendButton(el(harness)).click();
  TestBed.inject(HttpTestingController)
    .expectOne(AUTH_RESEND_VERIFICATION_URL)
    .flush(null, { status: 202, statusText: 'Accepted' });
  await harness.fixture.whenStable();
}

beforeAll(warmUp, WARM_UP_TIMEOUT);

describe('P-3 CheckEmailPage (/check-email)', () => {
  afterEach(() => {
    setTheme(null);
    TestBed.inject(HttpTestingController).verify();
  });

  it('with the email from router state: says where the email went; resend is one button', async () => {
    const { root } = await open('riya@example.com');
    expect(TestBed.inject(Router).url).toBe('/check-email');
    expect(text(root.querySelector('main h1'))).toBe('Check your inbox');
    expect(TestBed.inject(Title).getTitle()).toBe('Check your inbox · ServiceDesk');
    expect(document.activeElement).toBe(q(root, 'main h1')); // route focus
    expect(text(q(root, '.intro'))).toBe(
      "We've sent an email to riya@example.com. Follow the link in it to set your password.",
    );
    expect(root.querySelector('app-resend-verification input')).toBeNull();
    expect(text(resendButton(root))).toBe('Resend the link');
    expect(q(root, '.alternate a').getAttribute('href')).toBe('/login');
  });

  it('without state (a refresh or a direct visit): neutral copy, and resend asks for the email', async () => {
    const { harness, root, http } = await open();
    expect(text(q(root, '.intro'))).toBe(
      "If you've just created an account, we've sent you an email. Follow the link in it to set your password.",
    );
    const email = q<HTMLInputElement>(root, 'app-resend-verification input');
    expect(email.type).toBe('email');
    expect(email.getAttribute('autocomplete')).toBe('email');
    expect(text(email.labels?.[0])).toContain('Email');

    resendButton(root).click();
    await harness.fixture.whenStable();
    http.expectNone(AUTH_RESEND_VERIFICATION_URL);
    expect(document.activeElement).toBe(email);
    expect(text(root.querySelector('mat-error'))).toBe('Enter your email address.');

    type(email, ' riya@example.com ');
    resendButton(root).click();
    const req = http.expectOne(AUTH_RESEND_VERIFICATION_URL);
    expect(req.request.body).toEqual({ email: 'riya@example.com' });
    req.flush(null, { status: 202, statusText: 'Accepted' });
    await harness.fixture.whenStable();
    expect(text(q(root, '.confirmation'))).toBe(RESEND_CONFIRMATION);
  });

  it('resend: sends once, shows the neutral confirmation politely, then a 60 s cooldown', async () => {
    const { harness, root, http } = await open('riya@example.com');
    const announce = vi.spyOn(TestBed.inject(LiveAnnouncer), 'announce');
    const button = resendButton(root);
    button.click();
    harness.fixture.detectChanges();
    expect(button.getAttribute('aria-disabled')).toBe('true');
    expect(text(button)).toBe('Sending…');
    button.click(); // ignored while pending
    const req = http.expectOne(AUTH_RESEND_VERIFICATION_URL);
    expect(req.request.body).toEqual({ email: 'riya@example.com' });
    req.flush(null, { status: 202, statusText: 'Accepted' });
    await harness.fixture.whenStable();

    // Shown without a live role, announced politely.
    const confirmation = q(root, '.confirmation');
    expect(text(confirmation)).toBe("If that address is waiting for a password, we've sent a new link.");
    expect(confirmation.closest('[role], [aria-live]')).toBeNull();
    expect(announce).toHaveBeenCalledWith(RESEND_CONFIRMATION, 'polite');

    // Cooldown: blocked, and the hint explaining why is linked to the button.
    expect(text(button)).toBe('Resend the link');
    expect(button.getAttribute('aria-disabled')).toBe('true');
    const hint = document.getElementById(button.getAttribute('aria-describedby') ?? '');
    expect(text(hint)).toBe('You can ask for another link in a minute.');
    button.click();
    http.expectNone(AUTH_RESEND_VERIFICATION_URL);

    schedule.advance(RESEND_COOLDOWN_MS - 1);
    await harness.fixture.whenStable();
    expect(button.getAttribute('aria-disabled')).toBe('true');
    schedule.advance(RESEND_COOLDOWN_MS);
    await harness.fixture.whenStable();
    expect(button.hasAttribute('aria-disabled')).toBe(false);
    expect(button.hasAttribute('aria-describedby')).toBe(false);
    expect(root.querySelector('.cooldown')).toBeNull();

    await resendOk(harness); // works again
    expect(schedule.scheduled.filter((s) => s.ms === RESEND_COOLDOWN_MS)).toHaveLength(2);
  });

  it('a new resend clears the old confirmation, so it never sits next to a new error', async () => {
    const { harness, root, http } = await open('riya@example.com');
    await resendOk(harness);
    expect(root.querySelector('.confirmation')).not.toBeNull();
    const button = resendButton(root);
    expect(button.classList).toContain('cooling'); // not-allowed cursor, not "in progress"
    schedule.advance(RESEND_COOLDOWN_MS);
    await harness.fixture.whenStable();
    expect(button.classList).not.toContain('cooling');

    button.click();
    harness.fixture.detectChanges();
    expect(root.querySelector('.confirmation')).toBeNull(); // gone as soon as the send starts
    http
      .expectOne(AUTH_RESEND_VERIFICATION_URL)
      .flush({ status: 500, code: 'server-error' }, { status: 500, statusText: 'Error' });
    await harness.fixture.whenStable();
    expect(root.querySelector(BANNER)).not.toBeNull();
    expect(root.querySelector('.confirmation')).toBeNull();
  });

  it('429: the countdown banner gets focus and resend is blocked until it ends', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    try {
      const { harness, root, http } = await open('riya@example.com');
      resendButton(root).click();
      http
        .expectOne(AUTH_RESEND_VERIFICATION_URL)
        .flush(
          { status: 429, code: 'rate-limited' },
          { status: 429, statusText: 'Too Many', headers: { 'Retry-After': '3' } },
        );
      await harness.fixture.whenStable();
      const group = q(root, '.messages');
      expect(document.activeElement).toBe(group);
      expect(group.getAttribute('aria-label')).toBe('Problem sending the link');
      expect(root.querySelector('[role="alert"], .messages [role="status"]')).toBeNull();
      expect(text(q(root, `${BANNER} .tick`))).toBe('in 3 s.');
      expect(root.querySelector('.confirmation')).toBeNull();

      const button = resendButton(root);
      expect(button.getAttribute('aria-disabled')).toBe('true');
      button.click();
      http.expectNone(AUTH_RESEND_VERIFICATION_URL);

      vi.advanceTimersByTime(3000);
      await harness.fixture.whenStable();
      expect(button.hasAttribute('aria-disabled')).toBe(false);
      q<HTMLButtonElement>(root, `${BANNER} button`).click(); // Retry
      expect(document.activeElement).toBe(button);
      http
        .expectOne(AUTH_RESEND_VERIFICATION_URL)
        .flush(null, { status: 202, statusText: 'Accepted' });
      await harness.fixture.whenStable();
      expect(root.querySelector(BANNER)).toBeNull();
      expect(text(q(root, '.confirmation'))).toBe(RESEND_CONFIRMATION);
    } finally {
      vi.useRealTimers();
    }
  });

  it('a 400 validation on email shows on the field and focuses it', async () => {
    const { harness, root, http } = await open();
    const email = q<HTMLInputElement>(root, 'app-resend-verification input');
    type(email, 'riya@example');
    resendButton(root).click();
    http
      .expectOne(AUTH_RESEND_VERIFICATION_URL)
      .flush(
        { status: 400, code: 'validation', errors: { email: ['Enter a valid email address.'] } },
        { status: 400, statusText: 'Bad' },
      );
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(email);
    expect(email.getAttribute('aria-invalid')).toBe('true');
    expect(text(root.querySelector('mat-error'))).toBe('Enter a valid email address.');
    expect(root.querySelector(BANNER)).toBeNull();
  });

  it('is reachable signed in', async () => {
    const harness = await createAppHarness('/check-email', 'phone', { user: USERS.requester });
    expect(TestBed.inject(Router).url).toBe('/check-email');
    expect(text(el(harness).querySelector('main h1'))).toBe('Check your inbox');
  });

  it.each(['light', 'dark'] as const)(
    'has no axe violations with and without state, after resend and with the banner (%s)',
    async (theme) => {
      setTheme(theme);
      const { harness, root, http } = await open();
      expect(await axeViolations()).toEqual([]); // no state: the email field
      resendButton(root).click();
      await harness.fixture.whenStable();
      expect(await axeViolations()).toEqual([]); // inline error

      type(q<HTMLInputElement>(root, 'app-resend-verification input'), 'riya@example.com');
      await resendOk(harness);
      expect(await axeViolations()).toEqual([]); // confirmation + cooldown

      schedule.advance(RESEND_COOLDOWN_MS);
      await harness.fixture.whenStable();
      resendButton(root).click();
      http.expectOne(AUTH_RESEND_VERIFICATION_URL).error(new ProgressEvent('error'), { status: 0 });
      await harness.fixture.whenStable();
      expect(root.querySelector(BANNER)).not.toBeNull();
      expect(await axeViolations()).toEqual([]); // banner
    },
  );

  it.each(['light', 'dark'] as const)(
    'has no axe violations with the email from state (%s)',
    async (theme) => {
      setTheme(theme);
      await open('riya@example.com');
      expect(await axeViolations()).toEqual([]);
    },
  );
});
