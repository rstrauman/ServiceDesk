# Readiness Audit (step 10)

**Date:** 2026-12-14
**Auditor:** Claude (Tech Lead)
**Verdict:** **Ready.** Every condition in §3 was decided by the owner on 2026-12-14 (R-1 – R-4 → D-021 amendment 2, D-011 refinement, D-037, D-038, D-039) and the docs are updated. Development can be authorized (§5).

---

## 1. Checklist

| # | Check | Result |
|---|---|---|
| 1 | Every product spec approved (REQUIREMENTS, ROLES_PERMISSIONS, WORKFLOWS) | ✅ |
| 2 | Every technical spec approved (ARCHITECTURE, DATABASE, API_CONTRACTS, SECURITY) | ✅ |
| 3 | Test strategy exists | ✅ `TESTING.md` approved (D-037). **Was missing.** Referenced by ROLES §5, ARCHITECTURE §1.1 and AI_WORKFLOW §7.2. Drafted now: `TESTING.md` (D-037, Proposed). |
| 4 | Design specs approved (SCREENS, DESIGN_SYSTEM) plus a reviewed mockup | ✅ |
| 5 | Process approved (AI_WORKFLOW, agent definitions, templates) | ✅ |
| 6 | Backlog approved and imported (GitHub #1–#64, milestones, board) | ✅ |
| 7 | No decision left Proposed | ✅ after fix H-1 (D-021 was mislabelled Proposed in the index) |
| 8 | Deferred decisions don't block the MVP build | ✅ D-003, D-016, D-018 are post-MVP. D-023 (deployment target) is needed only before a public demo (M5). |
| 9 | Cross-document consistency | ✅ 3 contradictions found (§3: R-1 – R-3) and resolved |
| 10 | Local environment (.NET 10 SDK, Node 26, SQL Server 2025 Express + FTS, Git, gh as `rstrauman`) | ✅ Verified 2026-12-13/14 |
| 11 | GitHub (repo, squash-only, protection, labels, milestones, board) | ✅. "Enforce for admins" and required checks follow at authorization (§5). |
| 12 | First milestone (M1, B-001 – B-010) can be refined to Ready | ✅ R-4 approved (D-039) |
| 13 | Secrets and personal data | ✅ No secrets in the repo. A personal path was removed from the current docs (still present in early git history; owner accepted). |

## 2. Hygiene fixes applied during the audit (no decision changed)

| ID | Fix |
|---|---|
| H-1 | `DECISIONS.md` index showed D-021 as *Proposed*. Its body is Approved (amended). The index is corrected. |
| H-2 | ROLES V-7 still said "Assumption — confirm in step 4". It was confirmed by D-012 (I-5), so the text is updated. |
| H-3 | REQUIREMENTS §1.1 said attachment limits were "TBD". Now points to N-8. |
| H-4 | WORKFLOWS §4 listed attachment limits as open. Marked resolved (N-8). |
| H-5 | **ID collision:** assumptions A-1 – A-9 clashed with admin screen IDs A-1 – A-9. Assumptions are renamed **AS-1 – AS-9** everywhere, including issue #38. |
| H-6 | ROLES §5 pointed to a "TBD" TESTING.md. Now points to the draft. |

## 3. Findings needing owner decisions (all decided 2026-12-14: recommendations accepted)

### R-1 — Who owns the user profile (display name, organization)?

- **Problem:** ARCHITECTURE §2.2 says the **Directory** module owns "user profile (display name, org)". The approved DATABASE §2 (D-024) puts `DisplayName`, `OrganizationId` and `Kind` in **`identity.Users`**.
- **Recommendation:** amend ARCHITECTURE to match DATABASE.
  - **Identity** owns the user record and profile, and exposes the "batch name lookup" and "org of a user" contracts.
  - **Directory** owns organizations, teams and memberships.
- **Reasoning:** if the profile sat in Directory, every registration and invite would need a cross-module write and a synced profile copy, which is eventual consistency for no benefit.
- **Impact:** the ARCHITECTURE §2.2 table changes. API §8's requester lookup is served by Identity. B-017's scope wording changes ("Directory contracts: team IDs for a user"; name lookup moves to B-011).

### R-2 — What moves a ticket from New to Open (L-1)?

- **Problem:** WORKFLOWS L-1 lists four triggers: assign, public reply, status change, explicit Accept. API_CONTRACTS §5.2 says **any** staff command moves New → Open. That would also include an internal note, a priority or category change, or a transfer.
- **Recommendation:** adopt the API wording. **Any staff write action on a `New` ticket accepts it**, and reads never do.
- **Reasoning:** triage *is* acceptance. A ticket an agent has reprioritized or annotated but left "New" misleads the queue. One rule is also simpler to implement and test.
- **Alternative:** keep the narrow list, so internal notes and edits leave the ticket New.
- **Impact:** L-1 is reworded as a refinement of D-011. No schema or API change.

### R-3 — Staff notifications: L-2 says "the assignee is notified", but no staff email exists

- **Problem:** MVP email is "lite": account emails, "agent replied" and "ticket resolved", all requester-facing (REQUIREMENTS §1.1). The in-app notification centre is deferred. Nothing actually notifies the assignee.
- **Recommendation:** add **one staff email**, "Requester replied", sent to the **assignee** when a requester comments on an assigned ticket. That covers L-2 and reopen-by-reply (L-3). Unassigned tickets need no email, because the team queue shows them.
- **Alternative:** "notified" means a queue highlight only, with no email.
- **Impact:** the notification matrix below becomes the spec for B-052 and B-053, and the scope of B-053 grows slightly.

**Proposed notification matrix (MVP)**

| Event | Recipient | Template | Notes |
|---|---|---|---|
| Registration (new email) | User | `VerifyEmail` | Token body nulled after send |
| Registration (existing email) | Existing account | `AccountAlreadyExists` | Enumeration-safe (SECURITY §2.2) |
| Password reset requested | User (if the account exists) | `PasswordReset` | The response is always 202 |
| Invitation sent / resent | Invitee | `Invitation` | |
| Public staff comment (incl. the duplicate notice and incident update fan-out) | Requester | `AgentReplied` | One email per comment |
| Ticket resolved | Requester | `TicketResolved` | Contains the resolution comment. **Replaces** `AgentReplied` for that comment, so the requester doesn't get two emails. |
| Requester comment on an **assigned** ticket | Assignee | `RequesterReplied` | **R-3**. Includes the reply text; never internal notes. |
| Internal notes, assignment, transfer, priority change, auto-close, withdraw | — | none | Not in MVP |

### R-4 — Pre-approve the dependency short-list

- **Problem:** AI_WORKFLOW §11 requires owner approval for every new package. M1 can't start without a few known packages, and approving them one PR at a time would stall the first stories.
- **Recommendation:** approve this short-list now. Anything else still goes through the per-PR rule.
  - **Tests:** the eight items in TESTING §7 (xUnit v3, Mvc.Testing, NetArchTest.Rules, Respawn, Vitest, axe-core / @axe-core/playwright, Playwright, k6, Mailpit).
  - **Runtime:**

| Package | Use | Licence |
|---|---|---|
| MailKit | SMTP sending (ARCH §3.2) | MIT |
| openapi-typescript | Generate TS types from the OpenAPI document. Services stay on Angular `HttpClient`, so XSRF handling is kept (ARCH §2.6). | MIT |
| @fontsource/inter, /space-grotesk, /jetbrains-mono | Self-hosted fonts (DESIGN_SYSTEM §2.1, CSP) | OFL-1.1 fonts, MIT packaging |
| @material-symbols/svg-400 | Icons, registered individually (DESIGN_SYSTEM §2.3) | Apache-2.0 |

- Microsoft and Angular first-party packages (ASP.NET Core, EF Core, Angular, Material/CDK) are part of the approved stack (D-019) and need no listing.
- Licences are verified at install time.

## 4. Accepted risks carried into development

| Risk | Mitigation |
|---|---|
| Incidents add about a sprint to MVP | M4 is its own milestone; it can slip after M3 without blocking the core |
| Internal + external scope multiplies visibility edge cases | The authorization matrix suite (B-058) plus a `security-reviewer` on every `security` story |
| Free-tier hosting is undecided (D-023) | Adapters are swappable. Decide before the M5 demo. |
| Accepted gaps (D-018): GDPR erasure, malware scanning | Documented in SECURITY §4 |
| An incident **title** is visible to requesters (banner, I-1) | **Clarification added to the R-batch:** the incident create and edit form shows "Title is visible to affected requesters". The description stays staff-only. |
| Agent-built code quality | Briefs, two review layers, CI gates, the owner's merge (AI_WORKFLOW) |

## 5. On authorization (after §3 is decided)

1. Owner gives explicit authorization (logged as a decision).
2. CLAUDE.md "Current phase" becomes **Development authorized**.
3. GitHub: switch on **"Enforce for admins"**. From then on every change, docs included, goes through a PR.
4. Refine **B-001 – B-003** to Ready (full acceptance criteria) and move them to **Ready** on the board.
5. Sprint 1 = M1 Foundation. B-001 goes first; B-002, B-004 and B-006 follow in parallel once it merges.
