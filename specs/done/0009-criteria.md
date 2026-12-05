# Spec 0009 — Criteria

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-04
- Mode: lite
- Plan: `specs/plans/0009-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0009)
- Branch / worktree: `feature/0009-criteria` · `anew-hr-0009`

## Intent

A position says what the job is; its criteria say what a candidate must, or may, bring. Every later
hiring step rests on them: the match matrix of brief Screen 1 has one row per criterion, and each row
needs evidence (BR-02). So a criterion has to be something a person can check. Today a position has no
criteria. An HR Specialist or HR Manager needs to write the criteria of a draft position: each one a
short requirement, marked *Required* or *Preferred*, with a note on how it can be verified. They also
need to put them in order and to correct or remove them while the position is still a draft. The
position's Hiring Manager needs to read them. Success means:
- HR sets up a position's criteria on its details screen, with no second screen;
- once the position is open, its criteria stand still, so later assessments are measured against
  the same list;
- every criteria change is on record: who, when, what;
- every organization sees only its own criteria.

It deliberately leaves out the engine's posting-to-criteria converter, candidates, applications and
the match matrix. Constraints names where they connect.

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04 (sensitive areas S4, S5, S6: answered by
the agent and written here, as ADR-0001 allows):
- **Who manages criteria.** HR Specialist and HR Manager, with the same rights, as for positions
  (spec 0008). The Hiring Manager named on a position reads its criteria and changes nothing. Every
  other position answers "not found" to them, as in spec 0008. Administrators and Employees get no
  access. No role is a superuser.
- **When criteria can change: only while the position is a *Draft*.** This follows spec 0008: a
  draft is edited, an open or closed position is not. Applications attach to *Open* positions, and
  their assessments are made against the criteria. Changing the criteria of an open position, and
  what that does to assessments already made, is decided with the matrix (backlog B-46, extending
  B-42). Rejected: editing in *Open* now (assessments would silently refer to a list that has
  changed).
- **Opening is not tied to criteria.** Opening a draft with no criteria stays allowed, exactly as in
  spec 0008. Requiring at least one *Required* criterion changes 0008's opening rule. That is worth it
  only once applications exist, so it goes to the applications spec (backlog B-48).
- **What a criterion holds.** A text of up to 200 characters, for example "5+ years of backend
  experience". A type, *Required* or *Preferred*. A verifiability note of up to 500 characters, which
  says how the criterion can be checked, for example "CV, experience section; reference call". The
  note is **required**: the product's claim is that every decision has evidence, and a criterion
  nobody can check gives the matrix nothing to rest on. Text and note are trimmed. The note may span
  lines; the text is one line.
- **Order.** Criteria have an order, set by HR with "move up" and "move down", one step at a time.
  The order is the order of the matrix rows later. A new criterion goes last. Rejected:
  drag-and-drop only, because it has no keyboard path. Rejected: ordering by type, because HR wants
  the most important criterion first.
- **Limits.** At most 30 criteria per position. Brief Screen 1 shows 9, and every criterion costs an
  engine evaluation per candidate later. The same text twice in one position is refused. The check
  ignores letter case and the spaces around the text. Two identical matrix rows could not be told
  apart.
- **Removing.** A removed criterion leaves the position's list at once. The rest close the gap and
  keep their order. It is kept as removed, not erased, so its change records still point at
  something, and the converter can later count suggestions a human removed (BR-10). A removed
  criterion cannot be restored. Adding it again creates a new criterion.
- **Two people at once.** The criteria are part of their position: any criteria change counts as a
  change of the position. A change based on an outdated view of the position is refused with
  "changed meanwhile — reload", and nothing is overwritten. That covers another criteria change, a
  position edit, and a status change. Of two changes at the same moment, one succeeds.
- **Record of changes.** Added, edited, moved and removed are each recorded. A record holds who,
  when, which position, which criterion, the kind of change, the type before and after, and the
  place before and after. It is append-only, like spec 0008's record. Like that record, it holds no
  free text, neither the criterion text nor the note. Viewing it belongs to the later audit screens.
- **Criterion text and note are user content.** They are stored and shown exactly as written, never
  translated (BR-12c). They are shown as plain text, never as markup. The type names are product
  texts and are translated.

Self-critique (agent, delegated, ADR-0001, 2026-12-04). Gaps found and folded in above or below:
- the duplicate check's handling of case and spaces;
- a removed criterion's id (it answers "not found");
- a criterion id that belongs to another position of the same organization;
- moving the first criterion up or the last one down;
- the 30-criterion boundary;
- a criteria change racing a status change;
- what the Hiring Manager sees on a draft;
- spec 0008's forward note that the converter reads an *Open* position. It must now read a *Draft*
  (Constraints).

None left open.

## Requirements

1. An HR Specialist or HR Manager can add a criterion to a *Draft* position with a text, a type
   (*Required* or *Preferred*) and a verifiability note. It goes last in the position's order.
2. Adding or editing is refused, with the reason at its field and nothing changed, when:
   - the text is empty or longer than 200 characters (after trimming), or holds a line break;
   - the note is empty or longer than 500 characters (after trimming);
   - the type is missing or unknown;
   - another criterion of the same position has the same text (ignoring letter case and surrounding
     spaces).
3. Adding a 31st criterion to a position is refused with its reason.
4. HR can edit a criterion's text, type and note, remove it, and move it one place up or down. The
   first cannot move up and the last cannot move down. After a removal the rest keep their order,
   with no gap.
5. Every criteria change is refused on an *Open* or *Closed* position.
6. A criteria change based on an outdated view of the position is refused with "changed meanwhile",
   and nothing is overwritten. The outdated view may come from another criteria change, a position
   edit or a status change.
7. Everyone who may see a position sees its criteria in order on its details, with type and note. That
   is HR, and the Hiring Manager it names. The Hiring Manager can change nothing.
8. Administrators and Employees are refused every criteria action. A position or criterion of
   another organization answers "not found" to everyone (S4, BR-09). So do a removed criterion, and a
   criterion addressed through a position it does not belong to.
9. Adding, editing, moving and removing each write one record: who, when, which position, which
   criterion, kind, type before and after, place before and after. The record only grows and holds no
   free text.
10. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Sidebar → **Recruiting** → **Positions** → a title → **Position details** (spec 0008). A new
    **Criteria** card sits below the posting text card.
  - The card's heading shows the counts, for example "Criteria · 6 · 4 required, 2 preferred". On a
    *Draft*, HR sees **Add criterion** at the card's top right.
  - Each criterion is a row in the style of brief Screen 1's matrix rows:
    - left: its text in bold with its type badge;
    - right: its verifiability note in the muted italic of the brief's evidence column;
    - for HR on a *Draft*: **Move up**, **Move down**, **Edit** and **Remove** at the row's end.
  - **Add criterion** and **Edit** open the criterion dialog (spec 0005's dialog). It has a text
    field, a type choice (*Required* / *Preferred*, radio buttons, *Required* preselected on Add) and
    a note field (multi-line). Saving closes it, and the card shows the new list.
  - **Remove** opens a confirmation dialog naming the criterion. Confirming removes it.
  - **Move up / Move down** act at once, without a dialog. Focus stays on the moved row's same button.
    When that button no longer applies (the row is now first or last), focus goes to the row's other
    move button.
- **States.**
  - Criteria card:
    - loading (with the details);
    - list;
    - empty for HR on a *Draft*: "No criteria yet", with a line on what a criterion is, and
      **Add criterion**;
    - empty otherwise: "No criteria were set for this position";
    - read-only: HR on an *Open* or *Closed* position, with the line "Criteria are fixed once the
      position is open", and the Hiring Manager on any status;
    - limit reached: at 30, **Add criterion** is unavailable and the card says why;
    - moving (the row's buttons wait);
    - move refused: changed meanwhile, or no longer a draft, announced with reload.
  - Criterion dialog (add, edit):
    - form;
    - field errors (empty, too long, line break, duplicate, type);
    - saving;
    - limit reached (add);
    - changed meanwhile;
    - no longer a draft;
    - not found (edit of a criterion removed meanwhile);
    - server error.
  - Remove dialog: confirm · removing · changed meanwhile · no longer a draft · not found · server
    error.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, p. 4 (Screen 1, the
  criterion–evidence card), in spec 0003's visual language, inside spec 0008's Position details.
  The Criteria card is drawn like Screen 1's matrix card: one row per criterion, its name bold on the
  left with a pill badge, and the muted italic text in the right column. Type badges are upper case
  like verdict badges, but neutral. They never use the green, amber or red of `Met`, `Uncertain` or
  `NotMet`, so a type is never mistaken for a verdict. The brief draws no criteria editor. The dialogs
  are spec 0005's dialog, and the row buttons are the app's secondary buttons.
- **Accessibility.**
  - Every field is labelled; the type choice is a radio group with a legend.
  - Row buttons carry the criterion in their accessible name ("Move '5+ years backend' up").
  - Dialogs trap focus, close with Escape and return focus to the control that opened them. After a
    removal, focus goes to the next row, or to **Add criterion** when none is left.
  - Saves, moves, refusals and errors are announced; every action works from the keyboard.
  - A type is never shown by colour alone.

## Constraints & out of scope

- Sensitive area: S4 — tenant isolation (BR-09): criteria are per organization.
- Sensitive area: S5 — access control (RBAC): new role rules. The Hiring Manager row-level rule of
  spec 0008 now also covers criteria.
- Sensitive area: S6 — audit log (BR-08): a new append-only record of criteria changes.
- Not S1: no candidate, application or engine output is touched. The criteria become S1 input once
  the matrix exists.
- **Depends on:**
  - spec 0008 (positions), which is in BUILD and holds the migration slot (ADR-0002). This spec's
    BUILD starts after 0008 ships. It merges `main` and generates its migration on top of 0008's.
  - specs 0002, 0003, 0005 and 0006 (sign-in, visual language, dialog, text catalogue), shipped.
- **Where later specs connect.**
  - **Posting-to-criteria converter** (engine, backlog B-47). It reads a *Draft* position's posting
    text. That corrects spec 0008's forward note, which named an *Open* one: criteria are fixed once
    a position opens. Its output is a set of *suggested* criteria. These are engine output, kept
    apart from the criteria with their engine version, and they never become criteria on their own.
    HR accepts a suggestion, which creates a criterion with origin "suggested" and records the
    acceptance, or dismisses it. Editing or removing an accepted one is a human override, stored
    separately (BR-10). Output that does not match its schema is rejected and re-requested (BR-05).
    This spec adds no origin field: the converter spec adds it with its migration, and every existing
    criterion counts as written by a person.
  - **Match matrix and applications.** They take the criteria of an *Open* position in their order.
    Changing them after opening is decided there (B-46). So is requiring criteria before opening
    (B-48).
- **Out of scope:**
  - the converter;
  - candidates, applications, the matrix;
  - criteria changes on *Open* or *Closed* positions;
  - restoring a removed criterion;
  - weights or scores per criterion (the brief's matrix is "not a single score");
  - criteria templates shared between positions;
  - viewing the record of changes;
  - showing criteria counts in the positions list.
- **Limits:** text 200, note 500 characters; 30 criteria per position.
- **Split:** not needed. This is one capability (a position's criteria), with 9 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each add a criterion to a *Draft* position with text, type and note. It appears last, with its type badge and note. The 30th criterion is accepted. A 31st is refused with "limit reached" and nothing changes.
- [x] AC-2 — Add and edit are refused, with the reason at the field and nothing changed, for each of these inputs. The text: empty, 201 characters, or holding a line break. The note: empty or 501 characters. The type: missing or unknown. A text equal to another criterion's text of the same position, ignoring case and surrounding spaces. 200- and 500-character values are accepted. The same text on another position is accepted. On edit, a criterion's own text is accepted.
- [x] AC-3 — HR edits a criterion's text, type and note, and the details show the new values. HR removes a criterion: it leaves the list, and the rest keep their order with no gap. Its id then answers "not found" to every request.
- [x] AC-4 — HR moves a criterion one place up or down, and every viewer sees the new order. Moving the first up or the last down is refused, and the UI offers neither.
- [x] AC-5 — Every criteria change is refused on an *Open* and on a *Closed* position. A change sent with an outdated position version is refused with "changed meanwhile", and the other change stays. The other change may be a criteria change, a position edit or a status change. Two changes at the same moment are refused for one of them: two criteria changes, or a criteria change and opening the position. Exactly one succeeds; the other gets "changed meanwhile".
- [x] AC-6 — A Hiring Manager sees the criteria, in order, of every position that names them, whatever its status. They are offered no criteria action, and every criteria change request of theirs is refused. On any other position they get "not found", exactly as for an unknown id.
- [x] AC-7 — An Administrator and an Employee are refused every criteria request. A position or criterion id of another organization answers "not found" to every role and action, and changes nothing. So does a criterion id sent with another position of the same organization.
- [x] AC-8 — Add, edit, move and remove each write exactly one record. It holds actor, time, position, criterion, kind, the type before and after, and the place before and after. A refused change writes none. No record can be changed or removed, and none holds criterion text or note.
- [x] AC-9 — The Criteria card, the criterion dialog and the remove dialog show every state listed in User experience, in English and Turkish, within the brief's frame (Design reference). Type badges are never green, amber or red. Text and note are shown as plain text with the note's line breaks. Markup in them is shown as written, never interpreted. Fields are labelled. Dialogs trap and return focus, and focus lands as described after a move and a removal. Messages are announced, and every action works from the keyboard. Every new key is at the end of both locale files, uses only strict `{{name}}` placeholders, and is in the text catalogue.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 (each re-reviewed: rounds 2–4); VERIFY 3 rounds; one matcher fix at ship (L-4) |
| Review findings: real / noise / deferred | 20 / 6 / 2 (review and VERIFY; B-55, Info-9 on B-51) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
