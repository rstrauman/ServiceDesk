# Screens & Navigation

**Status:** Approved (D-029), 2026-12-13.
**Phase:** 3 — Planning only. This describes the UI; it is not code.
**Basis:**
- UI preferences (D-028)
- API_CONTRACTS (D-027)
- ROLES_PERMISSIONS
- WORKFLOWS
- N-3 (performance), N-6 (accessibility), N-7 (browsers and screen sizes)

Visual rules live in `DESIGN_SYSTEM.md`.

---

## 1. Areas & routing

The app has **three areas**, each lazy-loaded (ARCHITECTURE §2.6), plus public pages.

| Area | Route prefix | Who | Optimized for |
|---|---|---|---|
| Public | `/login`, `/register`, … | Anonymous | Mobile-first, single column |
| **Requester portal** | `/portal` | Requesters | **Mobile-first**, roomy, friendly (N-7) |
| **Agent workspace** | `/workspace` | Agent, Team Lead | **Desktop-first**, dense, split view (D-028). Usable on tablet and phone. |
| **Admin** | `/admin` | Admin | Desktop-first, forms and tables |

**After login:**
- Requesters go to `/portal`. Staff with Agent or Team Lead go to `/workspace`. Admin-only staff go to `/admin`. Staff with no role go to `/no-access` (P-8, D-051).
- If the login carried a `returnUrl` (e.g. from an email link), that URL wins **if** the user can open it.

**Combined roles (D-009):** users with access to more than one area get an **area switcher** in the user menu.

**Staff as requester (V-6):** a staff member's own requests live **inside the workspace** under "My requests". That screen uses the `/api/my` endpoints and shows the requester view, so staff never need the portal.

**Route guards:** guards only improve the UX. The API is what enforces access (ROLES §5).
- A user without a session is sent to `/login?returnUrl=…`.
- A user in the wrong area is sent to their home area.

**URLs are shareable state:**
- Filters, sort and page live in query parameters.
- The ticket selected in split view is part of the path.
- Back and forward navigation works, and a link to a queue opens it with the same filters.

## 2. Shells

| Shell | Layout |
|---|---|
| **Portal** | A top bar with logo, provider name, nav ("My tickets", "New ticket") and user menu. Content is centered: 720 px max for forms and detail, 960 px for lists. On phones the nav collapses into the user menu, and "New ticket" stays visible as the primary button. |
| **Workspace** | A **left sidebar**: Dashboard, Queues (My tickets · Unassigned in my teams · one entry per team · Urgent), Incidents, My requests, New ticket. A top bar holds the **global search / jump-to-number** box, the theme toggle and the user menu. Sidebar behaviour by width: a full sidebar at ≥ 1440 px, an icon rail at 1024–1439 px, a drawer below 1024 px. |
| **Admin** | The same sidebar pattern: Dashboard, Users, Invitations, Organizations, Teams, Categories, Priorities, Settings & branding, Audit log. |

All shells share:
- a **skip link** to main content
- landmarks (`header`, `nav`, `main`)
- `<title>` updated on every route, e.g. `#1001 Printer offline · Workspace · {Provider}`

---

## 3. Screen inventory

The **API** column refers to the sections of `API_CONTRACTS.md`.

### 3.1 Public

| ID | Route | Screen | API | Notes |
|---|---|---|---|---|
| P-1 | `/login` | Sign in | §2 login, §3 branding | Branded. "Remember me". The error is the same for every failure (no enumeration). After lockout or rate limiting, shows a generic message with a retry hint. |
| P-2 | `/register` | Create account (consumers) | §2 register | Name and email. Always ends on P-3. The password is set on the emailed link (D-054). |
| P-3 | `/check-email` | "Check your inbox" | §2 resend-verification | The same screen for new and existing emails |
| P-4 | `/verify-email` | Set your password / link invalid | §2 verify-email | Link from the email. Password with live length hint (12–128). Success continues to sign in. |
| P-5 | `/forgot-password` → `/reset-password` | Request and set a new password | §2 | The reset page shows password rules. Success goes to sign in. |
| P-6 | `/invite/:token` | Accept invitation | §2 invitations | Email is prefilled and read-only. The user sets a name and password, then is signed in to their home area. Invalid or expired links get a "Ask your administrator for a new invite" message. |
| P-7 | `**` | Not found | — | Also used for tickets that are invisible to the caller (404) |
| P-8 | `/no-access` | No access yet | §2 me, logout | For a signed-in staff account with no role (D-051): "Your account doesn't have access to any area yet. Ask your administrator to assign a role." Has a Sign out button. |

### 3.2 Requester portal

| ID | Route | Screen | API | Key content |
|---|---|---|---|---|
| R-1 | `/portal` | Home | §4 dashboard | Greeting. Stat tiles: Open, **Waiting on you** (highlighted), Resolved – please confirm. Recent tickets. A big "New ticket" call to action. |
| R-2 | `/portal/tickets` | My tickets | §4 list | Status filter chips and search. Desktop shows a table, phones show cards: number, title, requester-facing status (DESIGN_SYSTEM §6), last activity. |
| R-3 | `/portal/tickets/new` | New ticket | §4 create, categories | **Category first** (cards with descriptions), then title, description, optional urgency ("How urgent is this for you?") and attachments. Follow-up variant: `?followUpOf=1001` shows a "Follow-up to #1001" banner. Submit → R-4 with a success toast. |
| R-4 | `/portal/tickets/:number` | Ticket | §4 detail, timeline, comments, reopen, withdraw, §5.3 | **Status header** with a simple progress indicator (Received → In progress → Resolved → Closed; Waiting shown as a pause badge). Incident banner. Timeline of public comments and requester-safe events. Reply box (hidden when Closed). **Contextual actions:** Resolved shows "Yes, it's fixed" (no API call; just dismisses) and "Reopen"; before Resolved, "Withdraw" sits in an overflow menu with confirmation; Closed shows "Create follow-up". |
| R-5 | `/portal/account` | Account | §2 me, change-password | Name and email (read-only in MVP, D-016). Change password. Theme preference. |

### 3.3 Agent workspace

| ID | Route | Screen | API | Key content |
|---|---|---|---|---|
| W-1 | `/workspace` | Agent dashboard | §7 agent | Stat tiles: my open by status, unassigned in my teams, urgent. "Recently updated" list. Team Leads also get a team switcher linking to W-2. |
| W-2 | `/workspace/teams/:teamId/dashboard` | Team dashboard (Team Lead) | §7 team | Workload per agent (bar list), status breakdown, unassigned, urgent, open incidents touching the team |
| W-3 | `/workspace/queues/:queue` | **Queue (split view)** | §5.1 list | `:queue` = `mine` \| `unassigned` \| `team-{id}` \| `urgent` \| `all`. **Filter bar:** status, priority, category, assignee, requester, organization, created range, text. Sort menu. Dense table: number, title, requester, status, priority, assignee, last activity. Urgent rows get an accent stripe (L-10). Pagination (25/50/100). Refreshes on window focus and every 60 s while visible (Assumption AS-7). |
| W-4 | `/workspace/queues/:queue/tickets/:number` | **Ticket detail** (right pane at ≥ 1024 px, full page below) | §5.1 detail, timeline; §5.2 all commands; §5.3 | See §4 below |
| W-5 | `/workspace/tickets/:number` | Ticket detail (standalone) | Same as W-4 | Target of search jumps and email links. The same component as W-4, without the queue. |
| W-6 | `/workspace/tickets/new` | New ticket | §5.2 create, §8 lookups | **Requester picker** (default: me), category, team (pre-filled from the category, D-025, changeable), priority (default, D-026), optional assignee from the team, title, description, attachments |
| W-7 | `/workspace/incidents` | Incidents | §6 list | Status filter. "New incident". Active incidents first. |
| W-8 | `/workspace/incidents/:number` | Incident detail | §6 detail, tickets, updates, links, resolve | Header with status stepper (Investigating → Identified → Monitoring → Resolved). Description (staff-only). The create and edit form notes **"Title is visible to affected requesters"** (incident banner, I-1; readiness audit). **Updates feed.** "Post update" composer with a **"Visible to N requesters"** warning (I-2). Linked tickets table plus "N linked tickets you can't see". "Link tickets" dialog. **Resolve** (Team Lead only; hidden for Agents) dialog with the required message and "Also resolve linked tickets" checked by default (I-3). |
| W-9 | `/workspace/my-requests` (+ `/:number`) | My requests (V-6) | §4 (`/api/my`) | The portal screens R-2/R-4, rendered inside the workspace shell |
| W-10 | `/workspace/account` | Account | Same as R-5 | |

### 3.4 Admin

| ID | Route | Screen | API | Key content |
|---|---|---|---|---|
| A-1 | `/admin` | Admin dashboard | §7 admin | Users by kind, pending invitations, team sizes, inactive reference data. **No ticket figures** (D-008). |
| A-2 | `/admin/users` (+ `/:id`) | Users | §9 users | Filterable table. **User detail:** roles (staff), organization (requesters), deactivate/reactivate with confirmation. Your own Admin role and deactivation are disabled, with an explanation. |
| A-3 | `/admin/invitations` | Invitations | §9 invitations | Pending, expired and accepted tabs. "Invite" dialog: email, kind, roles or organization. Resend, revoke. |
| A-4 | `/admin/organizations` | Organizations | §9 | Table with type chip (Internal/External). Create and edit dialog. Deactivate. |
| A-5 | `/admin/teams` (+ `/:id`) | Teams & members | §9 teams | **Team detail:** members with a lead toggle, add member (staff picker), remove. A deactivation that would break routing shows the `409` reason inline. |
| A-6 | `/admin/categories` | Categories | §9 | Ordered list (sort order is editable with **move up/down buttons**, not drag only, per WCAG 2.5.7). Default team per category (D-025). |
| A-7 | `/admin/priorities` | Priorities | §9 | Rank order with the same move controls. "Urgent" flag. A "Default" radio (D-026). |
| A-8 | `/admin/settings` | Settings & branding | §9 settings | Provider name, logo upload/remove, primary colour picker with **live preview** of buttons and the top bar in light and dark themes, plus a **contrast check** (DESIGN_SYSTEM §3.3). Auto-close days (1–90). |
| A-9 | `/admin/audit-log` | Audit log | §9 audit | Filterable table: event, actor, target, time, IP |

---

## 4. Ticket detail (W-4/W-5) — the core screen

```
┌──────────────────────────────────────────────────────────────┬───────────────────────┐
│ #1001  Printer on 3rd floor offline         [In progress ▾]  │ PROPERTIES            │
│ Incident INC-12 banner (if linked)                           │ Status      In prog.  │
├──────────────────────────────────────────────────────────────┤ Assignee    A. Kim ▾  │
│ Timeline   [All | Public | Internal]                         │ Team        IT Ops ▾  │
│  ○ Created by Jane Doe · 2 h ago                             │ Priority    High ▾    │
│  💬 Jane Doe: description…                                   │ Category    Hardware ▾│
│  ⚙ Status New → Open (A. Kim)                                │ Urgency     High      │
│  🔒 INTERNAL NOTE  A. Kim: checked toner…  (tinted, labelled) │ ─────────────────     │
│  💬 A. Kim (public): Could you…                              │ REQUESTER             │
│                                                              │ Jane Doe · Finance    │
├──────────────────────────────────────────────────────────────┤ jane@…                │
│ [ Public reply | Internal note ]                             │ ─────────────────     │
│ ┌──────────────────────────────────────────────────────────┐ │ Created  Dec 13 09:14 │
│ │ Write a reply visible to the requester…                  │ │ First resp. 09:40     │
│ └──────────────────────────────────────────────────────────┘ │ ─────────────────     │
│ 📎 Attach      Send reply ▸   (+ set status after send ▾)    │ Actions ⋯             │
└──────────────────────────────────────────────────────────────┴───────────────────────┘
```

- **Header:** ticket number (display font), title (editable inline for staff, AS-4), status menu showing only **allowed** transitions (WORKFLOWS §2). The menu opens dialogs where a transition needs extra data:
  - Waiting: a reason
  - Resolve: a required public comment
  - In Progress without an assignee: prompts "Assign to me and start?"
- **New tickets (L-1):** while a ticket is `New`, a prominent **"Accept"** button is shown. Any other staff action also accepts it.
- **Properties panel:** each property is changed through a menu or picker that issues one command.
  - Assignee choices follow the matrix: Agents get "Assign to me" or "Unassign me"; Team Leads get any team member.
  - Team change opens the **Transfer** dialog with a required reason, recorded as an internal note (L-9).
  - Below 1440 px the panel moves into a collapsible section above the timeline.
- **Composer:** two clearly different modes.
  - **Public reply** uses the normal surface.
  - **Internal note** uses an amber-tinted surface, a lock icon and the label "Only staff can see this". The send button text changes to "Add internal note".
  - The mode never silently persists across tickets; it resets to Public reply.
  - The draft survives a `409` conflict and a navigation within the same tab (kept in memory only).
- **Actions menu:** Mark as duplicate (ticket search dialog, L-7 rules shown as validation), Link to incident, Close (Resolved only), Create follow-up (Closed only).
- **Closed tickets:** read-only, with a "Closed · {reason}" banner and a link to the duplicate original or the follow-up where applicable.

## 5. Shared states & feedback

| Situation | Pattern |
|---|---|
| Loading | **Skeletons** shaped like the content (N-3). Never a blank screen or a full-page spinner after the first load. Button spinners for commands. |
| Empty | An illustration-free empty state with a plain sentence and the next action, e.g. "No tickets waiting on you 🎉" or "This queue is clear". |
| Validation (`400 validation`) | Inline field errors from `errors`. Focus moves to the first invalid field, plus an error summary at the top for long forms. |
| Not found / no access (`404`) | P-7: "This ticket doesn't exist or you don't have access to it." |
| Forbidden (`403`) | Inline message on the action. The UI should already hide the action, so this is a fallback. |
| **Conflict (`409 concurrency-conflict`)** | A banner at the top of the ticket: "This ticket was updated by someone else." The **Reload** button keeps the composer draft and re-applies nothing automatically. |
| Invalid transition (`409 invalid-transition`) | An error snackbar with the server's `detail`, then a refresh of the ticket |
| Session expired (`401`) | Redirect to `/login?returnUrl=…` with the notice "Your session expired". The draft is lost (Assumption AS-8). |
| Rate limited (`429`) | A message with a countdown from `Retry-After` |
| Server / network error | A retry banner showing the `traceId` ("Reference: …") for support |
| Success | A snackbar (polite live region), e.g. "Reply sent". Undo is not offered (comments are immutable, AS-2). |

**Freshness:**
- There is no real-time push in MVP (SignalR is deferred).
- Lists refresh on window focus and every 60 s while visible (AS-7).
- Detail views refetch on focus and after each command. A refetch never touches the composer draft.

## 6. Responsive rules (N-7)

| Width | Name | Portal | Workspace | Admin |
|---|---|---|---|---|
| < 600 px | Compact | Single column. Lists as cards. Sticky bottom action on R-4 (Reply). | Drawer nav. Queue → detail as separate pages. Properties collapsible above the timeline. | Drawer nav. Tables become stacked rows. |
| 600 – 1023 | Medium | Single column, wider margins | Drawer nav. Separate pages. Table with fewer columns (number, title, status, priority). | Drawer nav |
| 1024 – 1439 | Expanded | Centered content | Icon rail. **Split view** (queue 40 % / detail 60 %). Properties inside the detail. | Icon rail |
| ≥ 1440 | Large | Centered content | Full sidebar. Split view plus a **properties side column**. | Full sidebar |

- Inputs on touch devices are **16 px** or larger, which prevents iOS zoom.
- Touch targets are ≥ 24×24 px (WCAG 2.5.8); the design target is 40 px on touch.
- Tested at 360, 768, 1024, 1440 and 1920 px, and with 200 % browser zoom.

## 7. Keyboard & focus (N-6)

**Focus:**
- On route change, focus moves to the page `h1` and the new title is announced.
- In split view, opening a ticket moves focus to the detail heading. `Esc` returns to the selected row.

**Workspace shortcuts:**

| Key | Action |
|---|---|
| `/` | Search |
| `j` / `k` | Next / previous ticket in the queue |
| `r` | Reply |
| `i` | Internal note |
| `?` | Shortcut help |

- Shortcuts are **active only when focus is not in a text field**. They can be turned off in Account (WCAG 2.1.4).
- Every action is reachable without shortcuts.

**Other rules:**
- Dialogs trap focus and return it to the trigger on close (Angular CDK a11y).
- Sticky headers and bars never hide the focused element (WCAG 2.4.11). `scroll-padding` accounts for them.

## 8. Assumptions

Assumption IDs use the `AS-` prefix (shared numbering across DATABASE, API_CONTRACTS and SCREENS) so they don't collide with admin screen IDs A-1 – A-9.

| ID | Assumption |
|---|---|
| AS-7 | Queues and dashboards poll every 60 s only while the tab is visible. Detail views refetch on focus. This is light enough for free-tier hosting (D-023). |
| AS-8 | Composer drafts are kept in memory only, never in browser storage, so internal-note text never persists on a shared machine. A drafts feature is post-MVP. |
| AS-9 | Requesters see the assignee's **display name** on public comments, but not the internal team structure. |
