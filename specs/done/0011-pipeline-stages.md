# Spec 0011 — Pipeline stages and the audit log

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0011)
- Branch / worktree: `feature/0011-stages` · `anew-hr-0011`

## Intent

Spec 0010 lets HR put a candidate on an *Open* position as an application in *Screening*, but nothing
moves it further: HR cannot invite to an interview, make an offer, close the process or say no, and
no one can see why an application is where it is. An HR Specialist or HR Manager needs to move an
application through the pipeline — *Screening → Interview → Offer → Outcome* — and to archive it
with a reason, each time writing down why. The position's Hiring Manager needs to follow their own
positions' pipeline and read those reasons, without changing anything. Success means:
- every stage change and every archive is a human action with a written rationale; there is no path
  that removes or moves a candidate silently (BR-01, the product's core claim);
- every such action lands in an append-only audit log that the product never changes or deletes
  (BR-08), holding who, when, what — never personal data;
- HR sees a position's pipeline at a glance, as brief Screen 2 draws it, and every application's
  history with its rationales, as Screen 1's decision panel frames it;
- every view stays masked, and every organization sees only its own pipeline.

It deliberately leaves out unmasking (BR-04), rejection notices to candidates (BR-06), the engine and
its suggestions, interview kits and rubrics, the decision evidence package, and an audit log screen.
Constraints names where they connect.

Clarify decisions — agent (delegated, ADR-0001), 2026-12-05 (sensitive areas S1, S4, S5, S6: answered
by the agent and written here, as ADR-0001 allows):
- **Who acts.** HR Specialist and HR Manager, with the same rights, as for positions and candidates.
  The Hiring Manager of a position **reads** its pipeline, its applications and their history with
  the rationales, and changes nothing: no move, no archive, no restore, no comment. Rejected for now:
  letting the Hiring Manager advance or comment (the persona "approves offers" and "fills interview
  rubrics" — those arrive with the interview kit and the decision package, where an approval has a
  defined meaning; backlog B-63). Administrators and Employees get no access. No role is a superuser.
- **Which moves.** One step at a time, forward or back: *Screening ↔ Interview ↔ Offer ↔ Outcome*.
  Skipping a stage is refused, and so is a move to the stage the application is already in. A step
  back exists so that a mistaken move is corrected by another recorded human action, never by
  editing history. Rejected: forward only (a slip would be permanent and invite a workaround through
  archiving); free jumps (they hide which steps were taken). Whether a step back stays allowed after
  unmasking is decided with unmasking (backlog B-59).
- **Outcome.** The last stage: the process has reached its result. In this slice it carries no
  decision value (hired, offer declined): that is the decision evidence package (backlog B-68). An
  application in *Outcome* can still be archived or stepped back to *Offer*.
- **Archive.** HR archives an application in any stage, with a **reason** from a fixed list and a
  rationale. The reasons are reference data, each with a resource key (BR-12a): *Does not meet the
  criteria*, *Candidate withdrew*, *No response from the candidate*, *Offer declined*, *Position
  closed or filled*, *Other*. A rationale is required for every reason, *Other* included. An
  archived application keeps the stage it was in, leaves the pipeline's columns and is listed under
  *Archived* with its reason; it cannot be moved. Organizations cannot define their own reasons yet
  (backlog B-64).
- **Restore.** HR restores an archived application, with a rationale, to the stage it was archived
  from. Archiving is how a candidate leaves the process; an archive made by mistake must have a
  recorded way back, otherwise the mistake is a removal nobody decided. Rejected: archive as final.
- **Rationale.** User content (BR-12c): stored exactly as written, never translated, shown as text
  (never as markup, line breaks kept). Required for every move, archive and restore: 10 to 1000
  characters after trimming. Ten characters keeps "ok" and "." out without burdening a real sentence.
  The dialog reminds HR to write about the decision, not about the person's identity, because a
  rationale is visible to the Hiring Manager and is not masked by the product.
- **The audit log (S6, BR-08).** This spec introduces the organization's **audit log**: one entry per
  move, archive and restore, with the actor, the time, the action, the application, its candidate's
  business id and position, the stage before and after, and the archive reason. The product only
  appends to it: no entry is ever changed or removed, by any role or path, and the database itself
  refuses it. Entries have a total order (the order they were written), so a later reader never has
  to guess (cf. B-34, B-49). An entry holds **no free text and no personal data**: the rationale is
  kept beside the entry, linked to it, not inside it — the log can then stay unchanged forever, while
  what anonymization does to a rationale is decided with anonymization (backlog B-66, with B-57).
  The audit log is shown only as an application's **history** in this slice; a screen to read and
  export the whole log, and moving spec 0005–0010's change records into it, wait for a later spec
  (backlog B-65). Unmasks and engine calls (BR-08) will append to the same log in their specs.
- **Masking (BR-04, S2).** Nothing is unmasked. Moving to *Interview* does **not** reveal identity:
  unmasking needs its own permission and its own audited action (BR-04; backlog B-59). The pipeline,
  the application view and the history show the candidate's business id and "Masked profile" to every
  role, HR included, exactly as spec 0010's masked view; the server leaves identity out of every answer.
- **Retention ended (S3).** Once the candidate's retention end has passed, the application can still
  be archived (HR must be able to close it out), but it can no longer be moved or restored: no further
  processing of a person whose retention period ended. What then happens to the data is B-57.
- **A closed position.** Closing a position changes no application: its applications stay in their
  stages and are still moved, archived and restored by HR. Closing a position must not reject anyone
  silently; HR archives them with a reason (*Position closed or filled*).
- **Notices.** Archiving sends nothing to the candidate. A rejection notice needs human approval
  (BR-06) and the candidate portal (B-1); it is a later spec (backlog B-67).
- **Two people at once.** Every action carries the version of the application the screen showed. An
  action based on an outdated view is refused with "changed meanwhile" and changes nothing; of two
  actions at the same moment on the same application exactly one succeeds and writes its entry.
- **Where it is seen.** A **Pipeline** screen per position, as brief Screen 2: the position heading,
  a position picker, four stage columns with counts and masked cards, the *Archived* list, and the
  notice strip. It is opened from the position's details (spec 0008) and from its Applications card
  (spec 0010). An **Application** screen, as brief Screen 1 without the engine's matrix: the masked
  heading with its badges, the *Assessment information* card (mask state, stage, applied on), the
  *Human decision* panel with the actions, and the history. No new sidebar entry: Recruiting →
  Positions stays the way in, as the brief's sidebar has only "İşe Alım".

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- whether a stage can be skipped, repeated or stepped back;
- what *Outcome* means without the decision package;
- whether *Other* needs a rationale, and the rationale's bounds and rendering;
- whether an archived application can be moved, archived again or restored, and to which stage;
- what closing a position does to its applications;
- moves after the retention end;
- where the rationale lives so that the audit log never needs to change, even at anonymization;
- the order of entries written in the same instant;
- whether moving to *Interview* unmasks;
- whether the Hiring Manager sees rationales;
- two actions on one application at once;
- the brief's "Başvuru" column (spec 0010 decided it is *Screening*);
- what the board shows without the engine's labels and criteria counts.

None left open.

## Requirements

1. An HR Specialist or HR Manager moves an application one stage forward or back, with a rationale.
   The application is in the new stage at once, and its history shows the move.
2. A move is refused, with the reason and nothing changed, when it skips a stage, goes before
   *Screening* or past *Outcome*, targets the current stage, the application is archived, the
   candidate's retention end has passed, the rationale is shorter than 10 or longer than 1000
   characters after trimming, or the screen's view of the application is outdated ("changed meanwhile").
3. HR archives an application in any stage with a reason from the list and a rationale. It keeps its
   stage, leaves the columns and appears under *Archived* with its reason. Archiving is refused when
   the application is already archived, the reason is missing or unknown, the rationale is out of
   bounds, or the view is outdated. A passed retention end does not prevent archiving.
4. HR restores an archived application with a rationale to the stage it was archived from. Restoring
   is refused when the application is not archived, the retention end has passed, the rationale is
   out of bounds, or the view is outdated.
5. Nothing else changes a stage or archives an application: not closing or reopening a position, not
   a passed retention end, not a consent change, not time.
6. The Pipeline screen shows a position's applications masked, in four stage columns with counts,
   and its archived applications apart, to HR and to the position's Hiring Manager. Every application
   opens on its Application screen: masked heading, mask state, stage, applied on, its archive reason
   when archived, and its full history — who, when, what, from and to, reason, rationale — oldest
   first. HR sees the actions; the Hiring Manager sees none.
7. A Hiring Manager reads only the pipelines and applications of the positions naming them; any other
   answers "not found", exactly as an unknown one. A Hiring Manager, an Administrator and an Employee
   are refused every move, archive and restore. Administrators and Employees are refused the pipeline
   and the Application screen. Anything of another organization answers "not found" (S4, BR-09).
8. Every move, archive and restore appends exactly one audit log entry in the same transaction: actor,
   time, action, application, candidate business id, position, stage before and after, archive reason.
   A refused action appends none. No entry is ever changed or removed. No entry holds free text or
   personal data; logs and error answers name a candidate by business id only.
9. Every view of this spec is masked for every role: no answer it receives holds a candidate's name,
   e-mail or phone.
10. Every new text — screens, stage and action names, archive reasons, messages — exists in English
    and Turkish (BR-12) and lands in spec 0006's text catalogue. Rationales are shown as written.

## User experience

- **Flow.**
  - Positions → a position → **Position details** (spec 0008/0009/0010): a **Pipeline** button in the
    heading actions (shown when the position is *Open* or *Closed*), and an **Open pipeline** link on
    the Applications card. Each masked card of the Applications card links to its Application screen.
  - **Pipeline** (brief Screen 2): top bar "Hiring pipeline"; heading "<title> — POZ-YYYY-NNN" with a
    sub-line "<n> applications · masked first screening · <status>"; a **Position** picker (the
    positions the user may see that are *Open* or *Closed*, by id and title) that switches the screen;
    four columns *Screening*, *Interview*, *Offer*, *Outcome* with their counts; in each, the masked
    cards of the applications in that stage, oldest application first: violet monospace `#A-NNNN`,
    "[Masked profile]" in bold, "Applied <date>", "In stage since <date>". Below the columns, a
    collapsible **Archived (<n>)** list: `#A-NNNN`, "[Masked profile]", the stage it was archived
    from, the reason badge and the archive date. At the bottom the violet notice strip: "Identity
    stays hidden until an unmask is approved. Every move and every archive needs a rationale; no
    candidate is removed silently." A card opens the Application screen. No drag and drop: moves are
    made on the Application screen, where the rationale is written.
  - **Application** (brief Screen 1, without the engine): heading "Application #A-NNNN · [Masked
    profile]" with the **MASKED SCREENING** violet pill and the stage badge (or **ARCHIVED**); a
    back link to the pipeline. Right column: the **Assessment information** card (key–value: Position
    "<id> — <title>", Mask state "Masked — name, age, gender, photo hidden", Stage, Applied on;
    Archive reason when archived) and, for HR, the **Human decision** panel (violet box as Screen 1's
    "İnsan kararı bekleniyor": "The engine only suggests and explains; no candidate is rejected
    automatically. Every decision needs your rationale.") with the buttons **Move to <next stage>**
    (primary), **Move back to <previous stage>**, **Archive**, or **Restore** when archived. Left
    column, where the matrix will sit later: the **History** card, oldest first: date and time, the
    actor's name, the action ("Added in Screening" from spec 0010's record; "Moved Screening →
    Interview"; "Archived — <reason>"; "Restored to <stage>"), and the rationale below it as written.
  - **Move dialog**: title "Move to <stage>"; the from → to line; a **Rationale** text area (with its
    counter and the reminder "Write about the decision, not about the person's identity."); **Move** /
    **Cancel**. **Archive dialog**: a **Reason** radio group (the six reasons) and **Rationale**;
    **Archive** / **Cancel**. **Restore dialog**: "Restore to <stage>" and **Rationale**; **Restore** /
    **Cancel**. After a save the dialog closes, the screen shows the new state and the new history line.
- **States.**
  - Pipeline: loading · columns with cards · a column with no cards ("None") · no applications at all
    ("No applications yet", with a link back to the position) · archived list empty (no list shown)
    and with items · a *Draft* position ("The pipeline opens once the position is open", with a link
    back) · not found · error with retry · no permission (Administrator, Employee).
  - Application: loading · active in each stage (*Screening* offers no step back, *Outcome* no step
    forward) · archived (Restore only) · retention ended (moves and Restore unavailable, Archive
    available, with the line "Retention period ended — the application can only be archived") ·
    read-only for the Hiring Manager (no Human decision panel) · not found · error with retry · no
    permission.
  - Move, archive and restore dialogs: form · field errors (rationale too short or long; no reason) ·
    saving · changed meanwhile (with Reload, which shows the current state) · refused (archived,
    not archived, retention ended, stage skipped) · server error.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6: **Screen 2** (p. 5) for the
  Pipeline — heading with sub-line, picker pill, stage columns with header counts on the grey column
  background, white masked cards with the violet monospace id and bold "[Maskeli Profil]", the violet
  notice strip with the lock; the brief's "Başvuru" column is *Screening* (spec 0010) and its
  "+ Yeni Pozisyon" button is not repeated here. **Screen 1** (p. 4) for the Application screen — the
  masked heading with the violet "MASKELİ İLK DEĞERLENDİRME" pill and a stage pill, the
  "Değerlendirme bilgisi" key–value card, the violet primary button, the outlined secondary button
  and the violet "İnsan kararı bekleniyor" panel; the matrix area holds the History card until the
  engine exists. Both in spec 0003's visual language; dialogs as spec 0005's dialog. The engine's
  labels on the cards ("7/9 kriter · 2 BELİRSİZ", "MÜLAKAT ÖNERİSİ") are not drawn: no engine yet.
  Stage badges violet (process state, `docs/conventions.md` Badges); the archive reason and
  *ARCHIVED* grey; "Retention period ended" red; the word always shown.
- **Accessibility.**
  - Each column is a labelled list region with its count in its name; cards are links named
    "Application #A-NNNN, <stage>".
  - Every field is labelled; the reasons are a radio group with a legend; the rationale counter is
    announced politely.
  - Dialogs trap focus, close with Escape and return focus to the button that opened them; after a
    save, focus goes to the Application screen's heading and the result is announced.
  - Every action works from the keyboard. A stage, an archive state or the mask state is never shown
    by colour alone.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning (BR-01): stage changes and archiving are built here, as
  human actions with a rationale only; no engine output, time or other change moves an application.
- Sensitive area: S5 — access control (RBAC): new role rules for moves, archive and restore; the
  Hiring Manager row rule of spec 0008 extends to the pipeline and the Application screen.
- Sensitive area: S6 — audit log (BR-08): the organization's append-only audit log is introduced.
- Sensitive area: S4 — tenant isolation (BR-09): audit entries, rationales and pipelines are per
  organization; another organization's ids answer "not found".
- Sensitive area: S2 — masking (BR-04): touched, not changed: every new view is masked server-side;
  nothing is unmasked.
- Sensitive area: S3 — personal data (BR-07): touched: a passed retention end stops moves and
  restores; the rationale is free text kept apart from the audit log so that anonymization (B-57,
  B-66) never needs to change the log.
- **Depends on spec 0010** (candidates and applications, `feature/0010-candidates`, in BUILD and
  holding the migration slot, ADR-0002). This spec's **BUILD starts after 0010 ships**: it merges
  `main`, generates its migration on top of 0010's, and builds on its application, its masked view,
  its Applications card and its application record. ANALYZE and PLAN run now (ADR-0002). If 0010
  changes its application model before shipping, this spec is re-checked at BUILD step 0 (R-08 if a
  criterion is affected).
- **Not in this slice, and where it connects:**
  - **Unmasking (BR-04)** — moving to *Interview* is the human-approved interview decision the later
    unmask spec builds on; it appends its own action to this audit log (backlog B-59).
  - **Rejection notices (BR-06)** — archiving notifies no one; the notice, its approval and its
    templates (BR-12a) come with the candidate portal (B-1; backlog B-67).
  - **Engine output on the cards** (criteria counts, labels, "interview suggested"), the match matrix,
    the interview kit and rubric, engine calls in the audit log — the engine specs (B-47).
  - **Decision evidence package** (decision *Offer* / *Archive*, Outcome's result) — backlog B-68.
  - **Hiring Manager approvals and comments** — backlog B-63.
  - **Organization-defined archive reasons** — backlog B-64.
  - **Audit log screen and export; moving older change records into the log** — backlog B-65.
  - **What anonymization does to rationales** — backlog B-66 (with B-57).
  - **Drag and drop, sorting by match, filters, paging on the board** — backlog B-69.
- **Out of scope:** unmasking; notices to candidates; the engine and its labels; bulk moves or
  archives; editing or removing a rationale or an audit entry (never: BR-08); adding an application
  from the pipeline; a pipeline across all positions; time-to-hire and funnel metrics.
- **Limits:** rationale 10–1000 characters after trimming. Up to 500 applications per position shown
  without paging, as Candidates (B-62); the history of one application is shown in full.
- **Split:** proposed — (a) moves, archive, restore and the audit log with the Application screen;
  (b) the Pipeline board. Kept as one — agent (delegated, ADR-0001), 2026-12-05: (a) without (b)
  leaves HR without the way in the brief draws (Screen 2 is how a position's applications are
  reached), and (b) without (a) is a read-only copy of 0010's Applications card. One capability: move
  an application through the pipeline with evidence. 10 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each move an application *Screening → Interview → Offer → Outcome* and back *Outcome → Offer*, one step at a time, each with a rationale; after each move the application is in the new stage on the Pipeline and Application screens, and its history shows actor, time, from, to and the rationale exactly as written (markup shown as text, line breaks kept). A move works on an application of a *Closed* position.
- [x] AC-2 — A move is refused, with its reason and nothing changed (stage, history and audit log as before), when it skips a stage (*Screening → Offer*), goes back from *Screening* or forward from *Outcome*, targets the current stage, the application is archived, or the candidate's retention end was yesterday (a retention end of today still allows it). A rationale of 9 or 1001 characters after trimming, or of spaces only, is refused at its field; 10 and 1000 are accepted.
- [x] AC-3 — HR archives an application in each of the four stages with each of the six reasons and a rationale; it keeps its stage, leaves the columns, and appears under *Archived* with its stage, reason and date, and as archived on its Application screen. Archiving is refused when the application is already archived, the reason is missing or not in the list, or the rationale is out of bounds; an application whose retention end has passed can be archived.
- [x] AC-4 — HR restores an archived application with a rationale; it returns to the stage it was archived from and to that column, and its history shows the archive and the restore. Restoring is refused when the application is not archived, the candidate's retention end has passed, or the rationale is out of bounds.
- [x] AC-5 — An action based on an outdated view of the application is refused with "changed meanwhile" and changes nothing, and the other action stays. Two actions on the same application at the same moment (two moves, a move and an archive): exactly one succeeds and exactly one audit entry is written. Closing and reopening a position, a consent change and a retention end passing change no application's stage or archive state.
- [x] AC-6 — The Pipeline screen shows, for HR and for the position's Hiring Manager, the position's active applications in four stage columns with correct counts, oldest application first, and the archived ones in the *Archived* list; the position picker switches positions. The Application screen shows the masked heading, mask state, stage, applied on, archive reason when archived, and the full history oldest first, including 0010's "Added in Screening". HR sees the actions allowed in the current state only; the Hiring Manager sees no action.
- [x] AC-7 — A Hiring Manager gets "not found" for the pipeline and the applications of a position not naming them, exactly as for an unknown id. A Hiring Manager, an Administrator and an Employee are refused every move, archive and restore, and nothing changes. Administrators and Employees are refused the pipeline and the Application screen, and see the no-permission state on their addresses. An application or position id of another organization answers "not found" to every role and action, and changes nothing.
- [x] AC-8 — Every successful move, archive and restore appends exactly one audit log entry with actor, time, action, application, candidate business id, position, stage before and after, and archive reason; a refused action appends none. Entries are read back in the order written, also when written in the same instant. The database refuses to update, delete or truncate entries and their rationales. No entry holds the rationale or any name, e-mail, phone or date given by the candidate; no log line and no error answer names a candidate other than by business id.
- [x] AC-9 — The answers behind the Pipeline and Application screens and the action answers contain no candidate's name, e-mail or phone, for any role, HR included; moving to *Interview* unmasks nothing.
- [x] AC-10 — The Pipeline screen, the Application screen and the move, archive and restore dialogs show every state listed in User experience, in English and Turkish, within the brief's frame (Design reference: Screens 1 and 2). Fields are labelled, dialogs trap and return focus, results and refusals are announced, every action works from the keyboard, and no state is shown by colour alone. Stage names and archive reasons come from resource keys; every new key is at the end of both locale files, uses only strict `{{name}}` placeholders, and is in the text catalogue.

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
| Fix rounds | 1 (fix-1 re-reviewed clean) + the ship-time test for VERIFY L-4; review 2 rounds, VERIFY 2 rounds |
| Review findings: real / noise / deferred | 12 / 2 / 2 (review rounds 1–2 and VERIFY rounds 1–2 per the plan's triage; review I-2 merged with VERIFY L-2 and VERIFY Info-5 a duplicate of review I-1, counted once each; deferred: Info-6 → B-81, Info-7 = existing B-80) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
