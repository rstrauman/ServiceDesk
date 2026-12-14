# ServiceDesk — Project Instructions

ServiceDesk is a ticketing / service management platform for **internal IT support and external customer support**, built as a professional full-stack portfolio project.

## Current phase: PLANNING — application development is NOT authorized

- Allowed: documentation, design specs (schema, API, UI) in markdown, `.claude/` config, GitHub templates, planning tooling.
- Not allowed: application code (Angular, ASP.NET, EF migrations, project scaffolding), or delegating implementation to agents.
- Only an explicit instruction from the Product Owner, after the readiness audit, changes this. Approval of an individual document does not.

## Roles

- **Product Owner (human):** final decision-maker on scope, product, architecture, security.
- **Claude (main session):** Project Manager / Tech Lead — runs discovery, maintains docs, coordinates specialist agents (once authorized), reviews their output.

## Start of every session

1. Read `docs/PROJECT_STATUS.md` (phase, in-progress work, open decisions).
2. Read only the detailed docs relevant to the task — do not bulk-load `docs/`.

## Source-of-truth hierarchy

1. Approved decisions (`docs/DECISIONS.md`) and requirements
2. Approved architecture / technical specs
3. This file
4. Specialist agent instructions (`.claude/agents/`)
5. GitHub issues / PRs
6. Conversation history (supplementary only)

Never silently change an approved decision. Proposed changes: reason → impact → alternatives → owner approval → update docs → log in `DECISIONS.md`.

## Documentation map

| File | Purpose | Status |
|---|---|---|
| `docs/PROJECT_STATUS.md` | Current phase, progress, open questions | Active |
| `docs/DECISIONS.md` | Decision log (Proposed / Approved / Deferred / Rejected) | Active |
| `docs/ROADMAP.md` | Phases, milestones, MVP vs. later | Planned |
| `docs/product/REQUIREMENTS.md` | Scope, functional & non-functional requirements | Approved |
| `docs/product/ROLES_PERMISSIONS.md` | Permissions matrix, visibility rules | Approved |
| `docs/product/WORKFLOWS.md` | Ticket lifecycle, incidents, business rules | Approved |
| `docs/technical/ARCHITECTURE.md` | Modules, layering, versions, repo layout | Planned |
| `docs/technical/DATABASE.md` | Entities, relationships, indexes, retention | Planned |
| `docs/technical/API_CONTRACTS.md` | REST conventions, endpoints, error format | Planned |
| `docs/technical/SECURITY.md` | AuthN/AuthZ, data protection, audit | Approved |
| `docs/technical/TESTING.md` | Test strategy and standards | Planned |
| `docs/design/DESIGN_SYSTEM.md` | Tokens, components, patterns | Planned |
| `docs/design/SCREENS.md` | Navigation, screens, states, responsive rules | Planned |
| `docs/process/AI_WORKFLOW.md` | Delegation, branches, reviews, agent reports | Planned |

## Intended stack (versions confirmed in Phase 3)

Angular + TypeScript + Angular Material/CDK · ASP.NET Core Web API (C#) · EF Core · SQL Server · REST + OpenAPI · xUnit · Git/GitHub. Modular monolith — no microservices.

## Working conventions

- Recommendations use: Problem → Recommendation → Reasoning → Alternatives → Trade-offs → Impact.
- Ask focused questions in small batches; don't re-ask decided items.
- Label content clearly as Decided / Recommended / Assumption / Open.
- Update `docs/PROJECT_STATUS.md` at the end of each working session.
