import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from '../../shared/ui/ticket-types';

/**
 * The Problem Details body of a failed call (API_CONTRACTS §1.3). Status `0` (no response) and
 * non-JSON bodies become a minimal object with just the status, which the problem banner maps to
 * the network or generic message.
 */
export function toProblem(error: unknown): ProblemDetails {
  if (!(error instanceof HttpErrorResponse)) {
    return { status: 0 };
  }
  const body: unknown = error.error;
  if (error.status !== 0 && body !== null && typeof body === 'object') {
    const p = body as Record<string, unknown>;
    return {
      type: str(p['type']),
      title: str(p['title']),
      status: error.status,
      detail: str(p['detail']),
      instance: str(p['instance']),
      code: str(p['code']),
      traceId: str(p['traceId']) ?? error.headers.get('X-Correlation-Id') ?? undefined,
      errors: isErrors(p['errors']) ? p['errors'] : undefined,
    };
  }
  return { status: error.status, traceId: error.headers.get('X-Correlation-Id') ?? undefined };
}

/** The Problem Details `code` of a failed call, if any. */
export function problemCode(error: unknown): string | undefined {
  return toProblem(error).code;
}

/**
 * `Retry-After` in whole seconds (RFC 9110 §10.2.3): delta-seconds or an HTTP-date. `null` when
 * absent, unparsable or already past.
 */
export function retryAfterSeconds(error: unknown, now = Date.now()): number | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  const value = error.headers.get('Retry-After')?.trim();
  if (!value) return null;
  if (/^\d+$/.test(value)) {
    const seconds = Number(value);
    return seconds > 0 ? seconds : null;
  }
  const at = Date.parse(value);
  if (Number.isNaN(at)) return null;
  const seconds = Math.ceil((at - now) / 1000);
  return seconds > 0 ? seconds : null;
}

function str(value: unknown): string | undefined {
  return typeof value === 'string' ? value : undefined;
}

function isErrors(value: unknown): value is Record<string, string[]> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}
