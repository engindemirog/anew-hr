# Spec 0020 — Lighter rationale for stage moves, and bulk move

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0020-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0020)
- Branch / worktree: `feature/0020-lighter-rationale` · `anew-hr-0020`

## Intent

Spec 0011 asks HR to write 10 to 1000 characters for every stage move. HR practitioners report that this is
operational load: most forward moves have one of a few ordinary reasons ("meets the must-have criteria",
"positive interview"), and writing them out every time, one application at a time, slows the pipeline without
adding evidence. The owner approved changing BR-01 (roadmap item 5): every move still records **why**, but a
forward move records it as a **reason chosen from a short fixed list** for its target stage, with an optional
note; a step back, an archive and a restore keep the written rationale, because they correct or end a
process and need a sentence. HR can also **move several applications of one stage forward at once**, with one
reason, and each application still gets its own audit entry. Success means: a forward move takes two clicks
and is still a recorded human decision with a reason (no silent move, S1); a batch of applications moves
together or not at all; the audit log still says who, when, what and why for every application.
It deliberately leaves out organization-defined reasons, bulk archive, bulk restore and bulk step back,
selection on the board's cards, and any change to who may act.

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05 (sensitive areas S1, S5, S6,
S4, S2: asked, answered by the agent and written here, as ADR-0001 allows):
- **Forward and back.** A *forward move* is one step towards *Outcome* (*Screening → Interview*,
  *Interview → Offer*, *Offer → Outcome*); a *step back* is one step towards *Screening*. 0011's rule of
  one step at a time stays. A forward move needs a **move reason** from the target stage's list and takes an
  optional **note**; a step back needs a written **rationale** (10–1000) and takes no reason, because it
  corrects a recorded decision and the correction must be explained in words. Rejected: a reason list for
  steps back (a correction's cause is rarely one of a few presets); optional text everywhere (BR-01 would
  lose its "why").
- **The reason lists.** A fixed product list per target stage, each reason a resource key in English and
  Turkish (BR-12a), stored as a code:
  - to *Interview*: `MeetsMustHaves` — "Meets the must-have criteria" / "Olmazsa olmaz kriterleri
    karşılıyor"; `PointsToClarify` — "Points to clarify in an interview" / "Mülakatta netleşecek noktalar
    var"; `Other` — "Other" / "Diğer".
  - to *Offer*: `InterviewPositive` — "Positive interview assessment" / "Mülakat değerlendirmesi olumlu";
    `ReferencesChecked` — "References checked" / "Referanslar kontrol edildi"; `Other`.
  - to *Outcome*: `OfferAccepted` — "Offer accepted" / "Teklif kabul edildi"; `ProcessCompleted` —
    "Hiring process completed" / "İşe alım süreci tamamlandı"; `Other`.
  A reason belongs to its target stage only: a reason of another stage's list is refused. *Other* needs a
  note. The list names the step, never the person (no reason refers to identity, age, gender or origin).
  Organizations cannot define their own reasons yet (backlog B-129, with B-64). Rejected: tenant-configurable
  now (a settings screen, translation per organization and reporting across differing lists are a spec of
  their own); one list for every stage (reasons would not fit their step).
- **The note.** Optional on a forward move with a preset reason, required with *Other*. When written it
  follows the rationale's bounds — 10 to 1000 characters after trimming, counted as the database counts
  them — and is stored and shown exactly like a rationale (user content, BR-12c; text only, line breaks
  kept). A note of spaces only is no note. Rejected: a shorter floor for notes (one rule for every free
  text a person writes; the database's guard on rationales stays unchanged).
- **BR-01, reworded (owner-approved).** "No engine output changes an Application's state. Stage changes and
  archiving are human actions only, and each records its reason: a forward move a reason from the fixed
  list for its target stage (with an optional note; *Other* needs one); a step back, an archive and a
  restore a written rationale (an archive also its archive reason)." Brief §4's "aşama geçişi ve
  arşivleme … gerekçe ister" still holds: a chosen reason is a recorded reason. The Pipeline's notice strip
  and the Human decision panel say the same.
- **The audit entry.** A forward move's entry holds its reason code beside 0011's fields; a note, when
  written, is kept beside the entry as 0011's rationale is (never inside it; no free text or personal data
  in an entry). Entries written before this spec stay as they are and are shown as before (a move with a
  rationale and no reason).
- **Bulk move.** On the Pipeline, HR opens **Move several** on the *Screening*, *Interview* or *Offer*
  column, ticks 1 to **50** of that column's applications and moves them **one step forward** with one
  reason and an optional note. All or nothing: if any ticked application cannot move (archived, retention
  ended, no longer in that stage, changed meanwhile, not found), nothing moves and HR sees each refused
  application with its reason, untick it and try again. Each moved application gets exactly one audit entry
  with the reason, its own copy of the note, and a shared bulk reference, so its history says it moved in a
  batch of N. Rejected: per-item results (a partial batch is a decision on a set the person did not make);
  any stage or any position in one batch (one reason must fit one step); more than 50 (keeps one batch a
  reviewable decision and one transaction short; a column holds up to 500, B-69). Step back, archive and
  restore stay one at a time, with their written rationale (bulk archive and restore: backlog B-130;
  bulk step back: B-131).
- **Two people at once.** Each ticked application carries the version the board showed. A single move and a
  bulk move touching the same application at the same moment: exactly one takes effect on it; if the single
  move wins, the whole bulk move is refused with "changed meanwhile" for that application. Two bulk moves
  over overlapping applications: one succeeds whole, the other is refused whole; neither waits forever.
- **Who acts.** Unchanged from 0011: HR Specialists and HR Managers move, step back, archive, restore and
  bulk-move; the position's Hiring Manager reads the pipeline and the history (reasons, notes, rationales,
  the batch line) and changes nothing; Administrators and Employees get no access.
- **Masking (S2).** Unchanged: the Move several list shows `#A-NNNN`, "[Masked profile]" and the applied
  date; every answer, the refusal list included, names a candidate by business id only.
- **Selection is not on the cards.** Every Pipeline card is a link to its Application screen (0011); a
  checkbox inside a link is not operable (the same finding as spec 0017). Selection lives in the Move
  several dialog as a labelled checkbox group. Rejected: a selection mode on the board (B-132).

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- whether a step back needs text or a reason, and whether a reason may be sent with it (refused);
- whether a reason of another stage's list is accepted (refused);
- the note's bounds, spaces-only notes, and *Other* without a note;
- how pre-0020 entries read (unchanged);
- the bulk size, the empty selection, a duplicate in the selection, an application of another position;
- whether a retention-ended application can be ticked (shown, not selectable; refused if sent);
- what a bulk refusal says about an id it cannot show (another organization's: "not found", nothing more);
- the order of a batch's entries (written in the order the applications were added, oldest first);
- whether the batch is visible in the history (yes, "moved in a batch of N");
- the notice strip's and decision panel's wording after BR-01 changes.

None left open.

## Requirements

1. An HR Specialist or HR Manager moves an application one stage forward with a reason from the target
   stage's list and an optional note (*Other*: required). Its history shows actor, time, from → to, the
   reason in the reader's language and the note as written.
2. A forward move is refused, with the reason and nothing changed, when the reason is missing, unknown or
   not in the target stage's list, *Other* has no note, or the note is out of bounds — besides 0011's
   refusals (skip, archived, retention ended, outdated view).
3. A step back needs a rationale (10–1000) and refuses a reason. Archive and restore stay as in spec 0011.
4. On the Pipeline, HR moves 1 to 50 active applications of one stage one step forward at once, with one
   reason and an optional note. All move, or none: a refusal names every application that could not move and
   why, and changes nothing.
5. Every moved application gets exactly one audit entry with its reason, in the same transaction as the move;
   a note is kept beside its entry; the entries of one bulk move share a bulk reference. A refused action or
   batch appends nothing. No entry holds free text or personal data.
6. Roles, row rules, tenant isolation and masking stay as in spec 0011 for every new action and view.
7. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue; reasons come
   from resource keys; notes are shown as written.

## User experience

- **Flow.**
  - **Application screen → Move to <next stage>** (spec 0011) opens the **forward move dialog**: title "Move
    to <stage>", the from → to line, a **Reason** radio group with the target's reasons (none chosen), a
    **Note (optional)** text area with its counter and 0011's reminder "Write about the decision, not about
    the person's identity." When *Other* is chosen the label reads **Note** and the field is required.
    **Move** / **Cancel**.
  - **Move back to <previous stage>** opens 0011's dialog unchanged (Rationale, required).
  - **Pipeline → a column head's Move several** (HR only, on *Screening*, *Interview* and *Offer* when the
    column has an application) opens the **Move several** dialog: title "Move several — <stage> →
    <next stage>"; a fieldset "Applications" with **Select all** and one checkbox per application of the
    column, oldest first, labelled "#A-NNNN · [Masked profile] · Applied <date>"; an application whose
    retention end has passed is listed unticked and unavailable with "Retention period ended"; the selected
    count "<n> selected (at most 50)"; the **Reason** radio group and **Note (optional)** as the forward
    dialog; **Move <n> applications** / **Cancel**. Select all ticks the first 50 available. After a save the
    dialog closes, the board shows the new columns and "<n> applications moved to <stage>." is announced.
  - **History** (Application screen): a forward move reads "Moved Screening → Interview — <reason>", the note
    below as written when there is one, and "· in a batch of <n>" for a bulk move. Older lines read as before.
  - **Wording.** The Pipeline notice strip: "Identity stays hidden until an unmask is approved. Every move
    records its reason, every archive a written rationale; no candidate is removed silently." The Human
    decision panel: "The engine only suggests and explains; no candidate is rejected automatically. Every
    decision records your reason." (Turkish alongside.)
- **States.**
  - Forward move dialog: form · field errors (no reason; *Other* without note; note too short or too long) ·
    saving · changed meanwhile (with Reload) · refused (archived, retention ended, stage skipped) · server
    error.
  - Move several dialog: form with nothing ticked (Move unavailable, "Tick at least one application") ·
    ticked · at the limit (further boxes unavailable, "At most 50 at once") · a retention-ended row · field
    errors · saving · refused (the list of refused applications, each "#A-NNNN — <reason>", the choices kept,
    with Reload, which refreshes the list) · server error · success (dialog closed, announcement).
  - Pipeline: as 0011, plus the Move several button on the three columns for HR, none for the Hiring
    Manager, none on an empty column or on *Outcome*.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6: **Screen 2** (p. 5) for the Pipeline —
  the column heads with their counts keep the brief's layout; Move several is a small secondary button in
  the head beside the count; the violet notice strip keeps its place and look. **Screen 1** (p. 4) for the
  Application screen — the "İnsan kararı bekleniyor" panel keeps its violet box. Dialogs as spec 0011's
  (spec 0005's dialog) in spec 0003's visual language; reason radios as 0011's archive reasons. The brief draws
  no bulk control: none is invented beyond the column-head button and the dialog.
- **Accessibility.**
  - The applications are a fieldset with a legend; each checkbox is labelled with the business id; Select
    all states how many it ticks; the selected count and the limit are announced politely; an unavailable
    row says why in text.
  - The reasons are a radio group with a legend; the note's required state follows *Other* and is announced.
  - Dialogs trap focus, close with Escape and return focus to their opener; after a bulk save focus goes to
    the Pipeline heading and the result is announced; a refusal list is announced and focused.
  - Every action works from the keyboard; nothing is shown by colour alone; 360 to 1440 px without page-level
    horizontal overflow.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning (BR-01 reworded, owner-approved): moves stay human actions with
  a recorded reason; a bulk move is one human decision applied to the applications the person ticked, never
  to any other; no engine output, time or other change moves an application.
- Sensitive area: S6 — audit log (BR-08): entries gain the move reason and the bulk reference; still
  append-only, still no free text or personal data in an entry.
- Sensitive area: S5 — access control: the bulk move gets 0011's roles and row rule.
- Sensitive area: S4 — tenant isolation: another organization's ids answer "not found" in a batch too.
- Sensitive area: S2 — masking: touched, not changed; the new list and answers are masked.
- Sensitive area: S3 — personal data: touched: a passed retention end refuses a move in a batch as alone;
  a note is free text kept like a rationale (B-66 applies to it).
- **Migration and slot (ADR-0002).** The move reason and the bulk reference are new facts of the audit entry,
  so this spec adds a migration. Order of the slot: 0015 → 0016 → 0018 → **0020** (0017 and 0019 add none).
  ANALYZE and PLAN run now; **BUILD waits until 0018 has shipped** (or released the slot), then merges `main`
  and generates its migration on top.
- **Builds on spec 0011** (shipped) and touches screens specs 0016, 0017 and 0018 also change (the Application
  screen, the Pipeline toolbar): BUILD step 0 re-reads them after merging `main`.
- **Docs.** `docs/domain.md` BR-01 and the Stage, Rationale and Audit log terms are reworded as decided above
  (the owner approved the change of BR-01).
- **Not in this slice, and where it connects:** organization-defined move reasons (B-129, with B-64);
  bulk archive and bulk restore (B-130); bulk step back (B-131); selection on the board, across stages or
  positions, or above 50 (B-132); counts of moves by reason in reports (B-133, with B-6); drag and drop
  (B-69).
- **Out of scope:** changing who may act; Hiring Manager actions (B-63); changing an entry or a note
  (never: BR-08); unmasking; notices to candidates.
- **Limits:** note and rationale 10–1000 characters after trimming; 1 to 50 applications per bulk move.
- **Split:** proposed — (a) reasons for forward moves; (b) bulk move. Kept as one — agent (delegated,
  ADR-0001), 2026-12-05: the bulk move is only light because of the reason list, and both change the same
  dialog, write path and audit entry; one capability: record a move's reason with less effort. 8 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each move an application *Screening → Interview → Offer → Outcome*, each step once with each reason of the target stage's list (*Other* with a note), with and without a note: the application is in the new stage on the Pipeline and Application screens; its history shows actor, time, from → to, the reason in English and in Turkish UI, and the note exactly as written (markup as text, line breaks kept); the audit entry holds the reason code; a move without a note stores no note; the dialog offers exactly the target stage's reasons. — *Evidence:* plan 0020, Criterion ↔ test map (AC-1) and VERIFY rounds 1–2 (AC-1, PASS; round 2 head `53d7d3a`, live script 145/145); history shots `0020-43`/`44`
- [x] AC-2 — A forward move is refused at its field, with nothing changed (stage, history, audit log as before), when the reason is missing, unknown, or of another stage's list (*OfferAccepted* to *Interview*), or *Other* comes with no note or a note of spaces only; a note of 9 or 1001 characters after trimming is refused, 10 and 1000 are accepted, and spaces only with a preset reason is accepted as no note. 0011's refusals still hold (skip, archived, retention end yesterday — today allowed —, outdated view). — *Evidence:* plan 0020, Criterion ↔ test map (AC-2) and VERIFY rounds 1–2 (AC-2, PASS; round 2 head `53d7d3a`); deliberate breaks B1, B16 caught
- [x] AC-3 — A step back still requires a rationale of 10–1000 characters and is refused when it carries a reason; archive and restore behave as in spec 0011 (reasons, rationale bounds, refusals). Audit entries and rationales written before this spec (moves with a rationale and no reason) read back unchanged and show as before in the history. — *Evidence:* plan 0020, Criterion ↔ test map (AC-3) and VERIFY rounds 1–2 (AC-3, PASS; pre-0020 rows md5-identical after `MoveReasons` up/down/up); deliberate break B11 caught
- [x] AC-4 — HR opens Move several on the *Screening*, *Interview* and *Offer* columns and moves 1, then 50 applications (Select all with more than 50 available ticks the first 50) one step forward with one reason, with and without a note: every ticked application is in the next stage, the column counts follow, the result is announced; each gets exactly one audit entry with that reason, its own note row when a note was written, and the same bulk reference, entries written oldest application first; each history shows the move, the reason, the note and "in a batch of <n>". Unticked applications are unchanged. — *Evidence:* plan 0020, Criterion ↔ test map (AC-4) and VERIFY rounds 1–2 (AC-4, PASS; the 50-batch's entries in `applied_at` order, one bulk id); review r1 L-2 fixed in fix round 1 (`PipelinePage.test.tsx`, shots `0020-97`/`98`); deliberate break B14 caught
- [x] AC-5 — A bulk move is refused whole — no application changed, no entry written — when it holds no application or 51, the same application twice, an application of another position or not in the column's stage, an archived one, one whose candidate's retention end was yesterday (today allowed), one sent with an outdated version, an unknown id or another organization's id, a reason not in the next stage's list, or *Other* without a note; the answer lists every refused application by business id with its reason (an unknown or foreign id as "not found", revealing nothing), and the dialog shows the list, keeps the choices and offers Reload. A retention-ended application is listed in the dialog but cannot be ticked. — *Evidence:* plan 0020, Criterion ↔ test map (AC-5) and VERIFY rounds 1–2 (AC-5, PASS; review r1 I-2, I-3 re-checked live in round 2); deliberate breaks B2, B6, B7, B8, B13, B15 caught
- [x] AC-6 — A single move and a bulk move sent at the same moment over the same application: exactly one takes effect on it, and when the single move wins the whole bulk is refused with "changed meanwhile" for that application. Two bulk moves at the same moment over overlapping applications: one succeeds whole, the other is refused whole, neither deadlocks, and the number of new audit entries equals the number of applications moved. — *Evidence:* plan 0020, Criterion ↔ test map (AC-6) and VERIFY rounds 1–2 (AC-6, PASS; single vs bulk and bulk vs bulk with rows held and waiters seen, 0 deadlocks); deliberate breaks B3, B5 caught
- [x] AC-7 — A Hiring Manager, an Administrator and an Employee are refused every forward move and bulk move, and nothing changes; the Hiring Manager sees no Move several and reads reasons, notes and the batch line in the history of own positions only (another position: "not found"). No answer of this spec (move, bulk move, refusal list, Move several list, history) to any role contains a candidate's name, e-mail or phone; no log line holds a note or names a candidate other than by business id. The database refuses to change, delete or truncate entries and notes, a move reason on an entry that is not a move, a move reason not in its target stage's list, and a bulk reference without a move reason. — *Evidence:* plan 0020, Criterion ↔ test map (AC-7) and VERIFY rounds 1–2 (AC-7, PASS; 41 live checks: roles, other organization, masking over every recorded body and the Trace log, append-only tables and the four checks); deliberate breaks B4, B9, B10 caught
- [x] AC-8 — The forward move dialog, the step back dialog, the Move several dialog and the reworded Pipeline notice strip and Human decision panel show every state listed in User experience, in English and Turkish, within the brief's frame (Screens 1 and 2) at 360, 768, 1024 and 1440 px without page-level horizontal overflow: the applications are a labelled checkbox fieldset outside every link, the reasons a radio group with a legend, the note's required state follows *Other*, counts, results and refusals are announced, dialogs trap and return focus, every action works from the keyboard, and nothing is shown by colour alone. Reason labels come from resource keys; every new key sits in the `moveReason`, `moveDialog`, `moveSeveral` and `moveHistory` groups, placed together in both locale files after spec 0018's groups and before spec 0015's `cv` groups, which spec 0015's catalogue test pins last (Revision 1), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0020, Criterion ↔ test map (AC-8) and VERIFY rounds 1–2 (AC-8, PASS in round 2 after F-1, F-2 fixed in fix round 1; column-head probe 360–1440 px en + tr, no overflow); gallery `0020-01` … `0020-98`

## Change log
- **Revision 1** (fix round 1, review round 1 L-1; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06) —
  R-08, wording only:
  - **AC-8 — where the new keys sit.** The new keys sit in their four groups after spec 0018's groups and before
    spec 0015's `cv` groups instead of "at the end of both locale files", because spec 0015's protected catalogue
    test requires its keys to be the last ones (tests are protected, rule 5); as specs 0016 and 0018 did in their
    Revision 1. Not a sensitive criterion; no behaviour of the build changes (plan amendment A-6).

  Spec revisions: 1.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed (BR-01 and the domain terms reworded)
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (revision 1, fix round 1: AC-8 wording — the four new key groups sit after spec 0018's groups and before spec 0015's `cv` groups, which 0015's catalogue test pins last (review r1 L-1, R-08, plan amendment A-6); no behaviour changed) |
| Fix rounds | 1 (fix round 1: review round 1 and VERIFY round 1 — write path I-2, I-3; web L-2, F-1, F-2, Info-2; spec Revision 1; amendment A-7). Review round 2 re-reviewed it (sensitive area): 1 Low, 1 Info, both resolved at ship by the merge of `main` (`a2e96e4`) and one documentation line, no code change; `main` merged again at ship (`58e174e`, spec 0019: locale groups and CSS blocks kept on both sides, this spec's catalogue test adapted to the merged order). Review rounds: 2. VERIFY rounds: 2 |
| Review findings: real / noise / deferred | 10 / 4 / 0 (14 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair or a multi-ID fold counts once — no fold here; VERIFY r2 Info-1 restates round 1's Info-1 unchanged and is not a new row. Round 1 (review r1 + VERIFY r1): 10 rows — 8 real (review L-1, L-2, I-1, I-2, I-3; VERIFY F-1, F-2, Info-2), 2 noise (VERIFY Info-1, Info-3). Round 2 (review r2 + VERIFY r2): 4 rows — 2 real (review r2 L-1, the conflict with `main`, resolved by the merge; review r2 Info-1, A-7 names two more files), 2 noise (VERIFY r2 Info-4, Info-5)) |
| Regressions introduced | 0 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. VERIFY r2 Info-4 (the Turkish *Screening* head wraps at 1440 px) and Info-5 (no focus ring after a mouse click on Reload) follow from fix round 1's F-2 and F-1 changes but are their intended behaviour (a head too narrow wraps; `:focus-visible`), triaged noise, not defects. Review r2 L-1 came from `main`'s B-144 line landing at the same place, not from a fix round; review r2 Info-1 names files the build changed (step 6) that fix round 1's A-7 left out — an incomplete record, not a defect a fix introduced |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 1 — pull_request run on `f2b0812`, attempt 1 red at `DefaultLanguageGuardTests` (B-82, known flaky, not this spec's code), attempt 2 green. The pull_request run on `2c40a2a` was red once on the redactor timing test (B-144, fixed on `main` by `a2e96e4`, merged at ship), not re-run (superseded by the next head). Every other run on the branch green on attempt 1 |
