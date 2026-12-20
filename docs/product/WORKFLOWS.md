# Workflows & Business Rules

**Status:** Approved (D-011, D-012), 2026-12-14. Permissions referenced from `ROLES_PERMISSIONS.md`.

## 1. Ticket statuses

| Status | Meaning | Invariants |
|---|---|---|
| **New** | Submitted, not yet touched by staff | No assignee |
| **Open** | Accepted by the owning team; not actively being worked | Assignee optional |
| **In Progress** | Actively being worked | **Assignee required** |
| **Waiting** | Paused | `WaitingReason` required: `OnRequester` \| `OnThirdParty` |
| **Resolved** | Fix delivered | Public resolution comment required; `ResolvedAt` set |
| **Closed** | Terminal | `ClosureReason` required: `Resolved` \| `Duplicate` \| `Withdrawn` \| `AutoClosed` |

## 2. Transition rules

| ID | Rule |
|---|---|
| L-1 | New → Open on the **first staff write action** of any kind: Accept, assign, public reply, internal note, priority/category/urgency/title edit, transfer, or status change (D-011 refinement, 2026-12-14). Viewing a ticket does not change its state (reads never mutate). Staff then move freely among Open / In Progress / Waiting. |
| L-2 | Requester reply while `Waiting (OnRequester)` → Open automatically; the assignee is notified by the `RequesterReplied` email (§5, D-038). |
| L-3 | Requester may reopen a Resolved ticket (button or reply) while it is still Resolved → Open, same assignee. |
| L-4 | Resolved tickets auto-close after **7 days** (configurable provider setting) with `ClosureReason = AutoClosed` (or `Resolved` if closed manually by staff). |
| L-5 | Closed is terminal for everyone. Follow-ups are new tickets with a `FollowUpOf` link to the closed ticket. |
| L-6 | Requester may withdraw a ticket in any status before Resolved → Closed (`Withdrawn`). |
| L-7 | Mark as duplicate → Closed (`Duplicate`) with `DuplicateOf` link; a public comment informs the requester. A ticket cannot be a duplicate of itself, of a ticket already closed as a duplicate, or of a ticket the agent cannot see. |
| L-8 | Reassignment within a team keeps status. |
| L-9 | Transfer to another team requires a reason (recorded as an internal note); clears the assignee and sets status to Open. |
| L-10 | Escalation (MVP) is manual: raise priority and/or transfer. Urgent tickets are visually highlighted in queues and dashboards. Automatic escalation arrives with SLAs (Phase 1.1). |

### Allowed status changes

| From \ To | Open | In Progress | Waiting | Resolved | Closed |
|---|---|---|---|---|---|
| **New** | Staff (L-1) | Staff (with assignee) | Staff | Staff | Duplicate (L-7), Withdrawn (L-6) |
| **Open** | — | Staff (with assignee) | Staff | Staff | Duplicate, Withdrawn |
| **In Progress** | Staff | — | Staff | Staff | Duplicate, Withdrawn |
| **Waiting** | Staff; requester reply (L-2) | Staff | — | Staff | Duplicate, Withdrawn |
| **Resolved** | Requester or staff reopen (L-3) | — | — | — | Staff (`Resolved`), auto (L-4) |
| **Closed** | ❌ | ❌ | ❌ | ❌ | — |

Every status change, assignment, transfer, priority/category change, and link creates a **system event** in ticket history (actor, timestamp, old → new value).

## 3. Incidents

| ID | Rule |
|---|---|
| I-1 | Linking a ticket to an incident does not change the ticket's status; the ticket displays an incident banner. A ticket can be linked to at most one incident at a time. |
| I-2 | An incident update posts a public comment to every linked, non-Closed ticket (requester-safe content only). |
| I-3 | Resolving an incident (Team Lead) offers "also resolve all open linked tickets with this message" — default on. If off, linked tickets are unaffected. |
| I-4 | Incident statuses: `Investigating` → `Identified` → `Monitoring` → `Resolved`. Non-resolved statuses may move freely among themselves. |
| I-5 | All Agents and Team Leads can see all incidents. |

Linking/unlinking a ticket and incident status changes are recorded as system events on the ticket and the incident.

## 4. Open items for later steps

- ~~Required ticket fields and validation~~ → resolved in `docs/technical/DATABASE.md` §8 (D-024).
- Routing: a new ticket is owned by its category's default team; staff may override when creating on behalf (D-025).
- Priority: the default priority is applied at creation; agents adjust it during triage (D-026).
- ~~Notification triggers per event~~ → §5 (D-038).
- ~~Attachment limits~~ → resolved in REQUIREMENTS N-8 (D-017).

## 5. Email notifications (MVP) — Approved (D-038)

MVP email is transactional only (REQUIREMENTS §1.1). There is no in-app notification centre (deferred).

| Event | Recipient | Template | Notes |
|---|---|---|---|
| Registration (new email) | User | `VerifyEmail` | Token body nulled after send |
| Registration (existing **verified** email) | Existing account | `AccountAlreadyExists` | Enumeration-safe (SECURITY §2.2) |
| Registration (existing **unverified** email) | That account | `VerifyEmail` | The newest registration's password and name replace the old ones; older links stop working (D-054) |
| Password reset requested | User (if the account exists) | `PasswordReset` | The response is always 202 |
| Invitation sent / resent | Invitee | `Invitation` | |
| Public staff comment (incl. the duplicate notice and incident update fan-out) | Requester | `AgentReplied` | One email per comment |
| Ticket resolved | Requester | `TicketResolved` | Contains the resolution comment. **Replaces** `AgentReplied` for that comment. |
| Requester comment on an **assigned** ticket | Assignee | `RequesterReplied` | Covers L-2 and reopen-by-reply (L-3). Unassigned tickets rely on the team queue. |
| Internal notes, assignment, transfer, priority change, auto-close, withdraw | — | none | Not in MVP |

Self-service auth emails (`VerifyEmail`, `AccountAlreadyExists`, `PasswordReset`) are capped at 3 per address per hour. Extra emails are silently not sent, and the response doesn't change. `VerifyEmail` doesn't echo the display name the registrant typed (D-055).

Emails never contain internal notes or staff-only data.

