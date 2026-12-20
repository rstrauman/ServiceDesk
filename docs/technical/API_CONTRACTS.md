# API Contracts

**Status:** Approved (D-027), 2026-12-13.
**Phase:** 3 — Technical design. Planning only: no code.
**Basis:**
- ARCHITECTURE §2.4 (Minimal APIs, one endpoint group per module)
- SECURITY (cookie auth, antiforgery)
- ROLES_PERMISSIONS (V-1 – V-7, matrix)
- WORKFLOWS (L-1 – L-10, I-1 – I-5)
- DATABASE (D-024)

---

## 0. Key choices (Approved — D-027)

| ID | Choice | Reasoning | Alternative |
|---|---|---|---|
| C-1 | **Separate requester API surface** `/api/my/...`, apart from the staff workspace `/api/tickets/...` | Requester DTO types **have no internal-note or staff-only fields at all**, so V-5 cannot leak through a forgotten `if`. This also gives staff-as-requester (V-6) a clean home. OpenAPI types stay simple. | One endpoint set with role-shaped responses, which leaves more room for leaks and gives polymorphic DTOs |
| C-2 | Tickets and incidents are addressed by their **display number** (`/api/tickets/1001`) | Matches what users see (`#1001`, `INC-12`) and keeps the internal `Id` private. Enumeration gains nothing because invisible tickets return 404 (ROLES §5). | Internal IDs in URLs |
| C-3 | **Optimistic concurrency via a `version` field** in responses and command bodies. A mismatch returns **409** with code `concurrency-conflict`. | Implements N-10 exactly as approved (409), and is simple for Angular | `ETag`/`If-Match` returning 412, more HTTP-pure but contradicts N-10's 409 |
| C-4 | **Lifecycle changes are explicit action endpoints** (`POST …/resolve`, `…/transfer`, …), not a generic `PATCH status` | Each rule (L-1 – L-10) gets its own validation, authorization, events and tests. Invalid transitions fail with a clear code. | Generic PATCH with server-side diffing |
| C-5 | **Unversioned `/api`** in MVP | The only client is the SPA, deployed together with the API in one artifact (D-022). If an external client ever appears, a breaking change introduces `/api/v2`. | `/api/v1` prefix from day one |
| C-6 | **Offset pagination** (`page`, `pageSize`) with `totalCount` | N-4 (25 default, max 100). Users jump between pages in queues. `COUNT` stays cheap on the indexed, visibility-filtered queries at N-1 volume. | Keyset/cursor pagination: faster at depth, but no page numbers |

---

## 1. Conventions

### 1.1 Transport & format

- **Paths:** all API routes live under `/api`. Health checks are at `/health/live` and `/health/ready` (ARCHITECTURE §3.5).
- **Request and response format:**
  - JSON (`application/json`) with **camelCase** properties.
  - Enums are serialized as **strings** in camelCase (`inProgress`, `onRequester`).
  - Optional fields are present with value `null`, never omitted.
- **Timestamps:**
  - ISO 8601 UTC with a `Z` suffix, millisecond precision (`2026-12-13T09:15:00.000Z`).
  - The client converts them to local time for display (N-13).
- **Resource paths:**
  - Plural nouns and kebab-case segments (`/api/admin/team-members`).
  - Actions are verbs under a resource: `POST /api/tickets/{number}/resolve`.
- **Status codes on success:**
  - `201 Created` with a `Location` header for creates. The response body is the created resource.
  - `200` with a body for actions that return the updated resource.
  - `204` when there is nothing to return.
- **Caching:** every `/api` response is sent with `Cache-Control: no-store`. It is personal data.
- **Request size:** JSON bodies are capped at 1 MB. Multipart requests are capped at 51 MB, and the per-file and per-upload rules of N-8 are checked individually.

### 1.2 Authentication & antiforgery (D-013, SECURITY §1)

- **Session:** a cookie session. Unauthenticated calls get `401` with Problem Details and are never redirected.
- **Antiforgery:**
  - The Host sets an `XSRF-TOKEN` cookie that JavaScript can read. Angular `HttpClient` sends it back in the `X-XSRF-TOKEN` header.
  - Every **unsafe** method (POST/PUT/PATCH/DELETE) is validated; a failure returns `400` with code `antiforgery-failed`.
  - The token is **reissued after login and logout**, because it is bound to the user.
- **Authorization:** role policies are applied per endpoint group, and resource rules in the handlers (ARCHITECTURE §2.3).
  - **404** — the resource is not visible to the caller (ROLES §5).
  - **403** — the resource is visible but the action is not allowed (e.g. an Agent tries to resolve an incident).

### 1.3 Errors (RFC 9457, N-11)

All errors are `application/problem+json`:

```json
{
  "type": "/problems/invalid-transition",
  "title": "This status change is not allowed.",
  "status": 409,
  "detail": "A ticket can only move to In Progress when it has an assignee.",
  "instance": "/api/tickets/1001/status",
  "code": "invalid-transition",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
}
```

Validation errors (`400`) add `errors`, keyed by camelCase field path:

```json
{ "type": "/problems/validation", "status": 400, "code": "validation", "title": "One or more fields are invalid.",
  "errors": { "title": ["Title must be 5–200 characters."], "attachments[1]": ["File type .svg is not allowed."] },
  "traceId": "…" }
```

| Status | `code` | When |
|---|---|---|
| 400 | `validation` | Field validation failed (DATABASE §8) |
| 400 | `antiforgery-failed` | Missing or invalid XSRF token |
| 401 | `unauthenticated` | No or expired session |
| 401 | `invalid-credentials` | Sign-in failed, for any reason (§2 login) |
| 403 | `forbidden` | Visible, but the action is not permitted for the caller's role |
| 404 | `not-found` | Missing **or not visible** |
| 405 | `method-not-allowed` | The route exists but not for this HTTP method (D-042) |
| 409 | `concurrency-conflict` | `version` mismatch (N-10). The UI prompts a refresh. |
| 409 | `invalid-transition` | Lifecycle rule violated (e.g. a reopen after Closed, or a duplicate of a ticket that is itself a duplicate) |
| 409 | `conflict` | Uniqueness clash (e.g. a team name that already exists) |
| 413 | `payload-too-large` | Over the N-8 limits, including the 50 MB per ticket |
| 415 | `unsupported-media-type` | File type not on the allowlist, or the signature doesn't match the extension |
| 429 | `rate-limited` | Auth endpoints (SECURITY §5). Includes a `Retry-After` header. |
| 500 | `server-error` | Generic message only. No stack traces or exception text ever reach clients. |

- Any other 4xx the framework produces (e.g. 406, 408, 431) uses the fallback code `bad-request` (D-042).
- `traceId` is the request's **32-hex W3C trace ID**. The same value appears in the log scope and in the `X-Correlation-Id` response header (D-042, ARCHITECTURE §3.5).
- `type` is a relative URI (allowed by RFC 9457).
- `code` is the stable, machine-readable value the SPA switches on.
- `title` is human-readable and may change.

### 1.4 Lists, filtering, sorting, paging (N-4)

- **Request:** `?page=1&pageSize=25&sort=-lastActivityAt&status=open,inProgress&q=printer`
- **Response envelope:**
  ```json
  { "items": [ … ], "page": 1, "pageSize": 25, "totalCount": 1342 }
  ```
- **`pageSize`:**
  - Default 25. Values over 100 are clamped to 100. Values below 1 return `400`.
- **`sort`:**
  - Format: a single field, where `-` means descending.
  - Each list documents its allowed fields; any other value returns `400`.
  - A stable tiebreaker (`number`) is always appended.
- **Filters:**
  - Multi-value filters take comma-separated values.
  - Unknown filter names return `400`, so typos are never silently ignored.

### 1.5 Concurrency (C-3, N-10)

- **Responses:** every editable aggregate (ticket, incident, team, provider settings) returns `"version": "AAAAAAAAB9E="`, which is the base64 `rowversion`.
- **Commands:**
  - Every command that changes one of those aggregates must send the `version` it read.
  - A missing `version` returns `400`. A stale one returns `409 concurrency-conflict`.
- **Adding a comment** does **not** require `version`. A comment does not conflict with field edits. Side effects on the ticket (L-2 auto-reopen, `FirstResponseAt`) are applied server-side.

### 1.6 Uploads (N-8, ARCHITECTURE §3.4)

- **Format:** files travel in the same request as the ticket or comment they belong to, as `multipart/form-data`:
  - a `payload` part containing the JSON body
  - zero to five `files` parts
- **Atomicity:** an upload either fully succeeds or stores nothing, so there are no orphaned files.
- **Downloads:** `GET /api/attachments/{id}` streams the file with:
  - `Content-Disposition: attachment; filename*=UTF-8''…`
  - `X-Content-Type-Options: nosniff`
  - the stored (validated) `Content-Type`
- **Download visibility:** the caller must be able to see the ticket. Requesters may only download attachments whose `visibility` is `public`.

### 1.7 OpenAPI

- **Generation:** the document is generated by ASP.NET Core's built-in OpenAPI support and **exported at build time** to `src/web/openapi.json`. The Angular types are generated from that file, and CI fails if they are stale (ARCHITECTURE §2.6).
- **Serving:** the document is served at runtime **only in Development**.
- **Quality bar:** every endpoint declares its success and error responses (`ProducesProblem`), so the contract above is visible in the document.

---

## 2. Auth & account — `/api/auth` (Identity module)

All endpoints in this section are anonymous unless noted. Rate-limited endpoints are marked ⏱.

| Method & path | Body → Response | Notes |
|---|---|---|
| `GET /api/auth/me` | → `200 { id, email, displayName, kind, roles[], organizationId, teams[{id,name,isLead}] }` | **Authenticated.** The SPA's bootstrap call. Without a session it returns `401`. |
| `POST /api/auth/register` ⏱ | `{ email, displayName }` → `202` | Consumers only (D-014). **Always `202`**, even if the email already exists. In that case an "account already exists" email is sent instead (SECURITY §2.2, no enumeration). No password is taken here; it is set on the emailed link (D-054). |
| `POST /api/auth/verify-email` ⏱ | `{ userId, token, password }` → `204` | From the email link: sets the password (12–128), confirms the email and ends every other link, in one step (D-054). An invalid, expired or already used token returns `400 invalid-token`. Doesn't sign in. |
| `POST /api/auth/resend-verification` ⏱ | `{ email }` → `202` | Always `202` |
| `POST /api/auth/login` ⏱ | `{ email, password, rememberMe }` → `200` (same shape as `/me`) | Failure: `401 invalid-credentials`, which **covers unknown email, wrong password, unverified email and deactivated account** (no enumeration). Lockout also returns `401 invalid-credentials` but is audit-logged. Issues a new XSRF token. |
| `POST /api/auth/logout` | → `204` | **Authenticated.** Clears the session and issues a new XSRF token. |
| `POST /api/auth/forgot-password` ⏱ | `{ email }` → `202` | Always `202` |
| `POST /api/auth/reset-password` ⏱ | `{ email, token, newPassword }` → `204` | Invalidates other sessions (SECURITY §2.2) |
| `POST /api/auth/change-password` | `{ currentPassword, newPassword }` → `204` | **Authenticated** |
| `GET /api/auth/invitations/{token}` ⏱ | → `200 { email, kind, organizationName }` | Prefills the accept form. Unknown, expired or used tokens return `404`. |
| `POST /api/auth/invitations/accept` ⏱ | `{ token, displayName, password }` → `200` (same shape as `/me`, signed in) | Single use (D-014, D-017) |

Password policy errors use `400 validation` on `password` / `newPassword` (12–128 characters, D-015).

## 3. Public branding — `/api/branding` (Configuration module)

| Method & path | Response | Notes |
|---|---|---|
| `GET /api/branding` | `{ providerName, primaryColor, logoUrl }` | Anonymous. Needed on the login page. |
| `GET /api/branding/logo` | image | Anonymous. Cacheable (`max-age=300`) — the one exception to `no-store`. |

---

## 4. Requester surface — `/api/my` (C-1)

**Who can call it:** any authenticated user. It returns only tickets where the caller is the requester (V-1, V-6), in the **requester projection**. That projection has no internal notes, no internal events, no `priority` (D-010) and no assignee identity beyond a display name.

| Method & path | Body → Response | Rules |
|---|---|---|
| `GET /api/my/tickets` | → page of `MyTicketSummary { number, title, status, categoryName, createdAt, lastActivityAt, hasIncident }` | Filters: `status`, `q`. Sort: `lastActivityAt` (default desc), `createdAt`, `number`. |
| `GET /api/my/tickets/{number}` | → `MyTicket { number, title, description, status, waitingReason, closureReason, category, urgency, createdAt, resolvedAt, closedAt, incidentBanner?, duplicateOfNumber?, followUpOfNumber?, attachments[] }` | `incidentBanner` is a public title and status only (I-1). `duplicateOfNumber` is shown **only if** the caller can also see the original ticket. |
| `GET /api/my/tickets/{number}/timeline` | → `[ { kind: "comment" \| "event", … } ]` oldest first | Public comments plus a requester-safe event subset: created, status changes, resolved, reopened, closed. |
| `POST /api/my/tickets` | multipart `{ title, description, categoryId, urgency?, followUpOfNumber? }` + files → `201 MyTicket` | DATABASE §8. Routed to the category's default team (D-025) with the default priority (D-026). `followUpOfNumber` must reference one of the caller's **Closed** tickets (L-5). |
| `POST /api/my/tickets/{number}/comments` | multipart `{ body }` + files → `201` comment | Not allowed when Closed (`409 invalid-transition`). Waiting(OnRequester) → Open (L-2). On Resolved, a comment is a **reply that reopens** (L-3). |
| `POST /api/my/tickets/{number}/reopen` | `{ version, comment? }` → `200 MyTicket` | Only from Resolved (L-3) |
| `POST /api/my/tickets/{number}/withdraw` | `{ version, comment? }` → `200 MyTicket` | Any status before Resolved → Closed(`Withdrawn`) (L-6) |
| `GET /api/my/categories` | → `[ { id, name, description } ]` | Active categories only |
| `GET /api/my/dashboard` | → `{ openCount, waitingOnMeCount, resolvedAwaitingCloseCount, recent[] }` | Requester dashboard |

---

## 5. Staff ticket workspace — `/api/tickets` (Ticketing module)

**Who can call it:** `Agent` or `TeamLead`. Every query applies `VisibleTo(user)` (V-2, V-3). Tickets outside it return `404`. A staff member's own ticket outside their teams is reached via `/api/my` (V-6).

### 5.1 Queries

| Method & path | Response | Notes |
|---|---|---|
| `GET /api/tickets` | page of `TicketSummary { number, title, status, waitingReason, priority{id,name,isUrgent}, category{id,name}, owningTeam{id,name}, assignee{id,displayName}?, requester{id,displayName,organizationName?}, incidentNumber?, createdAt, lastActivityAt }` | **Filters:** `status`, `teamId`, `assignee` (`me` \| `unassigned` \| user id), `priorityId`, `categoryId`, `requesterId`, `organizationId`, `incidentNumber`, `urgent` (bool), `createdFrom`, `createdTo`, `q` (number match or full-text, N-5). **Sort:** `lastActivityAt` (default desc), `createdAt`, `priority` (by rank), `number`. Names come from batch lookups through module contracts (ARCHITECTURE §2.1). |
| `GET /api/tickets/{number}` | `Ticket` = summary fields + `description`, `urgency`, `resolvedAt`, `closedAt`, `closureReason`, `firstResponseAt`, `duplicateOfNumber?`, `followUpOfNumber?`, `createdBy`, `attachments[]`, `version` | |
| `GET /api/tickets/{number}/timeline` | `[ comment \| event ]` oldest first | Includes internal notes and all events (V-5) |

### 5.2 Commands

Every command except comments takes `version` (C-3). Each successful command returns `200 Ticket` with the new `version`, and records a system event. The first command on a `New` ticket also moves it to Open (L-1).

| Method & path | Body | Rules & errors |
|---|---|---|
| `POST /api/tickets` | multipart `{ title, description, categoryId, requesterId?, urgency?, priorityId?, owningTeamId?, assigneeId?, followUpOfNumber? }` + files | `requesterId` omitted means self. The requester must be an active requester or staff (D-009). Team defaults to the category's team (D-025). The assignee must be a member of the owning team. Returns `201 Ticket`. |
| `PATCH /api/tickets/{number}` | `{ version, title?, categoryId?, priorityId?, urgency? }` | Only the fields present change, each with its own event. Description is not editable (Assumption AS-4). Not allowed when Closed. |
| `POST …/{number}/accept` | `{ version }` | New → Open (L-1) |
| `POST …/{number}/assign` | `{ version, assigneeId \| null }` | Agents may assign **themselves** or unassign themselves. Team Leads may assign anyone in led teams. Keeps status (L-8), except New → Open. Unassigning from In Progress returns `409 invalid-transition`. |
| `POST …/{number}/transfer` | `{ version, teamId, reason }` | `reason` is required and stored as an internal note. Clears the assignee and sets status Open (L-9). Allowed for the current assignee or a lead of the owning team (matrix). |
| `POST …/{number}/status` | `{ version, status: open \| inProgress \| waiting, waitingReason? }` | Working states only. Transition table in WORKFLOWS §2. `inProgress` requires an assignee. `waiting` requires a reason. |
| `POST …/{number}/resolve` | `{ version, comment }` | `comment` is a required **public** comment (WORKFLOWS §1). Sets `resolvedAt`. |
| `POST …/{number}/reopen` | `{ version, comment? }` | Resolved → Open (L-3) |
| `POST …/{number}/close` | `{ version }` | Resolved → Closed(`Resolved`) (L-4) |
| `POST …/{number}/mark-duplicate` | `{ version, originalNumber, comment? }` | L-7 checks: not itself; the original is visible to the caller; the original is not closed as a duplicate. Posts a public notice. Closes with `Duplicate`. |
| `POST …/{number}/comments` | multipart `{ body, visibility: public \| internal }` + files | Closed returns `409`. The first public staff comment sets `firstResponseAt`. Returns `201` comment. |

Staff cannot withdraw a ticket on a requester's behalf in MVP (L-6 is a requester action). Staff close unwanted tickets via resolve → close, or mark-duplicate.

### 5.3 Attachments

| Method & path | Notes |
|---|---|
| `GET /api/attachments/{id}` | Shared by staff and requesters. Visibility per §1.6. Anything not permitted returns `404`. |

---

## 6. Incidents — `/api/incidents` (Ticketing module)

**Who can call it:** `Agent` or `TeamLead` (V-7, I-5: all of them see all incidents).

| Method & path | Body → Response | Rules |
|---|---|---|
| `GET /api/incidents` | page of `{ number, title, status, linkedTicketCount, createdAt, resolvedAt }` | Filters: `status`, `q`. Sort: `createdAt` (default desc). |
| `GET /api/incidents/{number}` | `{ …, description, updates[], version }` | |
| `GET /api/incidents/{number}/tickets` | page of `TicketSummary` | **Only linked tickets the caller can see** (V-2/V-3), plus `hiddenCount` |
| `POST /api/incidents` | `{ title, description, status? }` → `201` | |
| `PATCH /api/incidents/{number}` | `{ version, title?, description? }` | |
| `POST …/{number}/status` | `{ version, status }` | Non-resolved statuses only (I-4) |
| `POST …/{number}/updates` | `{ version, body, status? }` → `200` | **Fans out `body` as a public comment** to every linked, non-Closed ticket (I-2). The UI warns that it is requester-visible. |
| `POST …/{number}/links` | `{ version, ticketNumbers[] }` | The caller must see each ticket. A ticket already linked elsewhere returns `409 conflict` (I-1). At most 100 per call. |
| `DELETE …/{number}/links/{ticketNumber}` | `?version=` → `204` | |
| `POST …/{number}/resolve` | `{ version, message, resolveLinkedTickets = true }` | **TeamLead only** (`403` for agents). One transaction (I-3, DATABASE §4.7). |

---

## 7. Dashboards — `/api/dashboards`

| Method & path | Role | Content |
|---|---|---|
| `GET /api/my/dashboard` | Any | §4 |
| `GET /api/dashboards/agent` | Agent | My open tickets by status, unassigned in my teams, urgent count, recently updated |
| `GET /api/dashboards/team?teamId=` | TeamLead (led teams) | Per-agent workload, status breakdown, unassigned, urgent, open incidents linked to the team's tickets |
| `GET /api/dashboards/admin` | Admin | **Configuration and user metrics only:** active users by kind, pending invitations, team sizes, inactive reference data. **No ticket content or ticket counts** (D-008, V-4). |

Phase 1.1 trend reporting will add `/api/reports/...`.

---

## 8. Staff lookups — `/api/lookups` (Agent or TeamLead)

| Method & path | Response | Notes |
|---|---|---|
| `GET /api/lookups/teams` | `[ { id, name } ]` | Active teams (transfer targets) |
| `GET /api/lookups/teams/{id}/members` | `[ { id, displayName } ]` | Assignee picker |
| `GET /api/lookups/categories` / `priorities` | Active items | |
| `GET /api/lookups/requesters?q=` | `[ { id, displayName, email, organizationName? } ]` | Minimum 2 characters, top 20 results. Used for "create on behalf" and the requester filter. |

---

## 9. Administration — `/api/admin` (Admin)

| Area | Endpoints | Notes |
|---|---|---|
| Users | `GET /users` (filters `kind`, `role`, `organizationId`, `isActive`, `q`) · `GET /users/{id}` · `PUT /users/{id}/roles { roles[] }` · `PUT /users/{id}/organization { organizationId }` · `POST /users/{id}/deactivate` · `POST /users/{id}/reactivate` | Requester and staff exclusivity (D-009). An admin cannot remove their own Admin role or deactivate themselves (prevents lock-out). Role changes invalidate sessions. |
| Invitations | `GET /invitations` · `POST /invitations { email, kind, roles[]?, organizationId? }` → `201` · `POST /invitations/{id}/resend` · `POST /invitations/{id}/revoke` | Resend issues a new token and expiry |
| Organizations | `GET` · `POST` · `PUT /{id}` · `POST /{id}/deactivate` · `/reactivate` | |
| Teams | `GET` · `POST` · `PUT /{id}` (with `version`) · deactivate/reactivate · `GET /{id}/members` · `PUT /{id}/members/{userId} { isLead }` · `DELETE /{id}/members/{userId}` | A team cannot be deactivated while it owns non-Closed tickets or is a category's default team (`409 conflict`). |
| Categories | `GET` · `POST { name, description, defaultTeamId, sortOrder }` · `PUT /{id}` · deactivate/reactivate | D-025 |
| Priorities | `GET` · `POST` · `PUT /{id}` · `PUT /{id}/default` · deactivate/reactivate | Exactly one default (D-026). The default cannot be deactivated. |
| Settings | `GET /settings` · `PUT /settings { version, providerName, primaryColor, autoCloseDays }` · `PUT /settings/logo` (multipart: png/jpg/webp, ≤ 1 MB) · `DELETE /settings/logo` | |
| Audit | `GET /audit-log` (filters `eventType`, `userId`, `from`, `to`) | Read-only (SECURITY §3) |

---

## 10. Assumptions

| ID | Assumption |
|---|---|
| AS-4 | Staff can edit a ticket's title, category, priority and urgency. The **description is immutable** after creation; corrections go in comments, consistent with AS-2. |
| AS-5 | Staff cannot withdraw on behalf of a requester (L-6 is a requester action). |
| AS-6 | No `Idempotency-Key` support in MVP. The SPA disables submit buttons while a request is in flight. Candidate for post-MVP. |
