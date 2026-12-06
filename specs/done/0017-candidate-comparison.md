# Spec 0017 — Side-by-side candidate comparison

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0017-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0017)
- Branch / worktree: `feature/0017-candidate-comparison` · `anew-hr-0017`
- Source: approved roadmap item 3 (comparison after the match matrix); spec 0016, Constraints ("Where the
  next specs connect": the comparison reads the newest assessment of each application, no change to what
  0016 stores)

## Intent

HR Specialists and HR Managers, and the Hiring Manager of a position, want to look at two to four
candidates of one position next to each other, criterion by criterion, to see where each one's evidence is
strong, missing or unclear — without opening one Application screen after another. Success means: the
person picks the applications, and sees a grid with the position's criteria as rows (*Must-have* first) and
the candidates as columns; each cell holds the verdict a person would see on that application's
*Criteria match* card (a human verdict over the engine's, marked as human), and opening a cell shows its
quoted passages and explanation. Candidates stay masked exactly as on the Pipeline. The comparison is
**evidence, not a decision**: it never ranks, scores, sorts by match or marks a "best" candidate, it says
so on screen, and nothing on it moves or archives an application (BR-01). It deliberately does not call the
engine, assess missing applications, export or print, compare across positions, or save a comparison.

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05 (sensitive areas S1, S2 and
S5, with S3 and S4 touched: answered by the agent and written here, as ADR-0001 allows):

- **Pure read on spec 0016's data.** The comparison reads, for each chosen application, its **newest
  assessment** and the newest human verdict per row, exactly as spec 0016 stores and shows them. No engine
  call, no new stored data, no change to 0016's tables. A cell shows what the application's *Criteria
  match* card would show for that criterion — never a different or recomputed verdict. Rejected:
  re-running or "refreshing" assessments from the comparison (cost and BR-01; assessing stays on the
  Application screen, bulk assessment stays backlog B-102).
- **Where it starts and how candidates are picked.** A **Compare candidates** button on the position's
  Pipeline screen (spec 0011) opens the **Comparison** screen of that position. The screen lists the
  position's applications masked (business id, "[Masked profile]", stage; archived ones marked) as
  checkboxes; the person ticks **2 to 4** and the grid shows them. The choice is kept in the screen's
  address, so reload and Back show the same comparison. Rejected: checkboxes on the Pipeline cards (each
  card is a link to its Application screen; a control inside a link is not operable, and the board would
  gain a second mode).
- **At most four.** Four candidate columns plus the criterion column fit 1024–1440 px side by side and stay
  readable; comparing more is a ranking task in disguise, which this product leaves to a person reading
  evidence. Fewer than two is not a comparison. A fifth tick is refused on screen with "Compare up to 4
  candidates at a time."; the server refuses a request outside 2–4 (or naming an application twice).
  More is backlog B-115.
- **Which applications.** Any application of the position, archived ones included (marked "Archived" in
  their column head): reading evidence of an archived application changes nothing, and a person
  reconsidering an archive needs exactly this. All chosen applications must belong to the position; an
  application of another position or organization makes the whole request "not found" — never a partial
  grid. Any position status (an application exists only on a position that was opened, spec 0010).
- **Rows.** The position's current criteria (removed ones not shown): every *Must-have* (`Required`) first,
  then every *Nice-to-have* (`Preferred`), each group in the position's own order; the type badge on
  each row. Criteria of an *Open* or *Closed* position cannot change (spec 0009), so every assessment read
  the same list; a criterion that a column's assessment has no row for still shows a "Not assessed" cell
  (defensive; cannot happen today). A position with no criteria shows "This position has no criteria to
  compare." and no grid.
- **Columns: masked, in a neutral order.** Each column head shows `#A-NNNN`, "[Masked profile]", the stage
  pill, "Archived" when archived, and the assessment summary exactly as spec 0016's card writes it ("7/9
  met · 2 uncertain", human verdicts counted and marked "1 by a person"), with a link to the application's
  screen. **No role sees a name here**: every view of a position's applications is masked by the server for
  every role, HR included (specs 0010 and 0011, BR-04); unmasking is backlog B-59. Columns are in the
  order the applications were added to the position, oldest first (the Pipeline's order), ties by business
  id — never by verdicts or summary.
- **Cells.** The effective verdict: the newest human verdict of that row if there is one, else the verdict
  spec 0016 shows for the engine's row (including a row shown as *Uncertain* because its passage was not
  found). The pill is the word (*MET* / *NOT MET* / *UNCERTAIN*; KARŞILIYOR / KARŞILAMIYOR / BELİRSİZ), and a
  human verdict carries the text "by a person". Each cell has a **Show evidence** disclosure, closed by
  default; open it shows the passages (up to three, quoted as written, with "— CV, page n" or "— CV"), the
  explanation, spec 0016's "passage was not found" line where it applies, the engine's verdict when a human
  verdict differs from it ("Engine: NOT MET"), and the human verdict's note with author and time. Passages
  stay in the CV's language (BR-12c); nothing is translated.
- **Column states (no verdicts shown where 0016 shows none).** A column whose application has **no
  assessment** says "Not assessed yet" with a link to the Application screen (where HR can assess) and no
  cells. A column whose newest assessment's **evidence was deleted** (CV replaced or removed, spec 0016)
  says so and shows no verdicts — a verdict without its evidence is never shown (BR-02). A column whose
  candidate's **retention end has passed** says "Retention period ended — no evidence is shown" and shows
  nothing of the assessment. A column whose assessment was made with an **earlier engine version** shows
  "Made with an earlier engine version" in its head and its cells as usual. These may be mixed in one
  comparison.
- **Not a ranking (BR-01, BR-05 spirit, S1).** No total, percentage, weight, rank, "best" mark, column
  highlight, sort or filter by verdict. A fixed notice above the grid: "Side by side, not ranked. Each cell
  is evidence for a person to weigh; the columns are in the order the applications were added. The final
  decision is a person's, and nothing here moves or archives an application." The screen has no stage,
  archive or verdict action; each column links to its Application screen, where those actions live (specs
  0011, 0016). Sorting by match on the Pipeline stays B-102's decision.
- **Who sees it (S5).** HR Specialists and HR Managers on every position; the position's **Hiring
  Manager** on own positions, seeing exactly what spec 0016 lets them read (verdicts, explanations, quoted
  passages with source, human verdicts with author). A position not naming them answers "not found" (as
  spec 0011). Administrators and Employees are refused before any lookup; another organization's ids
  answer "not found".
- **No audit entry.** The audit log records human decisions, unmasks and engine calls (BR-08,
  `docs/domain.md`); reading evidence is none of these, and opening the Application screen is not audited
  either. A record of who read whose evidence (a KVKK access log) is an open decision: backlog B-116.
- **Mobile.** From 768 px the grid is a table: criterion column fixed at the left, one column per
  candidate; at 768–1023 px with four candidates the table scrolls sideways inside its own region (the
  page never does). Below 768 px the same content is shown **one criterion at a time as a card** listing
  each candidate's verdict and its **Show evidence** — the question on a phone is "how do they compare on
  *this* criterion", and a 4-column table at 360 px is unreadable. Rejected: a table with horizontal scroll
  at 360 px (one candidate visible at a time defeats side by side; B-36 shows the caption problem).
- **One answer, no paging.** The comparison is one read with all passages: at most 4 × 30 rows × 3
  passages; opening a cell does not fetch. The answer is not cached by the browser (as spec 0016's read).
  What is shown is as of loading; there is no live update (reload shows newer assessments).

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- where selection happens (Pipeline cards vs the Comparison screen) and whether it survives reload;
- the maximum, the minimum and duplicate ids; applications of another position (partial vs refused);
- archived applications and Closed positions;
- the column order (selection order or match would imply a ranking);
- whether the summary counts invite ranking (kept: 0016's own wording, no total across columns);
- which verdict a cell shows when a human verdict exists, and how the engine's stays visible;
- columns with no assessment, deleted evidence, retention ended, an earlier engine version;
- a criterion missing from an assessment; a position with no criteria;
- what the Hiring Manager may read (same as 0016) and that no role sees a name;
- audit of reads; caching of the answer;
- 360 px layout and the table's overflow at 768–1023 px.

None left open.

## Requirements

1. On a position's Pipeline screen, HR and the position's Hiring Manager open the Comparison screen; it
   lists the position's applications masked, and the person picks 2 to 4 of them; the pick is kept in the
   screen's address.
2. The grid shows the position's current criteria as rows, *Must-have* first then *Nice-to-have*, each
   group in the position's order, and the picked applications as columns in the order they were added,
   oldest first.
3. Each cell shows the effective verdict of that application's newest assessment for that criterion (the
   newest human verdict, marked as human, else the verdict spec 0016 shows), and on demand its passages
   with source, explanation, the engine's verdict when overridden, and the human note with author and time.
4. A column without an assessment, with deleted evidence, or of a candidate whose retention end has passed
   shows its state and no verdict; an earlier engine version is marked.
5. Nothing on the screen ranks, scores, sorts or highlights candidates; a notice says so; nothing changes a
   stage, archives, records a verdict or calls the engine, and no record or audit entry is written.
6. HR reads every position's comparison, the Hiring Manager only their own positions'; Administrators and
   Employees are refused; another organization's or another position's applications answer "not found";
   no answer holds a candidate's name or contact data.
7. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Positions → a position → **Pipeline** (spec 0011): in the toolbar beside the position picker, a
    secondary button **Compare candidates** (shown to HR and the Hiring Manager when the position has at
    least two applications) → **Comparison** screen.
  - Comparison screen: back link "Back to pipeline"; heading "Compare candidates — <title> — POZ-YYYY-NNN";
    the notice (violet tinted strip, as Screen 2's "no silent rejection" strip); a **Choose candidates**
    group: one checkbox per application, labelled `#A-NNNN · [Masked profile] · <stage>` (and "Archived"),
    in the column order, with the hint "Pick 2 to 4." and the count chosen; the grid updates as the choice
    changes (with fewer than two chosen: "Pick at least two candidates to compare.").
  - Grid (≥ 768 px): a table captioned "Criteria and candidates"; first column the criterion text in bold
    with its type badge; one column per candidate with the column head described in Clarify; each cell the
    verdict pill (and "by a person"), and a small **Show evidence** button opening the details under the
    pill; **Hide evidence** closes them.
  - Below 768 px: one card per criterion (criterion text, type badge), listing per candidate `#A-NNNN`, the
    pill and **Show evidence**; the column heads become a compact list of the chosen candidates with their
    summary and state above the cards.
  - Each column head (and each candidate entry on a phone) links to the Application screen.
- **States.**
  - Screen: loading · load error with retry · position not found · no permission (Administrators and
    Employees never reach it; a direct address shows spec 0011's no-permission card) · position with fewer
    than two applications ("This position has fewer than two applications to compare.") · position with no
    criteria · nothing or one chosen · two to four chosen · fifth tick refused (message, the box stays
    unticked) · an address naming an unknown application, one of another position, one twice, or more
    than four (the choice is cleared, "Some candidates in the address could not be shown. Pick again.").
  - Column: assessed · assessed with human verdicts · rows shown as *Uncertain* for a missing passage ·
    earlier engine version · not assessed yet · evidence deleted (CV replaced / CV removed) · retention
    ended · archived (with any of these).
  - Cell: verdict (engine) · verdict (human, with the engine's in the details when it differs) · not
    assessed · evidence closed · evidence open.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6 (pp. 4–5). The brief draws no
  comparison screen; this one is composed only from what it draws: **Screen 2**'s page frame, heading with
  `POZ-YYYY-NNN`, picker pill row and masked cards (`#A-NNNN`, "[Maskeli Profil]", stage-coloured pills)
  for the chooser and column heads, and its violet notice strip; **Screen 1**'s criterion rows (bold
  criterion, verdict pills green KARŞILIYOR / amber BELİRSİZ / red KARŞILAMIYOR), its large violet "7/9"
  summary wording and its italic quoted passages with "— özgeçmiş, …" source, for cells and details. Not
  used: Screen 2's "Sıralama: Eşleşme skoru" sort pill (a ranking, deliberately absent). In spec 0003's
  visual language, badges by meaning (`docs/conventions.md`), spec 0016's verdict badges. 360–1440 px, en
  and tr. Nothing is invented beyond these.
- **Accessibility.**
  - The chooser is a `fieldset` with a legend and its hint; the count and the refusal are announced
    politely.
  - The grid is a real table with a caption, column headers (the candidate's business id) and row headers
    (the criterion), so a screen reader reads "Kubernetes, A-2041: Not met". On a phone each card is a
    labelled list named by the criterion.
  - The verdict is a word in the pill, never colour alone; "by a person" is text. **Show evidence** is a
    button with `aria-expanded` and `aria-controls`, named with criterion and candidate; passages are
    quotations (`blockquote`/`q`) with their source in text.
  - The notice is ordinary text before the grid (read in order, not hidden). Every control works from the
    keyboard; focus stays on a disclosure button when it toggles.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning: shows engine and human verdicts side by side; no ranking,
  score, sort or highlight, no stage change, no verdict recorded (BR-01, BR-03, BR-10).
- Sensitive area: S2 — masking: every answer and the screen stay masked for every role; passages only from
  0016's accepted passages (BR-04).
- Sensitive area: S5 — access control: HR on every position, the Hiring Manager on own positions only,
  Administrators and Employees refused before any lookup.
- Sensitive area: S3 — personal data: touched; no evidence after the retention end or after the CV's
  deletion (as spec 0016).
- Sensitive area: S4 — tenant isolation: touched; every lookup is per organization.
- **Runs under spec 0012's least-privilege application identity**; reads only.
- **Depends on:** spec 0016 (match assessments, human verdicts, evidence deletion, the matrix's read rules
  and verdict badges) **shipped** before BUILD; specs 0010, 0011 shipped. Spec 0015 ships before 0016.
- **No migration** (reads 0016's tables): this spec does not need the migration slot (ADR-0002); it
  touches the shared `App.tsx` and locale files.
- **Not in this slice, and where it connects:**
  - export, print or a shareable report of a comparison — backlog B-114 (with the decision package, B-68);
  - more than four candidates, comparing across positions, or saving a named comparison — backlog B-115;
  - recording who read whose evidence (comparison, matrix, Application screen) — backlog B-116 (S3, S6);
  - filters on rows ("only where they differ", "only *Uncertain*") — backlog B-117;
  - assessing the missing applications from the comparison, the pipeline cards' summary and sorting by
    match — B-102 (unchanged);
  - recording a human verdict from a cell — stays on the Application screen (spec 0016); Hiring Manager
    comments — B-103.
- **Limits:** 2–4 applications per comparison; criteria ≤ 30 (spec 0009); passages ≤ 3 per row (spec 0016).
- **Split:** not needed — one capability (read a comparison) in 7 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager (English and Turkish UI) open **Compare candidates** on a position's Pipeline and pick 2, then 4 applications (one archived): the grid has one row per current criterion, every *Must-have* before every *Nice-to-have*, each group in the position's order (a removed criterion absent), and one column per pick in the order the applications were added (oldest first) whatever the order ticked; each column head shows `#A-NNNN`, "[Masked profile]", stage, "Archived" where archived, spec 0016's summary and a link to the Application screen; the address holds the pick and a reload shows the same grid. No engine call, no audit entry, no record is written, and every application's stage, archive state and history are unchanged.
- [x] AC-2 — Each cell shows the effective verdict of the newest assessment: the newest human verdict where one exists, marked "by a person" (two human verdicts on a row: the newer shown), else the verdict 0016 shows (an engine *Met* without an accepted passage shows *Uncertain*); an older assessment's verdicts never appear. **Show evidence** reveals exactly the stored passages with "CV, page n" / "CV", the explanation, the "passage was not found" line where it applies, the engine's verdict when the human's differs, and the human note with author and time; it is closed by default and closes again.
- [x] AC-3 — In one comparison, a column with no assessment shows "Not assessed yet" with its link and no verdicts; a column whose CV was replaced, and one whose CV was removed, shows its evidence-deleted state and no verdict, passage or explanation; a column whose candidate's retention end was yesterday shows the retention-ended state and nothing of the assessment (today: shown); an assessment with an earlier engine version is marked so and shown; a criterion an assessment has no row for shows "Not assessed". A position with no criteria shows its state and no grid.
- [x] AC-4 — The server refuses (400, nothing read) 1 or 5 applications and an application named twice, and answers "not found" (404, no partial grid) when any named application is unknown, of another position or of another organization; 2 and 4 are accepted. On screen a fifth tick is refused with its message, fewer than two shows the pick hint, and an address with any of these cases clears the choice with its message.
- [x] AC-5 — The position's Hiring Manager reads the comparison of their own position with the same verdicts, passages, explanations and human verdicts as HR, and the Pipeline offers them **Compare candidates**; a position not naming them answers "not found"; Administrators and Employees are refused (403) before any lookup. No comparison answer to any role contains a candidate's name, e-mail or phone, or a distinctive phrase of the CV outside an accepted passage.
- [x] AC-6 — Nothing ranks: the answer holds no score, percentage, rank or order field, the screen has no sort, filter, total or highlighted column, and swapping two applications' verdicts leaves the column order unchanged; the notice is shown above the grid; the screen offers no stage, archive, verdict or assess action, and its only links lead to Application screens and the Pipeline.
- [x] AC-7 — The Comparison screen shows every state listed in User experience in English and Turkish within the brief's frame (Screens 1 and 2) at 360, 768, 1024 and 1440 px without page-level horizontal overflow: below 768 px one card per criterion, from 768 px the table with the criterion column fixed (scrolling sideways inside its region with four candidates at 768 px); the chooser is a labelled fieldset, the table has caption, row and column headers, disclosures expose `aria-expanded`, passages are quotations, the count and refusals are announced, every control works from the keyboard, and no verdict or state is shown by colour alone. Every new key sits in one `comparison.*` block placed just before spec 0015's `cv` block in both locale files (spec 0015's protected test keeps its keys last; Revision 1), uses only strict `{{name}}` placeholders, and is in the text catalogue.

## Change log
- **Revision 1** (BUILD step 0, plan 0017 amendment A-6; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06) — AC-7:
  the new locale keys sit in one `comparison.*` block just before spec 0015's `cv` block instead of at the very end,
  because spec 0015's protected test (`TextCatalogueTests.S0015_the_cv_texts_are_in_the_catalogue_at_its_end…`) requires
  its keys to be the last ones in the catalogue (tests are protected, rule 5) — the same revision spec 0016 made
  (its Revision 1). Wording only: no behaviour changes, and AC-7 is not a sensitive-area criterion. Spec revisions: 1.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (revision 1: AC-7 wording — the `comparison.*` locale block sits just before spec 0015's `cv` block; BUILD step 0, plan amendment A-6) |
| Fix rounds | 2 (fix round 1: review round 1; fix round 2: review round 2 and VERIFY round 1 — CSS widths only, AC-7 layout). Review rounds: 2. VERIFY rounds: 1 |
| Review findings: real / noise / deferred | 7 / 9 / 1 (17 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair or a multi-ID fold counts once — none in this spec. Round 1 (review r1): 6 rows — 4 real, 1 noise, 1 deferred (I-1 → B-142, B-143). Round 2 (review r2 + VERIFY r1): 11 rows — 3 real, 8 noise (VERIFY Info-1…Info-8)) |
| Regressions introduced | 0 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review r2 L-1 (four columns scroll at 1024 px beside a classic scrollbar) is not one: before fix round 1 the table scrolled at 1024 px with or without a scrollbar (928 px against 718 / 701 px); fix round 1 made it fit without a scrollbar and left the scrollbar case still scrolling. Nothing that worked before fix round 1 broke — the same M-1 defect, fixed incompletely, counted as its own finding (round 2). The type badge passing its box at 9.5rem came in with fix round 2's own change and was caught by that round's measurement before commit, not by a later round |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 0 — every CI run on the branch (12: push and pull_request on six heads) green on attempt 1; fix round 2 head `e4ac256` green — https://github.com/engindemirog/anew-hr/actions/runs/47643082204 · https://github.com/engindemirog/anew-hr/actions/runs/47643086761 |
