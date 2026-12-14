# Project Status

**Last updated:** 2026-12-13
**Phase:** 3 — Planning; steps 1–8 complete, step 9 next (development NOT authorized)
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
9. **AI workflow, agent definitions, GitHub templates, backlog** ← next
10. Readiness audit → request development authorization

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
3. Carried in: ticket text is plain text (A-1); immutable comments and description (A-2, A-4).
4. ✅ Private clickable mockup (D-028): https://claude.ai/artifact/Pih2NNW9vBXJAiyVpDCk3H. Covers the agent workspace split view (light/dark), the portal home and a ticket on a phone, and admin branding with the contrast gate. **Approved by owner 2026-12-13.**

## Next up (step 9 — start in a fresh session)

1. `docs/process/AI_WORKFLOW.md`: delegation rules, branch strategy, review gates, agent report format.
2. `.claude/agents/` specialist agent definitions (planning artifacts only, no implementation).
3. GitHub: issue/PR templates. Also fix the git upstream: `main` still tracks a missing `origin/main` (left over from the repo move); set up a new GitHub remote or unset it.
4. Backlog: MVP epics and stories derived from the approved docs.
5. Decide the balance of owner hands-on learning vs agent-implemented work (see Known risks).

## Step 7 — completed 2026-12-13

1. ~~Verify and recommend version set~~ — ✅ `ARCHITECTURE.md` §1 (D-019, D-020).
2. ~~Architecture~~ ✅ `ARCHITECTURE.md` §2–§3 (D-021 module projects, D-022 hosting/runtime). Deployment target deferred under a zero-cost constraint (D-023).
3. ~~Database~~ ✅ `DATABASE.md` (D-024). D-020 amended (Express), D-021 amended (categories/priorities → Ticketing), D-025 routing, D-026 default priority.
4. ~~API contracts~~ ✅ `API_CONTRACTS.md` (D-027).
5. ~~Carried items~~ ✅ SameSite=Strict and the starting CSP are now in SECURITY.md. Deployment target deferred (D-023).

## Open questions

- Local environment ready (2026-12-13): Node 26.15.0 LTS; SQL Server 2025 Express `.\SQLEXPRESS` 17.0.1000.7 with Full-Text Search ✅.

## Housekeeping

- Old OneDrive copy deleted; only an empty folder may remain at `C:\Users\riley\OneDrive\Desktop\Projects\ServiceDeskMaster` (was locked by the previous session) — safe to delete.
- Initial planning docs committed (`4870546`).

## Known risks

- Zero-cost constraint (D-023): free hosting tiers sleep when idle and have CPU, storage and email quotas. The design tolerates this, but a public demo may be slow on first load.

- Internal + external scope multiplies visibility rules and portal edge cases.
- Incidents add roughly a sprint of work to MVP.
- Accepted gaps (D-018): GDPR erasure, attachment malware scanning.
- Balance owner hands-on learning vs. agent-implemented work (decide before step 9).

## Blockers

None.
