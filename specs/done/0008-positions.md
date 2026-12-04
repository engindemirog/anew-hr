# Spec 0008 — Positions

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-04
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0008)
- Branch / worktree: `feature/0008-positions` · `anew-hr-0008`

## Intent

Hiring starts with an open job. Today HR has nowhere to record one, so no later hiring step
(criteria, applications, the pipeline of brief Screen 2) has anything to hang on. An HR Specialist or
HR Manager needs to write up a Position — title, unit, posting text — keep it as a draft while it is
shaped, then open it, and close it when hiring is done. A Hiring Manager needs to see the positions
they hire for, and nothing else. Success means:
- HR creates a position in under a minute and it gets its business id `POZ-YYYY-NNN` at once;
- two people creating positions at the same moment never get the same id or a gap;
- every position change is on record: who, when, what;
- every organization sees only its own positions.

It deliberately leaves out criteria extraction by the engine, candidates, applications, the pipeline
board, and units as managed records. Those are later specs; Constraints names where they connect.

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04 (sensitive areas S4, S5, S6: answered by
the agent and written here, as ADR-0001 allows):
- **Who manages positions.** HR Specialist and HR Manager, with the same rights (docs/domain.md,
  Personas: "HR Specialist opens positions"). The Administrator is a system role (users, languages)
  and gets no position access; no role is a superuser (docs/security.md). Employees get none.
- **Hiring Manager and ownership: in scope.** A position may name one hiring manager: an active user
  of the organization with the Hiring Manager role, chosen by HR. It is optional, because an
  organization may hire without one. A Hiring Manager sees only the positions that name them, read
  only (docs/security.md, Row-level rules). Every other position answers "not found" to them, as an
  unknown one does, so they cannot learn which positions exist. Doing this now sets the row-level
  rule before the pipeline builds on it.
- **Unit: plain text for now.** No Workforce module or Unit record exists yet. The unit is a required
  short text on the position, and the form suggests the units already used by the organization's
  positions. A managed Unit list belongs to the Workforce spec (org chart), which then turns these
  texts into unit records (backlog B-41). Rejected: a minimal unit list in this spec (it would design
  the org chart in passing and add a screen nobody asked for); no unit at all (the brief's data model
  and Screen 2 carry it).
- **Statuses.** *Draft* → *Open* → *Closed*, and *Closed* → *Open* again (reopen; hiring paused and
  resumed). A *Draft* can also be closed directly, which retires a draft made by mistake; positions are
  never deleted, so their ids are never reused. Nothing returns to *Draft*.
- **What can be edited.** Title, unit, hiring manager and posting text, only while *Draft*. After
  opening, the posting text is what later criteria and applications rest on (BR-02's evidence chain),
  so changing an open position is a later spec's decision (Constraints).
- **Opening needs content.** A draft may be saved with an empty posting text. Opening refuses until
  the posting text is filled.
- **Business id.** `POZ-<year>-<number>`: the year the position is created (UTC; the organization has
  no time zone yet), and the next number of that year in the organization, from 001. The number has at
  least three digits and grows past 999 (`POZ-2026-1000`) rather than refusing a thousandth position.
  It never changes and is never reused. A refused or failed creation takes no number.
- **Two people at once.** Editing a draft that someone else changed, opened or closed since it was
  loaded is refused with "changed meanwhile — reload"; nothing is silently overwritten. Two status
  changes at once: one succeeds, the other gets the same answer.
- **Record of changes.** Created, edited, opened, closed and reopened are each recorded with who,
  when, which position, and the status before and after. Append-only, like spec 0005's record. The
  record holds no posting text. Viewing it belongs to the later audit screens.
- **Posting text** is user content: stored and shown exactly as written, never translated (BR-12c),
  and shown as plain text with its line breaks, never as markup. A posting text of only spaces and
  line breaks counts as empty for opening. Title and unit are trimmed.
- **A hiring manager who leaves the role.** The position keeps naming them, and its details show the
  name. They see nothing while they are not an active Hiring Manager (role change or deactivation
  ends their sessions, spec 0005). Saving a draft that still names them is refused at the field until
  HR picks an eligible one or "None". The picker shows the active Hiring Managers' names only, no
  e-mail (data minimization).

Self-critique (agent, delegated, ADR-0001, 2026-12-04) — gaps found and folded in above: the hiring
manager who later leaves the role; whitespace-only posting text; trimming; the year at the New Year
boundary (UTC); the thousandth position; what the picker reveals. None left open.

## Requirements

1. An HR Specialist or HR Manager can create a position with a title, a unit, an optional hiring
   manager and a posting text. It starts as *Draft* and gets its business id (Clarify, Business id).
2. Creating or editing is refused, with the reason at its field and nothing changed, when:
   - the title is empty or longer than 150 characters (after trimming);
   - the unit is empty or longer than 100 characters (after trimming);
   - the posting text is longer than 20,000 characters;
   - the hiring manager is not an active Hiring Manager of the organization.
3. Business ids are unique within the organization and consecutive per year, even when several
   positions are created at the same moment. Each organization numbers its own positions.
4. HR Specialists and HR Managers see a list of all the organization's positions: business id,
   title, unit, hiring manager and status, newest first.
5. A *Draft* can be edited. An *Open* or *Closed* position cannot.
6. Status changes: open a *Draft* (refused while its posting text is empty), close a *Draft* or an
   *Open* position, reopen a *Closed* one. Any other change is refused. Each is confirmed first.
7. A change based on an outdated view (someone else changed the position since it was loaded) is
   refused with "changed meanwhile", and nothing is overwritten.
8. A Hiring Manager sees, in the same list and details, only the positions that name them, and can
   change nothing. Any other position answers "not found".
9. Administrators and Employees are refused every position action. A position of another
   organization answers "not found" to everyone (S4, BR-09).
10. Creating, editing, opening, closing and reopening each write one record: who, when, which
    position, kind, status before and after. The record only grows and holds no posting text.
11. Every new text exists in English and Turkish (BR-12) and lands in the text catalogue of spec 0006.

## User experience

- **Flow.**
  - Sidebar → **Recruiting** (HR Specialist, HR Manager, Hiring Manager; the brief's "İşe Alım") →
    **Positions** list.
  - Positions → **New position** (HR only; top right, as "+ Yeni Pozisyon" in brief Screen 2) → New
    position form: title, unit (with suggestions), hiring manager (a list of the organization's active
    Hiring Managers, or "None"), posting text → **Save draft** → the position's details.
  - Positions → a title → **Position details**: heading "<title> — POZ-YYYY-NNN" as in brief
    Screens 1–2; status badge; a details card (business id, unit, hiring manager, status, created,
    opened, closed); the posting text card. HR actions by status:
    - *Draft*: **Edit** (→ Edit position form, same fields → Save), **Open**, **Close**;
    - *Open*: **Close**; *Closed*: **Reopen**.
    Each status action opens a confirmation dialog naming the position and the effect.
- **States.**
  - Positions list: loading · list with status badges (*Draft* amber, *Open* green, *Closed* grey;
    the word always shown) · empty (HR: "No positions yet" with New position; Hiring Manager: "No
    positions name you as hiring manager") · error with retry · no permission.
  - New / Edit position: form · field errors · saving · changed meanwhile (edit) · server error · not
    found (edit of an unknown or invisible id) · no longer a draft (edit).
  - Position details: loading · details (with or without actions by role and status) · not found ·
    error with retry · no permission.
  - Status dialogs (open, close, reopen): confirm · saving · refused (posting text empty; changed
    meanwhile) · server error.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5 (Screens 1 and 2), in
  spec 0003's visual language: the dark sidebar with "Recruiting" selected, the white top bar with the
  screen title; the page heading row with the primary button right; the list as a table card like
  Users (spec 0005); business ids in the monospace accent style of the brief's ids (`#A-2041`); the
  details card as the brief's key-value "Değerlendirme bilgisi" card; dialogs as spec 0005's dialog.
  The positions screens are not drawn in the brief; they follow its frame, cards and badges.
- **Accessibility.**
  - Every field is labelled; the unit suggestions are a native suggestion list on a text field.
  - Dialogs trap focus, close with Escape and return focus to the control that opened them.
  - Saves, refusals and errors are announced; every action works from the keyboard.
  - A status is never shown by colour alone.

## Constraints & out of scope

- Sensitive area: S4 — tenant isolation (BR-09): positions are per organization.
- Sensitive area: S5 — access control (RBAC): new role rules and the Hiring Manager row-level rule.
- Sensitive area: S6 — audit log (BR-08): a new append-only record of position changes.
- Not S1: no candidate, application or engine output is touched.
- **Depends on:**
  - specs 0002, 0003, 0005 (sign-in, visual language, users and roles, dialog), shipped;
  - spec 0006 (language management, PR #8) holds the only migration slot (ADR-0002). This spec's BUILD
    starts after 0006 ships: it merges `main`, generates its migration on top of 0006's, and its new
    keys reach the text catalogue through 0006's embedded `en.json`.
- **Where later specs connect.**
  - Criteria (engine, posting-to-criteria converter): read an *Open* position's posting text.
  - Applications and the pipeline board (brief Screen 2): attach to *Open* positions; its "Position"
    selector lists them; the Hiring Manager row-level rule extends to their pipeline.
  - Workforce: turns the unit texts into Unit records (B-41).
  - Changing an *Open* position (posting text, hiring manager) and what that does to its criteria and
    applications: a later spec (B-42).
- **Out of scope:** criteria, candidates, applications, stages; deleting positions; a managed unit
  list; changing an *Open* position; several hiring managers per position; search, filters and paging
  of the list; viewing the record of changes; organization time zones.
- **Limits:** title 150, unit 100, posting text 20,000 characters. Up to 500 positions per
  organization shown without paging in v1, as Users.
- **Split:** not needed — one capability (positions), 10 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each create a position with title, unit, posting text and optionally a hiring manager. It is *Draft* with id `POZ-<UTC year>-<NNN>`, the next number of that year in the organization, starting at `001`. A position created at 2026-12-31 23:59:59 UTC gets `POZ-2026-…`; one at 2027-01-01 00:00:00 UTC gets `POZ-2027-001`. The 1000th of a year gets `POZ-<year>-1000`.
- [x] AC-2 — Positions created at the same moment in one organization get distinct, consecutive numbers with no gap. A refused or failed creation takes no number. Two organizations each start at `001`.
- [x] AC-3 — Create and edit are refused, with the reason at the field and nothing changed: empty or 151-character title, empty or 101-character unit, a 20,001-character posting text, and a hiring manager who is not an active Hiring Manager of the organization (another role, deactivated, or another organization's user). 150, 100 and 20,000 characters are accepted.
- [x] AC-4 — HR Specialists and HR Managers see every position of their organization with id, title, unit, hiring manager and status badge, newest first, and the empty state when there is none.
- [x] AC-5 — A *Draft* is edited and the details show the new values. Editing an *Open* or *Closed* position is refused. An edit based on a view that is out of date (the position was edited, opened or closed since) is refused with "changed meanwhile", and the other change stays.
- [x] AC-6 — Open (from *Draft*), close (from *Draft* or *Open*) and reopen (from *Closed*) work after confirmation. Opening with an empty posting text is refused with its reason. Every other change (open an *Open* one, close a *Closed* one, any return to *Draft*) is refused. Two status changes of one position at the same moment: exactly one succeeds, the other gets "changed meanwhile".
- [x] AC-7 — A Hiring Manager sees in the list and details only the positions that name them, with no create, edit or status action, and every such request of theirs is refused. Any other position's id answers "not found", exactly as an unknown id does.
- [x] AC-8 — An Administrator and an Employee are refused every position request, see no Recruiting entry, and see the no-permission state on the positions address. A position id of another organization answers "not found" to every role and action, and changes nothing.
- [x] AC-9 — Create, edit, open, close and reopen each write exactly one record with actor, time, position, kind and the status before and after; a refused action writes none. No record can be changed or removed, and none holds posting text.
- [x] AC-10 — Positions, New position, Edit position, Position details and the status dialogs show every state listed in User experience, in English and Turkish, within the brief's frame (Design reference). The posting text is shown as plain text with its line breaks; markup in it is shown as written, never interpreted. Fields are labelled, dialogs trap and return focus, messages are announced, and every action works from the keyboard. Every new key is in both locale files and in the text catalogue.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 (each re-reviewed: rounds 2–4); VERIFY 2 rounds |
| Review findings: real / noise / deferred | 10 / 9 / 4 (review and VERIFY; B-49, B-50, note on B-42, Info-5 on B-49) |
| Regressions introduced | 1 — fix-2 took the creation time after the counter wait, so time and id year could disagree at New Year (review round 3, Low-1), fixed before merge |
| Bugs escaped to production | 0 (not deployed yet) |
