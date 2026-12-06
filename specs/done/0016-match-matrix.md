# Spec 0016 — Candidate–criteria match matrix

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0016-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0016)
- Branch / worktree: `feature/0016-match-matrix` · `anew-hr-0016`
- Source: backlog B-74 (match matrix), B-96 (what the Hiring Manager sees of a CV), B-46 (assessments
  stamped with the criteria they read); product direction of 2026-12-05 (comparison and interview
  questions build on the matrix next)

## Intent

The product's one claim is that every hiring decision has evidence. HR Specialists and HR Managers
want the engine to read a candidate's CV against a position's criteria and say, criterion by
criterion, whether the CV shows it is met, not met, or that it cannot tell — and to quote the
candidate's own words for every verdict, so that a person can check the evidence instead of trusting
a score. Success means:
- HR gets, for one application, one row per criterion with a verdict (*Met*, *Not met*, *Uncertain*), a
  short explanation, and the exact passages of the masked CV it rests on, with their page;
- a verdict whose passage is not really in the CV is never shown as *Met* or *Not met*; when the CV
  does not show something, the answer is *Uncertain*, never a guess (BR-02, BR-03, BR-05);
- only the masked CV text and the criteria reach the organization's own engine provider (S2, S7), and
  every call is on the audit log (BR-08);
- a person can record their own verdict on a row, kept apart from the engine's, and nothing the engine
  or the person writes here moves or archives the application (BR-01, BR-10);
- the position's Hiring Manager reads the matrix with its quoted passages, and nothing more of the CV.

It deliberately does not rank or compare candidates (next spec), does not generate interview questions
from *Uncertain* rows (the spec after), does not assess many applications in one go, does not run on
its own, and does not count tokens or cost (B-77). The rows are stored so that those next specs read
them as they are: one verdict per application and criterion, with *Uncertain* rows carrying what is
unclear.

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05 (sensitive areas S1, S2,
S3, S5, S6, S7, with S4 touched: answered by the agent and written here, as ADR-0001 allows):

- **Three verdicts, not four.** The verdict of a row is *Met*, *Not met* or *Uncertain* — the domain's
  Label (`docs/domain.md`), the brief's data model (§7, KARŞILIYOR / KARŞILAMIYOR / BELİRSİZ) and its
  Screen 1. A *Partly met* verdict was asked about and is **not** added: a partial match is exactly what
  needs a human question, so it is *Uncertain* with the explanation naming what the CV shows and what it
  does not; a fourth value would blur *Uncertain*, invite the engine to hedge with a verdict that is
  neither, and change the domain language and the brief's model. Revisit with real use (backlog B-101).
- **Evidence for every verdict (BR-02, BR-03, BR-05).**
  - *Met* and *Not met* each need at least one passage that is in the masked CV text. *Not met* rests on
    a passage that shows the opposite or a clear shortfall (e.g. "basic Docker knowledge" for a
    production Kubernetes criterion); the **absence** of something in a CV is never *Not met* — it is
    *Uncertain* ("the CV does not mention it").
  - *Uncertain* may carry passages or none; its explanation says what is unclear, written so it can
    become an interview question later. This refines BR-02's wording ("a Label without an evidence quote
    … is never shown") for *Uncertain* only, as the brief itself does (§4: "BELİRSİZ bir değerdir";
    Screen 1's BELİRSİZ row "Sertifika beyanı yok …" has no quote): an *Uncertain* row states the
    absence of evidence and is never a claim about the candidate. `docs/domain.md` BR-02 is updated with
    this spec to say so; *Met* and *Not met* without a passage stay a system error, never shown.
  - A passage is accepted only when it is found in the masked CV text, compared exactly except that runs
    of spaces and line breaks count as one space (as spec 0014's posting passages); it is 10–500
    characters long and lies within one page. At most three passages per row are kept, in the engine's
    order. A passage that fails is dropped, never repaired, and never shown.
  - A *Met* or *Not met* row left with no accepted passage is **shown as *Uncertain*** with the line
    "The engine's passage was not found in the CV, so this is shown as uncertain." The engine's own
    verdict is kept for the record (BR-10, the evaluation set), never shown as a verdict.
  - The **source** of a passage — "CV, page n" for a PDF, "CV" for a DOCX — is worked out by the product
    from where the passage was found, never taken from the engine. Passages stay in the CV's language
    (BR-12c); explanations are written in the language of the person who asked (BR-12d).
  - The answer must have exactly one row per criterion, each criterion once, and only the three verdicts;
    otherwise it is an invalid answer, re-asked within spec 0013's three attempts, then *Engine
    unavailable — invalid answer*, and nothing is stored. Explanations longer than 500 characters or
    empty make the answer invalid the same way (they cannot be repaired without guessing).
- **What is sent (S2, S7).** The candidate's **masked evidence text** (spec 0015), page by page, and for
  each criterion of the position its number in the list, its text, its type (*Required* / *Preferred*)
  and its verifiability note; plus the language for explanations. Nothing else: no name, contact data,
  business id, position title, posting text, stage, other candidates, or the original file. The masked
  evidence text becomes a new named prompt source ("masked CV evidence", spec 0013's prompt boundary),
  reachable only from spec 0015's stored masked text. Rejected: sending the posting text for context (it
  adds cost and can carry HR's own wording into verdicts; the criteria already say what is asked).
- **When it can run.** HR (Specialist or Manager) asks on the Application screen of an application
  that is not archived, whose candidate's retention end has not passed, whose position is *Open* and has
  at least one criterion, and whose candidate has a CV with *Text read*. Any stage is allowed. Otherwise
  the button is unavailable with its reason, and the server refuses with the same reason, without
  calling the engine and without an audit entry. While one assessment of the application is running,
  another request for it is refused ("already running"); two different applications run independently.
- **One call, while HR waits.** One engine call assesses all criteria (at most 30, spec 0009) against the
  whole masked text (at most 100,000 characters, spec 0015). It runs while HR waits, as spec 0014's
  converter does (a queue stays backlog B-4); leaving the screen cancels it (recorded *Cancelled*). The
  button says it is a paid call to the organization's provider.
- **Stored as made (BR-10).** An answered assessment is stored with: the application, the CV it read
  (that upload), the criteria list it read (the position's criteria revision), the model, the engine
  version, who asked and when, and its rows. Nothing ever changes an assessment once stored. The
  passages and explanations are **CV-derived personal data**: they are encrypted at rest like the CV
  (spec 0015), so a database copy alone reveals none of them.
- **Asking again.** HR may assess again at any time the conditions hold; a confirmation says it is a new
  paid call and that human verdicts on the current assessment stay with it and are not carried over. The
  newest assessment becomes the one shown; earlier ones are kept (their list and reading them are backlog
  B-104). Re-running never happens on its own (cost; a human asks).
- **When the CV changes (S3, stale).** When the CV an assessment read is **replaced or removed** (spec
  0015's real deletions), that assessment's passages and explanations are **deleted in the same step**:
  the CV's words must not outlive the CV. Its verdicts, model, version, time and the human verdicts stay
  for the record and the transparency report, but rows are no longer shown (a verdict without its
  evidence is never shown, BR-02): the card says "This assessment read a CV that was replaced (or
  removed); its evidence was deleted with it." and offers **Assess again** when a readable CV is on file.
  An assessment made with an earlier engine version (product or instructions) stays shown, with "Made
  with an earlier engine version" beside its version. Criteria cannot change on an *Open* position (spec
  0009), so a criteria change cannot make an assessment stale yet; each assessment still records the
  criteria revision it read (B-46). After the candidate's retention end, nothing of the matrix's evidence
  is shown (as the CV itself, spec 0015).
- **Human verdict (BR-10, BR-01).** The domain's *Human override*, named "human verdict" on screen
  because it may also confirm the engine. On any shown row HR can **record a human verdict**: one of the three
  verdicts (it may equal the engine's, to confirm it) and a note of 10–1000 characters after trimming,
  stored trimmed and shown as written. It is stored apart from the engine's row and never changes it.
  A row shows the engine's verdict and, beside it, the newest human verdict with its author and time;
  recording another one later keeps the earlier ones (their history is B-104). The summary counts the
  human verdict where there is one, marked as such. A human verdict on an assessment that is no longer the
  newest, or whose evidence was deleted, is refused ("changed meanwhile"). Hiring Managers do not record
  verdicts in this slice (B-103). Nothing here changes a stage or archives (BR-01): moving stays on spec
  0011's actions with their rationale.
- **Who sees what (S2, S5; closes B-96).**
  - HR Specialists and HR Managers ask, read and record human verdicts.
  - The position's **Hiring Manager** reads the matrix of applications of their own positions: verdicts,
    explanations, the quoted passages with their source, human verdicts with their author, the summary,
    model and time. Never the whole masked text, never the original, never a name or contact data. A
    position not naming them answers "not found", as spec 0011.
  - Administrators and Employees: refused, before any lookup. Another organization's ids: "not found".
  - Every answer stays masked for every role: the matrix carries the business id and nothing of the
    candidate's identity; the passages come from the masked text only.
- **Audit and records (S6, BR-08).** Every engine call — answered, unavailable or cancelled — appends one
  audit entry through spec 0013's gateway with the purpose *Match assessment* (no prompt, no answer).
  Every human verdict is kept in its own append-only record (who, when, which assessment and criterion,
  verdict); its note in its own row beside it, as spec 0011's rationales (anonymizing notes: backlog
  B-107). A refused request records nothing.
- **Engine unavailable.** Each of spec 0013's reasons shows its own message (as spec 0014: *Not
  configured* tells HR an Administrator sets up the engine provider); the earlier assessment stays shown
  and nothing is stored.
- **Summary, not a score.** The card's head says, as the brief's Screen 1: "7/9 criteria met — not a
  single score; each row's evidence is below. The final decision is a person's." with the count of
  *Uncertain* rows. No percentage, weight or ranking; *Required* and *Preferred* are shown, not weighed.
- **Real provider.** No automated test reaches a provider (spec 0013). The matrix's handling of answers is
  proven on the engine evaluation set: synthetic masked CVs and criteria in English and Turkish with
  replayed answers, including invented passages, absent evidence and wrong coverage. One manual real-key
  check with a synthetic CV is added to `docs/testing.md`.

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- a fourth verdict *Partly met* vs the domain's three labels;
- *Uncertain* without any passage vs BR-02 (allowed for *Uncertain* only: absence is not evidence);
- what happens to a *Met*/*Not met* whose passage is invented (shown as *Uncertain*, engine verdict kept);
- passage length, count, page span, and whitespace comparison;
- who computes the source (the product, not the engine);
- missing, duplicated or unknown criteria in an answer; over-long explanations;
- the language of explanations vs passages;
- what is never sent (title, posting text, business id);
- preconditions: archived application, closed position, retention end, no text, no criteria;
- two requests for the same application at once;
- CV replaced or removed: quotes outliving a deleted CV (S3);
- quotes and explanations at rest (encrypted, as the CV);
- re-run and the fate of human verdicts; engine version changes;
- whether the summary counts human verdicts;
- what the Hiring Manager sees (B-96) and what stays HR-only;
- the call's duration, leaving the screen, cost notice.

None left open.

## Requirements

1. An HR Specialist or HR Manager asks for a match assessment of one application. When the conditions of
   Clarify, *When it can run*, hold, the engine receives the candidate's masked evidence text and the
   position's criteria (number, text, type, note) and nothing else, through spec 0013's gateway.
2. The result has exactly one row per criterion, in the criteria's order: verdict, explanation in the
   asker's language, and up to three accepted passages from the masked CV text, each with its source
   worked out by the product. The rules of Clarify, *Evidence for every verdict*, decide which passages
   are accepted and when a row is shown as *Uncertain*; an answer breaking the coverage or verdict rules
   is invalid.
3. A request is refused with its reason, without calling the engine and without an audit entry, when the
   application is archived, the retention end has passed, the position is not *Open* or has no criteria,
   the candidate has no CV or its text could not be read, or an assessment of the application is
   already running.
4. When the engine is unavailable, its reason is shown, nothing is stored, and the earlier assessment
   stays shown.
5. An answered assessment is stored unchanged with its CV, criteria revision, model, engine version,
   asker and time; its passages and explanations are encrypted at rest. The newest assessment is shown;
   asking again needs a confirmation.
6. When the CV an assessment read is replaced or removed, that assessment's passages and explanations are
   deleted in the same step; its rows are no longer shown and the card says why. An assessment made with
   an earlier engine version is marked so. After the retention end nothing of the evidence is shown.
7. HR records a human verdict with a note on a row of the shown assessment; it is kept apart from the
   engine's row, shown beside it with author and time, and counted in the summary as human. Nothing in
   this spec changes a stage or archives an application.
8. HR and the position's Hiring Manager read the matrix; only HR asks and records human verdicts.
   Administrators and Employees are refused; positions not naming a Hiring Manager and anything of another
   organization answer "not found". No answer holds the candidate's name or contact data.
9. Every engine call appends one audit entry with purpose *Match assessment*; every human verdict appends
   one record (note in its own row); stored assessments and records cannot be changed; refusals record
   nothing.
10. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Positions → a position → **Pipeline** → an application → **Application** screen (spec 0011). The left
    column, where the brief's Screen 1 draws the matrix, gets the **Criteria match** card above the
    History card.
  - Not assessed yet (HR): the card says "Not assessed yet." with **Assess against criteria** (violet
    primary) and the line "Sends the masked CV text and the criteria to your organization's engine
    provider. This is a paid call." When a condition fails, the button is unavailable and the reason is
    written under it ("No CV on file", "The CV's text could not be read", "The position has no criteria",
    "The position is not open", "The application is archived", "Retention period ended").
  - Running: the button reads "Assessing… this can take a minute or two" and waits; the card is busy.
  - Assessed: the card's head, as Screen 1: large violet "7/9" with "Criteria met — not a single score;
    each row's evidence is below. The final decision is a person's." and "2 uncertain"; then one row per
    criterion:
    - left: the criterion text in bold, its type badge (*Must-have* / *Nice-to-have*), the verdict pill
      (*MET* green, *UNCERTAIN* amber, *NOT MET* red; KARŞILIYOR / BELİRSİZ / KARŞILAMIYOR);
    - right: each passage in quotation marks, italic, as written, followed by "— CV, page 2"; then the
      explanation in muted text; for a row shown as *Uncertain* because a passage was not found, that line;
    - a human verdict, when there is one: "Human verdict: MET — <note> · <name>, <date>"; the summary
      marks counted human verdicts ("1 by a person");
    - HR only: **Record human verdict** on each row (secondary, small).
    - Under the rows: "Assessed by Claude Opus 5.5 · engine <version> · <date> by <name>", and for HR
      **Assess again** (secondary; confirmation "Assess again? This is a new paid call. Human verdicts
      on the current assessment stay with it and are not carried over." → **Assess again** / **Cancel**).
  - The *Assessment information* card (spec 0011) gains rows **Engine version** ("<version> · under
    human review", as Screen 1) and **Assessed** (date) once an assessment exists.
  - **Record human verdict** dialog: the criterion text and the engine's verdict read-only; the verdict as
    a radio group of three; the note (10–1000, counter); **Save** / **Cancel**. After saving, focus
    returns to the row's button and the row shows the human verdict.
  - Hiring Manager: the same card read-only — no ask, re-ask or human-verdict buttons; "Not assessed yet."
    without the button.
- **States.**
  - Criteria match card: loading (with the screen) · not assessed (button available) · not assessed with
    each unavailable reason · running · assessed · assessed with rows shown as *Uncertain* for a missing
    passage · assessed with human verdicts · made with an earlier engine version · evidence deleted (CV
    replaced / CV removed), with or without **Assess again** · retention ended (no evidence shown) · load
    error with retry · Hiring Manager read-only (assessed / not assessed).
  - Engine unavailable (on the card, announced, the earlier assessment kept below): *Not configured* ·
    *Key rejected* / *Model not available* · *Provider unreachable* · *Rate limited* · *Time limit* ·
    *Invalid answer* · server error; and the refusals of Requirement 3, incl. "already running".
  - Assess-again confirmation: confirm · cancelled.
  - Human verdict dialog: form · field errors (no verdict, note too short / too long) · saving · changed
    meanwhile (with reload) · server error.
  - No permission: Administrators and Employees never reach the Application screen (spec 0011).
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, p. 4, **Screen 1** ("Kanıtlı
  aday değerlendirmesi"): the criteria–evidence card with the large violet "7/9" head on the light violet
  band and its sentence; rows with the bold criterion and the verdict pill on the left (green
  KARŞILIYOR, amber BELİRSİZ, red KARŞILAMIYOR) and the italic quoted passage with "— özgeçmiş, …" source
  on the right; the *Değerlendirme bilgisi* card's "Motor sürümü v1.2 · insan denetiminde" row; the violet
  "İnsan kararı bekleniyor" panel (spec 0011) stays. Not drawn here: the brief's "Mülakat kiti üret"
  button (interview questions, a later spec) and "Karar kanıt paketini görüntüle" (B-68). In spec 0003's
  visual language, badges by meaning (`docs/conventions.md`), the dialog as spec 0005's. At 360 px a row
  stacks (criterion and pills, then passages and explanation); from 1024 px it uses Screen 1's two
  columns. 360–1440 px, en and tr. Nothing is invented beyond these.
- **Accessibility.**
  - The card is a labelled region; the rows are a list whose items are named by the criterion; the
    verdict is a word in the pill, never colour alone; a human verdict is labelled as human.
  - Passages are marked as quotations (`blockquote`/`q`) with their source in text.
  - The running request, its result, refusals and errors are announced politely; the button keeps focus
    while busy and is announced as busy.
  - The dialog traps focus, closes with Escape, returns focus to the button that opened it; the verdict
    is a radio group with a legend; the note counter is announced politely. Every action works from the
    keyboard.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning: engine verdicts and human verdicts; no stage change, no
  rejection, no ranking (BR-01, BR-03, BR-05, BR-10).
- Sensitive area: S2 — masking: only masked text is read and quoted; every answer stays masked; the
  Hiring Manager sees passages, never the whole text or the original (closes B-96).
- Sensitive area: S7 — prompt boundary: a new named prompt source "masked CV evidence"; nothing else of the
  candidate reaches the provider.
- Sensitive area: S3 — personal data: passages and explanations are CV-derived, encrypted at rest and
  deleted with the CV they came from.
- Sensitive area: S5 — access control: HR asks and records; the Hiring Manager reads own positions only.
- Sensitive area: S6 — audit log and records: one engine entry per call; append-only human-verdict
  records (trigger `<table>_append_only`, `docs/conventions.md` Data rule 9).
- Sensitive area: S4 — tenant isolation: touched; every lookup is per organization.
- **Runs under spec 0012's least-privilege application identity.** Engine output that must be deletable
  with its CV is never updatable; the human-verdict record and its notes are append-only.
- **Depends on:** spec 0015 (masked evidence text, CV per upload, replace and remove) **shipped**; spec
  0014 (first gateway caller: purpose, model/version stamp on the result, the gateway refusing an open
  transaction, B-85) shipped or merged; specs 0009, 0010, 0011, 0013 shipped.
- **Migration slot (ADR-0002).** Spec 0014 holds the one migration in flight, spec 0015 is next. This spec
  adds a migration, so its **BUILD waits** until 0015 has shipped and the slot is free; ANALYZE and PLAN
  run now.
- **Where the next specs connect.** Comparison (candidates × criteria of one position) reads the newest
  assessment of each application: verdict per criterion, human verdict where present, summary counts.
  Interview questions read the *Uncertain* rows (shown verdict, human's where present) and their
  explanations. Neither needs a change to what this spec stores.
- **Not in this slice, and where it connects:**
  - a *Partly met* verdict — backlog B-101;
  - assessing all applications of a position at once, the pipeline cards' "7/9 · 2 UNCERTAIN" and sorting
    by match (Screen 2) — backlog B-102 (extends B-69), with the comparison spec;
  - Hiring Manager verdicts or comments — backlog B-103 (with B-63);
  - the list of earlier assessments and the history of human verdicts — backlog B-104;
  - a queued assessment when calls outgrow waiting — B-4, noted in B-105;
  - a spending limit or daily cap per organization — B-77, noted in B-106;
  - anonymizing human-verdict notes at the retention end — backlog B-107 (with B-57, B-66);
  - reusing an identical earlier answer (same CV, criteria, engine version) instead of a new call — B-8,
    noted in B-108;
  - other evidence sources (cover letter, portfolio, interview notes) — B-94, noted in B-109;
  - interview questions from *Uncertain* rows and the interview kit — the spec after comparison.
- **Limits:** criteria ≤ 30 and masked text ≤ 100,000 characters (inherited); passages 10–500 characters,
  ≤ 3 per row, within one page; explanation 1–500 characters; human note 10–1000 characters; one running
  assessment per application.
- **Split:** proposed — (a) assess and read, (b) human verdicts. Kept as one — agent (delegated,
  ADR-0001), 2026-12-05: (a) alone would ship engine verdicts with no human answer to them, which BR-10
  and the brief's "insan denetiminde" make part of the matrix; (b) is one dialog and one record; one
  capability, "evidence matrix under human review", in 10 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each assess an application (Screening and Interview; Turkish and English UI) on an *Open* position with criteria and a CV with *Text read*: one gateway call with purpose *Match assessment*; the shown assessment has exactly one row per criterion in the criteria's order with verdict, explanation (replayed in the asker's language), accepted passages exactly as in the CV with "CV, page n" (PDF) or "CV" (DOCX), the "n/m criteria met" summary with the *Uncertain* count, model, engine version, asker and time; the stored assessment names the CV upload and the criteria revision it read. The application's stage, archive state and spec 0011 history are unchanged, and the only new audit entry is the engine call.
- [x] AC-2 — With replayed answers: a passage not in the masked text (one character changed), of 9 or 501 characters, spanning two pages, or fourth in a row is dropped and never shown; a passage differing only in spaces and line breaks is accepted (10 and 500 characters accepted); a *Met* and a *Not met* left without an accepted passage are shown as *Uncertain* with the "passage was not found" line while the stored engine verdict stays *Met* / *Not met*; an *Uncertain* row without passages is shown. An answer missing a criterion, repeating one, naming an unknown number, using a verdict outside the three, or with an empty or 501-character explanation is re-asked, and after the third attempt is *Engine unavailable — invalid answer* with nothing stored.
- [x] AC-3 — The captured provider request holds, as data apart from the fixed instructions, only the masked evidence text by page and each criterion's number, text, type and note, and the explanation language: none of the candidate's recorded name, e-mail, phone (seeded in the original CV), business id, position title or posting text. The new prompt source "masked CV evidence" is reachable only from spec 0015's stored masked text, and the prompt boundary rules (A9) pass, their planted violations still failing.
- [x] AC-4 — Asking is refused with its own reason, no engine call and no audit entry, for: an archived application; a candidate whose retention end was yesterday (today still allowed); a *Closed* position; a position with no criteria; a candidate with no CV; a CV with *No text found*; a second request for the same application while one runs (two different applications run at the same time). The Application screen shows the button unavailable with the same reasons.
- [x] AC-5 — For each engine-unavailable reason of spec 0013 (not configured, key rejected, model not available, unreachable, rate limited, time limit, invalid answer) the card shows its message, nothing is stored, the earlier assessment stays shown, and exactly one audit entry with that outcome is appended; leaving the screen during a call records *Cancelled* and stores nothing.
- [x] AC-6 — HR records a human verdict (each of the three verdicts, notes of 10 and 1000 characters) on a row: the engine's stored row is byte-for-byte unchanged, the row shows the human verdict with author and time, the summary counts it as human, and one record (note in its own row) is appended; notes of 9 and 1001 characters and a missing verdict are refused and record nothing; a human verdict on an assessment that is no longer the newest or whose evidence was deleted is refused as changed meanwhile. Assessing again after a confirmation shows the new assessment without the earlier human verdicts, which stay stored with the earlier assessment. No stage changes.
- [x] AC-7 — The position's Hiring Manager reads the matrix of an application of their position (verdicts, explanations, passages with source, human verdicts, summary, model, time) with no ask, re-ask or human-verdict action, and is refused asking and recording (403, nothing changes); a position not naming them answers "not found"; Administrators and Employees are refused every matrix request before any lookup; any id of another organization answers "not found". No matrix answer to any role contains the candidate's name, e-mail or phone, or a distinctive phrase of the CV that is not inside an accepted passage.
- [x] AC-8 — When the CV an assessment read is replaced, and in another case removed, that assessment's passages and explanations no longer exist in the database after that same step, while its verdicts, model, version, time and human-verdict records remain; the card shows the replaced / removed state, offering **Assess again** only when a CV with *Text read* is on file. An assessment stored with an earlier engine version is shown with "Made with an earlier engine version". After the candidate's retention end the card shows no verdict, passage or explanation.
- [x] AC-9 — Stored passages and explanations are encrypted: the database bytes contain no distinctive phrase of them. As spec 0012's application identity, the product cannot update stored assessments or their rows, and cannot update, delete or truncate human-verdict records or their notes (triggers named `<table>_append_only`; the owner identity is refused by the triggers too). No log line holds a passage, an explanation, a note or CV text; logs name the candidate by business id only. The whole flow runs as the application identity.
- [x] AC-10 — The Criteria match card, the assess-again confirmation and the human-verdict dialog show every state listed in User experience in English and Turkish, within the brief's frame (Screen 1), at 360, 768, 1024 and 1440 px without horizontal overflow; the region, rows, quotations, buttons and dialog are labelled and keyboard-operable, results and refusals are announced, the dialog traps and returns focus, and no verdict or state is shown by colour alone. Every new key sits in one `match.*` block placed just before spec 0015's `cv` block in both locale files (spec 0015's protected test keeps its keys last; Revision 1), uses only strict `{{name}}` placeholders, and is in the text catalogue.

## Change log
- **Revision 1** (fix round 1, review round 1 L-3; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06) — AC-10: the
  new locale keys sit in one `match.*` block just before spec 0015's `cv` block instead of at the very end, because spec
  0015's protected test requires its keys to be the last ones in the catalogue (tests are protected, rule 5). Wording
  only: no behaviour of the build changes. Spec revisions: 1.
  - **Withdrawn from Revision 1 (triage round 1b, M-2-R; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06):** the
    AC-7 rewording ("… not inside an accepted passage **or the engine's explanation**"). AC-7 is a sensitive-area
    criterion (S2, S3), and under R-08 a sensitive-area criterion is never weakened, so exempting the explanation was not
    open to a fix round. AC-7 stands as first approved and is made to hold in code: the gateway's answer check refuses an
    explanation that repeats five or more consecutive words of the masked CV outside its row's accepted passages — an
    invalid answer, re-asked within the three attempts, then *Engine unavailable — invalid answer* with nothing stored,
    like the other explanation rules of Clarify (rule in `docs/security.md`; plan 0016, fix round 2 amendment). Backlog
    B-138 is closed by it.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (revision 1: AC-10 wording — the `match.*` block sits just before spec 0015's `cv` block, fix round 1, review round 1 L-3; its AC-7 rewording was withdrawn in triage round 1b, so AC-7 stands as approved and is made to hold in code) |
| Fix rounds | 6 (review 6 rounds — round 6 = final check of fix round 6 —, VERIFY 1 round; fix rounds 4 and 5 under R-06, the root cause written and committed before code — both on AC-7's explanation quote check; fix round 6 narrow on the same check (review round 5: 0 High, 0 Medium; L-1 and Info-1 fixed); fix rounds 4–6 changed only that check (AC-7) and the unavailable button's look (AC-10), each proven by unit / integration tests seen red first) |
| Review findings: real / noise / deferred | 23 / 3 / 2 (28 findings = the rows of the plan's triage tables, rounds 1–5, from 28 raised IDs. Counting rule: one row is one finding — a duplicate pair or a multi-ID fold counts once (none in this spec). Triage round 1b (M-2-R) is a corrected decision on review r1 M-2, not a new finding, and is not counted again. Per round: 9 / 6 / 9 / 2 / 2. Noise: review r3 Info-2, VERIFY F2, VERIFY Info-4. Deferred: review r1 I-1 → B-139, review r3 Info-1 → B-140) |
| Regressions introduced | 3 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review round 3 L-1: fix round 3 dropped every format character in the quote check's word reader, so an invisible character between two words joined them and a quoted run slipped past; fixed in fix round 4 under R-06. Review round 4 M-1: fix round 4's every-reading search had no bound — 250 one-letter words joined by `U+200B` against a crafted CV cost about 10 to 14 s per row; fixed in fix round 5 under R-06 (the ambiguity refused at the boundary, one linear pass). Review round 5 L-1: fix round 4's word join (`words[^1] += …`, kept by fix round 5) was quadratic on a CV word cut by many invisible characters (420–605 ms for one 100,000-character word); fixed in fix round 6 (one builder per word, 28–32 ms). Review round 5 Info-1 (control characters) is a gap no round introduced, not a regression |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 1 — push run on `608918b`, attempt 1 red at `unit`: spec 0015's `EvidenceRedactorRound2Tests.AC2_M3_an_adversarial_line_is_masked_in_linear_time` (a 100,000-space line) hit the redactor's 1.0 s match timeout (`cvs.too-slow`) on a slow runner; attempt 2 green, and the pull_request run on the same head green on attempt 1. Not spec 0016's code → B-141 |
