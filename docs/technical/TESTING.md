# Testing Strategy

**Status:** Approved (D-037), 2026-12-14.
**Basis:**
- N-1 – N-14 (REQUIREMENTS §6)
- ROLES_PERMISSIONS §5 (every rule tested)
- AI_WORKFLOW §7.2 (Definition of Done) and §8 (CI)
- D-020 (SQL Server Express locally, a container in CI)
- D-023 (zero cost)

---

## 1. Principles

1. **Test behaviour through the real boundaries.**
   - Domain rules are unit-tested.
   - Everything that crosses HTTP, authorization or the database is tested **through HTTP against real SQL Server**. EF in-memory and SQLite are never used, because Full-Text Search, CHECK constraints, `rowversion` and the `json` type must behave as they do in production.
2. **Every rule has an ID-named test.** Lifecycle (L-n, I-n), visibility (V-n), NFRs (N-n) and security controls. A reviewer can then grep which rules are covered.
3. **Deterministic.**
   - Time comes from a fake `TimeProvider`. No `Thread.Sleep`.
   - Each test builds its own data. No test depends on another test's data or on run order.
4. **Negative cases are required.** For every endpoint, at least one caller who must **not** succeed, with the exact status and `code` (404 not-visible vs 403 forbidden, API_CONTRACTS §1.3).
5. **Free tooling only** (D-023, AI_WORKFLOW §11).

## 2. Test layers

| Layer | Scope | Tooling (Recommended) | Runs |
|---|---|---|---|
| **Domain unit** | Aggregates and value objects: ticket lifecycle invariants, incident rules, validation helpers. No I/O. | xUnit v3 | Every PR (`backend`) |
| **Architecture** | Module boundaries (no references to other modules' internals; Contracts-only), layering direction, no `DateTime.UtcNow` | NetArchTest.Rules | Every PR (`backend`) |
| **API integration** | Endpoints end to end through `WebApplicationFactory`: auth cookie, antiforgery, authorization, validation, Problem Details, DB effects, outbox rows | xUnit v3 + `Microsoft.AspNetCore.Mvc.Testing` + Respawn (DB reset) | Every PR (`backend-integration`) |
| **Authorization matrix** | Table-driven role × endpoint × resource-state cases from ROLES §2–§3 (B-058) | Same as API integration | Every PR |
| **Frontend unit / component** | Components, services, guards, pipes; axe on rendered components | Angular CLI default runner (**Vitest**, verify at B-002) + `axe-core` | Every PR (`frontend`) |
| **E2E** | Smoke journeys in a real browser against the built app and a seeded DB. Accessibility scan of key screens. Email-link flows under `SameSite=Strict` (B-054). | Playwright + `@axe-core/playwright` | Every PR once stable; until then nightly (`e2e-a11y`) |
| **Performance** | N-2 latency for list, detail and search at N-1 volume | N-1 generator (B-010) + k6 | Nightly or on demand. Not a PR gate. |

## 3. Databases in tests

- **Locally:**
  - Tests use the developer's SQL Server 2025 Express (`.\SQLEXPRESS`, D-020) through a connection string from user-secrets or environment variables.
  - Each test run creates uniquely named databases (`sd_test_<guid>`) and drops them at the end.
  - **Tests never touch the development database.**
- **In CI:** the SQL Server 2025 Linux image extended with `mssql-server-fts`, as a service container (B-003).
- **Isolation:**
  - One database per test *collection*, with migrations applied once.
  - **Respawn** resets the data between tests, keeping reference seed rows.
  - Full-Text Search tests wait for index population with a bounded poll, never a fixed sleep.

## 4. Conventions

- **Projects:** `tests/ServiceDesk.<Module>.Tests` (unit), `tests/ServiceDesk.IntegrationTests`, `tests/ServiceDesk.ArchitectureTests` (ARCHITECTURE §2.7). Frontend specs sit next to their components (`*.spec.ts`). E2E lives in `src/web/e2e/`.
- **Names:** `<RuleId>_<behaviour>` where a rule exists (e.g. `L9_transfer_requires_reason_and_clears_assignee`), otherwise `<Method>_<condition>_<result>`.
- **Builders:** test data builders per aggregate (`TicketBuilder`, `UserBuilder`). Requester, agent, lead and admin sign-in helpers produce authenticated `HttpClient`s **with antiforgery handled**.
- **Assertions:**
  - Assert the status **and** the Problem Details `code`.
  - For requester endpoints, also assert that **no internal field exists** in the JSON (V-5).
- **Coverage:** no percentage gate. The gate is the Definition of Done: every acceptance criterion and rule ID has a test. Coverage reports are informational.

## 5. What must always be tested

| Area | Minimum |
|---|---|
| Visibility (V-1 – V-7) | Each rule positive and negative, for list, detail, timeline, search and attachment download |
| Internal notes (V-5) | Never present in `/api/my/*` responses or downloads, including attachments on internal notes |
| Lifecycle (L-1 – L-10, I-1 – I-5) | Every allowed transition plus representative forbidden ones (`409 invalid-transition`) |
| Concurrency (N-10) | Stale `version` → `409 concurrency-conflict`, and nothing persisted |
| Auth (SECURITY) | Lockout after 5 attempts. Identical responses for unknown and known emails. Antiforgery rejection. Session invalidation on password or role change. |
| Uploads (N-8) | Size and count limits, blocked types, a signature mismatch (e.g. a `.png` that is really HTML), `Content-Disposition: attachment` on download |
| Outbox and email | An event row is written in the same transaction. A rolled-back change sends nothing. Handlers are idempotent. |
| Accessibility (N-6) | axe: zero violations on each screen's component tests and E2E pages |

## 6. Test data & privacy

- Generated data only (the N-1 generator and builders). **No real personal data** in tests, fixtures, screenshots or logs.
- Emails go to Mailpit in dev and E2E. Unit and integration tests use a fake sender.

## 7. Pre-approved test dependencies (D-039)

All are free and OSS. Licences were recalled from memory, so each is checked at install time (AI_WORKFLOW §11).

| Package | Use | Licence |
|---|---|---|
| xUnit v3, `Microsoft.AspNetCore.Mvc.Testing` | Unit and integration | Apache-2.0 / MIT |
| NetArchTest.Rules | Architecture tests | MIT |
| Respawn | DB reset between tests | Apache-2.0 |
| Vitest (via Angular CLI) | Frontend unit tests | MIT |
| axe-core, `@axe-core/playwright` | Accessibility checks | MPL-2.0 |
| Playwright | E2E | Apache-2.0 |
| k6 (standalone tool, not a project dependency) | Performance runs | AGPL-3.0 (tool use only) |
| Mailpit (standalone dev tool) | Local mail catcher | MIT |
