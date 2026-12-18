import { TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { axeViolations } from '../../../../testing/axe';
import { setTheme } from '../../../../testing/shell';
import { ProblemCode, ProblemDetails } from '../ticket-types';
import { ProblemBanner } from './problem-banner';
import {
  MAPPED_CODES,
  NETWORK_ERROR,
  SESSION_CHECK_FAILED,
  describeProblem,
  problemMessage,
} from './problem-messages';

const TRACE = '4bf92f3577b34da6a3ce929d0e0e4736';

function problem(code: string, extra: Partial<ProblemDetails> = {}): ProblemDetails {
  return { type: `/problems/${code}`, title: 'Title', status: 400, code, traceId: TRACE, ...extra };
}

async function render(p: ProblemDetails | null, retryAfter: number | null = null) {
  const fixture = TestBed.createComponent(ProblemBanner);
  fixture.componentRef.setInput('problem', p);
  fixture.componentRef.setInput('retryAfter', retryAfter);
  const retry = vi.fn();
  const reload = vi.fn();
  fixture.componentInstance.retry.subscribe(retry);
  fixture.componentInstance.reload.subscribe(reload);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  return { fixture, root, retry, reload };
}

const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

/** API_CONTRACTS §1.3: every code, with the expected message, action and reference. */
const TABLE: [ProblemCode, string, 'Retry' | 'Reload' | null, boolean][] = [
  ['validation', 'Some fields need attention. Fix them and try again.', null, false],
  ['antiforgery-failed', "Your request couldn't be verified. Try again.", 'Retry', false],
  ['unauthenticated', 'Your session expired. Sign in again to continue.', null, false],
  [
    'invalid-credentials',
    "We couldn't sign you in with that email and password. Check them and try again.",
    null,
    false,
  ],
  ['forbidden', "You don't have permission to do that.", null, false],
  ['not-found', "This ticket doesn't exist or you don't have access to it.", null, false],
  [
    'method-not-allowed',
    "That action isn't available here. Reload and try again.",
    'Reload',
    false,
  ],
  [
    'concurrency-conflict',
    'This ticket was updated by someone else. Reload to see the latest version.',
    'Reload',
    false,
  ],
  [
    'invalid-transition',
    "That change isn't allowed in the ticket's current status.",
    // SCREENS §5: a snackbar plus refetch, so the banner fallback offers no action.
    null,
    false,
  ],
  [
    'conflict',
    'That clashes with something that already exists. Change it and try again.',
    null,
    false,
  ],
  [
    'payload-too-large',
    'That upload is too large. Remove some files or choose smaller ones.',
    null,
    false,
  ],
  ['unsupported-media-type', "That file type isn't allowed. Choose a different file.", null, false],
  ['rate-limited', 'Too many attempts. Wait a moment, then try again.', null, false],
  ['server-error', 'Something went wrong on our side. Try again in a moment.', 'Retry', true],
  ['bad-request', "That request couldn't be processed. Reload and try again.", 'Reload', false],
];

describe('ProblemBanner', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [{ provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } }],
    }),
  );
  afterEach(() => {
    setTheme(null);
    vi.useRealTimers();
  });

  it('maps every API code (the table covers them all)', () => {
    expect(TABLE.map(([code]) => code).sort()).toEqual(
      MAPPED_CODES.filter((c) => c !== NETWORK_ERROR && c !== SESSION_CHECK_FAILED).sort(),
    );
  });

  it.each(TABLE)('%s → "%s" (%s)', async (code, message, action, reference) => {
    const { root, retry, reload } = await render(problem(code, { detail: undefined }));
    const banner = root.querySelector('[role="alert"]');
    expect(banner).not.toBeNull();
    expect(text(banner?.querySelector('.message'))).toBe(message);
    expect(banner?.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    expect(text(banner?.querySelector('.reference'))).toBe(
      reference ? `Reference: ${TRACE}` : undefined,
    );
    const button = banner?.querySelector<HTMLButtonElement>('button');
    expect(text(button)).toBe(action ?? undefined);
    if (button) {
      expect(button.type).toBe('button');
      button.click();
      expect(retry).toHaveBeenCalledTimes(action === 'Retry' ? 1 : 0);
      expect(reload).toHaveBeenCalledTimes(action === 'Reload' ? 1 : 0);
    }
  });

  it('treats a request without a response (status 0) as a network failure', async () => {
    const { root, retry } = await render({ status: 0, traceId: TRACE });
    expect(text(root.querySelector('.message'))).toBe(
      "Can't reach ServiceDesk. Check your connection and try again.",
    );
    expect(text(root.querySelector('.reference'))).toBe(`Reference: ${TRACE}`);
    root.querySelector('button')?.click();
    expect(retry).toHaveBeenCalledTimes(1);
  });

  it('omits the reference line when there is no traceId', async () => {
    const { root } = await render({ status: 0 });
    expect(root.querySelector('.reference')).toBeNull();
    expect(text(root.querySelector('button'))).toBe('Retry');
  });

  it.each([
    ['an unknown code', problem('teapot', { status: 418 })],
    ['no code at all', { status: 500, traceId: TRACE }],
  ])('shows a generic message with reference and Retry for %s', async (_case, p) => {
    const { root } = await render(p);
    expect(text(root.querySelector('.message'))).toBe(
      'Something went wrong. Try again, or contact support if it keeps happening.',
    );
    expect(text(root.querySelector('.reference'))).toBe(`Reference: ${TRACE}`);
    expect(text(root.querySelector('button'))).toBe('Retry');
  });

  it("prefers the server's detail for invalid-transition and conflict", async () => {
    const detail = 'A ticket can only move to In Progress when it has an assignee.';
    const { root } = await render(problem('invalid-transition', { status: 409, detail }));
    expect(text(root.querySelector('.message'))).toBe(detail);
    // …but not for codes whose message is fixed.
    expect(
      describeProblem(problem('server-error', { detail: 'NullReferenceException' })).message,
    ).toBe('Something went wrong on our side. Try again in a moment.');
  });

  it('exports the message alone for the invalid-transition snackbar', () => {
    const detail = 'A ticket can only move to In Progress when it has an assignee.';
    expect(problemMessage(problem('invalid-transition', { status: 409, detail }))).toBe(detail);
    expect(problemMessage(problem('invalid-transition', { status: 409 }), 'incident')).toBe(
      "That change isn't allowed in the incident's current status.",
    );
  });

  it('is an assertive alert by default and a polite status with live="polite"', async () => {
    const { fixture, root } = await render(problem('not-found', { status: 404 }));
    expect(root.querySelector('.banner')?.getAttribute('role')).toBe('alert');
    fixture.componentRef.setInput('live', 'polite');
    await fixture.whenStable();
    expect(root.querySelector('.banner')?.getAttribute('role')).toBe('status');
    expect(root.querySelector('[role="alert"]')).toBeNull();
  });

  it('renders no live role with live="off" (for banners that receive focus)', async () => {
    const { fixture, root } = await render(problem('invalid-credentials', { status: 401 }));
    fixture.componentRef.setInput('live', 'off');
    await fixture.whenStable();
    expect(root.querySelector('.banner')?.hasAttribute('role')).toBe(false);
    expect(root.querySelector('[role="alert"], [role="status"]')).toBeNull();
    expect(text(root.querySelector('.message'))).toBe(
      "We couldn't sign you in with that email and password. Check them and try again.",
    );
  });

  it('says the server could not be reached for a failed session check, even with status 0', () => {
    const view = describeProblem({ status: 0, code: SESSION_CHECK_FAILED, traceId: TRACE });
    expect(view.message).toBe(
      "We couldn't reach ServiceDesk. Check your connection and try again.",
    );
    expect(view.action).toBe('retry');
  });

  it('keeps "60 s" together with a non-breaking space', async () => {
    const { root } = await render(problem('rate-limited', { status: 429 }), 60);
    expect(root.querySelector('.tick')?.textContent).toBe('in 60\u00A0s.');
  });

  it('names the subject in messages', () => {
    expect(describeProblem(problem('concurrency-conflict'), 'incident').message).toBe(
      'This incident was updated by someone else. Reload to see the latest version.',
    );
  });

  it('renders nothing without a problem', async () => {
    const { root } = await render(null);
    expect(root.children.length).toBe(0);
  });

  describe('rate-limited countdown', () => {
    // Only the countdown's clock is faked; Angular's scheduler keeps its real setTimeout, so
    // `whenStable()` still settles. No real waiting happens.
    const fakeClock = () => vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });

    const hhmm = (d: Date) =>
      new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit' }).format(d);

    it('counts down from Retry-After, then offers Retry', async () => {
      fakeClock();
      vi.setSystemTime(new Date(2026, 11, 16, 14, 31, 50));
      const { fixture, root, retry } = await render(problem('rate-limited', { status: 429 }), 3);
      const tick = () => text(root.querySelector('.tick'));
      // Screen readers get a static time that stays true (deadline 14:31:53, rounded up to the
      // minute); the ticking seconds are aria-hidden.
      expect(root.querySelector('.tick')?.getAttribute('aria-hidden')).toBe('true');
      const srText = () => text(root.querySelector('.message .sd-visually-hidden'));
      expect(srText()).toBe(`after ${hhmm(new Date(2026, 11, 16, 14, 32))}`);
      expect(tick()).toBe('in 3 s.');
      expect(root.querySelector('button')).toBeNull();

      vi.advanceTimersByTime(1000);
      await fixture.whenStable();
      expect(tick()).toBe('in 2 s.');
      expect(srText()).toBe(`after ${hhmm(new Date(2026, 11, 16, 14, 32))}`);

      vi.advanceTimersByTime(2000);
      await fixture.whenStable();
      expect(text(root.querySelector('.message'))).toBe('You can try again now.');
      const button = root.querySelector<HTMLButtonElement>('button');
      expect(text(button)).toBe('Retry');
      button?.click();
      expect(retry).toHaveBeenCalledTimes(1);
      expect(vi.getTimerCount()).toBe(0);
    });

    it('formats the deadline in local hours and minutes for long waits', async () => {
      fakeClock();
      vi.setSystemTime(new Date(2026, 11, 16, 9, 5, 0));
      const { root } = await render(problem('rate-limited', { status: 429 }), 600);
      expect(text(root.querySelector('.tick'))).toBe('in 600 s.');
      expect(text(root.querySelector('.message .sd-visually-hidden'))).toBe(
        `after ${hhmm(new Date(2026, 11, 16, 9, 15))}`,
      );
    });

    it('stops its timer when the problem goes away', async () => {
      fakeClock();
      const { fixture } = await render(problem('rate-limited', { status: 429 }), 30);
      expect(vi.getTimerCount()).toBe(1);
      fixture.componentRef.setInput('problem', null);
      await fixture.whenStable();
      expect(vi.getTimerCount()).toBe(0);
    });

    it('falls back to the plain message without a usable Retry-After', async () => {
      const { root } = await render(problem('rate-limited', { status: 429 }), null);
      expect(text(root.querySelector('.message'))).toBe(
        'Too many attempts. Wait a moment, then try again.',
      );
    });
  });

  describe.each(['light', 'dark'] as const)('axe (%s theme)', (theme) => {
    it('has no violations for error and warning banners', async () => {
      setTheme(theme);
      for (const code of ['server-error', 'concurrency-conflict', 'not-found']) {
        const { root } = await render(problem(code));
        expect(await axeViolations(root)).toEqual([]);
      }
    });
  });
});
