/**
 * The signed-in user as `GET /api/auth/me` and `POST /api/auth/login` return it
 * (API_CONTRACTS §2). These are aliases of the types generated from `openapi.json`
 * (`core/api/schema.ts`), so the SPA and the API can't drift apart.
 */
import type { components } from '../api/schema';

type Schemas = components['schemas'];

/** `requester` accounts and `staff` accounts are exclusive (ROLES_PERMISSIONS §1, D-009). */
export type UserKind = Schemas['UserKind'];

/** Staff role names (ROLES_PERMISSIONS §1). Empty for requesters. */
export type StaffRole = 'Agent' | 'TeamLead' | 'Admin';

/** A team the user belongs to; active teams only. */
export type TeamMembership = Readonly<Schemas['CurrentUserTeam']>;

/**
 * Role names are typed as `string`, so a role this SPA doesn't know still type-checks.
 * `organizationId` is `null` for staff and for consumers without an organization.
 */
export type CurrentUser = Readonly<
  Omit<Schemas['CurrentUser'], 'roles' | 'teams'> & {
    roles: readonly string[];
    teams: readonly TeamMembership[];
  }
>;

export type LoginRequest = Readonly<Schemas['LoginRequest']>;
