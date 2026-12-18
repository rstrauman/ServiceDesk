import { MAX_RETURN_URL_LENGTH, sanitizeReturnUrl } from './return-url';

describe('sanitizeReturnUrl (open-redirect defence, SCREENS §1)', () => {
  it.each([
    '/portal',
    '/portal/tickets/1001',
    '/workspace/queues/mine?status=open&sort=-updated',
    '/workspace/queues/mine?q=printer%20jam',
    '/admin/users#top',
    '/portal/tickets;view=compact',
    '/@evil.com', // a path on our own origin, not a host
    '/portal/%E2%9C%93',
  ])('accepts the same-origin relative path %s unchanged', (url) => {
    expect(sanitizeReturnUrl(url)).toBe(url);
  });

  it.each([
    // Protocol-relative and backslash variants (browsers treat `\` as `/`).
    ['protocol-relative', '//evil.com'],
    ['protocol-relative with path', '//evil.com/portal'],
    ['backslash', '/\\evil.com'],
    ['double backslash', '\\\\evil.com'],
    ['backslash later in the path', '/portal\\..\\..\\evil'],
    ['triple slash', '///evil.com'],
    // Absolute URLs and scripts.
    ['https URL', 'https://evil.com'],
    ['http URL', 'http://evil.com/portal'],
    ['scheme without slashes', 'https:evil.com'],
    ['javascript:', 'javascript:alert(1)'],
    ['JavaScript: (mixed case)', 'JaVaScRiPt:alert(1)'],
    ['data:', 'data:text/html,<script>alert(1)</script>'],
    // Encoded variants: the router hands us the value decoded once; we decode once more to
    // check, and never twice.
    ['encoded protocol-relative, no leading slash', '%2F%2Fevil.com'],
    ['encoded slash after the leading one', '/%2Fevil.com'],
    ['encoded backslash after the leading one', '/%5Cevil.com'],
    ['encoded both slashes after a slash', '/%2F%2Fevil.com'],
    ['encoded tab', '/%09/evil.com'],
    ['encoded newline', '/portal%0A'],
    ['malformed escape', '/portal/%E0%A4%A'],
    // Whitespace and control-character tricks (URL parsers strip tab, CR, LF).
    ['leading space', ' /portal'],
    ['leading tab then //', '\t//evil.com'],
    ['tab between the slashes', '/\t/evil.com'],
    ['newline between the slashes', '/\n/evil.com'],
    ['carriage return', '/\r/evil.com'],
    ['space inside', '/portal /x'],
    ['NUL', '/portal\u0000'],
    ['DEL', '/portal\u007F'],
    ['non-breaking space', '/ /evil.com'],
    ['line separator', '/ /evil.com'],
    // Not paths at all.
    ['relative path', 'portal'],
    ['dot-relative path', './portal'],
    ['empty', ''],
    ['too long', '/portal/' + 'a'.repeat(MAX_RETURN_URL_LENGTH)],
  ])('rejects %s', (_case, url) => {
    expect(sanitizeReturnUrl(url)).toBeNull();
  });

  it.each([null, undefined, 42, ['/portal'], { url: '/portal' }])('rejects non-string %s', (v) => {
    expect(sanitizeReturnUrl(v)).toBeNull();
  });

  it('decodes once only: a double-encoded value is checked as the single-decoded string', () => {
    // `%252F` decodes once to the literal text `%2F`, a harmless path segment on our origin. It is
    // returned as-is and never decoded again, so it can't become `//` later.
    expect(sanitizeReturnUrl('/%252F%252Fevil.com')).toBe('/%252F%252Fevil.com');
  });
});
