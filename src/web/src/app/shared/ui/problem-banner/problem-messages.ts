import { ProblemCode, ProblemDetails } from '../ticket-types';

/** What the banner offers: Retry the failed request, Reload the stale data, or nothing. */
export type ProblemAction = 'retry' | 'reload' | null;

export interface ProblemMessage {
  /** The sentence shown. For `rate-limited` it is replaced by the countdown text. */
  readonly message: string;
  readonly action: ProblemAction;
  /** Show "Reference: {traceId}" (server and network errors, unknown codes). */
  readonly reference: boolean;
  readonly tone: 'error' | 'warning';
  readonly icon: string;
}

/** Pseudo-code for a request that got no HTTP response (status 0: offline, DNS, CORS). */
export const NETWORK_ERROR = 'network-error';

/**
 * Pseudo-code for a failed session check (`GET /api/auth/me` got a network error or a 5xx), so
 * whether the user is signed in is unknown. Set by the SPA, never sent by the API.
 */
export const SESSION_CHECK_FAILED = 'session-check-failed';

/**
 * Messages per API_CONTRACTS §1.3 `code`, worded per SCREENS §5 where it gives the copy and in
 * DESIGN_SYSTEM §6 voice otherwise (what happened, what to do next). `{subject}` is the thing the
 * screen shows ("ticket", "incident").
 */
const MESSAGES: Record<
  ProblemCode | typeof NETWORK_ERROR | typeof SESSION_CHECK_FAILED,
  ProblemMessage
> = {
  validation: {
    message: 'Some fields need attention. Fix them and try again.',
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'antiforgery-failed': {
    message: "Your request couldn't be verified. Try again.",
    action: 'retry',
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  unauthenticated: {
    message: 'Your session expired. Sign in again to continue.',
    action: null,
    reference: false,
    tone: 'warning',
    icon: 'warning',
  },
  'invalid-credentials': {
    // API_CONTRACTS §2: one answer for every sign-in failure (unknown email, wrong password,
    // unverified, deactivated, locked out), so the message must not hint at which (SCREENS §3.1).
    message: "We couldn't sign you in with that email and password. Check them and try again.",
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  forbidden: {
    message: "You don't have permission to do that.",
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'not-found': {
    message: "This {subject} doesn't exist or you don't have access to it.",
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'method-not-allowed': {
    message: "That action isn't available here. Reload and try again.",
    action: 'reload',
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'concurrency-conflict': {
    message: 'This {subject} was updated by someone else. Reload to see the latest version.',
    action: 'reload',
    reference: false,
    tone: 'warning',
    icon: 'warning',
  },
  'invalid-transition': {
    // SCREENS §5: screens show this in an error snackbar (server `detail` when present), then
    // refetch. No banner action; the screen refreshes on its own.
    message: "That change isn't allowed in the {subject}'s current status.",
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  conflict: {
    message: 'That clashes with something that already exists. Change it and try again.',
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'payload-too-large': {
    message: 'That upload is too large. Remove some files or choose smaller ones.',
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'unsupported-media-type': {
    message: "That file type isn't allowed. Choose a different file.",
    action: null,
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  'rate-limited': {
    message: 'Too many attempts. Wait a moment, then try again.',
    action: null,
    reference: false,
    tone: 'warning',
    icon: 'hourglass_top',
  },
  'server-error': {
    message: 'Something went wrong on our side. Try again in a moment.',
    action: 'retry',
    reference: true,
    tone: 'error',
    icon: 'error',
  },
  'bad-request': {
    message: "That request couldn't be processed. Reload and try again.",
    action: 'reload',
    reference: false,
    tone: 'error',
    icon: 'error',
  },
  [SESSION_CHECK_FAILED]: {
    message: "We couldn't reach ServiceDesk. Check your connection and try again.",
    action: 'retry',
    reference: true,
    tone: 'error',
    icon: 'wifi_off',
  },
  [NETWORK_ERROR]: {
    message: "Can't reach ServiceDesk. Check your connection and try again.",
    action: 'retry',
    reference: true,
    tone: 'error',
    icon: 'wifi_off',
  },
};

/** Any code this SPA version doesn't know (a newer server, or a missing `code`). */
const UNKNOWN: ProblemMessage = {
  message: 'Something went wrong. Try again, or contact support if it keeps happening.',
  action: 'retry',
  reference: true,
  tone: 'error',
  icon: 'error',
};

/** Codes whose message may be replaced by the server's `detail`. */
const USES_DETAIL = new Set(['invalid-transition', 'conflict']);

export function problemKey(problem: ProblemDetails): string | undefined {
  if (problem.code === SESSION_CHECK_FAILED) return SESSION_CHECK_FAILED;
  return problem.status === 0 ? NETWORK_ERROR : problem.code;
}

export function describeProblem(problem: ProblemDetails, subject = 'ticket'): ProblemMessage {
  const key = problemKey(problem);
  const known =
    key !== undefined && Object.hasOwn(MESSAGES, key)
      ? MESSAGES[key as keyof typeof MESSAGES]
      : UNKNOWN;
  const detail = key && USES_DETAIL.has(key) ? problem.detail?.trim() : undefined;
  return { ...known, message: detail || known.message.replace('{subject}', subject) };
}

/**
 * Just the sentence for a problem, e.g. for the `invalid-transition` snackbar (SCREENS §5), so
 * snackbars and the banner share one wording.
 */
export function problemMessage(problem: ProblemDetails, subject = 'ticket'): string {
  return describeProblem(problem, subject).message;
}

/** Every code the banner maps (for tests and documentation). */
export const MAPPED_CODES = Object.keys(MESSAGES);
