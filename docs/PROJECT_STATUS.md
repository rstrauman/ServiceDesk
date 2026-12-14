# Project Status

**Last updated:** 2026-12-13
**Phase:** 3 — Technical design complete; next UI/UX (Planning — development NOT authorized)
**Sprint:** n/a

## Planning roadmap

1. ~~Organization model~~ ✅ (D-001 – D-005)
2. ~~MVP scope cut~~ ✅ (D-006)
3. ~~Roles & permissions matrix~~ ✅ (D-007 – D-010)
4. ~~Ticket lifecycle & business rules~~ ✅ (D-011, D-012)
5. ~~Authentication & account model~~ ✅ (D-013 – D-016)
6. ~~Non-functional requirements~~ ✅ (D-017, D-018)
7. ~~Technical design: versions → architecture → database → API contracts~~ ✅ (D-019 – D-027)
8. **UI/UX: navigation, screens, design system** ← next
9. AI workflow, agent definitions, GitHub templates, backlog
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

## Next up (step 8 — start in a fresh session)

1. `docs/design/SCREENS.md` — navigation per area (portal / workspace / admin), screen inventory mapped to API_CONTRACTS endpoints, states (loading, empty, error, conflict 409), responsive rules (N-7).
2. `docs/design/DESIGN_SYSTEM.md` — tokens (incl. branding primary color), Angular Material theming, components, accessibility patterns (N-6, WCAG 2.2 AA).
3. Carried in: ticket text is plain text (A-1); immutable comments and description (A-2, A-4).

## Step 7 — completed 2026-12-13

1. ~~Verify and recommend version set~~ — ✅ `ARCHITECTURE.md` §1 (D-019, D-020).
2. ~~Architecture~~ ✅ `ARCHITECTURE.md` §2–§3 (D-021 module projects, D-022 hosting/runtime). Deployment target deferred under a zero-cost constraint (D-023).
3. ~~Database~~ ✅ `DATABASE.md` (D-024). D-020 amended (Express), D-021 amended (categories/priorities → Ticketing), D-025 routing, D-026 default priority.
4. ~~API contracts~~ ✅ `API_CONTRACTS.md` (D-027).
5. ~~Carried items~~ ✅ SameSite=Strict and the starting CSP are now in SECURITY.md. Deployment target deferred (D-023).

## Open questions

- Owner action before scaffolding: add the **Full-Text Search** feature to the existing SQL Server 2025 Express instance `SQLEXPRESS` (installed, v17.0.1000.7, FTS currently missing — D-020 amendment). Node 26.15.0 LTS installed 2026-12-13 ✅.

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
