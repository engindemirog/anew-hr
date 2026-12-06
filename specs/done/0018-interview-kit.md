# Spec 0018 — Interview kit: questions from *Uncertain* rows and the interview scorecard

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0018-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0018)
- Branch / worktree: `feature/0018-interview-kit` · `anew-hr-0018`
- Source: approved roadmap item 4 (interview questions + candidate summary), asked for by an HR
  practitioner; BR-03 ("*Uncertain* rows become interview questions"); spec 0016, Constraints ("Where the
  next specs connect": interview questions read the *Uncertain* rows — shown verdict, human's where
  present — and their explanations); backlog B-63 (the Hiring Manager fills interview rubrics)

## Intent

When the engine cannot tell from a CV whether a criterion is met, the product says *Uncertain* instead of
guessing (BR-03) — and the brief promises that such a row is **asked, not filled in**. HR Specialists and
HR Managers want, for one application, interview questions written for exactly those open points, and the
people who interview (HR and the position's Hiring Manager) want one place to write down, criterion by
criterion, what the interview showed. Success means:
- HR asks once and gets, for each *Uncertain* criterion of the application's newest match assessment,
  one to three suggested questions with a line on what an answer that settles it would show, each tied to
  its criterion, in HR's language; only criterion and evidence texts reach the engine (S7), never a
  question about a protected characteristic is shown, and every call is on the audit log (BR-08);
- nothing the engine suggests is used until a person accepts it (BR-01, BR-10): HR accepts, edits or
  dismisses each suggestion and may add their own questions for any criterion; the accepted questions are
  the application's **interview kit**;
- each interviewer records one **interview scorecard** per application — for every criterion an interview
  finding (*Met*, *Not met*, *Still unclear*, *Not covered*) with an optional note — stored apart from the
  engine's matrix and never changing it or the application's stage.

It deliberately does not write the candidate summary for the Hiring Manager (reserved as **spec 0019**,
below), does not score or rank candidates, does not recommend hiring, does not schedule interviews or send
anything to anyone, and does not unmask the candidate (B-59).

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05 (sensitive areas S1, S5, S6,
S7 and S3, with S2 and S4 touched: answered by the agent and written here, as ADR-0001 allows):

- **Split into two specs.** The roadmap item holds three capabilities: interview questions, the interview
  scorecard, and a candidate summary for the Hiring Manager. **This spec (0018)** is the *interview kit*
  — questions + scorecard — because the brief names them together ("Mülakat kiti üret (… soru + rubrik)",
  Screen 1; data model *InterviewKit / Rubric*: questions from *Uncertain* rows, scoring rubric, interview
  notes). **Spec 0019 — candidate summary for the Hiring Manager** follows it, because a summary is only
  worth reading once interview findings exist; its scope is recorded in backlog B-124. Kept as one would
  pass 15 criteria and mix an engine flow with a pure read.
- **Which criteria get questions.** The rows of the application's **newest** match assessment (spec 0016)
  whose verdict *as a person sees it* is *Uncertain*: the newest human verdict where there is one, else the
  shown verdict (which includes a *Met*/*Not met* shown as *Uncertain* because its passage was not found).
  So a human *Met* over an engine *Uncertain* gets no question, and a human *Uncertain* over an engine
  *Met* does. *Not met* rows get **no engine questions** in this slice: BR-03 names *Uncertain*, and a
  question that tries to overturn a stated shortfall is HR's call — HR may write their own question for
  any criterion, *Not met* and *Met* included. Engine questions for *Not met* rows: backlog B-118.
- **What the engine receives (S7, A9).** For each such criterion: its number in the list, its text, its
  type and its verifiability note; the row's **explanation** (spec 0016, engine text about the masked CV)
  and the row's **accepted passages** (up to three, already quoted from the masked CV); plus the language
  for the questions (the asker's, BR-12d). Nothing else: no name, contact data, business id, position
  title, posting text, other rows, the whole CV text, human-verdict notes, kit questions or scorecards.
  The explanation becomes a new named prompt source ("match explanation"), reachable only from spec 0016's
  stored explanation; the passages reuse spec 0016's "masked CV evidence" source. Rejected: sending the
  whole masked CV (cost, and the question is about the gap the row names, not a new reading of the CV).
- **What a suggestion is.** Each suggested question names the criterion it is for, a question (10–500
  characters, no line break) and a "listen for" line (10–300 characters, no line break: what an answer
  that settles the criterion would show — the kit's rubric hint). At most three per criterion and 30 per
  answer are kept, in the engine's order. A suggestion is **set aside** (counted, never shown, never
  repaired) when its criterion was not sent, a length or line-break rule fails, it repeats a question kept
  earlier in the answer (trimmed, case ignored), or it is over a limit. An answer that is not the task's
  schema is re-asked within spec 0013's three attempts, then *Engine unavailable — invalid answer*. An
  answer with no kept suggestion is stored and says so ("The engine suggested no usable question").
- **Protected characteristics (S7, no discrimination).** The fixed instructions tell the engine to ask
  only about the criterion's job-related content and never about age, birth, gender, marital or family
  status, pregnancy or children, religion or belief, ethnic origin, race, nationality or citizenship,
  health or disability, political opinion, union membership, sexual orientation, military service or
  appearance. In addition the **product checks every suggestion** (question and listen-for line) against a
  fixed word list per language for those categories (English and Turkish; whole words, case ignored, in
  Unicode NFC), and **sets aside** a suggestion that contains one, counted on its own line ("2 questions
  were set aside because they may touch a protected characteristic"). A listed word that also appears in
  the criterion's own text does not count (a criterion "Health-sector software experience" may get the
  word *health* back); the criterion's **note never exempts a word** — a note "Never ask whether the
  candidate is married" must not let "Are you married?" through (Revision 1). Rejected: a second engine call as a classifier (cost, and an engine
  checking an engine is no guarantee); flagging instead of setting aside (the safer default for an engine
  text). Questions in a language other than English and Turkish rely on the instructions and the human
  review only — backlog B-119. Questions HR writes or edits are **not** word-checked (the person is
  responsible); their dialog carries the reminder "Ask about the criterion, never about age, family,
  health, beliefs or origin."
- **Human in the loop (BR-01, BR-10).** Suggestions are shown with the **ENGINE SUGGESTION** pill (spec
  0014). On each, HR **accepts**, **edits and accepts** (question and listen-for line, same lengths; the
  criterion cannot change) or **dismisses**; one decision per suggestion, append-only, with actor and time
  (as spec 0014's suggestion decisions, counted later by the transparency report, B-6). HR may **add a
  question** of their own to any criterion of the position (same lengths; listen-for optional) and
  **remove** a question from the kit (kept for the record, no longer shown). An accepted question is not
  edited afterwards — remove and add. Only accepted and added questions form the **interview kit**, at most
  40 questions per application. The engine's stored suggestion never changes.
- **When questions can be suggested.** HR (Specialist or Manager) asks on the Application screen of an
  application that is not archived, whose candidate's retention end has not passed, whose position is
  *Open*, whose newest assessment still has its evidence (spec 0016: deleted with a replaced or removed
  CV), and which has at least one *Uncertain* row as defined above. Any stage is allowed (a phone screen
  in *Screening* is an interview too — Screen 1: "telefon taramasında teyit"). Otherwise the button is
  unavailable with its reason, and the server refuses with the same reason, without calling the engine and
  without an audit entry. One request per application runs at a time ("already running").
- **One call, while HR waits; asking again.** As spec 0016: one call for all *Uncertain* rows, while HR
  waits, cancelled by leaving the screen (recorded *Cancelled*), marked as a paid call. Asking again (a
  confirmation when undecided suggestions remain: "3 suggestions not yet reviewed will be replaced. The
  interview kit stays as it is.") makes the newest answer the shown list; undecided suggestions of older
  answers are *replaced* (kept, not shown), as spec 0014. A newer match assessment does not remove kit
  questions; suggestions of an answer that read an older assessment are shown with "Suggested from an
  earlier assessment".
- **Stored as made (BR-10, S3).** An answer is stored with the assessment it read, the model, engine
  version, language, asker and time, its kept suggestions and its set-aside counts; never changed. The
  suggestions' texts are CV-derived (they may quote a passage): they are **encrypted at rest** and **deleted
  with the CV** they came from, in the same step as spec 0016's evidence (the CV's words do not outlive the
  CV); the answer's record and the decisions stay. A question HR accepted or wrote is the organization's
  own interview text and stays in the kit after the CV changes.
- **Interview scorecard (the rubric).** Any person who may interview — HR Specialists, HR Managers and the
  position's Hiring Manager — records **their own** scorecard for an application that is not archived and
  whose retention end has not passed (any stage; position *Open* or *Closed*): the **interview date** (not
  in the future, at most 90 days back) and, for **every** criterion of the position in its order (the kit's
  questions shown under each), one **finding**: *Met*, *Not met*, *Still unclear* or *Not covered*
  (preselected *Not covered*), with an optional **note** of at most 1000 characters (stored trimmed, shown
  as written; required, 10–1000, when the finding is *Met* or *Not met*, so a finding has its evidence as
  the matrix does, BR-02 spirit). The findings reuse the matrix's three verdicts plus *Not covered* —
  **no numeric score, weight or overall recommendation** ("not a single score"; the hire decision is the
  decision package, B-68). Submitting is final: a scorecard is append-only; a person submitting again for
  the same application **replaces** their shown scorecard, the earlier one kept (its history: backlog
  B-123). No drafts in this slice (B-122). A scorecard never changes the matrix, a human verdict or the
  stage (BR-01, BR-10).
- **Who sees what (S5, S2).** HR Specialists and HR Managers suggest, decide, add and remove questions, and
  read everything. The position's **Hiring Manager** reads the kit and every scorecard of applications of
  their own positions, and records their own scorecard; they do not ask the engine or decide suggestions
  (they are not shown suggestions). A position not naming them answers "not found" (spec 0011).
  Administrators and Employees are refused before any lookup; another organization's ids answer "not
  found". Everything stays masked: business id only, never name or contact data. Seeing others' scorecards
  before submitting one's own is allowed in this slice (interviewer independence: backlog B-120).
- **Retention and KVKK (S3).** Kit questions, scorecard notes and findings are personal data about the
  candidate. After the candidate's retention end **nothing** of the kit, the suggestions or the scorecards
  is shown and nothing new is recorded (as spec 0016's evidence). Notes are free text a person may fill
  with identifying details; they are append-only, so anonymizing them at the retention end joins B-57,
  B-66 and B-107 — backlog B-121. The scorecard screen carries the reminder "Write what the interview showed
  about the criterion, not about the person's identity, health or private life."
- **Audit and records (S6, BR-08).** Every engine call — answered, unavailable or cancelled — appends one
  audit entry through the gateway with the purpose *Interview questions* (no prompt, no answer). Suggestion
  decisions, kit additions and removals, and scorecards are each kept in their own append-only records
  (who, when, what); notes in their own rows, as spec 0011's rationales. These are records of human input,
  not audit log entries (BR-08 lists stage changes, unmasks and engine calls). A refused request records
  nothing.
- **Engine unavailable.** Each of spec 0013's reasons shows its own message (as specs 0014 and 0016); the
  earlier suggestions and the kit stay shown; nothing is stored.
- **Real provider.** No automated test reaches a provider. The handling of answers is proven on the engine
  evaluation set (synthetic *Uncertain* rows in English and Turkish with replayed answers, incl. a
  protected-characteristic question, an unknown criterion and over-long texts). One manual real-key check
  is added to `docs/testing.md`.

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- *Uncertain* by human verdict vs by engine, and the passage-not-found case;
- *Not met* rows (HR's own questions only; B-118);
- which texts reach the engine; the human-verdict note and scorecards never do;
- the protected-characteristic check: where it runs, what it does on a hit, false positives from the
  criterion's own words, languages beyond en/tr, human-written questions;
- lengths, counts, duplicates, unknown criterion, empty answer;
- CV replaced or removed: engine text deleted, human-adopted questions kept;
- a newer assessment while a kit exists;
- the scorecard's scale (no score), date bounds, note required for a *Met*/*Not met* finding, resubmission;
- who interviews (Hiring Manager included) and what each role sees;
- retention end, anonymizing notes (B-121), stage never changed;
- two requests at once, cancel, cost notice.

None left open.

## Requirements

1. An HR Specialist or HR Manager asks for interview questions for one application. When the conditions of
   Clarify, *When questions can be suggested*, hold, the engine receives, through spec 0013's gateway, for
   each *Uncertain* criterion of the newest assessment (Clarify, *Which criteria get questions*) its number,
   text, type, note, the row's explanation and accepted passages, and the question language — nothing else.
2. The answer is stored with its stamp; its suggestions follow Clarify, *What a suggestion is* and
   *Protected characteristics*: each tied to a sent criterion, within the lengths and counts, free of the
   listed words; the rest are set aside and counted by reason. A schema failure is re-asked, then *Engine
   unavailable — invalid answer*.
3. A request is refused with its reason, without calling the engine and without an audit entry, when the
   application is archived, the retention end has passed, the position is not *Open*, there is no
   assessment or its evidence was deleted, no row is *Uncertain*, or a request for it is already running.
4. When the engine is unavailable its reason is shown and nothing is stored; asking again replaces only
   undecided suggestions.
5. HR accepts, edits and accepts, or dismisses each suggestion (one append-only decision each), adds own
   questions to any criterion, and removes questions; accepted and added questions form the interview kit
   (≤ 40). The stored suggestion never changes.
6. HR and the position's Hiring Manager each record their own interview scorecard: interview date and, per
   criterion, a finding (*Met*, *Not met*, *Still unclear*, *Not covered*) with a note (required for *Met*
   and *Not met*). A new submission by the same person replaces their shown scorecard; the earlier stays
   stored. Nothing here changes a stage, the matrix or a human verdict.
7. HR reads suggestions, kit and scorecards; the Hiring Manager reads the kit and scorecards of their own
   positions; Administrators and Employees are refused; other positions and other organizations answer "not
   found". No answer holds the candidate's name or contact data.
8. Suggestion texts are encrypted at rest and deleted with the CV they came from; after the retention end
   nothing of the kit, suggestions or scorecards is shown or recorded.
9. Every engine call appends one audit entry with purpose *Interview questions*; decisions, kit changes and
   scorecards are append-only records; refusals record nothing.
10. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Positions → a position → **Pipeline** → an application → **Application** screen (specs 0011, 0016).
  - In the right column, below the *Assessment information* card, as Screen 1: for HR the violet primary
    button **Suggest interview questions (2 uncertain)**, with the line "Sends the uncertain criteria and
    their evidence to your organization's engine provider. This is a paid call." When a condition fails it
    is unavailable with its reason under it ("No match assessment yet", "The assessment's evidence was
    deleted", "No uncertain criteria", "The position is not open", "The application is archived",
    "Retention period ended"). Running: "Writing questions… this can take a minute". With undecided
    suggestions it asks the replace confirmation first.
  - On the *Criteria match* card (spec 0016), an *Uncertain* row that has kit questions shows "→ 2 interview
    questions" (Screen 1's "→ mülakat sorusuna dönüştürüldü"), a link to that criterion in the kit card.
  - The **Interview kit** card, in the left column below the *Criteria match* card and above History:
    - heading "Interview kit · 5 questions"; one group per criterion that has questions or suggestions,
      in the criteria's order: the criterion in bold with its type badge and the row's verdict pill;
    - under it the kit questions (numbered; the question, then "Listen for: …" in muted text; "From engine
      suggestion" or "Added by <name>"), each with **Remove** (HR, secondary small);
    - then, HR only, the undecided suggestions with the violet **ENGINE SUGGESTION** pill: question and
      listen-for line, **Accept** (primary), **Edit and accept**, **Dismiss** (secondary); "Suggested by
      Claude Opus 5.5 · <date>" and, when present, the set-aside lines and "Suggested from an earlier
      assessment";
    - **Add question** (HR, secondary) opening the question dialog with a criterion picker;
    - the violet notice strip: "The engine only suggests. A question is used only after a person accepts
      it. Findings are recorded by people; nothing here moves or archives the application."
  - **Scorecards** section at the bottom of the kit card: one line per submitted scorecard ("<name> ·
    interviewed <date> · 3 met · 1 not met · 2 still unclear · 3 not covered"), opening it read-only; and
    **Record scorecard** (or **Replace my scorecard**) for HR and the position's Hiring Manager.
  - The **Interview scorecard** screen (its own address under the application, Back returns): heading
    "Interview scorecard · Application #A-NNNN · [Masked profile]"; the reminder line; **Interview date**;
    one block per criterion in order: criterion, type badge, the matrix verdict pill as context, the kit
    questions with their listen-for lines, the **Finding** radio group (*Met* / *Not met* / *Still unclear*
    / *Not covered*) and **Note** with its counter; **Submit scorecard** (primary) / **Cancel**. When
    replacing, a confirmation "Replace your scorecard of <date>? The earlier one stays on record." Read-only
    view of a submitted scorecard: the same blocks without inputs.
  - **Question dialog** (Add question; Edit and accept): criterion (picker when adding; read-only when
    editing), **Question** (10–500, counter), **Listen for** (optional when adding, 10–300), the reminder
    line; **Save** / **Cancel**.
  - Hiring Manager: no suggest button, no suggestions, no Accept/Remove/Add; the kit read-only; **Record
    scorecard** available.
- **States.**
  - Suggest button: available · unavailable with each reason · running · not shown (Hiring Manager).
  - Interview kit card: loading · empty kit and no suggestions ("No interview questions yet.") · kit only ·
    suggestions only · both · all suggestions reviewed · no usable question ("The engine suggested no
    usable question") · set-aside lines (rules; protected characteristic) · from an earlier assessment ·
    retention ended (nothing shown; "Retention period ended — the interview kit and scorecards are no
    longer shown") · load error with retry · Hiring Manager read-only.
  - Engine unavailable (on the card, announced, the earlier list kept): *Not configured* · *Key rejected* /
    *Model not available* · *Provider unreachable* · *Rate limited* · *Time limit* · *Invalid answer* ·
    server error; refusals of Requirement 3 incl. "already running".
  - Replace confirmation: confirm · cancelled.
  - Accept / dismiss / remove: working · refused with reload: changed meanwhile · already decided · replaced
    · kit full (40) · archived / retention ended.
  - Question dialog: form · field errors (too short, too long, line break, no criterion) · saving · kit full
    · changed meanwhile · server error.
  - Scorecards section: none yet · list · own scorecard present (Replace) · read-only scorecard view.
  - Scorecard screen: loading · form · field errors (date in the future or over 90 days back; note missing
    for *Met*/*Not met*; note too short or too long) · replace confirmation · saving · refused (archived,
    retention ended, changed meanwhile) · not found · server error · submitted (returns to the Application
    screen, announced).
  - No permission: Administrators and Employees never reach the Application screen (spec 0011).
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, p. 4, **Screen 1** ("Kanıtlı aday
  değerlendirmesi"): the violet primary button "🎯 Mülakat kiti üret (2 BELİRSİZ için soru + rubrik)" under
  the *Değerlendirme bilgisi* card (the emoji is not drawn: no icon package, own SVG or none), and the
  BELİRSİZ rows' "→ mülakat sorusuna dönüştürüldü" / "→ telefon taramasında teyit". The brief draws no kit
  or scorecard screen; they follow Screen 1's criterion rows (bold criterion and pill on the left, muted
  text on the right), spec 0014's ENGINE SUGGESTION rows and actions, Screen 1's violet notice strip, spec
  0005's dialog and spec 0011's form layout, in spec 0003's visual language. Findings use the verdict
  badges (green *Met*, red *Not met*, amber *Still unclear*, grey *Not covered*), always with their word.
  "Karar kanıt paketini görüntüle" stays B-68. At 360 px groups and scorecard blocks stack; from 1024 px
  the kit rows use the matrix's two columns. 360–1440 px, en and tr. Nothing is invented beyond these.
- **Accessibility.**
  - The kit card and scorecards section are labelled regions; each criterion group is a list named by its
    criterion; row buttons name their question ("Accept question 2 for 'Team leadership'").
  - Running requests, results, set-aside counts, refusals and errors are announced politely; the button is
    announced busy and keeps focus.
  - After a suggestion or question leaves, focus goes to the next row's first action, else the group
    heading. Dialogs trap focus, close with Escape and return focus.
  - The scorecard: each criterion block is a fieldset with its criterion as legend; the finding is a radio
    group; errors are linked to their fields and summarized at the top with focus moved there on submit.
    Every action works from the keyboard; no finding or verdict is shown by colour alone.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning: engine suggestions reviewed by a human; interview findings
  are human records apart from the engine; no stage change, no score, no recommendation (BR-01, BR-03,
  BR-05, BR-10).
- Sensitive area: S7 — prompt boundary: a new named prompt source "match explanation"; only the *Uncertain*
  rows' criterion and evidence texts reach the provider; a protected-characteristic check on engine text.
- Sensitive area: S5 — access control: HR asks and decides; HR and the position's Hiring Manager record
  scorecards; the Hiring Manager reads own positions only.
- Sensitive area: S6 — one engine audit entry per call; append-only decision, kit and scorecard records
  (triggers `<table>_append_only`, `docs/conventions.md` Data rule 9).
- Sensitive area: S3 — suggestions are CV-derived (encrypted, deleted with the CV); kit and scorecards are
  personal data hidden after the retention end; anonymization is B-121.
- Sensitive area: S2 — masking: touched; every answer carries the business id only.
- Sensitive area: S4 — tenant isolation: touched; every lookup is per organization.
- **Runs under spec 0012's least-privilege application identity.**
- **Depends on:** spec 0016 (match assessments, explanations, passages, human verdicts, evidence deletion
  with the CV, the gateway's answer check) **shipped** — BUILD waits for it; spec 0015 (CV) and 0014
  (suggestion pattern, gateway guards) shipped; 0009, 0010, 0011, 0013 shipped. Spec 0017 (comparison) is
  independent of this one.
- **Migration slot (ADR-0002).** Order 0015 → 0016 → this spec (0017 adds none). ANALYZE and PLAN run now;
  BUILD starts when 0016 has shipped and the slot is free.
- **Where the next spec connects (spec 0019 — candidate summary for the Hiring Manager, B-124).** It reads,
  per application, the newest assessment's verdicts (human's where present), the kit and the shown
  scorecards' findings and notes, as this spec stores them; no change to them needed.
- **Not in this slice, and where it connects:**
  - engine questions for *Not met* rows — backlog B-118;
  - the protected-characteristic word check in languages other than English and Turkish — B-119;
  - hiding others' scorecards until one's own is submitted (interviewer independence) — B-120;
  - anonymizing kit questions and scorecard notes at the retention end — B-121 (with B-57, B-66, B-107);
  - scorecard drafts, interview scheduling, calendar invitations, sending or printing the kit — B-122;
  - the history of a person's replaced scorecards and of earlier suggestion answers — B-123 (with B-104);
  - the candidate summary for the Hiring Manager — spec 0019 (B-124);
  - unmasking after the interview decision — B-59; the decision evidence package — B-68.
- **Limits:** ≤ 3 suggestions per criterion, ≤ 30 per answer; question 10–500, listen-for 10–300
  characters, no line break; kit ≤ 40 questions; scorecard note ≤ 1000 (10–1000 for *Met*/*Not met*);
  interview date today back to 90 days; one running request per application.
- **Split:** proposed — (a) 0018 interview kit: questions + scorecard, (b) 0019 candidate summary for the
  Hiring Manager. Taken — agent (delegated, ADR-0001), 2026-12-05. Within 0018, splitting questions from
  the scorecard was weighed and not taken: the brief draws them as one kit, and a scorecard without the
  kit's questions under its criteria is a blank form.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each ask for questions (Turkish and English UI; one application in *Screening*, one in *Interview*) on an application whose newest assessment has an engine-*Uncertain* row, a *Met* row with a human *Uncertain* verdict, an engine-*Uncertain* row with a human *Met* verdict, and a *Not met* row: one gateway call with purpose *Interview questions* covering exactly the first two criteria; the kit card shows the kept suggestions per criterion with question, listen-for line and the ENGINE SUGGESTION pill (replayed in the asker's language), model and time; the stored answer names the assessment it read. Stage, archive state, matrix, human verdicts and spec 0011 history are unchanged; the only new audit entry is the engine call. — *Evidence:* plan 0018, Criterion ↔ test map (AC-1) and VERIFY round 2 (AC-1, PASS, head `03e24f2`)
- [x] AC-2 — With replayed answers, a suggestion is set aside and counted (never shown) when: its criterion was not sent; its question has 9 or 501 characters or a line break; its listen-for line has 9 or 301 characters; it repeats an earlier question (trimmed, case ignored); it is the fourth for a criterion or the 31st in the answer; or its question or listen-for line contains a listed protected-characteristic word in English or Turkish (e.g. "age", "married", "yaş", "hamile"; counted on its own line). Questions of 10 and 500 and listen-for lines of 10 and 300 characters are kept; a listed word that appears in the criterion's own text is kept; "manage" is kept (whole words only). An answer with no kept suggestion is stored and says so. A schema failure is re-asked and after the third attempt is *Engine unavailable — invalid answer* with nothing stored. — *Evidence:* plan 0018, Criterion ↔ test map (AC-2) and VERIFY round 2 (AC-2, PASS, head `03e24f2`)
- [x] AC-3 — The captured provider request holds, as data apart from the fixed instructions, only each *Uncertain* criterion's number, text, type and note, its row's explanation and accepted passages, and the question language: none of the candidate's recorded name, e-mail, phone (seeded in the CV), business id, position title, posting text, another row's text, a human-verdict note, a kit question or a scorecard note. The new prompt source "match explanation" is reachable only from spec 0016's stored explanation; the prompt boundary rules (A9) pass, their planted violations still failing; the instructions name the protected characteristics of Clarify. — *Evidence:* plan 0018, Criterion ↔ test map (AC-3) and VERIFY round 2 (AC-3, PASS, head `03e24f2`)
- [x] AC-4 — Asking is refused with its own reason, no engine call and no audit entry, for: an archived application; a candidate whose retention end was yesterday (today allowed); a *Closed* position; no assessment; an assessment whose evidence was deleted; no *Uncertain* row (an engine *Uncertain* overruled by a human *Met* counts as none); a second request for the same application while one runs (two applications run at once). The button is unavailable with the same reasons, and absent for the Hiring Manager. — *Evidence:* plan 0018, Criterion ↔ test map (AC-4) and VERIFY round 2 (AC-4, PASS, head `03e24f2`); VERIFY round 1 F-2 fixed in fix round 2
- [x] AC-5 — For each engine-unavailable reason of spec 0013 the card shows its message, nothing is stored, the earlier suggestions and kit stay, and one audit entry with that outcome is appended; leaving the screen records *Cancelled*. Asking again after the confirmation shows the new suggestions; the undecided older ones are no longer shown but stay stored as replaced; decided suggestions and the kit are unchanged; after a newer assessment the older answer's suggestions show "Suggested from an earlier assessment". — *Evidence:* plan 0018, Criterion ↔ test map (AC-5) and VERIFY round 2 (AC-5, PASS, head `03e24f2`)
- [x] AC-6 — HR accepts one suggestion, edits and accepts another (question 10 and 500, listen-for 10 and 300 characters; 9/501/301 and a line break refused), dismisses a third: each appends one decision; accepted questions join the kit with their origin; the engine's stored suggestion is unchanged; deciding a decided or replaced suggestion is refused (changed meanwhile). HR adds an own question to a *Not met* criterion (listen-for empty allowed) and removes a kit question (kept on record, no longer shown); the 41st kit question is refused. None of this changes a stage. — *Evidence:* plan 0018, Criterion ↔ test map (AC-6) and VERIFY round 2 (AC-6, PASS, head `03e24f2`)
- [x] AC-7 — HR and the position's Hiring Manager each submit a scorecard: interview date today and 90 days back accepted, tomorrow and 91 days back refused; every criterion of the position present in order with one of the four findings (*Not covered* preselected); a *Met* or *Not met* finding with no note or a 9-character note refused, 10 and 1000 accepted, 1001 refused; *Still unclear* and *Not covered* without a note accepted. The Scorecards section lists each with its counts; a second submission by the same person after the confirmation replaces their shown scorecard while the first stays stored; the matrix, human verdicts and the stage are unchanged; an archived application or a passed retention end is refused. — *Evidence:* plan 0018, Criterion ↔ test map (AC-7) and VERIFY round 2 (AC-7, PASS, head `03e24f2`); VERIFY round 1 F-1 fixed in fix round 2
- [x] AC-8 — The position's Hiring Manager reads the kit and all scorecards of an application of their position, sees no suggestion and no suggest, accept, dismiss, add or remove action, and is refused those requests (403, nothing changes); a position not naming them answers "not found"; Administrators and Employees are refused every kit and scorecard request before any lookup; any id of another organization answers "not found". No kit, suggestion or scorecard answer to any role contains the candidate's name, e-mail or phone. After the candidate's retention end, no question, suggestion, finding or note is returned or shown. — *Evidence:* plan 0018, Criterion ↔ test map (AC-8) and VERIFY round 2 (AC-8, PASS, head `03e24f2`)
- [x] AC-9 — Stored suggestion texts are encrypted (the database bytes contain no distinctive phrase of them) and, when the CV their assessment read is replaced, and in another case removed, they no longer exist after that same step while the answer's record, decisions and the kit stay. As spec 0012's application identity the product cannot update, delete or truncate answers, decisions, kit questions, removals, scorecards, their findings or notes (triggers `<table>_append_only`; the owner identity is refused by the triggers too). No log line holds a question, listen-for line, note or passage; logs name the candidate by business id only. — *Evidence:* plan 0018, Criterion ↔ test map (AC-9) and VERIFY round 2 (AC-9, PASS, head `03e24f2`)
- [x] AC-10 — The suggest button, the Interview kit card, the replace confirmation, the question dialog, the Scorecards section and the scorecard screen show every state listed in User experience in English and Turkish, within the brief's frame (Screen 1), at 360, 768, 1024 and 1440 px without horizontal overflow; regions, groups, fieldsets, buttons and dialogs are labelled and keyboard-operable, results and refusals are announced, dialogs trap and return focus, scorecard errors are summarized and linked, and no finding or verdict is shown by colour alone. Every new key sits in the `kit.*` and `scorecard.*` blocks, placed together just before spec 0015's `cv` block in both locale files (spec 0015's protected test keeps its keys last; Revision 1), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0018, Criterion ↔ test map (AC-10) and VERIFY round 2 (AC-10, PASS, head `03e24f2`); F-5 fixed in fix round 3 (`ScorecardPage.test.tsx` "works in Turkish", exact heading); gallery `0018-01` … `0018-102`

## Change log
- **Revision 1** (fix round 1, review round 1 L-2 and L-4; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06) —
  R-08, two changes:
  - **Clarify, Protected characteristics (S7) — strengthened.** A listed word is exempt only when it stands in the
    criterion's own **text**, no longer in its note: a note is HR's guidance to the interviewer and may name exactly
    what must not be asked ("Never ask whether the candidate is married"), which let "Are you married?" through. More
    suggestions are set aside, none fewer; a sensitive-area rule is strengthened, never weakened (R-08). AC-2 is
    unchanged (it names only the criterion's own text). Code and tests: plan 0018, Triage round 1, L-2.
  - **AC-10 — wording.** The new keys sit in the `kit.*` and `scorecard.*` blocks just before spec 0015's `cv`
    block instead of at the very end, because spec 0015's protected test requires its keys to be the last ones
    (tests are protected, rule 5); as spec 0016 Revision 1 did. No behaviour of the build changes (plan amendment A-14).

  Spec revisions: 1.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (revision 1, fix round 1: Clarify, Protected characteristics strengthened — only the criterion's own text exempts a listed word, never its note (review r1 L-2, R-08); AC-10 wording — the `kit.*` and `scorecard.*` blocks sit just before spec 0015's `cv` block (review r1 L-4, plan amendment A-14)) |
| Fix rounds | 3 (fix round 1: review round 1; fix round 2: review round 2 and VERIFY round 1, with the merge of `main` at `dc6a489`; fix round 3: review round 3 and VERIFY round 2 — ship-prep, Low only: one Turkish label and two TypeScript types, no sensitive logic, re-reviewed in review round 4 (0 Low or higher, 2 Info), as the sensitive-area rule requires). Review rounds: 4. VERIFY rounds: 2 |
| Review findings: real / noise / deferred | 21 / 3 / 2 (26 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair or a multi-ID fold counts once — one here: review r3 L-2 + VERIFY r2 Info-6, the same stale suggest state, one row. Round 1 (review r1): 10 rows — 10 real (M-1…M-3, L-1…L-6, I-1; I-1 recorded in B-119 with no code change). Round 2 (review r2 + VERIFY r1): 12 rows — 9 real (VERIFY F-1…F-4, review r2 L-1, I-1, VERIFY Info-1, Info-3, Info-5), 3 noise (review r2 I-2, VERIFY Info-2, Info-4). Round 3 (review r3 + VERIFY r2): 4 rows — 2 real (review r3 I-1, VERIFY F-5), 2 deferred (review r3 L-1 → B-119 known gaps; review r3 L-2 + VERIFY Info-6 → B-145)) |
| Regressions introduced | 1 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review r3 L-2: the *Running* state that fix round 2's F-2 change added to the kit view stays on a loaded page after the other request ends, until a reload (Low, display only; the server guard is right) → B-145. Its folded half, VERIFY r2 Info-6 (the available label stays after a `kit.running` refusal), was already the behaviour at VERIFY round 1 (shots 0018-85/86) — not a regression. Not regressions: the false positives "aile şirketi" (fix round 1) and "we have a family of services" (fix round 2) were chosen trade-offs recorded in B-119 in the same round, not defects found later; review r2 L-1 and review r3 L-1 are gaps of the list that no round introduced; VERIFY r1 F-1…F-4, Info-3, Info-5 and VERIFY r2 F-5 date from BUILD (`7210086`); review r3 I-1 (a repeated type member, a nullable field no value reaches) is type tidiness, no defect; the `web/tsconfig.tsbuildinfo` committed in fix round 1 was removed in that round, and review r2 I-1 is the missing ignore rule |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 1 — push run on `2401561` (fix round 1), attempt 1 red at doctor's residue self-test ("a process from outside check does not fail it", not this spec's code; the pull_request run on the same head green on attempt 1); attempt 2 green. The red runs on `4fe56a9` were a real failure (the M-2 test's zone precondition on the runner), fixed by a new commit, not re-run. Every other run on the branch green on attempt 1 |
