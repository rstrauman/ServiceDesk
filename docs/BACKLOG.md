# MVP Backlog (draft)

**Status:** Approved (D-036), 2026-12-14. **Imported to GitHub Issues #1–#64 on 2026-12-14** (issue number = B-number, e.g. B-027 = #27), with labels and milestones M1–M5. GitHub Issues is now the source of truth; this file is a frozen snapshot.

**After approval:** these items are created as GitHub Issues on a GitHub Project board (D-033). GitHub then becomes the source of truth, and this file is archived.

**Scope:** the MVP only (D-006). Phase 1.1 items (SLAs, reporting) are listed at the end and not broken down.

**How to read this:**
- **Size:** S ≈ ≤ 1 day of agent work plus review; M ≈ 2–3 days. Nothing is L (D-034 / AI_WORKFLOW §7.1).
- **Acceptance criteria:** each item lists its scope and spec references. Full, testable criteria are written when the item is refined to **Ready** (AI_WORKFLOW §7.1), before any agent starts.
- **Labels:** follow AI_WORKFLOW §13. `sec` = `security` and `ui` = `ui`; each triggers a reviewer agent.

---

## Milestones

| Milestone | Goal | Items |
|---|---|---|
| **M1 Foundation** | Solution and CI skeleton, cross-cutting plumbing, design tokens. Nothing user-visible beyond the shells. | B-001 – B-010 |
| **M2 Accounts & configuration** | Sign-in, invitations, admin of users, teams, organizations, categories, priorities and branding | B-011 – B-026 |
| **M3 Ticketing core** | Full requester and agent ticket lifecycle, attachments, search, auto-close | B-027 – B-047 |
| **M4 Incidents & notifications** | Incidents with fan-out, transactional email | B-048 – B-054 |
| **M5 Dashboards & hardening** | Dashboards, test suites, performance, E2E/a11y, release docs | B-055 – B-064 |

These five milestones map onto the targeted 5–7 sprints (D-006). M3 is the largest and may take two sprints.

---

## M1 — Foundation

| ID | Item | Size | Labels | Specs | Depends |
|---|---|---|---|---|---|
| B-001 | Scaffold backend solution: `.slnx`, `global.json`, `Directory.Build.props` and `Directory.Packages.props`, Host, SharedKernel, five module projects, test projects, architecture tests enforcing module boundaries, `.github/dependabot.yml` | M | mod:infra | ARCH §1.3, §2.1–§2.7; AI_WORKFLOW §8 | — |
| B-002 | Scaffold Angular 22 workspace: three lazy areas plus `core/` and `shared/`, dev proxy, bundle budgets, OpenAPI export and generated-client pipeline with staleness check | M | mod:web | ARCH §2.6, §3.1; N-3 | B-001 |
| B-003 | CI workflows: `backend`, `backend-integration` (SQL Server 2025 + FTS image), `frontend`, `security`. Branch protection rules applied. | M | mod:infra | AI_WORKFLOW §8, §10; D-020 | B-001, B-002 |
| B-004 | Cross-cutting HTTP: Problem Details with codes, correlation ID, JSON logging, health checks, `no-store`, request size limits | M | mod:infra, sec | API §1.1, §1.3; ARCH §3.5; N-11 | B-001 |
| B-005 | Security headers and CSP, cookie and antiforgery baseline (`SameSite=Strict`, XSRF cookie/header), rate-limiter policies | M | mod:infra, sec | SECURITY §1, §5; API §1.2 | B-004 |
| B-006 | Integration-event outbox: SharedKernel abstraction, per-module outbox table pattern, dispatcher `BackgroundService`, idempotent handler base | M | mod:infra | ARCH §3.2–§3.3; DB §7 | B-001 |
| B-007 | `IFileStorage` and local filesystem implementation: allowlist and signature validation, size limits, safe download helper | M | mod:infra, sec | ARCH §3.4; N-8; API §1.6 | B-001 |
| B-008 | Design tokens (light/dark), self-hosted fonts, Material M3 theme mapping, theme toggle, three shells with responsive nav | M | mod:web, ui | DS §2–§3; SCREENS §2, §6 | B-002 |
| B-009 | Shared UI batch 1: `sd-page-header`, `sd-status-chip`, `sd-priority-badge`, `sd-ticket-number`, `sd-empty-state`, `sd-skeleton`, `sd-problem-banner`, `sd-confirm-dialog` | M | mod:web, ui | DS §4–§6; SCREENS §5 | B-008 |
| B-010 | Reference-seeding framework: idempotent, ordered startup seeders with an app lock. Each schema story adds its own seed data. The N-1 generator moved to B-065 (D-046). | M | mod:infra | DB §10 | B-001 |

## M2 — Accounts & configuration

| ID | Item | Size | Labels | Specs | Depends |
|---|---|---|---|---|---|
| B-011 | Identity schema: Identity tables with `Guid` keys, user profile extensions, invitations, auth audit log, migrations, Identity contracts (batch name lookup, org of a user) | M | mod:identity, sec | DB §2 | B-001 |
| B-012 | Sign in/out and `/api/auth/me`: cookie session, lockout, generic failure, XSRF reissue, audit events, P-1 sign-in screen, route guards and `returnUrl` | M | mod:identity, mod:web, sec, ui | API §2; SECURITY §1–§3; SCREENS §1, P-1 | B-005, B-011, B-009 |
| B-013 | Email queue and SMTP sender (MailKit), Mailpit for dev, retries, body-retention job | M | mod:notifications | DB §6; ARCH §3.2 | B-006 |
| B-014 | Consumer registration and email verification (enumeration-safe, "already exists" email), P-2 – P-4 | M | mod:identity, sec, ui | API §2; SECURITY §2.1; SCREENS P-2 – P-4 | B-012, B-013 |
| B-015 | Forgot and reset password (1-h single-use token, other sessions invalidated), P-5 | S | mod:identity, sec, ui | API §2; SECURITY §2.2 | B-012, B-013 |
| B-016 | Change password (R-5 / W-10 account page, theme preference) | S | mod:identity, ui | API §2; SCREENS R-5 | B-012 |
| B-017 | Directory schema: organizations, teams, memberships, migrations, Directory contracts (team IDs for a user; team and organization lookups) | M | mod:directory | DB §3; ARCH §2.2 | B-001 |
| B-018 | Admin: organizations (API + A-4) | S | mod:directory, ui | API §9; SCREENS A-4 | B-017, B-012 |
| B-019 | Admin: teams and members, lead toggle, deactivate guard (API + A-5) | M | mod:directory, ui | API §9; SCREENS A-5 | B-017, B-012 |
| B-020 | Admin: invitations (create, list, resend, revoke, with email) and P-6 accept-invite page | M | mod:identity, sec, ui | API §2, §9; SECURITY §2.1; SCREENS A-3, P-6 | B-013, B-018 |
| B-021 | Admin: users list and detail, roles, organization, deactivate/reactivate, self-lockout guard, session invalidation (A-2) | M | mod:identity, sec, ui | API §9; D-009; SECURITY §2.2 | B-020, B-019 |
| B-022 | Admin: auth audit log screen (A-9) | S | mod:identity, ui | API §9; SECURITY §3 | B-012 |
| B-023 | Ticketing reference data: categories (default team, D-025) and priorities (default, D-026), schema and admin (API + A-6, A-7) | M | mod:ticketing, ui | DB §4.1–§4.2; API §9 | B-019 |
| B-024 | Provider settings and branding: settings API, logo upload, contrast gate (client and server), public branding endpoint, live preview (A-8), branding applied at bootstrap | M | mod:config, sec, ui | DB §5; API §3, §9; DS §3.3 | B-007, B-008 |
| B-025 | Staff lookups API (teams, members, categories, priorities, requester search) | S | mod:directory, mod:ticketing | API §8 | B-019, B-023 |
| B-026 | Admin dashboard (A-1): configuration and user metrics only (D-008) | S | mod:identity, ui | API §7; SCREENS A-1 | B-021 |

## M3 — Ticketing core

| ID | Item | Size | Labels | Specs | Depends |
|---|---|---|---|---|---|
| B-027 | Ticket domain model and schema: `Tickets`, number sequence, CHECK constraints, `TicketEvents`, `Comments`, `Attachments` tables, rowversion, indexes | M | mod:ticketing | DB §4.3 – §4.6; WORKFLOWS §1 | B-023 |
| B-028 | `VisibleTo(user)` filter and staff ticket list API: filters, sort, paging, name batch lookups | M | mod:ticketing, sec | API §5.1; ROLES §2, §5; N-2, N-4 | B-027, B-017 |
| B-029 | Requester: create ticket (routing D-025, default priority D-026, follow-up option) API + R-3 | M | mod:ticketing, ui | API §4; DB §8; SCREENS R-3 | B-027, B-016 |
| B-030 | Requester: my tickets list and detail and timeline (requester projection) API + R-2, R-4 (read parts) | M | mod:ticketing, sec, ui | API §4; C-1; DS §6 | B-029 |
| B-031 | Requester: comment, reopen, withdraw, and auto-reopen on reply (L-2, L-3, L-6), R-4 actions | M | mod:ticketing, ui | WORKFLOWS L-2, L-3, L-6; API §4 | B-030 |
| B-032 | Workspace split view: queue screen (W-3) with filter bar, URL state, polling, `j`/`k` | M | mod:web, ui | SCREENS §3.3, §5 – §7 | B-028, B-009 |
| B-033 | Staff ticket detail and timeline (W-4/W-5): properties panel, read-only first | M | mod:ticketing, ui | API §5.1; SCREENS §4 | B-032 |
| B-034 | Staff comments: public reply and internal note composer, `FirstResponseAt` | M | mod:ticketing, sec, ui | API §5.2; SCREENS §4; V-5 | B-033 |
| B-035 | Accept and assign/unassign (L-1, L-8, matrix rules) | S | mod:ticketing | API §5.2; WORKFLOWS L-1, L-8 | B-033 |
| B-036 | Status changes, resolve, reopen and close (staff), with the allowed-transition menu | M | mod:ticketing, ui | WORKFLOWS §1 – §2; API §5.2 | B-035 |
| B-037 | Transfer to another team with required reason (L-9) | S | mod:ticketing, ui | WORKFLOWS L-9; API §5.2 | B-035 |
| B-038 | Edit title, category, priority and urgency (AS-4) | S | mod:ticketing, ui | API §5.2 (PATCH) | B-033 |
| B-039 | Mark as duplicate (L-7) with ticket search dialog | S | mod:ticketing, ui | WORKFLOWS L-7; API §5.2 | B-036 |
| B-040 | Staff create ticket on behalf (W-6) | S | mod:ticketing, ui | API §5.2; SCREENS W-6 | B-025, B-029 |
| B-041 | Follow-up tickets from Closed (L-5), staff and requester entry points | S | mod:ticketing | WORKFLOWS L-5 | B-029, B-036 |
| B-042 | Attachments on create and comments: upload limits (N-8), visibility copying, download endpoint | M | mod:ticketing, sec, ui | DB §4.6; API §1.6, §5.3 | B-007, B-034 |
| B-043 | Search: number jump and Full-Text Search on title and description, global search box | M | mod:ticketing | N-5; DB §4.3; SCREENS §2 | B-028 |
| B-044 | Auto-close job (L-4), catch-up safe | S | mod:ticketing | WORKFLOWS L-4; ARCH §3.2; D-023 | B-036, B-006 |
| B-045 | Concurrency conflict handling end to end (409 banner keeps the draft) | S | mod:ticketing, ui | N-10; API §1.5; SCREENS §5 | B-036 |
| B-046 | Staff "My requests" (V-6, W-9) | S | mod:web, ui | ROLES V-6; SCREENS W-9 | B-030 |
| B-047 | Ticket integration events (`TicketCommentAdded`, `TicketResolved`, status changes) published to the outbox | S | mod:ticketing | ARCH §3.3 | B-006, B-036 |
| B-065 | N-1 demo and performance data generator (dev-only, `SqlBulkCopy`). Split from B-010 (D-046). | M | mod:infra | DB §10; N-1 | B-010, B-011, B-017, B-029 |

## M4 — Incidents & notifications

| ID | Item | Size | Labels | Specs | Depends |
|---|---|---|---|---|---|
| B-048 | Incident schema, create, edit, list and detail, status changes (I-4), W-7/W-8 (read and edit) | M | mod:ticketing, ui | DB §4.7; API §6; WORKFLOWS I-4, I-5 | B-027 |
| B-049 | Link and unlink tickets (I-1), incident banner on tickets (staff and requester), visible-ticket list with `hiddenCount` | M | mod:ticketing, sec, ui | API §6; WORKFLOWS I-1 | B-048, B-033 |
| B-050 | Post incident update with public fan-out to linked non-Closed tickets (I-2), with a requester-visible warning | M | mod:ticketing, ui | WORKFLOWS I-2; API §6 | B-049, B-034 |
| B-051 | Resolve incident (Team Lead) with bulk-resolve, in one transaction (I-3) | S | mod:ticketing, sec | WORKFLOWS I-3; DB §4.7 | B-050, B-036 |
| B-052 | Account emails: verification, reset, invite, "account already exists" (templates; live-token bodies nulled after send) | S | mod:notifications, sec | DB §6; SECURITY §2 | B-013 |
| B-053 | Ticket emails: "agent replied", "ticket resolved", incident update fan-out, and staff "requester replied" to the assignee (idempotent handlers; matrix WORKFLOWS §5) | S | mod:notifications | REQ §1.1; WORKFLOWS §5; ARCH §3.3 | B-047, B-013 |
| B-054 | Email-link E2E checks under `SameSite=Strict` (verify, reset, invite, view ticket) | S | mod:web, sec | SECURITY §1; ARCH §3.6 | B-052, B-053 |

## M5 — Dashboards & hardening

| ID | Item | Size | Labels | Specs | Depends |
|---|---|---|---|---|---|
| B-055 | Requester dashboard (R-1) | S | mod:ticketing, ui | API §4, §7; SCREENS R-1 | B-030 |
| B-056 | Agent dashboard (W-1) | S | mod:ticketing, ui | API §7; SCREENS W-1 | B-036 |
| B-057 | Team Lead dashboard (W-2) | M | mod:ticketing, ui | API §7; SCREENS W-2 | B-056, B-049 |
| B-058 | Authorization matrix test suite (every role × endpoint, allowed and denied) | M | test, sec | ROLES §2 – §5 | M3 done |
| B-059 | Lifecycle rules test suite (L-1 – L-10, I-1 – I-5) | M | test | WORKFLOWS | M4 done |
| B-060 | Performance check at N-1 volume (N-2 targets), query-plan fixes | M | test | N-1, N-2; DB §4.3 | B-065, B-043 |
| B-061 | E2E smoke plus axe checks in CI (`e2e-a11y` job), manual keyboard and screen-reader pass | M | mod:web, ui | N-6; DS §7; AI_WORKFLOW §8 | M3 done |
| B-062 | Keyboard shortcuts with off switch, focus management audit (SCREENS §7) | S | mod:web, ui | SCREENS §7 | B-032 |
| B-063 | Backup and restore runbook (N-14), deployment-neutral | S | type:chore | N-14; DB §10 | — |
| B-064 | Portfolio README: overview, architecture diagram, local setup (Express + FTS, Node 26), screenshots, decision highlights | S | type:chore | All | M4 done |

---

## Phase 1.1 (not broken down yet)

- SLAs: policies per priority, business hours, pause rules, breach indicators and escalation (D-006; DB §9 hooks).
- Staff MFA (D-016).
- Trend charts and reporting.

## Totals

64 items: 25 S, 39 M. 19 carry `sec` (≈ 30 %) and 36 carry `ui` (≈ 56 %).
