/**
 * The signed-in user as `GET /api/auth/me` and `POST /api/auth/login` return it
 * (API_CONTRACTS §2).
 *
 * TODO(B-012 merge): use generated schema type. Replace these hand-written shapes with
 * `components['schemas'][...]` from `core/api/schema.ts` once the backend half of B-012 has
 * regenerated `openapi.json`, and keep the exported names as aliases so callers don't change.
 */

/** `requester` accounts and `staff` accounts are exclusive (ROLES_PERMISSIONS §1, D-009). */
export type UserKind = 'requester' | 'staff';

/** Staff role names (ROLES_PERMISSIONS §1). Empty for requesters. */
export type StaffRole = 'Agent' | 'TeamLead' | 'Admin';

// TODO(B-012 merge): use generated schema type
export interface TeamMembership {
  readonly id: number;
  readonly name: string;
  readonly isLead: boolean;
}

// TODO(B-012 merge): use generated schema type
export interface CurrentUser {
  /** A GUID. */
  readonly id: string;
  readonly email: string;
  readonly displayName: string;
  readonly kind: UserKind;
  /** Role names; typed as `string` so a role this SPA doesn't know still type-checks. */
  readonly roles: readonly string[];
  /** `null` for staff and for consumers without an organization. */
  readonly organizationId: number | null;
  readonly teams: readonly TeamMembership[];
}

// TODO(B-012 merge): use generated schema type
export interface LoginRequest {
  readonly email: string;
  readonly password: string;
  readonly rememberMe: boolean;
}
