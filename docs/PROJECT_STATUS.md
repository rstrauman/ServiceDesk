# Project Status

**Last updated:** 2026-12-16
**Phase:** 4 — Development (authorized 2026-12-14, D-041). **Sprint 1 (M1 Foundation) complete.** Sprint 2 (M2 Accounts & configuration) is next.
**Sprint:** 1 closed 2026-12-16

## Sprint 1 — M1 Foundation (2026-12-14 – 2026-12-16) ✅

**All 10 stories merged.** Board: https://github.com/users/rstrauman/projects/1

| Story | PR | Review |
|---|---|---|
| B-001 Backend scaffold | #66 | Tech Lead |
| B-002 Angular workspace | #67 | Tech Lead |
| B-003 CI (4 required checks) | #74 | Tech Lead |
| B-004 Cross-cutting HTTP | #71 | security ×2 |
| B-005 Security headers, cookies, antiforgery, rate limits | #78 | security |
| B-006 Integration-event outbox | #73 | Tech Lead |
| B-007 File storage, N-8 validation, safe downloads | #83 | security |
| B-008 Design tokens, theme, shells | #79 | a11y |
| B-009 Shared UI batch 1 | #84 | a11y |
| B-010 Reference-seeding framework (split, D-046) | #82 | Tech Lead |

**Decisions this sprint:**

| ID | Decision |
|---|---|
| D-041 | Development authorized |
| D-042 | SharedKernel HTTP vocabulary, `method-not-allowed`/`bad-request`, 32-hex `traceId` |
| D-043 | N-3 budget measured raw |
| D-044 | SharedKernel outbox plumbing, dead events kept, Dependabot security updates |
| D-045 | Auth rate limits, DB TLS guard outside Development, `check:colors`, the one icon sanitizer bypass, budget = JS + CSS, critical-CSS inlining off |
| D-046 | B-010 split: seeding framework now; N-1 generator → B-065 (#80, M3) |
| D-039 amendment | `@angular-eslint` pre-approved |

**State at sprint end:**
- **Backend:** ~433 tests (unit, integration on SQL Server, architecture).
- **Frontend:** 171 tests. Initial bundle 307.6 kB raw (budget 500 kB, JS + CSS).
- **CI:** all 4 required checks green on `main`.

## Next session — start here (Sprint 2, M2)

Refine to Ready, then build at most 2 in parallel:

1. **B-011** Identity schema (#11, `security`). The first real seeder goes here: roles and the first admin. Check that the build-time OpenAPI export still leaves `openapi.json` unchanged.
2. **B-017** Directory schema (#17). It has no dependency on B-011, so it can run in parallel.
3. **B-013** Email queue and SMTP with Mailpit (#13). It depends on B-006 (done) and adopts the outbox, so add the unique `[IntegrationEvent]` name check.
4. Then **B-012** sign-in (#12), which needs B-011. The B-005 review requirements are in the #12 comment.

## Follow-ups noted, not yet scheduled

- **Security hardening (#77, M5):**
  - unsafe-endpoint startup guard;
  - exact `Retry-After`;
  - `__Host-` antiforgery cookie;
  - `ForwardedHeaders` at deploy;
  - `.tmp` sweep and orphan-file reconciliation;
  - storage-root documentation;
  - CSV formula injection (known gap).
- **B-042 attachments (#42):** settle 415 vs `400 validation` for blocked types, and the code for empty files; delete-on-DB-failure. The details are in the #42 comment.
- **Startup checks:** resolve options right after `Build()` (pattern: `ValidateLocalFileStorage`, `ProductionDatabaseGuard`). Relying only on `ValidateOnStart` races with `WebApplicationFactory` on Linux.
- **Frontend:**
  - `shared/ui/ticket-types.ts` is a local stand-in; swap it for generated types once the Ticketing endpoints exist.
  - The portal's 600 px breakpoint lives in both SCSS and TS.
  - Area icon sets must list every icon a screen uses.
  - `sd-page-header` `numberLabel` and `sd-ticket-number` `ariaHideNumber` must be set together; a ticket-header wrapper is a candidate.
- **Interceptor story (B-012+):** build `ProblemDetails` with `status: 0` for network errors, and pass `Retry-After` into the banner. On `antiforgery-failed`, retry exactly once.
- **Chore:** Prettier reports CRLF differences in some `src/web` files. It isn't in CI; consider `.gitattributes eol=lf` for `src/web`.
- **Code:** in `ServiceDesk.*` code, a bare `Directory` resolves to the module namespace; write `System.IO.Directory` in full.

## Hosting thoughts (2026-12-14) — still deferred to M5 (D-023)

- The options and their catches are in ARCHITECTURE §3.7.
- Current lean: Azure F1 plus the Azure SQL free offer, with the repo, README and a demo video in any case.
- Quiet-when-idle background jobs approved (D-040).
- Deployment prerequisites are tracked in #77.

## Planning (complete)

Steps 1–10 are done (D-001 – D-041). See `docs/DECISIONS.md` and `docs/process/READINESS_AUDIT.md`.
- **Mockup** (approved 2026-12-13): https://claude.ai/artifact/Pih2NNW9vBXJAiyVpDCk3H
- **Backlog:** `docs/BACKLOG.md`, mirrored in GitHub Issues (B-number = issue number; B-065 = #80).

## Repo state

- `main` requires a PR plus the `backend`, `backend-integration`, `frontend` and `security` checks, with branches up to date. Admins are included. Squash merges only.
- Dependabot: weekly NuGet, npm and Actions updates (majors skipped); security updates on.
- Test DB fixture: `tests/ServiceDesk.IntegrationTests/Sql/SqlServerTestDatabase.cs`. It creates `sd_test_*` databases only.
- Local environment: Node 26.15.0; SQL Server 2025 Express `.\SQLEXPRESS` with Full-Text Search.

## Known risks

- **Zero-cost constraint (D-023):** free hosting tiers sleep when idle and have CPU, storage and email quotas, so a public demo may be slow on first load.
- **Scope:** internal plus external support multiplies visibility rules and portal edge cases. Incidents add roughly a sprint of work.
- **Accepted gaps (D-018):** GDPR erasure, attachment malware scanning.

## Blockers

None.
