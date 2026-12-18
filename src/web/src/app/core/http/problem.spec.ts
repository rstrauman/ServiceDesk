import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { problemCode, retryAfterSeconds, toProblem } from './problem';

function error(status: number, body: unknown, headers: Record<string, string> = {}) {
  return new HttpErrorResponse({ status, error: body, headers: new HttpHeaders(headers) });
}

describe('toProblem / retryAfterSeconds', () => {
  it('reads the Problem Details body', () => {
    const p = toProblem(error(401, { code: 'invalid-credentials', title: 'No', traceId: 'abc' }));
    expect(p).toMatchObject({
      status: 401,
      code: 'invalid-credentials',
      title: 'No',
      traceId: 'abc',
    });
    expect(problemCode(error(400, { code: 'antiforgery-failed' }))).toBe('antiforgery-failed');
  });

  it('falls back to the status (and X-Correlation-Id) without a JSON body', () => {
    expect(toProblem(error(502, 'Bad gateway', { 'X-Correlation-Id': 'trace' }))).toEqual({
      status: 502,
      traceId: 'trace',
    });
    expect(toProblem(error(0, new ProgressEvent('error')))).toEqual({
      status: 0,
      traceId: undefined,
    });
    expect(toProblem(new Error('boom'))).toEqual({ status: 0 });
  });

  it.each([
    ['delta-seconds', '30', 30],
    ['padded', ' 5 ', 5],
    ['zero', '0', null],
    ['garbage', 'soon', null],
    ['negative', '-5', null],
  ])('Retry-After %s', (_case, value, expected) => {
    expect(retryAfterSeconds(error(429, {}, { 'Retry-After': value }))).toBe(expected);
  });

  it('Retry-After as an HTTP-date, rounded up; past dates and a missing header are null', () => {
    const now = Date.parse('2026-12-18T10:00:00Z');
    const at = (iso: string) =>
      retryAfterSeconds(error(429, {}, { 'Retry-After': new Date(iso).toUTCString() }), now);
    expect(at('2026-12-18T10:01:30Z')).toBe(90);
    expect(at('2026-12-18T09:59:00Z')).toBeNull();
    expect(retryAfterSeconds(error(429, {}))).toBeNull();
    expect(retryAfterSeconds(new Error('x'))).toBeNull();
  });
});
