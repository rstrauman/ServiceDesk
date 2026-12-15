# ServiceDesk — Project Instructions

ServiceDesk is a ticketing / service management platform for **internal IT support and external customer support**, built as a professional full-stack portfolio project.

## Current phase: DEVELOPMENT — authorized 2026-12-14 (D-041)

- Development follows `docs/process/AI_WORKFLOW.md`: one story per branch and PR, builder agents work from a brief in an isolated worktree, Claude reviews, the owner squash-merges.
- Every change, docs included, goes through a pull request ("Enforce for admins" is on). Claude never merges.
- Approved specs stay the source of truth. A spec change still needs owner approval and a decision-log entry.

## Roles

- **Product Owner (human):** final decision-maker on scope, product, architecture, security.
- **Claude (main session):** Project Manager / Tech Lead — maintains docs, refines stories, briefs and coordinates the builder and reviewer agents, reviews their output, opens PRs.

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
| `docs/ROADMAP.md` | Superseded: milestones live in `BACKLOG.md` / GitHub milestones, progress in `PROJECT_STATUS.md` | Not used |
| `docs/product/REQUIREMENTS.md` | Scope, functional & non-functional requirements | Approved |
| `docs/product/ROLES_PERMISSIONS.md` | Permissions matrix, visibility rules | Approved |
| `docs/product/WORKFLOWS.md` | Ticket lifecycle, incidents, business rules | Approved |
| `docs/technical/ARCHITECTURE.md` | Modules, layering, versions, repo layout | Approved |
| `docs/technical/DATABASE.md` | Entities, relationships, indexes, retention | Approved |
| `docs/technical/API_CONTRACTS.md` | REST conventions, endpoints, error format | Approved |
| `docs/technical/SECURITY.md` | AuthN/AuthZ, data protection, audit | Approved |
| `docs/technical/TESTING.md` | Test strategy and standards | Approved |
| `docs/process/READINESS_AUDIT.md` | Step 10 readiness audit | Complete |
| `docs/design/DESIGN_SYSTEM.md` | Tokens, components, patterns | Approved |
| `docs/design/SCREENS.md` | Navigation, screens, states, responsive rules | Approved |
| `docs/process/AI_WORKFLOW.md` | Delegation, branches, reviews, agent reports | Approved |
| `docs/BACKLOG.md` | MVP backlog (source of truth moves to GitHub Issues, D-033) | Approved |

## Stack (confirmed — D-019)

Angular 22 + TypeScript 6.0 + Angular Material/CDK · ASP.NET Core 10 / .NET 10 LTS (C#) · EF Core 10 · SQL Server 2025 (Express locally, with Full-Text Search) · Node 26 LTS (build only) · REST + OpenAPI · xUnit v3 · Git/GitHub. Modular monolith (D-021): no microservices. Everything must stay zero-cost (D-023).

## Working conventions

- Recommendations use: Problem → Recommendation → Reasoning → Alternatives → Trade-offs → Impact.
- Ask focused questions in small batches; don't re-ask decided items.
- Label content clearly as Decided / Recommended / Assumption / Open.
- Update `docs/PROJECT_STATUS.md` at the end of each working session.
