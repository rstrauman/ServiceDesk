# Decision Log

Statuses: **Proposed** · **Approved** · **Deferred** · **Rejected**.
Other docs reference decisions by ID (e.g. "per D-001") rather than restating the reasoning.

| ID | Decision | Status | Date |
|---|---|---|---|
| D-001 | Organization model: single support provider, many requester organizations | Approved | 2026-12-14 |
| D-002 | Requester visibility: own tickets only | Approved | 2026-12-14 |
| D-003 | Organization-contact role (see all org tickets) | Deferred | 2026-12-14 |
| D-004 | Repository location outside OneDrive | Approved | 2026-12-14 |
| D-005 | Individual consumer requesters (organization optional for external requesters) | Approved | 2026-12-14 |
| D-006 | MVP scope cut | Approved | 2026-12-14 |
| D-007 | Agent ticket visibility is team-scoped | Approved | 2026-12-14 |
| D-008 | Administrator role grants no ticket access | Approved | 2026-12-14 |
| D-009 | Staff roles combinable; Requester exclusive | Approved | 2026-12-14 |
| D-010 | Requesters indicate urgency; agents set priority | Approved | 2026-12-14 |
| D-011 | Ticket lifecycle & transition rules (L-1 – L-10) | Approved | 2026-12-14 |
| D-012 | Incident rules (I-1 – I-5) | Approved | 2026-12-14 |
| D-013 | Authentication: ASP.NET Core Identity + same-site cookie sessions | Approved | 2026-12-14 |
| D-014 | Account provisioning: consumer self-registration; org members & staff by invite | Approved | 2026-12-14 |
| D-015 | Credential, session & auth-audit policy | Approved | 2026-12-14 |
| D-016 | MFA, SSO, email change, breached-password checks | Deferred | 2026-12-14 |
| D-017 | Non-functional requirements N-1 – N-14 | Approved | 2026-12-14 |
| D-018 | Accepted gaps: GDPR erasure, attachment malware scanning | Deferred | 2026-12-14 |

---

## D-001 — Organization model

**Status:** Approved (2026-12-14)

**Decision:** One deployment represents one **support provider** (its branding and settings). Staff users (Agents, Team Leads, Admins) belong to the provider and are organized into support teams. Requesters belong to an **Organization** with a `Type`:
- `Internal` — departments (e.g. Finance, HR); requesters are employees.
- `External` — customer organizations; requesters are customers.

Seed/demo data includes both types.

**Reasoning:** Mirrors established helpdesk products (staff vs. end users), keeps the security model simple — staff scoped by team, requesters scoped by their own tickets.

**Alternatives rejected:** Full multi-tenant SaaS (TenantId on every row) — disproportionate complexity for the MVP. Internal-only — drops half the product vision.

**Impact / constraints:** No hardcoded provider identity; provider settings live in one configuration entity so a future move to multi-tenancy is a contained migration.

**Open follow-up:** Q-001 (see `PROJECT_STATUS.md`) — whether external requesters may be individual consumers with no organization.

## D-002 — Requester ticket visibility

**Status:** Approved (2026-12-14)

**Decision:** A requester can view only tickets they submitted (or that were submitted on their behalf and list them as requester). Organization membership does not grant visibility into colleagues' tickets.

**Security implication:** Must be enforced server-side on every ticket query and endpoint; covered by authorization tests.

## D-003 — Organization-contact role

**Status:** Deferred (2026-12-14) — candidate for post-MVP.

**Proposal:** A flag allowing a designated requester to view all tickets for their organization. Deferred in favor of the simpler own-tickets rule (D-002).

## D-004 — Repository location

**Status:** Approved (2026-12-14)

**Decision:** The repository lives at `C:\dev\ServiceDeskMaster` (outside OneDrive), with a desktop shortcut for access.

**Reasoning:** OneDrive sync conflicts with `node_modules`, `bin/obj`, `.git` internals, and database files (locks, corruption, slow builds).

## D-005 — Individual consumer requesters

**Status:** Approved (2026-12-14) — resolves Q-001.

**Decision:** External requesters may be individual consumers with no Organization. `Internal` requesters always belong to an `Internal` organization; external requesters belong to an `External` organization **or none**.

**Impact:**
- `User.OrganizationId` is nullable for requesters; a check rule enforces that internal requesters have one.
- Implies a self-service registration path for consumers (details in step 5, Authentication).
- Visibility is unaffected — D-002 (own tickets only) applies to every requester.

## D-006 — MVP scope cut

**Status:** Approved (2026-12-14)

**Decision:** MVP scope as defined in `docs/product/REQUIREMENTS.md` §1. Summary:
- **MVP:** core ticketing, assignment, teams, search/filter, history; public comments / internal notes / system events; attachments; email notifications (lite); incidents (core); mark-as-duplicate; auto-close of resolved tickets; per-role dashboards (focused); branding (lite).
- **Phase 1.1:** SLAs (data model must accommodate them in MVP), trend charts & reporting.
- **Deferred / post-MVP:** in-app notification center, full ticket merging, SignalR real-time, knowledge base, CSAT surveys, email-to-ticket, canned responses.

**Reasoning:** Incidents are a product differentiator in the vision; SLAs (business hours, pause rules) are a sprint on their own and can follow immediately after MVP. Target MVP size: ~5–7 sprints.

## D-007 — Agent visibility is team-scoped

**Status:** Approved (2026-12-14)

**Decision:** Agents see tickets owned by their teams plus tickets assigned to them personally. Team Leads see all tickets of teams they lead.

**Reasoning:** Least privilege; demonstrates real authorization logic. **Alternative rejected:** all agents see all tickets.

## D-008 — Administrator has no implicit ticket access

**Status:** Approved (2026-12-14)

**Decision:** Administrator is a configuration role. Ticket and internal-note access require Agent/Team Lead (via D-009).

## D-009 — Role combination

**Status:** Approved (2026-12-14)

**Decision:** Staff roles (Agent, Team Lead, Admin) are combinable; Requester is exclusive. Staff submit their own tickets from the agent workspace; when viewing such a ticket without team access they get the requester view.

## D-010 — Priority ownership

**Status:** Approved (2026-12-14)

**Decision:** Requesters select category and optional urgency; agents set priority during triage.

**Reasoning:** Prevents priority inflation.

Full matrix: `docs/product/ROLES_PERMISSIONS.md`.

## D-011 — Ticket lifecycle

**Status:** Approved (2026-12-14)

**Decision:** Statuses New / Open / In Progress / Waiting (with reason) / Resolved / Closed (with closure reason), and transition rules L-1 – L-10 in `docs/product/WORKFLOWS.md`. Key points: Closed is terminal (follow-ups are linked new tickets); requester can reopen while Resolved; auto-close after 7 days (configurable); team transfer clears assignee and returns to Open.

**Refinement (2026-12-14):** L-1 was approved as "first staff view or assignment moves New → Open". Recorded as "first staff *action*" — a read must never mutate state (REST/HTTP GET semantics). Raised with the Product Owner.

## D-012 — Incident rules

**Status:** Approved (2026-12-14)

**Decision:** Rules I-1 – I-5 in `docs/product/WORKFLOWS.md`. Incident updates fan out as public comments; resolving an incident optionally bulk-resolves linked tickets (default on); all agents/team leads see incidents.

## D-013 — Authentication mechanism

**Status:** Approved (2026-12-14)

**Decision:** ASP.NET Core Identity with HttpOnly/Secure/SameSite cookie sessions; SPA and API on the same origin; antiforgery (XSRF) enabled.

**Reasoning:** Avoids token theft via XSS that localStorage JWTs are exposed to; supports server-side revocation. **Trade-off:** non-browser clients would need token auth added later.

## D-014 — Account provisioning

**Status:** Approved (2026-12-14)

**Decision:** Consumers self-register with mandatory email verification. Organization members and staff are invited by an admin. Domain-based org auto-join deferred.

## D-015 — Credential, session & audit policy

**Status:** Approved (2026-12-14)

**Decision:** As specified in `docs/technical/SECURITY.md` §2.2 and §3 (12-char minimum, 5-attempt lockout, 1-h reset tokens, 8-h sliding sessions, 14-day remember-me, deactivate-not-delete, auth event audit log).

## D-016 — Deferred authentication features

**Status:** Deferred (2026-12-14)

**Decision:** MFA (staff, target Phase 1.1), SSO, email change, breached-password checks are out of MVP.

## D-017 — Non-functional requirements

**Status:** Approved (2026-12-14)

**Decision:** N-1 – N-14 in `docs/product/REQUIREMENTS.md` §6. Also confirms: invite links expire after 7 days; auth responses must not reveal account existence.

## D-018 — Accepted MVP gaps

**Status:** Deferred (2026-12-14)

**Decision:** GDPR-style personal-data erasure and attachment malware scanning are out of MVP. Recorded as known risks; mitigations in `docs/technical/SECURITY.md` §4.
