# Design System

**Status:** Approved (D-030), 2026-12-13.
**Phase:** 3 — Planning only.
**Basis:**
- UI preferences (D-028): light and dark themes; "calm pro tool with bold moments"
- Angular Material / CDK 22 (D-019)
- N-3 (bundle budget), N-6 (WCAG 2.2 AA)
- CSP (no CDNs, self-hosted fonts)

---

## 1. Principles

1. **Calm by default, bold at moments.** Neutral surfaces, borders rather than shadows, compact density where people work all day. Personality appears in a few deliberate places:
   - an expressive **display typeface** for page titles, ticket numbers and dashboard figures
   - confident **status colour**
   - an **accent stripe** on urgent work
   - a celebratory "resolved" moment
2. **Status is never colour alone.** Every status or priority shows **icon + label + colour**.
3. **Staff-only means visibly different.** Internal notes and staff-only data have a distinct tinted surface and a lock icon (SCREENS §4).
4. **Two densities.** The workspace and admin are compact (people scan lots of rows). The portal is comfortable (occasional visitors, often on phones).
5. **Accessible by construction.** Tokens are pre-checked for contrast (§3), and components come from Angular Material and the CDK, which handle ARIA and focus behaviour.

## 2. Foundations

### 2.1 Typography (self-hosted, OFL-licensed, free)

| Role | Font | Use |
|---|---|---|
| **Display** | **Space Grotesk** (500/700) | Page titles, ticket and incident numbers, stat-tile numbers. This is the "bold" note. |
| **UI / body** | **Inter** (variable) | Everything else |
| **Mono** | **JetBrains Mono** | Trace IDs, file sizes, log snippets in comments |

Fonts are self-hosted, subset to Latin, as WOFF2 with `font-display: swap`. Only Inter is preloaded. The enforced 500 KB budget (N-3, D-043) covers **JS + CSS** only. That is what the Angular budget measures and CI checks. Font sizes are reported separately in each PR (D-045).

**Type scale** (rem, with a 16 px root):

| Token | Size / line height | Weight | Use |
|---|---|---|---|
| `display-lg` | 2.25 / 2.75 | Space Grotesk 700 | Dashboard hero numbers |
| `display-md` | 1.75 / 2.25 | Space Grotesk 700 | Page titles (portal) |
| `title-lg` | 1.375 / 1.875 | Space Grotesk 500 | Page titles (workspace), ticket number + title |
| `title-md` | 1.125 / 1.5 | Inter 600 | Section headings, dialog titles |
| `body-lg` | 1 / 1.5 | Inter 400 | Portal body, **all inputs on touch** |
| `body-md` | 0.875 / 1.25 | Inter 400 | Workspace body, tables |
| `label` | 0.8125 / 1.125 | Inter 500 | Chips, buttons (compact), table headers |
| `caption` | 0.75 / 1 | Inter 400 | Timestamps, helper text. **Never the only carrier of essential information.** |

### 2.2 Spacing, shape, elevation, motion

- **Spacing:** a 4 px grid. Tokens `space-1`…`space-8` = 4, 8, 12, 16, 24, 32, 48, 64 px.
- **Density:** Material density `-2` in the workspace and admin, `0` in the portal and public pages.
- **Radius:** `radius-sm` 6 px (inputs, buttons), `radius-md` 10 px (cards, dialogs), `radius-lg` 16 px (portal hero cards). Chips are fully rounded.
- **Elevation:** surfaces are separated by **1 px borders** and canvas-versus-surface contrast. Shadows only appear on floating layers (menus, dialogs, snackbars).
- **Motion:**
  - 150 ms for small changes and 250 ms for panels, with standard easing.
  - The "resolved" moment is a 400 ms check-mark draw.
  - Under `prefers-reduced-motion`, everything becomes an instant cross-fade.

### 2.3 Icons

- Material Symbols (Rounded), included as **individual SVGs registered through `MatIconRegistry`**. Only icons actually used are bundled.
- The full icon font is not used, because it would break the N-3 budget, and loading it from a CDN would break the CSP.
- Icons next to text are `aria-hidden`. Icon-only buttons have an `aria-label` and a tooltip.

## 3. Colour

### 3.1 Token tiers

| Tier | Example | Rule |
|---|---|---|
| Reference | `--sd-ref-blue-600: #2F5BEA` | Raw palette. Never used directly in components. |
| **System (semantic)** | `--sd-sys-surface`, `--sd-sys-on-surface`, `--sd-sys-brand`, `--sd-sys-status-waiting-bg` | Themed per light and dark. Mapped onto Angular Material's M3 system tokens (`--mat-sys-*`) so Material components follow automatically. |
| Component | `--sd-timeline-internal-bg` | Only when a component needs a variation |

- Themes switch via `color-scheme` and a `data-theme` attribute on `<html>`.
- The default follows the OS (`prefers-color-scheme`). A toggle in the top bar and Account cycles System → Light → Dark. The choice is stored in `localStorage` (not sensitive).

### 3.2 Core palette (contrast verified 2026-12-13)

| System token | Light | Dark | Checked |
|---|---|---|---|
| `canvas` (app background) | `#F7F8FA` | `#0F1115` | — |
| `surface` (cards, panes) | `#FFFFFF` | `#16181D` | — |
| `on-surface` (text) | `#1A1D23` | `#E8EAEE` | 16.9 : 1 / 14.7 : 1 |
| `on-surface-muted` | `#5B6170` | `#A0A6B3` | 6.2 : 1 / 7.3 : 1 |
| `border` (decorative dividers) | `#D5D9E0` | `#343842` | Decorative only |
| `input-border` (form controls) | `#8A909C` | `#6B7280` | 3.2 : 1 / 3.7 : 1 (≥ 3 : 1 non-text) |
| **`brand`** (default; replaceable by branding) | `#2F5BEA` | `#8FA8FF` | 5.5 : 1 / 7.8 : 1 on surface |
| `on-brand` | `#FFFFFF` | `#0F1115` | 5.5 : 1 / 8.3 : 1 |
| `focus-ring` | = brand | = brand | ≥ 3 : 1, 2 px outline + 2 px offset |
| **`accent`** (personality: coral) | Fill `#FF6B4A` (**decorative only**, 2.8 : 1); text `#C2410C` | Text and fill `#FF9A80` | 5.2 : 1 / 8.6 : 1 for text |
| `danger` text | `#B3261E` | `#F2B8B5` | 6.5 : 1 / 10.4 : 1 |
| `success` text | `#166534` | `#BBF7D0` | 7.1 : 1 / ≥ 7 : 1 |
| `internal-note` surface / border | `#FFF7E0` / `#D97706` | `#2A2414` / `#F59E0B` | Text 15.8 : 1 / 12.8 : 1; border 3.2 : 1 / 8.3 : 1 |

**Where the coral accent appears:**
- the urgent-row stripe (paired with the Urgent badge, so it is never the only signal)
- the active-nav indicator
- the stat-tile highlight for "Waiting on you"
- the resolved-moment check mark

All of these are decorative or redundant, so the fill's 2.8 : 1 is acceptable.

### 3.3 Provider branding (D-006 branding lite)

- The admin sets **one primary colour** (A-8). It replaces `brand` in light mode.
- The dark-mode brand is **derived automatically**: same OKLCH hue and chroma, lightness raised until it reaches ≥ 4.5 : 1 on the dark surface.
- `on-brand` is chosen as black or white, whichever has higher contrast.
- **Contrast gate:** the settings screen rejects a colour that gives less than **4.5 : 1** against white in light mode. The message suggests the nearest darker shade that passes. The rule is the same server-side (validation on `PUT /api/admin/settings`).
- Branding touches only: the logo, the top-bar accent, primary buttons, links, the focus ring and selected states. Status colours are **never** themeable.

## 4. Status & priority language

**Ticket statuses.** Text on tinted background, with the contrast shown for light / dark. Status names are shown in sentence case in the UI ("In progress"), per §6.

| Status | Icon | Light fg / bg | Dark fg / bg | Contrast |
|---|---|---|---|---|
| New | `fiber_new` | `#1E40AF` / `#DBEAFE` | `#BFDBFE` / `#1E3A8A` | 7.2 / 7.3 |
| Open | `radio_button_unchecked` | `#3730A3` / `#E0E7FF` | `#C7D2FE` / `#312E81` | 8.1 / 7.7 |
| In Progress | `progress_activity` | `#6D28D9` / `#EDE9FE` | `#DDD6FE` / `#4C1D95` | 6.0 / 7.9 |
| Waiting | `pause_circle` | `#92400E` / `#FEF3C7` | `#FDE68A` / `#78350F` | 6.4 / 7.3 |
| Resolved | `check_circle` | `#166534` / `#DCFCE7` | `#BBF7D0` / `#14532D` | 6.5 / 7.5 |
| Closed | `lock` | `#374151` / `#E5E7EB` | `#D1D5DB` / `#374151` | 8.3 / 7.0 |

**Priorities.** The seeded set is shown below. Admin-created priorities get the Normal style unless flagged Urgent.

| Priority | Style |
|---|---|
| Urgent | **Solid** badge: white on `#B91C1C` (6.5 : 1), the same in light and dark, `priority_high` icon, plus the coral row stripe in queues |
| High | `#9A3412` on `#FFEDD5` (6.4) / dark `#FED7AA` on `#7C2D12` (6.9), `keyboard_double_arrow_up` icon |
| Normal | Neutral outline badge |
| Low | Muted text, `keyboard_double_arrow_down` icon |

Incident statuses reuse the same pattern:

| Incident status | Styled like |
|---|---|
| Investigating | Waiting |
| Identified | In Progress |
| Monitoring | Open |
| Resolved | Resolved |

## 5. Components

### 5.1 From Angular Material / CDK (themed, not re-implemented)

- **Buttons:** filled = primary action (one per view), tonal, outlined, text, icon.
- **Inputs:** form field (outline appearance), select, autocomplete (pickers), datepicker.
- **Choice controls:** checkbox, radio, slide toggle.
- **Overlays:** dialog, menu, tooltip, snackbar.
- **Data display:** table, sort, paginator, chips, tabs.
- **Layout:** sidenav (shell), progress bar and spinner.
- **CDK:** a11y (`FocusTrap`, `LiveAnnouncer`, `FocusMonitor`), overlay, layout (`BreakpointObserver`), `cdk-text-field` autosize.

### 5.2 Custom components (`shared/ui`)

| Component | Purpose & key rules |
|---|---|
| `sd-page-header` | Title (display font), optional number, breadcrumbs or back link, action slot |
| `sd-status-chip` | Icon + label + colours from §4. A `requester` input switches to requester wording (§6). |
| `sd-priority-badge` | §4. Urgent is solid. |
| `sd-ticket-number` | `#1001` / `INC-12` in the display font. A copy-link button on hover or focus. |
| `sd-avatar` | Initials on a hashed neutral tint (no photos in MVP). The name is always shown or available as accessible text. |
| `sd-timeline` / `sd-timeline-item` | Kinds: comment (public), **internal note** (amber surface, lock, "Internal" label), system event (compact single line, muted), incident update (link icon, "From INC-12"). Ordered oldest first, and paged from the end for long threads. |
| `sd-composer` | Public / Internal mode tabs (SCREENS §4), autosize textarea, attachment picker **with a button** (drag-and-drop is an extra, WCAG 2.5.7), file chips showing type, size and allowlist errors, character count near the limit, optional "set status after sending" menu |
| `sd-attachment-list` | Name, size, type icon. Download through the API. No inline preview in MVP (forced download, N-8). |
| `sd-filter-bar` | Chips for active filters with remove buttons, "Add filter" menu, clear all. Writes to query parameters. |
| `sd-property-panel` | Label/value rows. Each editable row is a button that opens a menu or picker (single command). |
| `sd-stat-tile` | Label, big number (display font), optional delta or link. The `highlight` variant gets the coral top bar. |
| `sd-empty-state` | Icon, one sentence, optional action. No illustrations in MVP. |
| `sd-skeleton` | Row, card, timeline and panel shapes. Shimmer is disabled under reduced motion. |
| `sd-problem-banner` | Maps API `code` values to messages and actions (SCREENS §5). Shows the `traceId` for server errors. |
| `sd-incident-banner` | On tickets: "Part of INC-12 · Identified", linking to the incident (staff) or showing the public title only (requester) |
| `sd-confirm-dialog` | For destructive or irreversible actions: withdraw, close, deactivate, mark duplicate, bulk resolve. The confirm button text names the action ("Withdraw ticket"), never "OK". |
| `sd-theme-toggle` | System / Light / Dark |

## 6. Content & voice

- Plain, friendly and brief. Use sentence case everywhere. Address requesters as "you".
- Error messages say what happened and what to do next.
- **Requester-facing status wording** (staff see the internal names):

| Internal | Requester sees |
|---|---|
| New | Received |
| Open / In Progress | Open / In progress |
| Waiting (OnRequester) | **Waiting on you** |
| Waiting (OnThirdParty) | Waiting on a third party |
| Resolved | Resolved — confirm or reopen |
| Closed (Resolved / AutoClosed) | Closed |
| Closed (Duplicate) | Closed — duplicate |
| Closed (Withdrawn) | Withdrawn |

- **Dates:**
  - Within 7 days: relative ("2 h ago"), with the absolute local time in a tooltip and in the accessible label.
  - Older: absolute ("Dec 13, 2026, 09:14").
  - Formatted with the browser locale and time zone (N-13).

## 7. Accessibility checklist (WCAG 2.2 AA, N-6)

| Criterion | How it is met |
|---|---|
| 1.4.3 / 1.4.11 contrast | Tokens pre-verified (§3–§4). Branding gate (§3.3). |
| 1.4.1 use of colour | Icon + label on every status, priority and urgent marker |
| 1.4.10 / 1.4.4 reflow and zoom | Layouts tested at 320 CSS px and 200 % zoom (SCREENS §6) |
| 2.1.1 / 2.1.4 keyboard and shortcuts | Everything is keyboard-operable. Single-key shortcuts only outside text fields, and they can be turned off. |
| 2.4.3 / 2.4.7 / 2.4.11 focus | Logical order, visible 2 px focus ring, no sticky element obscuring focus |
| 2.5.7 dragging | Every drag interaction (reorder, file drop) has a button alternative |
| 2.5.8 target size | At least 24 × 24 px (40 px design target on touch) |
| 3.3.1 / 3.3.3 errors | Inline messages linked via `aria-describedby`, plus an error summary on long forms |
| 3.3.7 redundant entry | Pickers and pre-fills (requester, team from category); no re-typing of known data |
| 3.3.8 accessible authentication | Paste and password managers allowed; no CAPTCHA puzzles; "show password" toggle |
| 4.1.3 status messages | Snackbars and "saved" or "sent" confirmations go through `LiveAnnouncer` (polite) |

**Automated checks:**
- axe-core runs in component and E2E tests in CI (N-6).
- A manual keyboard and screen-reader pass (NVDA + Chrome) is done per release.

## 8. Implementation notes (for later phases — no code now)

- **Theme files:** in `src/web/src/styles/`: `_tokens.scss` (reference + system, light and dark), `_material-theme.scss` (Material M3 `mat.theme` mapped to the tokens), `_typography.scss`.
- **Custom properties:** components read `--sd-sys-*` only. A check forbids hex colours outside the token files: a small custom `npm run check:colors` script, run as part of `npm run lint`, with no extra package (D-045).
- **Branding:** applied at bootstrap from `GET /api/branding`. It sets the `--sd-sys-brand*` properties on `<html>`. This is allowed under the CSP, since `style-src` includes `'unsafe-inline'` (D-022).
