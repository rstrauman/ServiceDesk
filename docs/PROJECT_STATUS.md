# Project Status

**Last updated:** 2026-12-14
**Phase:** 4 — Development (authorized 2026-12-14, D-041). Sprint 1 = M1 Foundation, 5 of 10 merged.
**Sprint:** n/a

## Planning roadmap

1. ~~Organization model~~ ✅ (D-001 – D-005)
2. ~~MVP scope cut~~ ✅ (D-006)
3. ~~Roles & permissions matrix~~ ✅ (D-007 – D-010)
4. ~~Ticket lifecycle & business rules~~ ✅ (D-011, D-012)
5. ~~Authentication & account model~~ ✅ (D-013 – D-016)
6. ~~Non-functional requirements~~ ✅ (D-017, D-018)
7. ~~Technical design: versions → architecture → database → API contracts~~ ✅ (D-019 – D-027)
8. ~~UI/UX: navigation, screens, design system~~ ✅ (D-028 – D-030, mockup approved)
9. ~~AI workflow, agent definitions, GitHub templates, backlog~~ ✅ (D-031 – D-036; GitHub repo, issues and board set up)
10. ~~Readiness audit~~ ✅ `docs/process/READINESS_AUDIT.md` (2026-12-14) → development authorized (D-041) ✅

## Completed

- Phase 1 onboarding & assessment.
- Phase 2 product discovery — all product requirements approved:
  - `docs/product/REQUIREMENTS.md` (scope, org model, NFRs)
  - `docs/product/ROLES_PERMISSIONS.md` (roles, visibility, matrix)
  - `docs/product/WORKFLOWS.md` (ticket lifecycle, incidents)
  - `docs/technical/SECURITY.md` (authentication, accounts, data protection, controls)
- Repo moved to `C:\dev\ServiceDeskMaster` with desktop shortcut (D-004).
- Phase 3 technical design: `ARCHITECTURE.md`, `DATABASE.md`, `API_CONTRACTS.md`, SECURITY updates (D-019 – D-027).

## Step 8 — completed 2026-12-13

1. ✅ `docs/design/SCREENS.md` (D-029) — navigation per area (portal / workspace / admin), screen inventory mapped to API_CONTRACTS endpoints, states (loading, empty, error, conflict 409), responsive rules (N-7).
2. ✅ `docs/design/DESIGN_SYSTEM.md` (D-030) — tokens (incl. branding primary color), Angular Material theming, components, accessibility patterns (N-6, WCAG 2.2 AA).
3. Carried in: ticket text is plain text (AS-1); immutable comments and description (AS-2, AS-4).
4. ✅ Private clickable mockup (D-028): https://claude.ai/artifact/Pih2NNW9vBXJAiyVpDCk3H. Covers the agent workspace split view (light/dark), the portal home and a ticket on a phone, and admin branding with the contrast gate. **Approved by owner 2026-12-13.**

## Sprint 1 — M1 Foundation (started 2026-12-14)

**Progress: 5 of 10 merged.** Board: https://github.com/users/rstrauman/projects/1

| Story | Status | PR |
|---|---|---|
| B-001 Backend scaffold | ✅ Merged | #66 |
| B-002 Angular workspace | ✅ Merged | #67 |
| B-003 CI (4 required checks) | ✅ Merged | #74 |
| B-004 Cross-cutting HTTP | ✅ Merged | #71 |
| B-006 Integration-event outbox | ✅ Merged | #73 |
| B-005 Security headers, cookies, antiforgery, rate limiting | Backlog: needs acceptance criteria | — |
| B-007 File storage | Backlog: needs acceptance criteria | — |
| B-008 Design tokens, theme, shells | Backlog: needs acceptance criteria | — |
| B-009 Shared UI batch 1 | Backlog: needs acceptance criteria (after B-008) | — |
| B-010 Seeder and demo data | Backlog: needs acceptance criteria | — |

**Decisions this sprint:**
- D-041: development authorized.
- D-042: SharedKernel HTTP vocabulary, `method-not-allowed`/`bad-request`, 32-hex `traceId`.
- D-043: N-3 budget measured raw.
- D-044: SharedKernel outbox plumbing, dead events kept, Dependabot security updates on.
- `@angular-eslint` pre-approved (D-039 amendment).

**Repo state:**
- `main` requires PRs plus the `backend`, `backend-integration`, `frontend` and `security` checks, with branches up to date. Admins are included.
- Dependabot: weekly NuGet, npm and Actions updates, majors skipped; security updates on.
- Test DB fixture: `tests/ServiceDesk.IntegrationTests/Sql/SqlServerTestDatabase.cs`. It creates `sd_test_*` databases only.

**Next session — start here:**
1. Refine **B-005** to Ready. Include the 6 carried-over security items in the #5 comment. The most important: auth must not block the anonymous SPA shell.
2. Refine **B-008** to Ready. It's frontend only, so it can run in parallel with B-005.
3. Then B-007 (`security` label) and B-010; B-009 after B-008.

**Follow-ups noted, not yet scheduled:**
- In `ServiceDesk.*` code, a bare `Directory` resolves to the module namespace. Write `System.IO.Directory` in full.
- Build-time OpenAPI export boots `Program.cs`. Modules that do startup I/O need a guard (from B-011 on).
- There is no Angular not-found route yet (a later UI story).
- First module that adopts the outbox: add a check that `[IntegrationEvent]` names are unique.

## Hosting thoughts (2026-12-14) — still deferred to M5 (D-023)

- Options and catches are noted in ARCHITECTURE §3.7.
- Current lean: Azure F1 + Azure SQL free offer, plus repo/README/demo video in any case.
- ✅ Quiet-when-idle background jobs approved (D-040, ARCHITECTURE §3.2).

## Step 10 — readiness audit (2026-12-14)

- Verdict: **Ready**. See `docs/process/READINESS_AUDIT.md`.
- Fixed during the audit: D-021 index status, stale V-7, TBD references, and the assumption/admin-screen ID clash (assumptions are now **AS-1 – AS-9**).
- Decided: R-1 Identity owns the user profile (D-021 amendment 2). R-2 any staff write accepts a New ticket (D-011 refinement 2). R-3 staff `RequesterReplied` email plus notification matrix (D-038, WORKFLOWS §5). R-4 TESTING.md (D-037) and the dependency short-list (D-039).
- GitHub issues #11, #17, #25, #38 and #53 updated to match.
- **On authorization:**
  1. Log the decision.
  2. Set the CLAUDE.md phase.
  3. Enable "Enforce for admins" on `main`.
  4. Refine B-001 – B-003 to Ready.
  5. Start Sprint 1 (M1).

## Step 9 — completed 2026-12-14

1. ✅ `docs/process/AI_WORKFLOW.md` (D-035). Decisions taken: D-031 agents build / owner reviews, D-032 repo `rstrauman/ServiceDesk` with the `rstrauman` account, D-033 backlog in Issues + Projects, D-034 branch + PR per story.
2. ✅ `.claude/agents/`: backend-dev, frontend-dev, test-engineer, security-reviewer, a11y-ux-reviewer (D-035).
3. ✅ `.github/` issue forms and PR template (D-035). GitHub CLI signed in as `rstrauman` (admin), git uses it via `gh auth setup-git`.
4. ✅ `docs/BACKLOG.md` (D-036): 64 items, 5 milestones, imported as GitHub Issues #1–#64 (B-number = issue number) with labels and milestones.
5. ✅ GitHub: `main` pushed to `rstrauman/ServiceDesk`; squash-only merges; branch protection applied (AI_WORKFLOW §10).
6. ✅ Project board **ServiceDesk MVP** (https://github.com/users/rstrauman/projects/1, private, linked to the repo): columns Backlog → Ready → In progress → In review → Done; all 64 issues in Backlog.
7. Then: step 10, the readiness audit. At authorization, switch on "enforce for admins" and add required status checks (B-003).
- ~~Hands-on vs agent balance~~ ✅ D-031.

## Step 7 — completed 2026-12-13

1. ~~Verify and recommend version set~~ — ✅ `ARCHITECTURE.md` §1 (D-019, D-020).
2. ~~Architecture~~ ✅ `ARCHITECTURE.md` §2–§3 (D-021 module projects, D-022 hosting/runtime). Deployment target deferred under a zero-cost constraint (D-023).
3. ~~Database~~ ✅ `DATABASE.md` (D-024). D-020 amended (Express), D-021 amended (categories/priorities → Ticketing), D-025 routing, D-026 default priority.
4. ~~API contracts~~ ✅ `API_CONTRACTS.md` (D-027).
5. ~~Carried items~~ ✅ SameSite=Strict and the starting CSP are now in SECURITY.md. Deployment target deferred (D-023).

## Open questions

- Local environment ready (2026-12-13): Node 26.15.0 LTS; SQL Server 2025 Express `.\SQLEXPRESS` 17.0.1000.7 with Full-Text Search ✅.

## Housekeeping

- Initial planning docs committed (`4870546`).

## Known risks

- Zero-cost constraint (D-023): free hosting tiers sleep when idle and have CPU, storage and email quotas. The design tolerates this, but a public demo may be slow on first load.

- Internal + external scope multiplies visibility rules and portal edge cases.
- Incidents add roughly a sprint of work to MVP.
- Accepted gaps (D-018): GDPR erasure, attachment malware scanning.

## Blockers

None.
