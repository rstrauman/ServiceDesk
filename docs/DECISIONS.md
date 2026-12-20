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
| D-019 | Technology version set (.NET 10 LTS, Angular 22, Node 26, SQL Server 2025) | Approved | 2026-12-13 |
| D-020 | Local dev database: SQL Server 2025 Express (amended from LocalDB); FTS-enabled container in CI | Approved (amended) | 2026-12-13 |
| D-021 | Modular monolith structure: module projects, DbContext + schema per module, Minimal APIs | Approved (amended) | 2026-12-13 |
| D-022 | Hosting & runtime: same-origin SPA, in-process jobs, outbox, file storage abstraction, SameSite=Strict, CSP | Approved | 2026-12-13 |
| D-023 | Deployment target deferred; zero-cost constraint on all infrastructure | Deferred | 2026-12-13 |
| D-024 | Database design (DATABASE.md) | Approved | 2026-12-13 |
| D-025 | Ticket routing: required default team per category | Approved | 2026-12-13 |
| D-026 | Default priority applied at ticket creation | Approved | 2026-12-13 |
| D-027 | API contracts (API_CONTRACTS.md), incl. choices C-1 – C-6 | Approved | 2026-12-13 |
| D-028 | UI preferences: light + dark, calm pro tool with bold moments, split-view workspace, mockup after specs | Approved | 2026-12-13 |
| D-029 | Screens & navigation (SCREENS.md) | Approved | 2026-12-13 |
| D-030 | Design system (DESIGN_SYSTEM.md) | Approved | 2026-12-13 |
| D-031 | Build model: specialist agents implement, owner reviews every PR | Approved | 2026-12-14 |
| D-032 | GitHub: repository `rstrauman/ServiceDesk`, used only with the `rstrauman` account | Approved | 2026-12-14 |
| D-033 | Backlog in GitHub Issues + Projects (drafted in markdown first) | Approved | 2026-12-14 |
| D-034 | Git workflow: short-lived branch + PR per story; protected `main` | Approved | 2026-12-14 |
| D-035 | AI workflow, agent roster, GitHub templates (AI_WORKFLOW.md, `.claude/agents/`, `.github/`) | Approved | 2026-12-14 |
| D-036 | MVP backlog draft (BACKLOG.md, 64 items in 5 milestones) | Approved | 2026-12-14 |
| D-037 | Testing strategy (TESTING.md) | Approved | 2026-12-14 |
| D-038 | Email notification matrix incl. staff `RequesterReplied` email | Approved | 2026-12-14 |
| D-039 | Pre-approved dependency short-list (amended: + @angular-eslint) | Approved | 2026-12-14 |
| D-040 | Background jobs are quiet when idle (signal-driven, slow fallback sweep) | Approved | 2026-12-14 |
| D-041 | Development authorized; Sprint 1 (M1 Foundation) starts | Approved | 2026-12-14 |
| D-042 | B-004 spec amendments: SharedKernel HTTP mapping; `method-not-allowed`, `bad-request`, 32-hex `traceId` | Approved | 2026-12-14 |
| D-043 | N-3 initial bundle budget measured raw, not gzipped | Approved | 2026-12-14 |
| D-044 | B-006 decisions: SharedKernel outbox plumbing (EF Core); dead outbox events kept; Dependabot security updates on | Approved | 2026-12-14 |
| D-045 | Auth rate-limit values; DB TLS guard outside Development; custom colour check; icon sanitizer exception; budget = JS+CSS | Approved | 2026-12-15 |
| D-046 | Split B-010: seeding framework in M1; seed data with each schema story; N-1 generator becomes B-065 (M3) | Approved | 2026-12-15 |
| D-047 | Auth emails through a direct Notifications contract (no token in the outbox); SMTP TLS required outside Development; first admin seeded from secrets | Approved | 2026-12-17 |
| D-048 | Email queue: stored `ContainsSecret` flag; 30-day body wipe also for Failed rows; SMTP host and From required outside Development | Approved | 2026-12-17 |
| D-049 | Identity: keyed hash for unknown-email audit entries; all valid email characters allowed in usernames; nullable audit IP | Approved | 2026-12-17 |
| D-050 | Data Protection keys stored in SQL Server (`identity.DataProtectionKeys`) | Approved | 2026-12-18 |
| D-051 | Staff with no role sign in to a "No access yet" page (P-8) | Approved | 2026-12-18 |
| D-052 | Server-side sessions (`identity.Sessions`); sign-out is audited | Approved | 2026-12-18 |
| D-053 | Absolute session lifetime of 30 days | Approved | 2026-12-19 |
| D-054 | Verification links last 24 hours; the password is set on the emailed link, not at registration | Approved | 2026-12-19 |
| D-055 | Self-service auth emails capped at 3 per address per hour; verification emails don't echo the typed display name | Approved | 2026-12-19 |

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

**Refinement 2 (2026-12-14, readiness audit R-2, Approved):** L-1 now reads "the first staff **write** action of any kind" (Accept, assign, public reply, internal note, field edit, transfer, status change). This matches API_CONTRACTS §5.2. Reasoning: triage is acceptance, and one rule is simpler to implement and test.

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

## D-019 — Technology version set

**Status:** Approved (2026-12-13)

**Decision:** .NET 10 LTS / ASP.NET Core 10 / EF Core 10 · Angular 22 + Material/CDK 22 · TypeScript 6.0 · Node 26 LTS (build only) · SQL Server 2025 (Express locally per amended D-020, a Linux container in CI). Pinning and update policy as in `docs/technical/ARCHITECTURE.md` §1.

**Reasoning:** Picks the longest-supported option at each layer (.NET 10 and .NET 11 both reach end of support in 2028-11, so LTS maturity decides; Angular 21 is already in LTS-only support; Node 24 is in maintenance). Full detail in ARCHITECTURE.md §1.2.

**Alternatives:** .NET 11 STS (newer features, same end date, less mature ecosystem); Angular 21 (forces an early upgrade).

## D-020 — Local development database

**Status:** Approved (2026-12-13) — resolves Q-002.

**Decision:** Local development runs on SQL Server 2025 LocalDB. CI runs integration tests against a SQL Server 2025 Linux container (GitHub Actions service container). Docker is not required on the developer machine.

**Reasoning:** LocalDB is already installed and needs no setup. CI still exercises the real engine version on Linux.

**Trade-off:** local integration tests run against LocalDB rather than an isolated container. Tests must create and drop their own databases, and must not depend on LocalDB-only behaviour. Testcontainers can be added later without changing the design.

**Amendment (2026-12-13, resolves Q-004, Approved):**
- *Reason:* LocalDB 2025 has no Full-Text Search (verified: `IsFullTextInstalled = 0`), and N-5 requires FTS.
- *Change:* local development uses **SQL Server 2025 Express** instead, which is free and includes FTS. CI uses the official SQL Server 2025 Linux image extended with the `mssql-server-fts` package.
- *Impact:* a one-time Express install with Full-Text Search on the developer machine. Docker is still not required locally.
- *Alternatives rejected:* an FTS/`LIKE` switch (dev and prod behave differently); weakening N-5 to title-only `LIKE`.

## D-021 — Modular monolith structure

**Status:** Approved (2026-12-13) — option B chosen.

**Decision:** `docs/technical/ARCHITECTURE.md` §2:
- five modules (Identity, Directory, Ticketing incl. Incidents, Configuration, Notifications), each its own project with `internal` types and a public `Contracts` namespace
- one DbContext and SQL schema per module; cross-module references by ID only
- folder-based layering inside each module
- Minimal APIs; no mediator or auto-mapper libraries
- architecture tests enforce the boundaries

**Alternatives:**
- (A) a single project with module folders and one DbContext — simplest, but its boundaries rely on discipline alone
- (C) horizontal Clean Architecture projects (Domain/Application/Infrastructure/Api) — familiar, but organized by layer rather than by module

**Amendment (2026-12-13, resolves Q-005, Approved):**
- *Reason:* ticket queues filter and sort by category and priority on every request. Cross-module calls on the hottest queries would cost performance and simplicity.
- *Change:* Categories and Priorities move from Configuration into **Ticketing**. Configuration keeps provider settings and branding only.
- *Impact:* none on other decisions. Admin endpoints for categories and priorities live in the Ticketing module.

**Amendment 2 (2026-12-14, readiness audit R-1, Approved):**
- *Reason:* ARCHITECTURE placed the user profile in Directory, while the approved DATABASE §2 keeps `DisplayName`, `Kind` and `OrganizationId` in `identity.Users`.
- *Change:* **Identity owns the user record and profile**, and exposes batch name lookup, org-of-user and requester search. Directory owns organizations, teams and memberships.
- *Impact:* ARCHITECTURE §2.2 and issues #11, #17 and #25 updated. No schema change.

## D-022 — Hosting & runtime

**Status:** Approved (2026-12-13)

**Decision:** `docs/technical/ARCHITECTURE.md` §3:
- the Angular build is served by the ASP.NET Core host (same origin; dev proxy)
- in-process `BackgroundService` jobs for auto-close, outbox dispatch and email
- a transactional outbox per module for integration events
- `IFileStorage` with a local filesystem implementation
- built-in structured logging with correlation IDs
- `SameSite=Strict` cookies and the starting CSP in §3.6 (now recorded in SECURITY.md §1 and §5)

## D-023 — Deployment target & cost constraint

**Status:** Deferred (2026-12-13) — resolves Q-003 as "decide later".

**Decision:** No deployment target yet. **Constraint (Approved):** everything must run at **zero cost** — tooling, CI, hosting, database, email and storage. Only free editions and free tiers.

**Design impact (applies now):**
- Design only against free engines: SQL Server 2025 Express or Developer, and Azure SQL free offer-compatible features. No Enterprise-only features.
- Keep the adapters swappable (`IFileStorage`, SMTP email, connection string) so any free host can be chosen later.
- Background jobs must tolerate an app that sleeps when idle, as free tiers do. Auto-close is a catch-up job ("close everything overdue"), not a precisely timed one. The outbox and email queue are durable, so nothing is lost while the app sleeps.
- Respect free-tier limits: keep the image and memory footprint small, and send email in batches that stay within daily quotas.
- CI uses free GitHub Actions minutes. Do not add paid services (monitoring, malware scanning, etc.).

## D-024 — Database design

**Status:** Approved (2026-12-13)

**Decision:** `docs/technical/DATABASE.md`. Conventions, per-module tables, CHECK constraints mirroring the lifecycle invariants, indexes for N-2, outbox and email queue, required ticket fields (resolves WORKFLOWS §4 item 1), and Phase 1.1 SLA hooks.

**Resolved with it:** Q-004 (D-020 amended), Q-005 (D-021 amended), Q-006 (D-025), Q-007 (D-026). Assumptions AS-1 – AS-3 (plain-text bodies, immutable comments, no hard deletes) stand unless the owner overrides them.

## D-025 — Ticket routing

**Status:** Approved (2026-12-13) — resolves Q-006.

**Decision:** Every category has a required **default team**. A new ticket is owned by its category's default team. Staff creating a ticket on a requester's behalf may choose a different team.

**Reasoning:** every ticket needs an owning team for visibility (V-2). Category-based routing is the simplest rule a requester never has to think about.

## D-026 — Default priority at creation

**Status:** Approved (2026-12-13) — resolves Q-007.

**Decision:** Every ticket receives the provider's default priority (seeded as "Normal") at creation. Agents change it during triage (D-010), and the requester's urgency is shown alongside it. Priority is never empty.

**Reasoning:** keeps queues sortable and gives Phase 1.1 SLAs a target from the first minute.

## D-027 — API contracts

**Status:** Approved (2026-12-13)

**Decision:** `docs/technical/API_CONTRACTS.md`. Key choices:
- C-1: a separate requester surface `/api/my`
- C-2: number-based URLs
- C-3: a `version` field with 409 on conflict (N-10)
- C-4: explicit lifecycle action endpoints
- C-5: unversioned `/api`
- C-6: offset pagination

It also covers RFC 9457 error codes, enumeration-safe auth endpoints, and assumptions AS-4 – AS-6.

## D-028 — UI preferences

**Status:** Approved (2026-12-13), from the owner's answers.

**Decision:**
- **Themes:** light and dark. The default follows the OS, with a manual toggle.
- **Visual direction:** a calm, dense professional tool with **some boldness for personality**. In practice: an expressive display typeface, confident status colour and a coral accent at deliberate moments.
- **Agent workspace:** a split view (queue beside the ticket) on wide screens.
- **Mockup:** a private clickable mockup of key screens is produced after SCREENS.md and DESIGN_SYSTEM.md are approved. Built and approved by the owner on 2026-12-13: https://claude.ai/artifact/Pih2NNW9vBXJAiyVpDCk3H

## D-029 — Screens & navigation

**Status:** Approved (2026-12-13)

**Decision:** `docs/design/SCREENS.md`:
- three lazy-loaded areas (portal, workspace, admin) plus public pages
- a screen inventory mapped to API_CONTRACTS
- the ticket detail layout
- state patterns, including 409 handling
- responsive breakpoints
- keyboard and focus rules
- assumptions AS-7 – AS-9

## D-030 — Design system

**Status:** Approved (2026-12-13)

**Decision:** `docs/design/DESIGN_SYSTEM.md`:
- self-hosted fonts (Space Grotesk display, Inter, JetBrains Mono)
- a 4 px spacing grid, with compact density in the workspace and comfortable density in the portal
- a contrast-verified light and dark palette, plus status and priority colours
- provider branding with a 4.5 : 1 contrast gate and a derived dark variant
- a component inventory (Angular Material + custom `sd-*`)
- requester-facing status wording
- the WCAG 2.2 AA checklist

## D-031 — Build model

**Status:** Approved (2026-12-14) — resolves the "hands-on learning vs agent work" risk.

**Decision:** Once development is authorized (step 10), Claude's specialist agents implement stories. Claude (main session) briefs and reviews them. The owner reviews and merges every PR.

**Impact:** learning happens through review. Every PR explains *what* changed and *why*, linking the spec sections it implements (`docs/process/AI_WORKFLOW.md`).

**Alternatives rejected:** a hybrid where the owner hand-builds pattern slices; owner-built with Claude assisting.

## D-032 — GitHub repository & account

**Status:** Approved (2026-12-14)

**Decision:** The remote is `https://github.com/rstrauman/ServiceDesk` (public; it existed empty as of 2026-12-14). All GitHub operations use the **`rstrauman`** account. `rstrauman0402` is not used or added as a collaborator.

**Owner action:** sign the GitHub CLI in as `rstrauman` (it is currently signed in as `rstrauman0402`, which has read-only access).

## D-033 — Backlog location

**Status:** Approved (2026-12-14)

**Decision:** The backlog lives in GitHub Issues with a GitHub Project board (free). Claude drafts it in markdown first (`docs/BACKLOG.md`) for owner approval, then creates the issues once GitHub access works. After import, GitHub is the source of truth and the markdown draft is archived.

## D-034 — Git workflow

**Status:** Approved (2026-12-14)

**Decision:**
- Every story is built on its own short-lived branch and merged to `main` through a PR, only after CI passes and the owner approves.
- `main` is protected. Details are in `docs/process/AI_WORKFLOW.md`.

## D-035 — AI workflow, agents & templates

**Status:** Approved (2026-12-14)

**Decision:**
- `docs/process/AI_WORKFLOW.md`:
  - the story lifecycle (brief → agent build → Claude review → reviewer agents → PR → CI → owner squash-merge)
  - task brief and agent report formats
  - Definitions of Ready and Done
  - CI jobs
  - branch protection with no required approval count, because GitHub does not let an author approve their own PR; the owner's merge is the approval
  - dependency policy, escalation rules and labels
- Five agents in `.claude/agents/`: `backend-dev`, `frontend-dev`, `test-engineer`, and the read-only `security-reviewer` and `a11y-ux-reviewer`.
- `.github/` story and bug issue forms and a PR template with a "How it works" learning section (D-031).

## D-036 — MVP backlog

**Status:** Approved (2026-12-14)

**Decision:** `docs/BACKLOG.md`. It has 64 S/M items in five milestones (M1 Foundation → M5 Dashboards & hardening), with spec references and dependencies. Full acceptance criteria are written at refinement to Ready. Once approved and GitHub access works, the items become GitHub Issues on a Project board (D-033).

## D-037 — Testing strategy

**Status:** Approved (2026-12-14) — readiness audit item 3.

**Decision:** `docs/technical/TESTING.md`:
- domain unit tests, architecture tests, and API integration tests through HTTP against **real SQL Server** (Express locally, an FTS container in CI; Respawn reset)
- an authorization matrix suite
- Vitest for the frontend, and Playwright + axe for E2E
- k6 for nightly performance runs
- rule-ID test names, and mandatory negative cases
- no coverage percentage gate

## D-038 — Email notification matrix

**Status:** Approved (2026-12-14) — readiness audit R-3.

**Decision:** The MVP email matrix in WORKFLOWS §5. It adds one staff email, `RequesterReplied`, to the assignee when a requester comments on an assigned ticket. That fulfils L-2's "assignee is notified". `TicketResolved` replaces `AgentReplied` for the resolution comment.

**Alternative rejected:** queue highlight only.

## D-039 — Pre-approved dependency short-list

**Status:** Approved (2026-12-14) — readiness audit R-4.

**Decision:** These packages may be added without per-PR approval. The licence is still verified at install.
- the test tools in TESTING §7
- MailKit, openapi-typescript
- @fontsource/inter, /space-grotesk, /jetbrains-mono
- @material-symbols/svg-400

All other packages follow AI_WORKFLOW §11.

**Amendment (2026-12-14):** `@angular-eslint` (MIT) added to the list, for the frontend lint step in CI (AI_WORKFLOW §8, B-002).

## D-040 — Background jobs quiet when idle

**Status:** Approved (2026-12-14)

**Decision (amends ARCHITECTURE §3.2):**
- The outbox dispatcher and email sender are woken by an in-process signal when work is committed, plus a slow fallback sweep (default 5 min) that also picks up retries and anything missed after a restart.
- Auto-close runs at startup and then on a configurable interval (default hourly).
- No job polls every few seconds.

**Reasoning:** frequent polling keeps a free serverless database awake and would use up the Azure SQL free allowance in about 2–3 days (D-023). The signal keeps emails near-instant; the sweep keeps delivery reliable.

**Alternative rejected:** fixed short-interval polling.

**Impact:** scope of B-006 (outbox dispatcher), B-013 (email sender) and B-044 (auto-close).

## D-041 — Development authorized

**Status:** Approved (2026-12-14) by the Product Owner, after the readiness audit (`docs/process/READINESS_AUDIT.md`, verdict Ready).

**Decision:** Application development is authorized and Sprint 1 (M1 Foundation, B-001 – B-010) starts with B-001.

**Effects:**
- CLAUDE.md phase set to Development.
- "Enforce for admins" switched on for `main`; from now on every change goes through a PR.
- B-001 – B-003 refined to Ready.
- Work follows AI_WORKFLOW (D-031, D-034, D-035).

## D-042 — B-004 spec amendments

**Status:** Approved (2026-12-14) by the Product Owner, raised by the builder agent on #4.

**Decisions:**
1. **SharedKernel may reference the ASP.NET Core shared framework**, to hold the error vocabulary (`ProblemCodes`, `ApiProblem`) that every module uses. It still holds no business logic (ARCHITECTURE §2.5).
   - *Reasoning:* modules already reference the framework, and modules can't reference the Host. This gives one shared way to return coded errors.
   - *Alternative rejected:* constants only, with every endpoint building the full problem response by hand.
2. **New error codes (API_CONTRACTS §1.3):**
   - `405 method-not-allowed`
   - `bad-request` as the fallback for any other framework-produced 4xx.
3. **`traceId` format:** `traceId` is the 32-hex W3C trace ID, the same value as in the log scope and the `X-Correlation-Id` header.

## D-043 — N-3 bundle budget measured raw

**Status:** Approved (2026-12-14)

**Decision:** N-3's initial bundle budget is ≤ 500 KB **raw** (uncompressed). Previously it said "gzipped".

**Reasoning:** Angular budgets, the enforcement N-3 names, can only measure raw size. Raw is also the stricter reading: at B-002 the bundle was 196 KB raw, about 53 KB transferred.

## D-044 — B-006 decisions and Dependabot security updates

**Status:** Approved (2026-12-14) by the Product Owner, raised during #6 and #3.

**Decisions:**
1. **SharedKernel may reference EF Core (Relational) and `Microsoft.Data.SqlClient`** for the reusable outbox plumbing:
   - the mapping, the event writer, the commit-signal interceptor and the idempotent handler base.

   The dispatcher stays in the Host (ARCHITECTURE §2.5).
   - *Reasoning:* modules must use these and can't reference the Host. The EF surface is small and easy to move later.
   - *Alternative rejected:* a separate `SharedKernel.Persistence` project.
2. **Dead outbox events are kept** (DATABASE §7). After max attempts an event stays unprocessed and unpurged, for manual inspection and replay. Tooling is post-MVP.
3. **DATABASE §1 corrected:** outbox keys are the event's `uniqueidentifier`, not `bigint IDENTITY`. This matches §7.
4. **Dependabot security updates switched on** for the repository, alongside vulnerability alerts. Routine updates still skip major versions (#3). Security fix PRs are opened regardless.

## D-045 — B-005 / B-008 refinement decisions

**Status:** Approved (2026-12-15) by the Product Owner, at refinement of #5 and #8.

**Decisions:**
1. **Auth rate limits, per IP, configurable** (SECURITY §5):

   | Policy | Endpoints | Limit |
   |---|---|---|
   | `auth-login` | login | 10 per minute |
   | `auth-email` | register, resend verification, forgot password | 10 per 15 minutes |
   | `auth-token` | verify email, reset password, invitation lookup and accept | 20 per 15 minutes |

   - *Reasoning:* generous enough for an office behind one shared IP. Account lockout (5 failures) already protects individual accounts.
   - *Alternatives rejected:* stricter limits (5/min, 3 per hour), which would risk colleagues locking each other out; looser limits.
2. **Production refuses to start** if `ConnectionStrings:ServiceDesk` has `TrustServerCertificate=True`. Development and tests are unaffected.
   - *Alternative rejected:* only logging a warning.
3. **Colour check:** a small custom npm script, `check:colors`, run from `npm run lint`, enforces "no hex colours outside the token files" (DESIGN_SYSTEM §8).
   - *Alternative rejected:* stylelint, an extra dependency.

**Amendment (2026-12-15, after the B-005 security review and the B-008 build):**
4. **DB TLS guard extended.** The startup check also refuses `Encrypt` other than `Mandatory`/`Strict`, and it applies in **every non-Development environment**, not only Production.
   - *Reasoning:* `Encrypt=False` sends ticket data in clear text, which is worse than an unverified certificate. A public staging site needs the same protection.
5. **Sanitizer bypass exception.** One `bypassSecurityTrustHtml`, in `core/icons/icons.ts`, is allowed. It registers build-time Material Symbols SVG constants with `MatIconRegistry`, which accepts only `SafeHtml`. It is never used for runtime or user data. Any other bypass needs approval.
   - *Alternative rejected:* hand-written inline SVG components.
6. **Bundle budget is JS + CSS.** The N-3 / D-043 500 KB budget is what Angular measures and CI enforces. Fonts are reported separately. DESIGN_SYSTEM §2.1 is clarified to match.
7. **Critical-CSS inlining is off** in the Angular build. Its inline script conflicts with the CSP. Recorded in SECURITY §5.

## D-046 — Split B-010 (reference seeder and N-1 generator)

**Status:** Approved (2026-12-15) by the Product Owner, at the refinement of #10.

**Problem:** B-010 (M1) was meant to seed roles, priorities, the provider settings row and the first admin, and to generate the N-1 demo data. None of those tables exist in M1. They arrive with B-011 and B-017 (M2), the M3 ticketing stories and B-024.

**Decision:**
1. **B-010 (M1)** becomes the **reference-seeding framework**:
   - an `IReferenceSeeder` contract in SharedKernel;
   - an ordered, idempotent startup runner in the Host, with a SQL Server application lock, that fails startup on error;
   - `Seeding:Enabled`.
2. **Each schema story seeds its own reference data** through the framework:
   - roles and the first admin: B-011;
   - priorities and categories: the M3 schema;
   - the settings row: B-024.
3. **The N-1 demo and performance generator** becomes a new story, **B-065 (M3, #80)**. B-060 now depends on B-065 instead of B-010.

**Alternatives rejected:**
- Moving the whole of B-010 to M3, which leaves ad-hoc seeding in M2.
- Dropping the shared framework, which means inconsistent seeding and no protection against concurrent startup.

**Note:** `IFileStorage` (B-007) and `IReferenceSeeder` are abstractions in SharedKernel, within ARCHITECTURE §2.5. Neither needs a new package reference.

## D-047 — Sprint 2 refinement: auth emails, SMTP TLS, first admin

**Status:** Approved (2026-12-17) by the Product Owner, at the refinement of #11 and #13.

1. **Auth emails go through a direct contract.**
   - *Problem:* modules communicate through outbox events, and Notifications exposed no contract (ARCHITECTURE §2.2). But outbox rows are kept for 7 days, and invite tokens are live for 7 days. A raw token would sit in the database, which DATABASE §6 forbids.
   - *Decision:* Notifications exposes one narrow transactional auth-email contract, which Identity calls directly. The token appears only in the queued email body, which is nulled right after sending and after the final failure. Ticket emails still flow only through events.
   - *Alternatives rejected:*
     - events carrying a token ID, with Notifications calling back into Identity: a circular dependency and more moving parts;
     - events with immediate purge: the token still sits in the outbox until delivery, and in any dead rows.
   - Amends ARCHITECTURE §2.2 and DATABASE §6.
2. **SMTP TLS is required outside Development.** Startup fails unless SMTP uses `StartTls` or `SslOnConnect`. This matches the database rule in D-045.
   - *Alternative rejected:* a warning only.
   - Recorded in SECURITY §5.
3. **The first admin is seeded from secrets.**
   - *When:* only when no Admin exists.
   - *Inputs:* email and display name from configuration; the password only from environment variables or user-secrets. A password found in `appsettings*.json` fails startup.
   - *Checks:* the 12–128 rule. If nothing is configured, a warning is logged and the app starts.
   - *Never:* changes an existing user.
   - *Alternative rejected:* a one-time CLI command, which adds a CLI mode and a manual deployment step.
   - Recorded in SECURITY §5.

**Sequencing note (Tech Lead, 2026-12-17):** B-017 (#17) also builds the shared module-persistence plumbing: the DbContext setup, Development migrations at startup, the pending-model-changes CI check, and test databases with migrations. B-011 and B-013 start after it merges, so two builders don't write that plumbing twice.

## D-048 — Email queue details (B-013 review)

**Status:** Approved (2026-12-17) by the Product Owner, at the review of #13.

1. **A stored `ContainsSecret` flag.**
   - *Problem:* the sender must know that an email holds a one-time secret when it sends it, possibly after a restart. DATABASE §6 had no column for this.
   - *Decision:* add `ContainsSecret bit NOT NULL` to `EmailMessages`.
   - *Alternative rejected:* deriving it from `SourceEventId IS NULL`. The rule would be implicit, and wrong for any future non-secret email queued directly.
2. **Failed rows are wiped too.**
   - *Problem:* retention nulled bodies only on `Sent` rows, so permanently failed emails kept ticket content (personal data) forever.
   - *Decision:* the 30-day body wipe applies to `Sent` and `Failed` rows. The row stays as a delivery record.
   - *Alternative rejected:* keeping failed bodies for troubleshooting indefinitely.
3. **SMTP host and From are required outside Development.**
   - *Problem:* without them the app started and every email silently ended as `Failed`.
   - *Decision:* startup fails, like the TLS and database checks (D-045, D-047).
   - *Alternative rejected:* starting anyway.

Also clarified in DATABASE §6: `Attempts` counts every attempt, the successful one included.

## D-049 — Identity details (B-011 security review)

**Status:** Approved (2026-12-17) by the Product Owner, at the review of #11.

1. **Unknown-email audit entries use a keyed hash.**
   - *Problem:* a failed sign-in for an unknown email stored a plain SHA-256 of what was typed. If a user typed their password into the email field, anyone who can read the table could crack it offline.
   - *Decision:* store HMAC-SHA256 with a server secret kept outside the database. The key comes from environment variables or user-secrets, and is required outside Development; Development uses a fixed, non-secret key. Holders of the key can still check whether an address tried to sign in.
   - *Alternative rejected:* storing nothing for unknown emails, which loses the ability to spot repeated attempts against one address.
   - Amends DATABASE §2 and SECURITY §5.
2. **All valid email characters are allowed in usernames.**
   - *Problem:* the username is the email, and Identity's default username characters reject valid addresses such as `o'brien@example.com`.
   - *Decision:* allow every ASCII character valid in an email address's local part. Email format is still validated separately.
   - *Alternative rejected:* keeping the default and refusing rare addresses.
3. **The audit IP is nullable.**
   - *Problem:* events with no web request, such as seeders, have no IP.
   - *Decision:* `AuthAuditLog.IpAddress` is NULL for those events. Every sign-in attempt still records its IP.
   - *Alternative rejected:* a placeholder value such as `system`.
   - Amends DATABASE §2.

## D-050 — Where the Data Protection keys live

**Status:** Approved (2026-12-18) by the Product Owner, at the refinement of #12.

- *Problem:* the session cookie is encrypted with ASP.NET Core Data Protection keys, and no spec said where they are kept. The framework default is the user profile on Windows and memory on Linux containers. A restart or redeploy would then sign everyone out, and several instances couldn't share sessions.
- *Decision:* store the key ring in SQL Server through the first-party EF Core key store (`Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`, covered by D-019), in the table `identity.DataProtectionKeys`. It is backed up with the database. The keys aren't encrypted again at rest; the database is already the trust boundary, and encryption can be added in M5 hardening.
- *Alternatives rejected:*
  - a folder on the file system, which must be shared by every instance and backed up separately;
  - the framework default, which loses sessions on restart in production.
- Amends DATABASE §2 and SECURITY §1.

## D-051 — Staff accounts with no role

**Status:** Approved (2026-12-18) by the Product Owner, at the review of #12.

- *Problem:* a staff account can exist with no role, for example when an admin hasn't assigned Agent, Team Lead or Admin yet. No spec said what such a user sees after signing in.
- *Decision:* the sign-in succeeds and the user lands on a new screen, P-8 `/no-access`: "Your account doesn't have access to any area yet. Ask your administrator to assign a role." It has a Sign out button. The API still refuses every area endpoint for this user.
- *Alternative rejected:* refusing the sign-in with the generic error. Users couldn't tell that their password works and only the role is missing.
- Amends SCREENS §1 and §3.1. Also adds the `invalid-credentials` row to API_CONTRACTS §1.3, which §2 already used.

## D-052 — Server-side sessions; sign-out audited

**Status:** Approved (2026-12-18) by the Product Owner, at the review of #12.

1. **Sessions are stored on the server.**
   - *Problem:* with the default cookie, the encrypted cookie holds the whole session. Sign-out only deletes it from the browser, so a copy keeps working until it expires: up to 8 hours, or 14 days with "Remember me". OWASP ASVS V3.3.1 and the #12 acceptance criteria require sign-out to end the session on the server.
   - *Decision:* the cookie holds only a random session key, through an `ITicketStore`. The session lives in the new table `identity.Sessions`, keyed by the SHA-256 of that key, with the ticket encrypted by Data Protection.
     - Sign-out deletes the row.
     - Password change, role change and deactivation can end every session of a user.
     - Expired rows are deleted daily.
   - *Alternative rejected:* rotating the security stamp on sign-out. A copied cookie would still work for up to 5 minutes, and signing out on one device would sign the user out everywhere.
   - Amends DATABASE §2 and SECURITY §1.
2. **Sign-out is audited.** A new `Logout` event type in `AuthAuditLog`. Amends DATABASE §2 and SECURITY §3.

## D-053 — Absolute session lifetime

**Status:** Approved (2026-12-19) by the Product Owner, at the security review of #12.

- *Problem:* both session lengths slide with no upper limit, so a session that keeps being used, such as a "Remember me" session used every few days, never has to sign in again. A stolen copy of the cookie would live until sign-out. OWASP ASVS L1 V3.3.2 expects periodic re-authentication.
- *Decision:* every session ends at most **30 days after sign-in**, however active. The session's `CreatedAt` (DATABASE §2, `identity.Sessions`) is the reference.
- *Alternatives rejected:*
  - 14 days, which would make "Remember me" users sign in twice a month;
  - no maximum, which doesn't meet ASVS L1.
- Amends SECURITY §2.2.

## D-054 — Email verification details

**Status:** Approved (2026-12-19) by the Product Owner, at the refinement of #14.

1. **Verification links last 24 hours.**
   - *Problem:* no spec said how long a verification link stays valid. Reset links last 1 hour and invitations 7 days.
   - *Decision:* 24 hours. An expired link shows P-4's "link invalid" state with a way to resend.
   - *Alternative rejected:* 7 days, which leaves a forwarded or leaked email usable for a week.
   - Amends SECURITY §2.2.
2. **The password is set on the emailed link, not at registration.**
   - *Problem:* if registration stores a password before the address is proven, someone else can register your address with a password they know. The B-014 security reviews showed this twice:
     - keeping the first registration's password lets an attacker who registers first sign in once the real owner verifies;
     - the next attempt, letting the newest registration replace the password, still let an attacker who keeps re-registering get their password confirmed when the owner clicked the newest link. It also let them silently kill the owner's links once the D-055 cap was full.
   - *Decision:*
     - **P-2 "Create account" asks only for name and email.** No password is stored at registration.
     - **The emailed link opens a "Set your password" page (P-4).** Setting the password there proves control of the inbox, then saves the password, confirms the email and rotates the security stamp in one atomic step, which also ends every other link.
     - **Re-registering an unverified, active email sends a fresh link.** The display name becomes the newest one; it isn't a credential and isn't echoed in emails (D-055). Nothing else changes, and earlier links stay valid until they expire.
     - **A verified or deactivated account** gets `AccountAlreadyExists` and is not changed.
     - Every path returns the same `202`, and registration does no password hashing on any path.
   - *Why:* only the person who controls the inbox ever chooses the password, so pre-registering someone's address gains an attacker nothing beyond a nuisance email.
   - *Alternatives rejected:*
     - keeping the first password;
     - the newest registration replacing the password;
     - re-typing the password on the verify page (friction for every user, and a confusing failure for a victim);
     - accepting the residual risk.
   - Amends SCREENS P-2/P-4, API §2 (`register`, `verify-email`) and WORKFLOWS §5.

## D-055 — Limits on self-service auth emails

**Status:** Approved (2026-12-19) by the Product Owner, from the B-014 security review (S2).

**Problem:** the D-045 rate limits are per IP. Someone with many IP addresses could flood one person's inbox with verification or "account already exists" emails. A new account's verification email also greeted the recipient with the display name the registrant typed, so up to 100 characters of attacker-chosen text could reach a stranger from ServiceDesk's real address.

**Decision:**
1. **A cap per recipient:** at most **3 self-service auth emails per address per rolling hour**. Self-service means emails a visitor can trigger without signing in: `VerifyEmail`, `AccountAlreadyExists`, and `PasswordReset` from B-015. Invitations are sent by admins and are not capped. Emails over the cap are silently not queued. The API response doesn't change (always `202`), so the cap reveals nothing. The count comes from the stored email queue, so it holds across restarts.
2. **No typed display name in `VerifyEmail`:** the email greets with a neutral "Hi," instead. `AccountAlreadyExists` still doesn't use the typed name (it never did).

**Alternatives rejected:** a cap without dropping the name (still a phishing relay); deferring both to M5.

**Impact:** an addendum to D-045 (SECURITY §2.3) and to WORKFLOWS §5.

**Deferred, same review (S3):** removing accounts that are never verified. Under D-054 the password is set only on the emailed link, so a squatted address doesn't block its real owner, and rate limits cap the growth. Tracked in #77.

