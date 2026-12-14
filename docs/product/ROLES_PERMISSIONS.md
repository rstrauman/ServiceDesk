# Roles & Permissions

**Status:** Approved (D-002, D-007 – D-010), 2026-12-14. Ticket-action details that depend on the lifecycle are finalized in `WORKFLOWS.md`.

## 1. Roles

| Role | Belongs to | Purpose |
|---|---|---|
| **Requester** | An `Internal` org, an `External` org, or no org (consumer) — D-001, D-005 | Submits and tracks own tickets |
| **Agent** | Provider; member of ≥1 support team | Works tickets for their teams |
| **Team Lead** | Provider; leads ≥1 team | Oversees team workload and assignments |
| **Administrator** | Provider | Configures the system; **no implicit ticket access** (D-008) |

### Role combination (D-009)

- Staff roles (Agent, Team Lead, Admin) are combinable; permissions are the union.
- Team Lead implies Agent capabilities for the teams they lead.
- Requester is exclusive — a requester account cannot hold staff roles, and vice versa.
- Staff may submit tickets for themselves from the agent workspace (they become the ticket's requester).

## 2. Visibility rules

| Rule | Description |
|---|---|
| V-1 | A requester sees only tickets where they are the requester (D-002). |
| V-2 | An Agent sees tickets owned by any team they belong to, plus any ticket assigned to them personally (D-007). |
| V-3 | A Team Lead sees all tickets of the teams they lead (plus V-2 for teams they're only a member of). |
| V-4 | Administrator role grants no ticket visibility (D-008). |
| V-5 | Internal notes are visible only to staff who can see the ticket under V-2/V-3. Never to requesters. |
| V-6 | **Staff-as-requester:** when a staff user views a ticket where they are the requester and they would not otherwise see it under V-2/V-3, they get the requester view (no internal notes). |
| V-7 | Incidents are visible to all users holding Agent or Team Lead. *(Assumption — confirm in step 4.)* |

## 3. Permissions matrix

"—" = not granted by this role alone (may come from a combined role).

| Capability | Requester | Agent | Team Lead | Admin |
|---|---|---|---|---|
| Submit ticket for self | ✅ | ✅ | ✅ | — |
| Submit ticket on behalf of a requester | — | ✅ | ✅ | — |
| View / comment on own tickets (public) | ✅ | ✅ | ✅ | — |
| Attach files to own tickets | ✅ | ✅ | ✅ | — |
| View team tickets | — | Own teams (V-2) | Led teams (V-3) | — |
| Read / write internal notes | ❌ never | ✅ | ✅ | — |
| Assign to self / take from team queue | — | ✅ | ✅ | — |
| Reassign to another agent | — | — | ✅ (led teams) | — |
| Transfer ticket to another team | — | Tickets assigned to them | ✅ (led teams) | — |
| Change priority, category, status | — | ✅ | ✅ | — |
| Mark as duplicate | — | ✅ | ✅ | — |
| Create incident, link/unlink tickets, post updates | — | ✅ | ✅ | — |
| Resolve incident | — | ❌ | ✅ | — |
| Team dashboard / workload view | — | — | ✅ (led teams) | — |
| Manage users, roles, team membership | — | — | — | ✅ |
| Manage categories, priorities, organizations | — | — | — | ✅ |
| Manage branding & provider settings | — | — | — | ✅ |

Requester ticket actions (reopen, withdraw) are defined in `WORKFLOWS.md`.

## 4. Priority (D-010)

Requesters do not set priority. They choose a category and may indicate **urgency** ("how urgent is this for you?"). Agents set the actual priority during triage.

## 5. Enforcement principles

- All authorization is enforced **server-side**; the UI only hides what the API already forbids.
- Ticket queries are filtered by visibility rules at the data-access level, never post-filtered in the client.
- A ticket the caller cannot see returns **404**, not 403, to avoid revealing that it exists.
- Internal notes are excluded at the query/projection level for requester views — never fetched and then hidden.
- Every rule in §2–§3 must have automated authorization tests (see `docs/technical/TESTING.md`, TBD).
