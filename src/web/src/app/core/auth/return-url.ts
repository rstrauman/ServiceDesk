/** Longer values are rejected outright; no in-app URL needs this much. */
export const MAX_RETURN_URL_LENGTH = 2048;

/** A throwaway origin to resolve against: a result on any other origin left the app. */
const PROBE_ORIGIN = 'https://servicedesk.invalid';

/** C0 controls and DEL. URL parsers silently strip tabs and newlines, which enables tricks. */
// eslint-disable-next-line no-control-regex
const CONTROL_CHARS = /[\u0000-\u001F\u007F]/;
/** Any whitespace (incl. Unicode spaces and line separators) or a backslash, in the raw value. */
const RAW_FORBIDDEN = /[\s\\]/;

/**
 * Sanitizes a `returnUrl` query parameter (SCREENS §1, open-redirect defence).
 *
 * Returns the value unchanged when it is a same-origin, root-relative path, otherwise `null`:
 * - it starts with exactly one `/`: not `//host` (protocol-relative) and not `/\host` (browsers
 *   treat `\` as `/`);
 * - it has no scheme (`https:`, `javascript:`, `data:` …), which the leading `/` already rules out;
 * - it contains no control characters, whitespace or backslashes;
 * - decoded **once** (the router has already decoded the query parameter once), it still meets
 *   the same prefix and control-character rules, so `/%2F%2Fevil.com` and `/%09/evil.com` fail.
 *   It is never decoded twice, so a double-encoded value can't be smuggled through a later decode;
 * - resolved by the URL parser against a probe origin, it stays on that origin.
 *
 * The caller then checks the user can open the target's area (`postLoginUrl`). Navigation uses
 * `Router.navigateByUrl`, which never leaves the app; this is defence in depth.
 */
export function sanitizeReturnUrl(raw: unknown): string | null {
  if (typeof raw !== 'string' || raw.length === 0 || raw.length > MAX_RETURN_URL_LENGTH) {
    return null;
  }
  if (!hasSafePrefix(raw) || CONTROL_CHARS.test(raw) || RAW_FORBIDDEN.test(raw)) {
    return null;
  }

  let decoded: string;
  try {
    decoded = decodeURIComponent(raw);
  } catch {
    return null; // malformed escape such as `%E0%A4%A`
  }
  if (!hasSafePrefix(decoded) || CONTROL_CHARS.test(decoded)) {
    return null;
  }

  try {
    if (new URL(raw, PROBE_ORIGIN).origin !== PROBE_ORIGIN) {
      return null;
    }
  } catch {
    return null;
  }
  return raw;
}

/** One leading `/`, not followed by another `/` or a `\`. */
function hasSafePrefix(value: string): boolean {
  return value.startsWith('/') && value[1] !== '/' && value[1] !== '\\';
}
