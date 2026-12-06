# Spec 0019 — Candidate summary for the Hiring Manager

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0019-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0019)
- Branch / worktree: `feature/0019-candidate-summary` · `anew-hr-0019`
- Source: approved roadmap item 4, second half (interview questions + candidate summary), asked for by an
  HR practitioner; spec 0018, Clarify (*Split*) and Constraints ("Where the next spec connects"); backlog
  B-124 (scope of this spec, on spec 0018's branch); B-63 (what the Hiring Manager does with a pipeline)

## Intent

After the CV has been read against the criteria (spec 0016) and the interviews are written down (spec 0018),
the position's Hiring Manager wants **one page per candidate** that says, criterion by criterion, what the
evidence shows so far — without opening the matrix, the kit and each scorecard one by one. HR wants the
same page to hand the Hiring Manager before a decision meeting. Success means: from the Application screen
HR and the position's Hiring Manager open the **Candidate summary**, which shows, for every criterion of the
position, the verdict a person would see on the *Criteria match* card (a human verdict over the engine's,
marked), the evidence on demand, the interview kit's questions and every interviewer's finding with their
note; it lists the criteria still open after the interviews and those where the recorded findings differ.
The page is put together **by the product from what is stored**, the same way every time: no engine call,
no new stored data, no score, no ranking and **no hire recommendation** — it is evidence for a person to
weigh, and it says so. It stays masked, shows nothing after the candidate's retention end, and nothing on
it moves, archives or decides anything (BR-01). It deliberately does not write prose with the engine, does
not print or export, does not record an overall opinion or the hiring decision (B-68), and does not unmask
(B-59).

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05 (sensitive areas S1, S2, S3
and S5, with S4 touched: answered by the agent and written here, as ADR-0001 allows):

- **Composed, never generated.** Everything on the page is read from what specs 0016 and 0018 store and is
  laid out by fixed rules: the same data gives the same page. No engine call (so no prompt, no cost, no
  audit entry, and human notes never reach a provider). Rejected: an engine-written narrative ("the
  candidate is strong on…") — it would turn interviewers' notes into prompt data (S7), add an unchecked
  text between the evidence and the reader, and read as a recommendation; if users ask for it, it is its own
  spec with its own prompt boundary (backlog B-126).
- **Where it opens.** A secondary button **Candidate summary** on the Application screen (right column, under
  the *Assessment information* card) for HR and the position's Hiring Manager, opening the **Candidate
  summary** screen at its own address under the application (reload and Back work; Back returns to the
  Application screen). Any stage, archived or not, position *Open* or *Closed*. Rejected: a card on the
  Application screen (that screen already holds the matrix, the kit and the history; the summary is a
  reading view of them) and a link on the Pipeline cards (each card is already a link).
- **Sections, in this order.**
  1. *Head*: "Candidate summary · Application #A-NNNN · [Masked profile]", the **MASKED SCREENING** pill,
     the stage pill (and **ARCHIVED**), the position ("POZ-YYYY-NNN — <title>"), and "Put together from
     recorded evidence on <date, time>" (the moment of loading).
  2. *Notice* (violet strip, as Screen 1/2's): "A summary of recorded evidence, not a recommendation. There
     is no score; each criterion's evidence and interview findings are below. The decision is a person's,
     and nothing here moves or archives the application."
  3. *At a glance*: the assessment summary exactly as spec 0016's card writes it ("7/9 criteria met · 2
     uncertain · 1 by a person"), with "Made with an earlier engine version" where it applies; the
     interviews line ("3 interviews recorded · latest on <date>"; "No interview recorded yet"); and two
     counts that link to the lists below: "2 criteria still open" and "1 criterion with differing
     findings". Counts of criteria, never a total, percentage or rate across interviews.
  4. *Still open* and *Findings differ*: two short lists of criteria (text and type badge, each a link to
     its block), in the criteria's order; each list absent when empty ("Nothing open after the interviews."
     is shown when both are empty and at least one interview is recorded).
  5. *Criteria*: one block per current criterion, every *Must-have* first then every *Nice-to-have*, each
     group in the position's order (as spec 0017). A block holds: the criterion in bold with its type
     badge; **CV evidence** — the effective verdict pill (the newest human verdict where there is one,
     marked "by a person", else the verdict spec 0016 shows, including a row shown as *Uncertain* because
     its passage was not found), the explanation, the line "Engine: NOT MET" when a human verdict differs
     from the engine's shown verdict, and **Show evidence** (closed by default: passages with source, the
     "passage was not found" line, the human verdict's note with author and time — as spec 0017's cell);
     **Interview questions (n)** — closed by default: the kit's questions for the criterion with their
     listen-for lines; **Interview findings** — one line per shown scorecard that covers it: interviewer's
     name, interview date, finding badge (*Met* / *Not met* / *Still unclear* / *Not covered*) and the note
     as written; "No interview recorded yet" when none.
  6. *Interviews*: one line per shown scorecard ("<name> · interviewed <date> · 3 met · 1 not met · 2 still
     unclear · 3 not covered", as spec 0018's Scorecards section), each opening spec 0018's read-only
     scorecard.
- **Still open (deterministic).** A criterion is *still open* when its effective verdict is *Uncertain* (or
  no verdict is shown: not assessed, evidence deleted) **and** no shown scorecard records *Met* or *Not met*
  for it. So *Still unclear* and *Not covered* findings leave it open; one interviewer's *Met* or *Not met*
  closes it as a matter of record (the finding is shown with its author, never weighed). A criterion whose
  effective verdict is *Met* or *Not met* is not listed as open.
- **Findings differ (disagreement shown, never resolved).** A criterion is listed under *Findings differ*
  when, among its effective verdict and the findings of the shown scorecards, both a *Met* and a *Not met*
  appear (*Still unclear* and *Not covered* differ from nothing). Every source stays visible and attributed
  — the engine's verdict when a person overrode it ("Engine: NOT MET"), the human verdict with its author,
  each interviewer's finding with their name — side by side. The product never picks a side: no majority,
  no per-criterion tally of findings ("2 of 3 interviewers"), no colour or order that favours one. An engine
  verdict overridden by a human verdict is shown but is not itself a "difference" (the person's verdict
  already answers it).
- **What each role sees (S5, S2).** HR Specialists, HR Managers and the position's **Hiring Manager** see the
  **same page**: spec 0016 already lets the Hiring Manager read verdicts, explanations, quoted passages and
  human verdicts with author, and spec 0018 the kit and every scorecard, so the summary adds no new right.
  Nobody sees engine suggestions that no person accepted (not part of the kit, BR-01), a replaced scorecard
  (B-123), earlier assessments (B-104) or the stage history (on the Application screen). A position not
  naming the Hiring Manager answers "not found" (spec 0011); Administrators and Employees are refused before
  any lookup; another organization's ids answer "not found". Every role sees the candidate masked: business
  id and "[Masked profile]" only; interviewers and verdict authors are staff and are named.
- **States (no verdict without its evidence, BR-02).**
  - *No assessment*: "Not assessed yet" at a glance; each block's CV evidence says "Not assessed"; the
    interview parts are shown as usual; every criterion without a *Met*/*Not met* finding is still open.
  - *Evidence deleted* (the assessment's CV was replaced or removed, spec 0016): at a glance "The assessment
    read a CV that was replaced (removed); its evidence was deleted with it."; no verdict, passage or
    explanation anywhere; interview parts shown (they are people's records, not CV text).
  - *No scorecards*: "No interview recorded yet" at a glance and in each block; the *Still open* list is the
    *Uncertain* rows (or every criterion when there is no verdict).
  - *No kit questions* for a criterion: the **Interview questions** disclosure is absent.
  - *Stale*: an assessment made with an earlier engine version is marked so (as spec 0016); a scorecard
    submitted before the newest assessment was made is marked "Recorded before the current assessment" in
    the *Interviews* list and on its findings. Both are shown; nothing is hidden for being older.
  - *Retention ended*: from the day after the candidate's retention end, the head and "Retention period ended
    — the summary is no longer shown" only; the answer holds no verdict, passage, explanation, question,
    finding or note (as specs 0016 and 0018). On the retention end day itself the summary is shown.
  - *No criteria* (defensive; an application exists only on a position that was opened): "This position has
    no criteria to summarize." and the *Interviews* section only.
  - Archived application, *Closed* position: shown as usual, with their pills.
- **Not a recommendation (S1, BR-01).** The answer and the page carry no score, percentage, weight, rank,
  "fit", "strength" or recommendation, and no hire, offer, reject, move, archive, verdict or scorecard
  action. Its only links lead to the Application screen, the criterion blocks and the read-only scorecards.
  Recording an overall opinion or a hire/no-hire on the summary is the decision package's job (B-68; the
  Hiring Manager's own input: backlog B-127).
- **No print or export in this slice.** A summary leaving the product carries a candidate's evidence and
  interview notes outside its access rules and retention end (S2, S3), and nobody would know who took it
  (B-116). Printing, PDF or sharing a link: backlog B-125 (with B-114 and B-122). The page is ordinary
  screen layout; nothing is promised for the browser's own print.
- **No record, no audit entry.** Reading is not a decision, an unmask or an engine call (BR-08), so nothing
  is written; recording who read whose evidence stays backlog B-116 (spec 0017). The page is as of loading;
  there is no live update and no stored snapshot of what was read (a snapshot at decision time: backlog
  B-128, with B-68). The answer is not cached by the browser (as specs 0016 and 0017).
- **No migration.** The summary reads spec 0016's assessments, rows, evidence and human verdicts (through
  spec 0017's shared verdict projection, so a block never disagrees with the *Criteria match* card or a
  comparison cell) and spec 0018's kit questions and shown scorecards with findings and notes; it stores
  nothing.
- **Mobile.** At 360 px every block stacks (criterion, CV evidence, questions, findings); from 1024 px a block
  uses Screen 1's two columns (criterion and verdict left; evidence, questions and findings right).

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- engine prose vs composition, and whether notes may reach a provider;
- where the page opens, its address, Back;
- section order, criteria order (Must-have first, as the comparison) and what "at a glance" may count;
- the exact rules for *Still open* and *Findings differ*, and that no tally or majority is shown;
- what the Hiring Manager sees vs HR (the same; no new right) and what nobody sees (undecided suggestions,
  replaced scorecards, earlier assessments);
- no assessment, evidence deleted, no scorecards, no kit, earlier engine version, a scorecard older than the
  assessment, retention ended today/yesterday, no criteria, archived, *Closed*;
- printing and export; read records; caching; snapshot at decision time;
- whether a migration is needed (no).

None left open.

## Requirements

1. On the Application screen, HR Specialists, HR Managers and the position's Hiring Manager open the
   Candidate summary of that application at its own address; any stage, archived or not, position *Open* or
   *Closed*.
2. The summary shows, in the order of Clarify (*Sections*), the head, the notice, the at-a-glance lines, the
   *Still open* and *Findings differ* lists, one block per current criterion (*Must-have* first, each group
   in the position's order) and the list of shown scorecards.
3. Each criterion block shows the effective verdict of the newest assessment exactly as the *Criteria match*
   card would (human verdict marked, the engine's verdict when overridden), its evidence on demand, the kit's
   questions for it on demand, and every shown scorecard's finding for it with interviewer, date and note.
4. *Still open* and *Findings differ* follow the rules of Clarify; every source of a differing finding stays
   visible and attributed; no majority, tally, score or recommendation is shown.
5. The states of Clarify (*States*) are shown as written: no verdict without its evidence, interview records
   kept when evidence was deleted, nothing after the retention end, stale items marked.
6. Nothing on the summary calls the engine, changes a stage, archives, records a verdict or a scorecard, or
   writes any record or audit entry.
7. HR reads every position's summaries, the Hiring Manager only their own positions'; Administrators and
   Employees are refused; another position's or organization's ids answer "not found"; no answer holds the
   candidate's name or contact data.
8. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Positions → a position → **Pipeline** → an application → **Application** screen (specs 0011, 0016, 0018):
    in the right column, under the *Assessment information* card, the secondary button **Candidate summary**
    (HR and the position's Hiring Manager).
  - **Candidate summary** screen: back link "Back to application"; the sections of Clarify in order. In the
    *Criteria* section each block's **Show evidence** and **Interview questions (n)** are disclosures, closed
    by default; the *Still open* / *Findings differ* entries and the at-a-glance counts jump to their block
    and move focus to its heading; each *Interviews* line opens the read-only scorecard (spec 0018), whose
    Back returns here.
- **States.**
  - Screen: loading · load error with retry · not found · no permission (Administrators and Employees never
    reach it; a direct address shows spec 0011's no-permission card) · retention ended · no criteria.
  - At a glance: assessed (with human verdicts counted) · earlier engine version · not assessed yet ·
    evidence deleted (CV replaced / CV removed) · interviews recorded · no interview yet.
  - *Still open* / *Findings differ*: both with entries · one empty (that list absent) · both empty ("Nothing
    open after the interviews." when at least one interview is recorded, else no section).
  - Criterion block: verdict by the engine · by a person (with "Engine: …" when it differs) · shown as
    *Uncertain* for a missing passage · not assessed · evidence deleted (no verdict) · evidence closed / open
    · questions absent / closed / open · findings: none yet / one / several, incl. differing · a finding
    recorded before the current assessment.
  - *Interviews*: none · list · a line marked "Recorded before the current assessment".
  - Application screen: **Candidate summary** button shown to HR and the Hiring Manager.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, p. 4, **Screen 1** ("Kanıtlı aday
  değerlendirmesi"): the masked heading with the violet "MASKELİ İLK DEĞERLENDİRME" pill and the stage pill;
  the large violet "7/9" summary on the light violet band and its sentence ("tek skor değil"); criterion rows
  with the bold criterion and the verdict pill on the left (green KARŞILIYOR, amber BELİRSİZ, red
  KARŞILAMIYOR) and the italic quoted passage with its "— özgeçmiş, …" source on the right; the violet notice
  strip. The brief draws no summary screen; this one is composed only from those parts and from specs 0016
  (card, human-verdict line), 0017 (Must-have-first order, "Engine: …" line, evidence disclosure) and 0018
  (finding badges: green *Met*, red *Not met*, amber *Still unclear*, grey *Not covered*; Scorecards line), in
  spec 0003's visual language, badges by meaning (`docs/conventions.md`). Not drawn: "Karar kanıt paketini
  görüntüle" (B-68) and any print or export control. 360–1440 px, en and tr. Nothing is invented beyond
  these.
- **Accessibility.**
  - The page has one `h1`; each section is a labelled region with its heading; each criterion block is an
    `article` named by its criterion; the lists are real lists.
  - Verdicts, findings, "by a person", "Findings differ" and "still open" are words, never colour alone.
  - **Show evidence** and **Interview questions** are buttons with `aria-expanded` and `aria-controls`, named
    with the criterion; passages are quotations (`blockquote`/`q`) with their source in text.
  - The notice is ordinary text before the content. Jump links move focus to the block heading. Every
    control works from the keyboard; focus stays on a disclosure button when it toggles.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning: shows engine verdicts, human verdicts and interview findings
  side by side; no score, ranking, majority or recommendation; no stage change (BR-01, BR-03, BR-10).
- Sensitive area: S2 — masking: the page and the answer stay masked for every role; passages only from spec
  0016's accepted passages (BR-04).
- Sensitive area: S5 — access control: HR on every position, the Hiring Manager on own positions only,
  Administrators and Employees refused before any lookup.
- Sensitive area: S3 — personal data: nothing after the retention end; no evidence after the CV's deletion;
  no export (B-125).
- Sensitive area: S4 — tenant isolation: touched; every lookup is per organization.
- **Runs under spec 0012's least-privilege application identity**; reads only.
- **Depends on:** spec 0018 (kit questions, shown scorecards, findings, notes, the scorecard screen, finding
  badges) **shipped** — BUILD waits for it; spec 0016 (assessments, human verdicts, evidence deletion, the
  card's summary wording) and spec 0017 (the shared verdict projection, the evidence disclosure) shipped;
  specs 0010, 0011 shipped.
- **No migration** (reads 0016's and 0018's tables): this spec does not need the migration slot (ADR-0002);
  it touches the shared `App.tsx` and locale files.
- **Not in this slice, and where it connects:**
  - printing, PDF export or sharing the summary — backlog B-125 (with B-114, B-122);
  - an engine-written narrative summary — backlog B-126 (its own spec and prompt boundary, S7);
  - the Hiring Manager's overall opinion or hire/no-hire on the summary — backlog B-127 (with B-63, B-68);
  - a stored snapshot of the summary as read at decision time — backlog B-128 (with B-68);
  - recording who read the summary — B-116; replaced scorecards and earlier assessments — B-123, B-104;
    hiding others' findings until one's own scorecard is in — B-120; unmasking — B-59.
- **Limits:** criteria ≤ 30 (spec 0009); passages ≤ 3 per row (spec 0016); kit ≤ 40 questions and one shown
  scorecard per interviewer (spec 0018). One read, no paging.
- **Split:** not needed — one capability (read a summary) in 6 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist, an HR Manager and the position's Hiring Manager (English and Turkish UI) open **Candidate summary** from the Application screen of an application with an assessment, human verdicts, kit questions and two interviewers' scorecards (one replaced once): the sections appear in Clarify's order; one block per current criterion, every *Must-have* before every *Nice-to-have*, each group in the position's order (a removed criterion absent); each block's verdict equals the *Criteria match* card's for that criterion (human verdict marked "by a person", "Engine: …" where it differs), **Show evidence** and **Interview questions** reveal exactly the stored passages, explanation, note and the kit's questions with listen-for lines, and **Interview findings** list each shown scorecard's finding, interviewer, date and note as written; the replaced scorecard and every undecided engine suggestion are absent. HR and the Hiring Manager receive the same answer. The address survives reload and Back. — *Evidence:* plan 0019, Criterion ↔ test map (AC-1) and VERIFY round 2 (AC-1, PASS, head `8f06f04`)
- [x] AC-2 — With seeded cases: an engine *Uncertain* row with only *Still unclear* and *Not covered* findings is *still open*; the same row with one *Met* finding is not; a *Met* or *Not met* effective verdict is never *still open*; a row whose effective verdict is *Met* with one interviewer's *Not met*, and a row with two interviewers' *Met* and *Not met*, are under *Findings differ* with every source named; an engine *Not met* overridden by a human *Met* with no findings is not. Both lists follow the criteria's order and link to their blocks; at a glance counts them; no per-criterion tally, majority or ordering by finding appears. — *Evidence:* plan 0019, Criterion ↔ test map (AC-2) and VERIFY round 2 (AC-2, PASS, head `8f06f04`)
- [x] AC-3 — In separate cases: no assessment ("Not assessed yet", blocks "Not assessed", interviews shown); CV replaced, and CV removed (evidence-deleted line; the answer holds no verdict, passage or explanation; interview findings shown); no scorecards ("No interview recorded yet"); a criterion without kit questions (no questions disclosure); an earlier engine version and a scorecard submitted before the newest assessment (each marked, both shown); an archived application and a *Closed* position (shown, with pills); a candidate whose retention end was yesterday (head and retention line only; the answer holds no verdict, passage, explanation, question, finding or note), and today (shown); a position with no criteria (its line and the *Interviews* section). — *Evidence:* plan 0019, Criterion ↔ test map (AC-3) and VERIFY round 2 (AC-3, PASS, head `8f06f04`)
- [x] AC-4 — Opening the summary makes no engine call and writes no audit entry or record (row counts before and after), and every stage, archive state, matrix row, human verdict, kit question and scorecard is unchanged. The answer has no score, percentage, weight, rank, fit or recommendation member; the screen has no hire, offer, reject, move, archive, verdict, assess or scorecard action and no total across interviews; its only links lead to the Application screen, its own blocks and read-only scorecards; the notice is shown above the content. — *Evidence:* plan 0019, Criterion ↔ test map (AC-4) and VERIFY round 2 (AC-4, PASS, head `8f06f04`)
- [x] AC-5 — A position not naming the Hiring Manager answers "not found" (404, as an unknown id); Administrators and Employees are refused (403) before any lookup; an application of another organization answers "not found" to every role. No summary answer to any role contains the candidate's name, e-mail or phone (seeded in the candidate and the CV) or a distinctive phrase of the CV outside an accepted passage; the answer is sent with `Cache-Control: no-store`; no log line holds a passage, note or question, and logs name the candidate by business id only. — *Evidence:* plan 0019, Criterion ↔ test map (AC-5) and VERIFY round 2 (AC-5, PASS, head `8f06f04`)
- [x] AC-6 — The **Candidate summary** button and screen show every state listed in User experience in English and Turkish within the brief's frame (Screen 1) at 360, 768, 1024 and 1440 px without page-level horizontal overflow (blocks stacked below 1024 px, two columns from 1024 px); regions, blocks and lists are labelled, disclosures expose `aria-expanded`, passages are quotations, jump links move focus to the block heading, every control works from the keyboard, and no verdict, finding or state is shown by colour alone. Every new key sits in the `summary.*` group of both locale files, after spec 0018's groups and before spec 0015's `cv` groups, which spec 0015's catalogue test pins last (Revision 1), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0019, Criterion ↔ test map (AC-6) and VERIFY round 2 (AC-6, PASS, head `8f06f04`)

## Change log
- **Revision 1** (fix round 1, review round 1 I-2; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06) — R-08,
  wording only:
  - **AC-6 — key placement.** "Every new key is at the end of both locale files" now reads: the `summary.*` group sits
    after spec 0018's groups and before spec 0015's `cv` groups, which spec 0015's catalogue test pins last
    (tests are protected, rule 5); as the Revision 1 of specs 0016–0018 did. AC-6 is not a sensitive-area criterion; no
    behaviour of the build changes (plan amendment A-9 f).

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
| Spec revisions | 1 (revision 1, fix round 1: AC-6 wording — the `summary.*` keys sit after spec 0018's groups and before spec 0015's `cv` groups, which spec 0015's catalogue test pins last (review r1 I-2, R-08, plan amendment A-9 f); no behaviour changed) |
| Fix rounds | 1 (fix round 1: review round 1 and VERIFY round 1 — the reader reads the clock once and treats the card's `RetentionEnded` as head only (L-1), the composer's evidence-deleted guard test (Info-3), the *Interviews* inset (F-1), "Engine: …" once (Info-1), plan and spec wording). Review rounds: 2 (round 2 re-reviewed fix round 1, as the sensitive-area rule requires: 0 Low or higher, 1 Info). VERIFY rounds: 2 (round 2: PASS 6/6, no findings) |
| Review findings: real / noise / deferred | 7 / 4 / 0 (11 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair or a multi-ID fold counts once — none here. Round 1 (review r1 + VERIFY r1): 10 rows — 7 real (review L-1, I-1, I-2, I-3; VERIFY F-1, Info-1, Info-3), 3 noise (review I-4, I-5; VERIFY Info-2). Round 2 (review r2 + VERIFY r2): 1 row — 1 noise (review r2 Info-1); VERIFY r2 had no findings) |
| Regressions introduced | 0 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review round 2 found nothing of Low or higher in fix round 1's diff and VERIFY round 2 had no findings; its regression smoke (round 1's suites, unchanged) and spec 0017's comparison screens stayed as before. Review r2 Info-1 is a limit of a test fake, not a defect |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 0 — every run on the branch green on attempt 1. The full local check's one red step during BUILD and fix round 1 was the known timing test B-144 (not this spec's code), fixed on `main` at `a2e96e4` and merged before ship |
