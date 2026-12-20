# Project Status

**Last updated:** 2026-12-20
**Phase:** 4 — Development (authorized 2026-12-14, D-041). Sprint 1 (M1 Foundation) complete. **Sprint 2 (M2 Accounts & configuration) in progress.**
**Sprint:** 2 started 2026-12-17

## Sprint 2 — M2 Accounts & configuration (from 2026-12-17)

Board: https://github.com/users/rstrauman/projects/1

| Story | PR | Review | Status |
|---|---|---|---|
| B-017 Directory schema + shared module-persistence plumbing | #87 | Tech Lead | ✅ Merged |
| B-013 Email queue, SMTP sender, retention, auth-email contract | #90 | security | ✅ Merged |
| B-011 Identity schema, credential policy, audit log, seeders | #91 | security ×2 | ✅ Merged |
| B-012 Sign in/out, `/me`, server-side sessions, P-1, P-8, guards | #95 | security ×4, a11y ×2 | ✅ Merged |
| B-014 Registration and set-password email verification | #99 | security ×4, a11y ×3 | PR open, awaiting merge |
| #96 B-012 a11y polish (countdown announcement, menu divider, P-8 busy state) | — | — | Ready |

Still to do in M2: B-015 reset password (#15), B-016 change password (#16), B-018–B-026 admin and configuration stories.

**Decisions this sprint:**

| ID | Decision |
|---|---|
| D-047 | Auth emails through a direct Notifications contract (no token in the outbox); SMTP TLS required outside Development; first admin seeded from secrets |
| D-048 | Email queue: stored `ContainsSecret`; 30-day body wipe also for `Failed`; SMTP host and From required outside Development |
| D-049 | Keyed HMAC for unknown-email audit entries; all valid email characters in usernames; nullable audit IP |
| D-050 | Data Protection keys in SQL Server (`identity.DataProtectionKeys`) |
| D-051 | Staff with no role land on P-8 "No access yet" |
| D-052 | Server-side sessions (`identity.Sessions`); sign-out audited |
| D-053 | Absolute session lifetime of 30 days |
| D-054 | Verification links last 24 hours; **the password is set on the emailed link**, not at registration |
| D-055 | Self-service auth emails capped at 3 per address per hour; no typed display name in `VerifyEmail` |

**State now:**
- **Backend:** 847 tests on main; 992 with B-014 (#99).
- **Frontend:** 372 tests on main; 417 with B-014. Initial bundle 327.7 kB raw (budget 500 kB).
- **CI:** all 4 required checks green on `main`.
- **Runnable locally:** sign-in works end to end against a real database. Set the first admin with `dotnet user-secrets` (README, "Local secrets"), run `dotnet run` in `src/ServiceDesk.Host` and `npm start` in `src/web`, then open http://localhost:4200. Development migrates and seeds the local `ServiceDesk` database on startup.

## Next session — start here

1. **#99 (B-014):** if the owner has merged it, move #14 to Done. Then delete the local `feat/14-*` branches and the `b014-combined` worktree.
2. **#96 a11y polish** (small, `ui`): the B-012 and B-014 nits are collected in its comments.
3. **B-015 forgot/reset password (#15):** refine it.
   - It must call `IUserSessions.EndAllAsync` (D-052), stay enumeration-safe and count toward the D-055 cap.
   - Decide what to do for passwordless, unfinished accounts (see the #15 comment).
4. **Then:** B-016 change password and account page (#16, which includes display-name editing), and the B-018–B-026 admin stories (#20 has a note on unfinished accounts).

## Lessons from Sprint 2 (process)

- **Parallel builders on shared plumbing:** build the shared piece first, alone (B-017), then fan out. It worked well.
- **Frontend tests under load:** heavy specs (axe, lazy chunks) need a warm-up `beforeAll` and controlled clocks. Pattern: `testing/shell.ts` `warmUp()`, the `SCHEDULE` token and `ManualSchedule`.
- **Security reviews pay off:** the B-012 reviews caught a session-fixation bug and two enumeration leaks before merge. Keep re-reviewing every fix round on `security` stories.
- **Fix-round limit:** B-012 needed an owner-approved third round. Brief auth stories with the enumeration and timing rules up front.
- **Design flaws surface in review:** B-014's security review overturned the registration design twice: first the password kept from the first registration, then the newest registration winning. On the next auth story, ask "who can end up holding a known credential?" while refining, before the builders start.
- **Machine limits:** a full backend run alongside frontend tests and agents ran out of memory once. Run heavy checks one after another, not side by side.

## Follow-ups noted, not yet scheduled

- **Security hardening (#77, M5).** See the issue comments for details.
  - From Sprint 1: unsafe-endpoint startup guard, exact `Retry-After`, `__Host-` antiforgery cookie, `ForwardedHeaders`, `.tmp` sweep and orphan reconciliation, storage-root docs, CSV formula injection.
  - From Sprint 2:
    - SMTP password must not come from appsettings; check MailKit for known vulnerabilities;
    - CSV escaping now that usernames can start with `= + - @`;
    - an empty-roles invitation CHECK;
    - an audit-key ID for rotation;
    - escaping cookie names when the Cookie header is rebuilt;
    - the row-lock latency note.
- **B-042 attachments (#42):** settle 415 vs `400 validation` for blocked types, and the code for empty files; delete-on-DB-failure.
- **Startup checks:** resolve options right after `Build()`. Module hooks go through `ValidateServiceDeskModules()`.
- **Data:**
  - `HasStringEnum` CHECKs are case-insensitive under the default collation;
  - move `OrganizationId` to SharedKernel `Ids/`, next to `UserId`;
  - `GetTeamsOfUsersAsync` includes inactive teams, which callers filter.
- **Tests:** M3 integration tests need a way to build cross-module test data, through HTTP or an approved IVT.
- **Frontend:**
  - `shared/ui/ticket-types.ts` is a stand-in until the Ticketing endpoints exist;
  - the portal's 600 px breakpoint lives in both SCSS and TS;
  - `numberLabel` and `ariaHideNumber` must be set together.
- **Chore:** CRLF Prettier noise in `src/web`; consider `.gitattributes eol=lf`.
- **Code:** a bare `Directory` resolves to the module namespace in `ServiceDesk.*` code; write `System.IO.Directory` in full.

## Sprint 1 — M1 Foundation (2026-12-14 – 2026-12-16) ✅

All 10 stories merged (B-001 to B-010: #66, #67, #74, #71, #78, #73, #83, #79, #84, #82). Decisions D-041 to D-046.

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
