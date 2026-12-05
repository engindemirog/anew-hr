# Spec 0010 — Candidates and applications intake

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0010-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0010)
- Branch / worktree: `feature/0010-candidates` · `anew-hr-0010`

## Intent

Positions exist (spec 0008) and get criteria (spec 0009), but no one can apply to them yet. Today a
CV arrives by e-mail or a colleague refers someone, and HR has nowhere to record that person or
that they applied. An HR Specialist or HR Manager needs to record a candidate by hand with the least
personal data that lets HR reach them, where they came from, their KVKK consent and how long their
data may be kept. HR then needs to put the candidate on an *Open* position as an application in
*Screening*. The position's Hiring Manager needs to see that the position has applications, without
learning who the applicants are. Success means:
- HR records a candidate in under a minute, and the candidate gets the business id `A-NNNN` at once;
- every application view of the screening stage is masked: an id, never a name or contact data;
- every candidate carries a consent status with its date and a retention end, from the first day;
- every candidate and application change is on record, and the record holds no personal data;
- every organization sees only its own candidates.

It deliberately leaves out stage changes (BR-01), unmasking, CV upload and parsing, the engine, the
candidate portal, the talent pool and its duplicate detection, and anonymization at the retention
end. Constraints names where they connect.

Clarify decisions — agent (delegated, ADR-0001), 2026-12-05 (sensitive areas S1, S2, S3, S4, S5, S6:
answered by the agent and written here, as ADR-0001 allows):
- **Who manages candidates.** HR Specialist and HR Manager, with the same rights, as for positions.
  The Hiring Manager reads the masked applications of the positions naming them and nothing else:
  no candidate list, no candidate record. Administrators and Employees get no access. No role is a
  superuser.
- **What a candidate holds (data minimization, `docs/conventions.md` Data rule 6).** Each personal
  field is justified here, as the rule asks:
  - *full name* (one field, required, up to 150 characters): HR has to address the person, and one
    field fits every naming culture;
  - *e-mail* (up to 254 characters) and *phone* (7 to 20 characters: digits, spaces, `+`, `-`, `(`,
    `)`, at least 7 digits), each optional, **at least one required**: HR has to reach the person;
  - *source*: `Email` (sent their CV by e-mail), `Referral`, `JobBoard` or `Other`. It is not
    personal data; the funnel report needs it later. No referrer name is stored: that would be a third
    person's data;
  - *consent status* with its date, and the *retention end* (below).

  Nothing else is collected: no national ID, health data, photo, birth date, age, gender, address
  or free-text note. Age, gender and photo are the fields BR-04 hides; not collecting them is the
  strongest masking. A free-text note was rejected because it invites exactly that data.
- **Masking (BR-04, S2).** Masking is a property of the *screening views*, not of the candidate
  record:
  - every view of an application — the position's applications, for every role, HR included — shows
    the candidate's business id, "Masked profile", the stage and the applied date, never the name or
    contact data. The server leaves them out of the answer; the screen does not merely hide them;
  - the candidate record (name, contact data, consent, retention) is seen only by HR Specialists and
    HR Managers, on the Candidates screens, because they record it, contact the person and answer for
    KVKK. The Hiring Manager never sees it;
  - there is no unmask in this slice. Every application is masked; unmasking needs a human-approved
    interview decision (BR-04), which needs stage changes, so both come in one later spec.

  Rejected: hiding identity from HR as well (nobody could then record or contact a candidate);
  masking only on the screen (the identity would still travel to a Hiring Manager's browser). The
  residual risk — HR can match an id to a name on the Candidates screen — is the brief's own model
  (Screen 1 and 2 are HR's screens, masked by view); separating intake from screening staff is
  decided with unmasking (backlog B-59).
- **Business id.** `A-<number>`: the next number in the organization, from `A-0001`, at least four
  digits, growing past 9999 (`A-10000`) rather than refusing. Not per year (the brief's `#A-2041`
  carries none). It never changes and is never reused; a refused or failed creation takes no number.
  Two organizations each start at `A-0001`.
- **Consent (KVKK explicit consent, S3).** Its statuses are *Not given*, *Given* (with the date the
  candidate gave it) and *Withdrawn* (with the date they withdrew it). At intake HR records *Given*
  with its date, or *Not given*. Afterwards HR records changes as the candidate makes them: *Not
  given* → *Given*, *Given* → *Withdrawn*, *Withdrawn* → *Given* (given again). Recording the status
  it already has is refused. A date is never in the future (UTC), never more than two years back, and
  a new date is never before the current one.
  - **What consent gates.** Consent is the prerequisite for the talent pool (BR-07), which does not
    exist yet. An application does not need it: considering a person who applied for a job rests on
    the steps before a contract (KVKK art. 5(2)(c)), not on consent. So *Not given* and *Withdrawn*
    candidates can still be added to positions.
  - **Withdrawal** is recorded with its date and changes nothing else now: no application is touched
    and the retention end stays. What withdrawal does to retention and pool membership is decided
    with anonymization (backlog B-57). Rejected: shortening the retention end on withdrawal now (that
    designs the retention flow in passing).
- **Retention end (S3).** A calendar date (UTC) on the candidate, required at intake. The form
  suggests one year from today; HR may pick any date from tomorrow up to two years from today. There
  is no organization retention policy yet (backlog B-58), and it cannot be changed after intake in
  this slice (backlog B-57). Once the date has passed, the candidate is shown as "Retention period
  ended" and cannot be added to a position; their data stays until anonymization exists (B-57). The
  record of changes holds no personal data, so anonymizing later means changing one candidate's own
  fields, never an append-only record.
- **Applications.** HR adds a candidate to a position from the candidate's record. Only an *Open*
  position takes applications. A candidate applies to a position once; adding them again is refused
  with "already applied". A candidate may apply to several positions. The application starts in
  *Screening* (`docs/domain.md`, Stage; the brief's "Başvuru" column of Screen 2 is a screening
  application the engine has not assessed yet, so no separate stage is added), masked, with the time
  it was added. Nothing changes its stage in this slice (BR-01). Applications of a position that is
  later closed stay and stay visible.
- **Duplicates.** The same person recorded twice gets two ids: there is no duplicate check. Duplicate
  detection belongs to the talent pool (`docs/domain.md`, Talent pool; backlog B-56). Rejected:
  refusing a known e-mail now (it reveals that someone is already on file and misses a changed
  address, so it gives false comfort).
- **Two people at once.** Candidates created at the same moment get distinct, consecutive numbers. A
  consent change based on an outdated view of the candidate is refused with "changed meanwhile".
  Adding a candidate to a position while the position is being closed either lands while the position
  was still open, or is refused as "not open"; never an application on a closed position. Two adds of
  the same candidate to the same position at once: one succeeds, the other gets "already applied".
- **Record of changes (S6).** Candidate created, consent recorded and application created are each
  recorded with who, when, which candidate (and position), the kind, the consent status before and
  after, or the stage. Append-only, like spec 0008's record. No record holds a name, contact data or
  any date given by the candidate.
- **Correcting a candidate's data** (a mistyped e-mail, the KVKK right to rectification) needs an
  edit with its own record; it is not in this slice (backlog B-60).

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- which contact data is required, and the phone format;
- the lower bound and the order of consent dates;
- whether withdrawal blocks an application or shortens retention;
- the retention end on its last day and after it, and the earliest and latest date;
- whether HR's own position view is masked;
- whether the API, not only the screen, leaves identity out of the masked view;
- logs and error answers naming a candidate;
- an application racing a position close, and two identical adds at once;
- the 10,000th candidate;
- what a *Draft* position's applications card shows;
- the brief's "Başvuru" column against the domain's stages.

None left open.

## Requirements

1. An HR Specialist or HR Manager can record a candidate with a full name, an e-mail and/or a phone,
   a source, a consent status (with its date when *Given*) and a retention end. The candidate gets
   their business id (Clarify, Business id).
2. Recording is refused, with the reason at its field and nothing changed, when:
   - the full name is empty or longer than 150 characters (after trimming);
   - both e-mail and phone are empty; the e-mail is not an address or longer than 254 characters; the
     phone is not 7 to 20 characters of digits, spaces, `+`, `-`, `(`, `)` with at least 7 digits;
   - the source is missing or unknown;
   - the consent status is missing, or not *Given* or *Not given*; *Given* has no date; *Not given*
     has a date; the date is in the future or more than two years back;
   - the retention end is missing, today or earlier, or more than two years from today.
3. Business ids are unique within the organization and consecutive, even when several candidates are
   recorded at the same moment. Each organization numbers its own candidates.
4. HR sees a list of the organization's candidates: business id, full name, source, consent status,
   retention end, newest first; and each candidate's record with contact data, consent, retention and
   applications.
5. HR records a consent change: *Not given* → *Given*, *Given* → *Withdrawn*, *Withdrawn* → *Given*,
   each with a date that is not in the future, not more than two years back and not before the current
   consent date. Any other change is refused. A change based on an outdated view is refused with
   "changed meanwhile".
6. HR adds a candidate to an *Open* position. The application is in *Screening*, masked, with the
   time it was added. It is refused when the position is not *Open*, the candidate already applied to
   it, or the candidate's retention end has passed.
7. Everyone who may see a position sees its applications on its details: HR, and the Hiring Manager it
   names. Every application there is masked: business id, "Masked profile", stage, applied date. The
   answer the screen receives holds no name and no contact data, for any role.
8. Only HR sees candidates. A Hiring Manager, an Administrator and an Employee are refused every
   candidate request. Administrators and Employees are refused every application request. A candidate
   or position of another organization answers "not found" to everyone (S4, BR-09), and a Hiring
   Manager gets "not found" for any position not naming them, as in spec 0008.
9. Recording a candidate, recording a consent change and adding an application each write one record:
   who, when, which candidate (and position), kind, consent status before and after or the stage. The
   record only grows and holds no personal data. Logs name candidates only by business id.
10. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Sidebar → **Recruiting** → **Positions** (spec 0008) and, for HR only, **Candidates**.
  - Candidates → **New candidate** (top right, the primary button as in brief Screen 2) → New candidate
    form: full name, e-mail, phone, source (a list), consent (radio group *Given* / *Not given*; *Given*
    shows its date field), retention end (date, prefilled one year from today) → **Save** → the
    candidate's record.
  - Candidates → a row → **Candidate record**: heading "<full name> — A-NNNN"; a contact card (e-mail,
    phone, source, added on); a KVKK card (consent status badge with its date, retention end, and
    "Retention period ended" when past) with **Record consent change**; an Applications card (position
    id and title, stage badge, applied date, newest first) with **Add to position**.
    - **Record consent change** opens a dialog offering only the allowed next status with a date field
      → **Save**.
    - **Add to position** opens a dialog with the organization's *Open* positions (id and title) →
      **Add** → the Applications card shows the new application. With no *Open* position the dialog
      says so and offers no Add. When the retention period has ended, the button is unavailable and the
      card says why.
  - Positions → a title → **Position details** (spec 0008, with 0009's Criteria card): a new
    **Applications** card below the criteria, drawn like brief Screen 2's masked cards: "#A-2041",
    "[Masked profile]", the *Screening* stage badge and the applied date, with the count in the
    heading and the brief's notice line "Identity stays hidden during screening. No candidate is
    removed without a human decision." The cards link nowhere.
- **States.**
  - Candidates list: loading · list with consent badges · empty ("No candidates yet" with New
    candidate) · error with retry · no permission (Hiring Manager, Administrator, Employee).
  - New candidate: form · field errors · saving · server error.
  - Candidate record: loading · record (consent *Given* / *Not given* / *Withdrawn*; retention running
    or ended; with and without applications: "No applications yet") · not found · error with retry ·
    no permission.
  - Consent dialog: form · field errors (date) · saving · changed meanwhile (with reload) · refused
    transition · server error.
  - Add-to-position dialog: loading · list of *Open* positions · no *Open* position · saving · refused
    (not open, already applied, retention ended) · server error.
  - Position Applications card: loading (with the details) · list · empty on an *Open* or *Closed*
    position ("No applications yet") · *Draft* ("Applications can be added once the position is
    open") · error with retry.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5: Screen 2 (masked
  cards: violet monospace `#A-NNNN`, "[Masked profile]" in bold, a stage pill; the violet notice
  strip at the bottom) and Screen 1 (the key-value "Değerlendirme bilgisi" card, for the KVKK card;
  the "MASKELİ İLK DEĞERLENDİRME" violet pill as the masked badge), in spec 0003's visual language and
  spec 0008's screens: the Candidates list as the positions table card, the record as Position details,
  the dialogs as spec 0005's dialog. The brief draws no candidate intake screen; it follows this
  frame. Consent badges: *Given* green, *Not given* grey, *Withdrawn* amber; "Retention period ended"
  red; the word always shown.
- **Accessibility.**
  - Every field is labelled; consent is a radio group with a legend; the date fields are native date
    inputs with their format stated.
  - Dialogs trap focus, close with Escape and return focus to the control that opened them.
  - Saves, refusals and errors are announced; every action works from the keyboard.
  - A consent status, a stage or the masked state is never shown by colour alone.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning (BR-01): applications and their stage are created here.
  The only stage ever set is the initial *Screening*, by a human; no path changes a stage, and no
  engine is involved.
- Sensitive area: S2 — masking (BR-04): every application view is masked, server-side, for every role.
- Sensitive area: S3 — personal data and KVKK (BR-07): new personal data (name, e-mail, phone),
  consent with its dates, retention end; data minimization as justified in Clarify.
- Sensitive area: S4 — tenant isolation (BR-09): candidates and applications are per organization.
- Sensitive area: S5 — access control (RBAC): new role rules; the Hiring Manager row rule of spec 0008
  extends to applications.
- Sensitive area: S6 — audit log (BR-08): new append-only records of candidate and application changes.
- **Depends on:**
  - spec 0008 (positions), shipped;
  - spec 0009 (criteria, `feature/0009-criteria`), in BUILD and holding the migration slot (ADR-0002).
    This spec's BUILD starts after 0009 ships: it merges `main`, generates its migration on top of
    0009's, and its Applications card sits below 0009's Criteria card;
  - specs 0002, 0003, 0005 and 0006 (sign-in, visual language, dialog, text catalogue), shipped.
- **Where later specs connect.**
  - **Stage changes, the pipeline board (brief Screen 2), archiving with a reason, unmasking (BR-01,
    BR-04, BR-08):** one later spec; it introduces the general audit log and decides whether these
    records move into it (backlog B-61), and who may unmask (B-59).
  - **CV upload and parsing** (B-2), **the engine and the matrix** (Screen 1): attach to an
    application. The engine's prompt is built only from a masked view (`docs/security.md`, Prompt
    boundary); this spec's masked application view is the start of it.
  - **Candidate portal** (B-1): the candidate applies and gives consent themselves.
  - **Talent pool**: duplicate detection (B-56), consent as the pool's gate (BR-07).
  - **Anonymization, deletion requests, changing the retention end, withdrawal's effect** (B-57);
    **an organization retention policy** (B-58); **correcting contact data** (B-60).
  - **Requiring criteria before opening** (B-48) and **changing criteria after applications exist**
    (B-46) stay with 0009's backlog entries; this slice changes neither rule.
- **Out of scope:** stage changes and archiving; unmasking; the pipeline board; CV upload; the engine;
  the candidate portal; the talent pool and duplicate detection; anonymization and deletion; editing a
  candidate's name, contact data, source or retention end; removing a candidate or an application;
  adding an application from the position's screen; search, filters and paging of the candidates list;
  viewing the record of changes; organization time zones.
- **Limits:** full name 150, e-mail 254, phone 20 characters. Up to 500 candidates per organization
  shown without paging in v1, as Positions (B-62).
- **Split:** proposed none. Candidates and applications are one capability here (intake: record a
  person and put them on a position); either alone gives HR nothing usable. 10 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each record a candidate with full name, e-mail and/or phone, source, consent (*Given* with a date, or *Not given*) and retention end. The candidate gets `A-<NNNN>`, the next number in the organization from `A-0001`; the 10,000th gets `A-10000`. The record shows every value as entered, names and e-mails trimmed.
- [x] AC-2 — Candidates recorded at the same moment in one organization get distinct, consecutive numbers with no gap. A refused or failed recording takes no number. Two organizations each start at `A-0001`.
- [x] AC-3 — Recording is refused, with the reason at the field and nothing changed, for: an empty or 151-character name; neither e-mail nor phone; an e-mail without `@` or of 255 characters; a phone of 6 or 21 characters, with a letter, or with 6 digits; a missing or unknown source; a missing consent status or *Withdrawn* at intake; *Given* without a date; *Not given* with a date; a consent date tomorrow or two years and a day back; a retention end today, missing, or two years and a day from today. 150 and 254 characters, a 7- and a 20-character phone, a consent date today and exactly two years back, and a retention end tomorrow and exactly two years from today are accepted.
- [x] AC-4 — HR sees every candidate of the organization in the list with id, name, source, consent badge and retention end, newest first, and the empty state when there is none. A candidate's record shows contact data, source, consent with its date, retention end ("Retention period ended" once it has passed) and their applications.
- [x] AC-5 — HR records *Not given* → *Given*, *Given* → *Withdrawn* and *Withdrawn* → *Given*, each with its date, and the record shows the new status. Recording the current status again, *Not given* → *Withdrawn*, a date in the future, more than two years back or before the current consent date is refused. A change from an outdated view is refused with "changed meanwhile", and the other change stays.
- [x] AC-6 — HR adds a candidate to an *Open* position: the application appears on the candidate's record and on the position's Applications card in *Screening*, masked, with its applied time. A candidate with consent *Not given* or *Withdrawn* can be added. Adding is refused for a *Draft* or *Closed* position, a second time to the same position ("already applied"), and when the candidate's retention end is before today; a candidate whose retention end is today can still be added. An add racing a close of the position either lands while the position is open or is refused as not open; two identical adds at once: exactly one succeeds.
- [x] AC-7 — On a position's details, HR and the position's Hiring Manager see every application of it masked: business id, "[Masked profile]", stage and applied date. The answer for that view contains no name, e-mail or phone of any candidate, for any role. A Hiring Manager gets "not found" for the applications of a position not naming them, exactly as for an unknown position.
- [x] AC-8 — A Hiring Manager, an Administrator and an Employee are refused every candidate request (list, record, new candidate, consent change, add to position), see no Candidates entry, and see the no-permission state on the candidates address. Administrators and Employees are refused a position's applications. A candidate or position id of another organization answers "not found" to every role and action, and changes nothing.
- [x] AC-9 — Recording a candidate, a consent change and an application each write exactly one record with actor, time, candidate (and position for an application), kind, and the consent status before and after or the stage; a refused action writes none. No record can be changed or removed. No record and no log line holds a candidate's name, e-mail, phone or consent date; logs and error answers name a candidate by business id only.
- [x] AC-10 — The Candidates list, New candidate, Candidate record, the consent and add-to-position dialogs and the position's Applications card show every state listed in User experience, in English and Turkish, within the brief's frame (Design reference). Names are shown as plain text; markup in them is shown as written. Fields are labelled, dialogs trap and return focus, messages are announced, and every action works from the keyboard. A status is never shown by colour alone. Every new key is at the end of both locale files, uses only strict `{{name}}` placeholders, and is in the text catalogue.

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
| Fix rounds | 2 (fix-1 re-reviewed; fix-2 CSS only, measured live); VERIFY 2 rounds |
| Review findings: real / noise / deferred | 11 / 6 / 0 (review and VERIFY; review Info-A and VERIFY Info-1 are the same pill, counted once each) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
