# Architecture

**Status:** Draft — §1 Approved (D-019, D-020); §2 Approved (D-021); §3 Approved (D-022); deployment target Deferred with a zero-cost constraint (D-023).
**Phase:** 3 — Technical design. Planning only: nothing here authorizes scaffolding or code.

---

## 1. Technology versions (Approved — D-019)

Lifecycle data was checked on 2026-12-13 against vendor sources. Re-check before scaffolding.

### 1.1 Version set

| Component | Recommended | Support window | Notes |
|---|---|---|---|
| .NET SDK / runtime | **.NET 10 (LTS)**, SDK 10.0.4xx band, C# 14 | Until 2026-11 → **2028-11-14** | .NET 8 and 9 reached end of support on 2026-11-10. |
| ASP.NET Core | 10.0 | Same as .NET 10 | Identity, antiforgery, ProblemDetails (RFC 9457), built-in OpenAPI document generation. |
| EF Core | 10.0 (LTS) | Same as .NET 10 | SQL Server provider. |
| SQL Server | **2025 (v17)** | Mainstream support for years past MVP | Local: **SQL Server 2025 Express** with Full-Text Search (D-020 as amended). CI: SQL Server 2025 Linux container plus `mssql-server-fts`. Production edition depends on the deployment target (Open, see §1.4). |
| Angular / Angular Material + CDK | **22.x** | Active to 2027-06, LTS to **2028-06** | v23 expected ~2027-06. Angular now ships one major release a year. |
| TypeScript | 6.0.x | Pinned by Angular 22 (`>=6.0 <6.1`) | |
| Node.js (build tooling only) | **26 LTS** | Active LTS since 2026-10, EOL **2029-04** | Angular 22 supports Node `^22.22.3 \| ^24.15 \| ^26`. Not used at runtime. |
| Test frameworks | xUnit v3 (backend); Angular CLI default runner (frontend) | — | Detailed in `TESTING.md`. Confirm the CLI default runner at scaffolding. |

### 1.2 Reasoning

- **.NET 10 LTS over .NET 11 (STS).** Under the 24-month STS policy, .NET 11 support also ends in November 2028, so it offers no longer runway. .NET 10 has a year of patches behind it and full library and hosting support. LTS is also the conventional choice for a production codebase. The upgrade path is .NET 12 LTS, expected November 2027.
- **Angular 22 over 21.** Angular 21 has been in LTS (security fixes only) since 2026-06. Starting a new project on it would mean an upgrade within months.
- **Node 26 over 24.** Node 24 entered maintenance in 2026-10. Node 26 is the current Active LTS with the longest runway, and it is the last release under the old odd/even model.
- **SQL Server 2025 everywhere.** Dev, CI and production run the same major version. This avoids compatibility-level surprises.

### 1.3 Version pinning & update policy

- `global.json` pins the .NET SDK feature band with `rollForward: latestFeature`.
- `Directory.Packages.props` provides NuGet central package management, with all versions in one place.
- `.nvmrc` and `package.json` `engines` pin Node 26. `package-lock.json` is committed.
- **Patch** updates: taken routinely through Dependabot PRs, after CI passes.
- **Minor** updates: taken deliberately, one at a time, with a changelog check.
- **Major** updates: need a decision-log entry.

### 1.4 Local environment gaps (Assumption: checked 2026-12-13)

| Tool | Installed | Needed | Action |
|---|---|---|---|
| .NET SDK | 8.0.416, 10.0.400, 11.0.101 | 10.0.4xx | None. `global.json` selects 10.0.4xx. The 8.0 SDK is out of support and can be removed. |
| Node.js | 26.15.0 (upgraded 2026-12-13) | 26 LTS | None. |
| SQL Server LocalDB | 2025 (v170) | Not used | LocalDB lacks Full-Text Search (D-020 amendment). |
| SQL Server 2025 Express | 17.0.1000.7, instance `.\SQLEXPRESS`, Full-Text Search added 2026-12-13 | With Full-Text Search | None. RTM build: apply the latest cumulative update when convenient. |
| Docker | Not installed | Not required | Per D-020: Express locally, a container only in CI. |

**Open:** the deployment target, and with it the production SQL Server edition (Express 2025 has a 50 GB per-database cap, or Azure SQL). Decided later in §2 Hosting.

### 1.5 Sources

- [.NET support policy](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)
- [.NET STS releases supported for 24 months](https://devblogs.microsoft.com/dotnet/dotnet-sts-releases-supported-for-24-months/)
- [Angular releases](https://angular.dev/reference/releases) · [Angular version compatibility](https://angular.dev/reference/versions)
- [Node.js: evolving the release schedule](https://nodejs.org/en/blog/announcements/evolving-the-nodejs-release-schedule)
- [Editions and components of SQL Server 2025](https://learn.microsoft.com/sql/sql-server/editions-and-components-of-sql-server-2025)

---

## 2. Modules & layering (Approved — D-021)

### 2.1 Style

There is one deployable: a single ASP.NET Core host that serves the API and the Angular build. Inside it, the code is split into **modules with enforced boundaries**:

- Each module is its own class library. Types are `internal` by default.
- Only a module's `Contracts` namespace is public: interfaces, DTOs and integration events.
- There is one SQL Server database. Each module has its **own DbContext and SQL schema**.
- Modules refer to each other's data **by ID only**. Foreign keys and navigation properties never cross module boundaries.
- Cross-module reads go through the owning module's contract. Cross-module side effects go through integration events (§3.3).
- Architecture tests (e.g. NetArchTest) fail the build if a module references another module's internals.

### 2.2 Modules

| Module | Schema | Owns | Main contracts it exposes |
|---|---|---|---|
| **Identity** | `identity` | ASP.NET Core Identity users **including profile** (display name, kind, organization ID), roles, sessions, invitations, email verification, auth audit log (SECURITY §3) | Current user, roles, batch name lookup, org of a user, requester search |
| **Directory** | `directory` | Organizations (Internal/External), support teams, team membership, team leads | Team IDs for a user (member/lead), team and organization lookups |
| **Ticketing** | `ticketing` | Categories (with default team, D-025), priorities (D-026), tickets, comments/internal notes, system events, attachments metadata, incidents and links, duplicates, auto-close, ticket-centric dashboard queries | Ticket integration events (§3.3) |
| **Configuration** | `config` | Provider settings and branding, auto-close period (categories and priorities moved to Ticketing, D-021 amendment) | Provider settings |
| **Notifications** | `notifications` | Outbound email queue, templates, delivery attempts | One narrow **transactional auth-email** contract, which Identity calls directly for verification, reset and invite emails (D-047). Ticket emails still arrive only as events. |

- **Incidents sit inside Ticketing.** Linking, update fan-out and bulk-resolve change ticket state transactionally (I-1 – I-5). Separate modules would need distributed coordination for no benefit.
- **Dashboards are read queries in the module that owns the data.** Most of it is Ticketing data. Phase 1.1 reporting may add a read-only `Reporting` module that queries through SQL views.
- **Phase 1.1 SLAs** become a module of their own, or a Ticketing sub-area, that consumes ticket events. `DATABASE.md` will reserve the data hooks it needs.

### 2.3 Layering inside a module

Each module project uses folders, not separate projects:

```
ServiceDesk.Ticketing/
  Contracts/        public: interfaces, DTOs, integration events
  Domain/           entities/aggregates, value objects, invariants (lifecycle rules L-1 – L-10 live here)
  Application/      use-case handlers, authorization checks, validation, read queries
  Infrastructure/   DbContext, EF configurations, migrations, outbox, external adapters
  Endpoints/        Minimal API endpoint group(s) for this module
  TicketingModule.cs  AddTicketingModule() / MapTicketingEndpoints()
```

- Dependencies point inward: Endpoints → Application → Domain. Infrastructure implements Application interfaces.
- **No mediator library and no auto-mapper.** Handlers are plain classes resolved from DI, and mapping is explicit. This keeps the call path readable. MediatR and AutoMapper have also moved to commercial licences.
- **Authorization:**
  - Coarse role policies are applied on endpoints.
  - Resource rules (D-002, D-007 – D-009) are applied in Application handlers.
  - Ticket visibility is a single reusable query filter (`VisibleTo(user)`). Every list, detail, search and export query uses it, which makes it testable in one place.

### 2.4 API style

- **Minimal APIs** with one endpoint group per module, under `/api`.
- Built-in OpenAPI document generation, ProblemDetails (RFC 9457) and validation.
- Conventions belong in `API_CONTRACTS.md`.
- **Alternative:** MVC controllers. They are more familiar to many .NET developers but add ceremony, and they are no longer where new ASP.NET Core features land first.

### 2.5 Shared code

`ServiceDesk.SharedKernel` holds only stable primitives:
- strongly-typed IDs base
- `Result`/error types
- the integration-event abstraction
- current-user abstraction
- `TimeProvider` usage (no `DateTime.UtcNow`, so time can be tested)

**Rule:** no business logic in SharedKernel.

**HTTP mapping (D-042):** SharedKernel may reference the ASP.NET Core shared framework so that it can hold the API error vocabulary: the `ProblemCodes` constants and the `ApiProblem` factory that module endpoints use to return coded Problem Details (API_CONTRACTS §1.3). These hold HTTP mapping data only.

**Outbox plumbing (D-044):** SharedKernel may also reference EF Core (Relational) and `Microsoft.Data.SqlClient` for the reusable outbox pieces every publishing module uses: the `OutboxMessages` mapping, the event writer, the commit-signal interceptor and the idempotent handler base (§3.3). The dispatcher itself lives in the Host.

### 2.6 Frontend structure (high level; detail in step 8)

- Angular standalone components and signals. No NgRx in MVP.
- Three lazy-loaded areas: `portal/` (requester), `workspace/` (agent/team lead), `admin/`. Shared code lives in `core/` (auth, HTTP, error handling) and `shared/` (UI components).
- API types are **generated from the OpenAPI document** so the frontend cannot drift from the API. A CI check fails if the generated output is stale.

### 2.7 Repository & solution layout

```
ServiceDeskMaster/
  ServiceDesk.slnx
  global.json  Directory.Build.props  Directory.Packages.props
  src/
    ServiceDesk.Host/                 composition root, middleware, SPA hosting, health checks
    ServiceDesk.SharedKernel/
    Modules/
      Identity/ServiceDesk.Identity/
      Directory/ServiceDesk.Directory/
      Ticketing/ServiceDesk.Ticketing/
      Configuration/ServiceDesk.Configuration/
      Notifications/ServiceDesk.Notifications/
    web/                              Angular workspace
  tests/
    ServiceDesk.<Module>.Tests/       unit tests per module
    ServiceDesk.IntegrationTests/     HTTP-level tests via WebApplicationFactory against SQL Server
    ServiceDesk.ArchitectureTests/
  docs/  .github/  .claude/
```

---

## 3. Hosting & runtime (Approved — D-022)

### 3.1 Same-origin hosting (per D-013)

- **Production:**
  - The Angular build is copied into the Host's `wwwroot`.
  - The API is served under `/api/*` and health checks under `/health`.
  - All other paths fall back to `index.html`.
  - The result is one origin, one deployable and no CORS.
- **Development:**
  - The Angular dev server proxies `/api` to the Host (`proxy.conf.json`), so the browser still sees one origin and cookies and antiforgery behave as in production.
  - Mail is caught by Mailpit.
  - The database is SQL Server 2025 Express (D-020 as amended).

### 3.2 Background processing

All background work runs in-process as `BackgroundService`s. There is no Hangfire or Quartz in MVP.

| Job | Schedule | Design |
|---|---|---|
| **Auto-close** (L-4) | At startup, then on a configurable interval (default hourly; daily on free-tier hosting) | Closes tickets in `Resolved` whose resolution is older than the configured period. Works in batches. Writes a system event per ticket and sets `ClosureReason = AutoClosed`. Idempotent, so re-running is harmless. |
| **Outbox dispatcher** | **Signal-driven** (D-040): woken in-process right after a transaction that wrote outbox rows commits, plus a slow fallback sweep (default every 5 min) for anything missed, e.g. after a restart | Delivers integration events (§3.3) to in-process handlers. Retries with backoff. |
| **Email sender** | **Signal-driven** (D-040): woken when Notifications queues an email, plus the same slow fallback sweep, which also picks up due retries | Sends via SMTP (MailKit) with retry and backoff. Marks a message failed after N attempts and logs the failure. |

**Quiet when idle (D-040):** with no user activity, no job touches the database more often than its fallback interval, so a free serverless database can auto-pause. All intervals are configuration values.

**Assumption:** MVP runs as a single instance. If it is ever scaled out, each job takes a SQL Server application lock (`sp_getapplock`) so only one instance runs it.

### 3.3 Integration events & outbox

- A module that raises an event (e.g. `TicketCommentAdded`, `TicketResolved`) writes it to **its own outbox table in the same transaction** as the state change. A notification is therefore never sent for a change that rolled back, and never lost for one that committed.
- The dispatcher delivers each event at least once. Handlers must be idempotent (dedupe on event ID).
- **First consumer:** Notifications, which turns events into queued emails. Phase 1.1 SLAs will consume the same events.

### 3.4 File storage

- An `IFileStorage` abstraction with a **local filesystem** implementation for MVP. The root path is configurable and lies outside `wwwroot` and the repository.
- An Azure Blob (or S3) implementation can be added later without touching Ticketing.
- Files are stored under a generated key (GUID). The user's file name exists only as metadata and is never used as a path.
- Uploads are validated by extension allowlist **and** file signature (magic bytes), plus the size limits in N-8.
- Downloads go only through an authorized endpoint that checks ticket visibility, with `Content-Disposition: attachment` and `X-Content-Type-Options: nosniff`.

### 3.5 Cross-cutting

- **Logging:** built-in structured logging (JSON console). Correlation ID middleware adds a request ID to every log line and to the `traceId` field of ProblemDetails (N-11). OpenTelemetry export is post-MVP.
- **Health checks:** `/health/live` (process) and `/health/ready` (database reachable).
- **Configuration and secrets:** `appsettings.json` with environment overrides. User Secrets locally. Environment variables or a vault in deployment. Nothing secret in the repository (N-12).

### 3.6 Security items carried from step 5 (Approved — now in SECURITY.md)

- **Cookie `SameSite=Strict`:**
  - Applies to the session and antiforgery cookies.
  - Email links (verify, reset, invite, "view ticket") open the SPA's static `index.html`, which needs no cookie.
  - The SPA's own API calls that follow are same-site, so the cookie is sent. Strict therefore breaks no flow, and `Lax` is not needed.
  - **To validate:** an end-to-end test of each email-link flow.
- **Starting CSP:**

  ```
  default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline';
  img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none';
  base-uri 'self'; form-action 'self'; frame-ancestors 'none'
  ```

  - `style-src 'unsafe-inline'` is an accepted trade-off. Angular and Material inject component styles, and branding sets a CSS variable.
  - **Hardening option:** Angular's CSP nonce (`ngCspNonce`), with the Host injecting a per-request nonce into `index.html`.
  - Fonts are self-hosted. There are no CDNs.
- Once approved, both items move into `SECURITY.md`.

### 3.7 Deployment target — Deferred (D-023)

The target is chosen later, under a **zero-cost constraint**: every component must run on a free edition or free tier. Until then:
- Use only features available in free SQL Server editions.
- Keep storage, email and database adapters swappable.
- Background jobs must tolerate an app that sleeps when idle: auto-close catches up on missed runs, and the outbox and email queue are durable.

**Hosting notes (2026-12-14). Not a decision; the choice stays deferred to M5. Free-tier terms change, so re-check them then.**

| Option | Summary | Main catches |
|---|---|---|
| **A. Azure App Service F1 + Azure SQL Database free offer** (current lean) | Native .NET hosting, HTTPS on `*.azurewebsites.net`. Database: 32 GB, 100,000 vCore-s a month, no time limit. Set the limit behaviour to **auto-pause, never overage billing**. | F1: 60 CPU-min a day, 1 GB RAM, 1 GB disk, sleeps when idle. App cold start plus database resume can mean a **first load of 30–60 s**. An Azure account needs card verification. **Full-Text Search on the free database not yet verified.** |
| B. MonsterASP.NET free plan | .NET 10 + SQL Server included, no card | Free-plan limits and FTS support unclear. Less control and less portfolio credibility. |
| C. Own PC + Cloudflare Tunnel | Same as dev (Express + FTS), no quotas, no open ports | Up only while the PC is on. Random URL unless a paid domain is used. Exposes a home machine. |
| **D. No live site: repo, README, screenshots and demo video** (do in any case) | Zero cost and zero risk. Reviewers always see it working. | No clickable demo |

- **Email (any option):** Brevo free plan (300 a day, "Sent with Brevo" footer) or Resend free (≈ 3,000 a month), both over SMTP.
- **Ruled out:**
  - Render, Railway, Fly.io free tiers: no SQL Server, ephemeral disk, or no free tier.
  - Oracle Always Free ARM: SQL Server does not run on ARM.
- **Background jobs are quiet when idle** (§3.2, D-040). Polling every few seconds would keep a per-second-billed free database awake and use up its monthly allowance in about 2–3 days.
- **At M5:**
  1. Re-check the terms.
  2. Spike: does FTS work on the Azure SQL free database, and is the cold start acceptable?
  3. Pick A, B or C, and produce D regardless.
