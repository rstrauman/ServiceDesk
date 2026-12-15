# Product Requirements

Status legend: **Approved** · **Draft** · **TBD**. Decisions referenced by ID from `docs/DECISIONS.md`.

## 1. MVP scope — Approved (D-006)

### 1.1 In MVP

| Area | Scope |
|---|---|
| Ticket management | Create, auto-numbered IDs, view, edit, assign (agent + team), categorize, prioritize, status tracking, search/filter, history, ownership transfer |
| Communication | Public comments, private internal notes, system-generated events — strictly separated; requesters never see internal notes |
| Attachments | Files/screenshots on tickets and comments; size limit and file-type allowlist (values in N-8) |
| Email notifications (lite) | Transactional only: account/password emails, "agent replied", "ticket resolved", and to staff "requester replied" (assignee only). Full matrix: WORKFLOWS §5 (D-038). Dev uses a local mail catcher (Mailpit) |
| Incidents (core) | Create master incident, link/unlink tickets, post updates propagated to linked tickets, resolve; linked tickets keep their own lifecycle |
| Duplicates | "Mark as duplicate of #N" — closes the ticket with a link to the original |
| Auto-close | Resolved tickets close automatically after a configurable N days |
| Dashboards | Small, focused set per role (requester, agent, team lead, admin) |
| Branding (lite) | Provider name, logo, primary color |
| Configuration | Categories, priorities, teams, organizations, provider settings |

### 1.2 Phase 1.1 (immediately post-MVP)

- **SLAs** — response/resolution targets, business hours, pause rules. *MVP data model must not preclude this.*
- **Trend charts & reporting** beyond simple counts.

### 1.3 Deferred / post-MVP

In-app notification center · full ticket merging · real-time updates (SignalR) · knowledge base · CSAT surveys · email-to-ticket ingestion · canned responses · organization-contact role (D-003).

## 2. Organizations & requesters — Approved (D-001, D-002, D-005)

- One deployment = one support provider. Staff (Agent, Team Lead, Admin) belong to the provider and its teams.
- Requester organizations have a type: `Internal` (departments) or `External` (customer companies).
- External requesters may be individual consumers with no organization.
- Requesters see only their own tickets.

## 3. Roles & permissions — Approved (D-007 – D-010)

→ `docs/product/ROLES_PERMISSIONS.md`

## 4. Ticket lifecycle & business rules — Approved (D-011, D-012)

→ `docs/product/WORKFLOWS.md`

## 5. Authentication & accounts — Approved (D-013 – D-016)

→ `docs/technical/SECURITY.md` §1–§3

## 6. Non-functional requirements — Approved (D-017, D-018)

| ID | Area | Requirement |
|---|---|---|
| N-1 | Reference data volume | Design and test against 100k tickets, ~1M comments, 200 staff, 10k requesters (generated seed data) |
| N-2 | API latency | p95 < 300 ms for ticket list/detail at N-1 volume; search p95 < 500 ms |
| N-3 | Frontend performance | LCP < 2.5 s on broadband; route transitions < 200 ms perceived (skeleton states); initial bundle budget ≤ 500 KB **raw** (enforced via Angular budgets, which measure uncompressed size; D-043) |
| N-4 | Lists | Server-side filtering, sorting, pagination; default page size 25, max 100 |
| N-5 | Search | Ticket-number match + SQL Server Full-Text Search on title & description; comment search deferred |
| N-6 | Accessibility | WCAG 2.2 AA; full keyboard operability; automated a11y checks in CI |
| N-7 | Browsers & responsive | Last 2 versions of Chrome, Edge, Firefox, Safari; 360 px – 1920 px+; requester portal mobile-first; agent workspace desktop-first, usable on tablet/phone |
| N-8 | Attachments | 10 MB/file, 5 files/upload, 50 MB/ticket. Allowlist: png, jpg, gif, webp, pdf, txt, log, csv, docx, xlsx. Blocked: svg, html, zip and all others. Stored outside webroot; served only via authorized endpoint with `Content-Disposition: attachment` |
| N-9 | Retention | No hard delete of tickets in MVP; users deactivated (D-015); audit log retained ≥ 1 year |
| N-10 | Concurrency | Optimistic concurrency on tickets; conflicting update returns 409 and UI prompts refresh |
| N-11 | Observability | Structured logging with correlation IDs; health-check endpoint; RFC 9457 Problem Details for all API errors |
| N-12 | Security baseline | OWASP ASVS Level 1; rate limiting on login/registration/reset; security headers incl. CSP and HSTS; automated dependency vulnerability alerts; no secrets in the repository |
| N-13 | Localization & time | English only; timestamps stored in UTC, displayed in the user's local time zone |
| N-14 | Backup & recovery | Documented approach: daily full DB backup + attachment storage backup. No formal uptime SLA (portfolio deployment) |

### Known gaps (accepted, D-018)

- Personal-data anonymization/erasure on request (GDPR-style) — post-MVP.
- Malware scanning of uploaded attachments — post-MVP; mitigated by type allowlist, size limits, forced download.
