# Spec 0003 — Visual design foundation

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0003)

## Intent

ANEW HR is built in public, and people following the challenge judge it by what they see. Today the
screens show the browser's default styling, which hides the product the domain brief describes. The
brief's mockups (§6) fix the visual language:
- a dark navigation sidebar with a violet current item;
- a white top bar that names the screen and the signed-in person;
- light pages with white cards;
- coloured pill badges for verdicts and states;
- a violet primary action.

Success means every existing screen looks like it belongs in those mockups, in English and Turkish,
on wide and narrow screens, while all existing behaviour stays exactly as it is. Every later spec
then reuses this foundation instead of inventing its own look. It deliberately adds no new
behaviour, no dark mode and no screens for modules that do not exist yet.

Clarify decisions — agent (delegated, ADR-0001), on the owner's instruction "the product must look
like the mockups", 2026-12-04:
- **Design reference:** the brief's mockups. Their information architecture and visual language
  are binding; their sample data is not.
- **Navigation:** shows only destinations that exist and that the person may use. Modules from the
  mockups that are not built yet (Hiring, Talent pool, Employees, Leave) are not shown, so there
  are no dead links.
- **Setup and Sign in:** the mockups do not show these screens, so they use the same visual
  language as a centred card on the page background, without the sidebar.
- **Timing:** this spec builds on the screens of spec 0002 and starts its BUILD once 0002 ships.

## Requirements

1. Every screen of a signed-in person sits in the application frame of the reference:
   - **Sidebar:** dark, with the "ANEW HR" mark ("HR" accented) and the navigation, the current
     item highlighted. Its footer holds the product version and the organization name.
   - **Top bar:** white. It shows the screen title on the left, and on the right the person's name,
     their role and a circle with their initials.
2. Navigation lists only the destinations the person can open: Dashboard for everyone, Users for an
   Administrator. The current destination is marked visually and for assistive technology.
3. The Dashboard shows the system status from spec 0001 as a card. Healthy, degraded and error each
   show their own badge colour. The error state keeps its retry action.
4. The Users screen shows the users in a table inside a card, with each role as a badge. Its loading,
   error and no-permission states are cards in the same language.
5. Setup and Sign in show a centred card on the page background, with the "ANEW HR" mark, labelled
   fields and a full-width primary button. Field errors appear under their field, and messages
   (invalid credentials, locked, session ended, organization ready) appear as tinted panels.
6. The language switch is a two-option control. The selected language is visible by shape or weight
   as well as colour, which resolves B-12. It sits in the top bar, and in the card on Setup and
   Sign in.
7. Colours, type and shapes follow the reference:
   - page `#f1f5f9`, sidebar `#0f172a`, accent `#7c3aed`, text `#0f172a`, muted text `#64748b`;
   - cards white with a light border and rounded corners;
   - badge pairs: green `#d1fae5`/`#065f46`, amber `#fef3c7`/`#92400e`, red `#fee2e2`/`#991b1b`,
     violet `#ede9fe`/`#5b21b6`;
   - a sans-serif system font.

   Where the reference would break WCAG AA contrast, the nearest compliant shade is used.
8. Every interactive element shows a visible focus ring in the accent colour. On every signed-in
   screen a "Skip to content" link is the first stop for the keyboard.
   Clarified at plan approval (R-10) — agent (delegated, ADR-0001), 2026-12-04: the skip link is on
   signed-in screens only. Setup and Sign in have no repeated navigation to skip (WCAG 2.4.1), and
   spec 0001's keyboard-order test there stays unchanged (AC-11).
9. **Narrow screens.** Below 768 px wide, the sidebar folds into a menu button in the top bar, which
   opens and closes the navigation. Nothing scrolls sideways at 360 px wide.
10. All existing behaviour, texts and keyboard paths from specs 0001 and 0002 stay as they are.
    New texts exist in English and Turkish (BR-12).

## User experience

- **Flow.** Unchanged from specs 0001 and 0002. Only the presentation changes.
- **States.** Every state listed in specs 0001 and 0002, each in the new visual language:
  - Setup: form, field errors, submitting, server error.
  - Sign in: form, field errors, submitting, invalid credentials, locked, server error, session ended.
  - Dashboard: status loading, healthy, degraded, error with retry.
  - Users: loading, list, error with retry, no permission.
  - Navigation (narrow screens): menu closed and menu open.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pages 4–5: Screens 1–3,
  the candidate assessment, the hiring pipeline and the talent pool.
- **Accessibility.**
  - WCAG 2.2 AA contrast for every text and badge.
  - A visible focus ring, and the skip link.
  - `aria-current` on the current navigation item.
  - The menu button reports whether the menu is open, and focus returns to the button when the
    menu closes.
  - Layout holds at 200 % zoom.

## Constraints & out of scope

- **Depends on:** spec 0002 shipped (its screens are restyled here).
- **Out of scope:**
  - Dark mode.
  - Custom logo artwork.
  - Screens for modules that are not built.
  - Animations beyond focus and hover.
  - A component library for later specs beyond what these screens use.
- **Renumbering:** this spec takes number 0003. OTP moves to 0004, user management to 0005 and
  languages to 0006 — agent (delegated, ADR-0001), 2026-12-04.

## Acceptance criteria

- [x] AC-1 — Every signed-in screen shows the sidebar (mark with accented "HR", navigation, footer with version and organization name) and the top bar (screen title; name, role and initials circle), matching the reference layout.
- [x] AC-2 — An Administrator sees Dashboard and Users in the navigation. Any other role sees only Dashboard. The current item is highlighted and carries `aria-current="page"`.
- [x] AC-3 — The Dashboard status card shows loading, healthy (green badge), degraded (amber badge) and error (red badge, with a retry that asks again).
- [x] AC-4 — The Users screen shows the list as a table in a card with role badges. Loading, error with retry and no-permission each appear as a card.
- [x] AC-5 — Setup and Sign in show the centred card with the mark, labelled fields and a full-width primary button. Each field error sits under its field. Invalid credentials, locked, session ended and organization ready each appear as a tinted panel.
- [x] AC-6 — The language switch shows the selected language by weight or shape as well as colour, in the top bar and on Setup and Sign in. Switching keeps every behaviour from spec 0001 AC-4.
- [x] AC-7 — Every text and badge colour pair used meets WCAG AA (4.5:1 for normal text, 3:1 for large text). The page, sidebar, accent and badge colours are the reference values or their nearest compliant shade.
- [x] AC-8 — Every interactive element shows a visible accent focus ring. On every signed-in screen the first Tab reaches "Skip to content", which moves focus to the main content.
- [x] AC-9 — At 1280 px and 1440 px wide the frame matches the reference. Below 768 px the navigation sits behind a menu button that opens, closes with Escape and returns focus. At 360 px wide and at 200 % zoom nothing scrolls sideways.
- [x] AC-10 — Every state listed in User experience is captured in English and Turkish, at 1440 px, and compared with the reference. Narrow navigation is also captured at 360 px. The screenshots are published on the delivery dashboard.
- [x] AC-11 — The behaviour tests of specs 0001 and 0002 pass with unchanged assertions.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (AC-8 clarified at plan approval, R-10) |
| Fix rounds | 2 (review round 1; VERIFY round 1) |
| Review findings: real / noise / deferred | 7 / 4 / 1 |
| Regressions introduced | 0 (spec 0001/0002 tests unchanged and green) |
| Bugs escaped to production | 0 (not deployed; waits for spec 0004) |
