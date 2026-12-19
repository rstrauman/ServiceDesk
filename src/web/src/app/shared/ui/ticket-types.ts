/**
 * Local wire types for the shared UI components.
 *
 * `core/api/schema.ts` has no ticket types yet. These mirror the API as specified: enums are
 * camelCase strings (API_CONTRACTS §1.1), values from DATABASE §Tickets and §Priorities. Replace
 * them with the generated types (`components['schemas'][...]`) once the Ticketing endpoints exist.
 */

/** Ticket status (WORKFLOWS §2). */
export type TicketStatus = 'new' | 'open' | 'inProgress' | 'waiting' | 'resolved' | 'closed';

/** Set only while a ticket is Waiting. */
export type WaitingReason = 'onRequester' | 'onThirdParty';

/** Set only once a ticket is Closed. */
export type ClosureReason = 'resolved' | 'autoClosed' | 'duplicate' | 'withdrawn';

/** Incident status (WORKFLOWS, incidents). */
export type IncidentStatus = 'investigating' | 'identified' | 'monitoring' | 'resolved';

/** The priority shape lookups and ticket summaries return (`priority{id,name,isUrgent}`). */
export interface PriorityRef {
  readonly name: string;
  readonly isUrgent: boolean;
}

/** Stable error codes the SPA switches on (API_CONTRACTS §1.3, and §2 for sign-in). */
export type ProblemCode =
  | 'validation'
  | 'antiforgery-failed'
  | 'unauthenticated'
  | 'invalid-credentials'
  | 'forbidden'
  | 'not-found'
  | 'method-not-allowed'
  | 'concurrency-conflict'
  | 'invalid-transition'
  | 'conflict'
  | 'payload-too-large'
  | 'unsupported-media-type'
  | 'rate-limited'
  | 'server-error'
  | 'bad-request';

/** RFC 9457 Problem Details as the API returns them (API_CONTRACTS §1.3). */
export interface ProblemDetails {
  readonly type?: string;
  readonly title?: string;
  /** HTTP status. `0` means the request never got a response (network failure, CORS, offline). */
  readonly status?: number;
  readonly detail?: string;
  readonly instance?: string;
  /** A `ProblemCode`; typed as `string` so unknown codes from newer servers still type-check. */
  readonly code?: string;
  readonly traceId?: string;
  readonly errors?: Readonly<Record<string, readonly string[]>>;
}
