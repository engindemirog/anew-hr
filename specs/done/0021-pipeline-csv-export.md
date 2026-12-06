# Spec 0021 — Export a position's applications as CSV

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-06
- Mode: lite
- Plan: `specs/plans/0021-plan.md`
- Self-critique: done
- Branch / worktree: `feature/0021-csv-import-export` · `anew-hr-0021`
- Source: approved roadmap item 7 (CSV/API), first slice; backlog B-95 (CVs by import, deferred to the import slice),
  B-65 (audit export, related), B-69 (500 applications per board)

## Intent

HR teams report on their hiring outside the product: a weekly status list for management, a hand-over between
recruiters, a count by stage for a planning meeting. Today they copy the Pipeline board by hand. An **HR Specialist or
HR Manager** wants to **download one position's applications as a CSV file** that any spreadsheet application opens
correctly, in their own language, with Turkish characters intact. Success means: from the Pipeline screen HR exports the
position's applications — business id, stage, active or archived, archive reason and dates — **masked, as the board
shows them**, in one click after a short notice; the file cannot carry a spreadsheet formula, leaves out every candidate
whose retention period has ended, and **every export is recorded in the audit log** (who, when, which position, how many
rows). It deliberately does **not** import anything (the next slice, spec 0022 — backlog B-146), does not export names or
contact data (B-147), engine verdicts, match summaries, rationales or notes (B-148), and is not offered to the Hiring
Manager (B-149), across positions or as another file format (B-150), or as an integration API (B-151).

Why export first and import second (agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06): an export reads data the
product already shows and adds one recorded action; an import creates candidates and applications from an outside file
— identity data, consent and retention dates without a person typing them, duplicates (B-56 has no rule yet),
CV-less applications that the engine cannot assess, partial failure across hundreds of rows, size and encoding attacks
on a parser, and the attach path of B-95. Export delivers value in one week with one sensitive surface (data leaving
the system); import needs its own spec with its own sensitive-area clarify (S3, S4, S5) and decisions on duplicates
and consent first. Rejected: both in one spec (two capabilities, more than ten criteria, two very different risk
profiles — the SIZE rule of `prompts/spec.md`).

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-06 (sensitive areas S2, S3, S5, S6, with S4
touched: asked, answered by the agent and written here, as ADR-0001 allows):

- **What one export holds.** The applications of **one position**, the same set and order the Pipeline board shows
  (spec 0011: every application, active and archived, oldest first, at most 500 — B-69), minus those whose candidate's
  retention period has ended (below). One row per application, these columns in this order:
  1. *Position* — the position's business id (`POZ-YYYY-NNN`);
  2. *Position title* — as written (user content, BR-12c);
  3. *Application* — the candidate's business id (`A-NNNN`), without the board's `#`;
  4. *Stage* — the stage's name;
  5. *Status* — *Active* or *Archived*;
  6. *Archive reason* — the reason's name, empty for an active application;
  7. *Applied on (UTC)*, 8. *In stage since (UTC)*, 9. *Archived on (UTC)* (empty when active) — dates as
     `YYYY-MM-DD`, the UTC date as everywhere in the product until organizations have a time zone.
  Rejected: a "[Masked profile]" column (carries nothing); times of day (a report reads dates; the board shows dates).
- **Masked, always (S2).** The file holds nothing the board does not: no name, e-mail, phone, CV text, passage,
  rationale, move note, human-verdict note, interview question, scorecard note, engine verdict or "7/9" summary. An
  unmasked export needs the unmask decision (BR-04, B-59) and a KVKK purpose: backlog B-147. Rejected: an "include
  names" option for HR (HR sees names on a candidate's record, but a file of names by stage on one position is a
  disclosure the masked board deliberately avoids).
- **No engine output, no ranking (S1 not touched).** Match summaries and verdicts stay out: in a spreadsheet they are
  sorted into a ranking in one click, which the product refuses on screen (BR-01, spec 0017). Backlog B-148, decided
  with the comparison and summary exports (B-114, B-125).
- **Retention end (S3).** An application whose candidate's retention end has passed (from the day after, as spec 0010)
  is **left out** of the file; on the retention end day itself it is included. The person exporting is told how many
  were left out. Rejected: include them flagged (a new copy of data past its retention end is what BR-07 forbids);
  refuse the whole export (one ended candidate would block the report).
- **Who exports (S5).** HR Specialists and HR Managers, on every position they see (all positions, spec 0008), *Open* or
  *Closed*. The position's Hiring Manager reads the board but does not export (refused like Administrators and
  Employees, before any lookup): the Hiring Manager has no record screen and no retention duty, and a file outside the
  product is HR's responsibility under KVKK. Backlog B-149. Another organization's or an unknown position answers "not
  found".
- **Recorded (S6, BR-08).** Every export that produces a file appends **one** audit log entry: actor, time, action
  *applications exported*, the position, the number of rows written and the number left out for retention. No
  candidate id, title or other text. The entry is written **before** the file is sent: if it cannot be written, no
  file is sent. A refused export (role, not found, invalid input) writes nothing. A download that fails in the browser
  after the entry stays recorded (the attempt is the fact). The applications a given export held can be reconstructed
  from the entry's position and time (applications are never deleted; the set is the board's set at that time, minus
  retention-ended ones), so no per-candidate rows are stored; listing exports per candidate for a KVKK access request
  joins B-116. There is no screen for these entries yet (B-65).
- **Spreadsheet safety.** Every cell whose first character is `=`, `+`, `-`, `@`, a tab or a carriage return — or the
  full-width `＝`, `＋`, `－`, `＠` — is written with a leading apostrophe `'` so no spreadsheet runs it as a formula
  (OWASP CSV injection). The rule applies to every cell, so a future column inherits it. Cells holding the separator,
  a double quote, a line feed or a carriage return are quoted and inner quotes doubled (RFC 4180); rows end with CRLF.
- **Encoding and separator.** UTF-8 with a byte-order mark, so spreadsheet applications show *ç, ğ, ı, İ, ö, ş, ü*
  correctly when the file is opened by double-click. The separator is chosen in the dialog: **comma** or
  **semicolon**, preselected by the person's UI language (Turkish → semicolon, because a spreadsheet application set to
  Turkish expects `;` as its list separator; every other language → comma). Rejected: a `sep=` first line (it makes
  some spreadsheet applications ignore the byte-order mark); a spreadsheet file format (backlog B-150).
- **Language.** Column headings, stage names, *Active*/*Archived* and archive reasons are product texts (BR-12a) in the
  exporting person's UI language, with the product's fallback (a missing translation → the organization's default
  language → English; a raw key never). Ids, dates and the position title are not translated.
- **File name.** `<position business id>_<export UTC date>.csv`, e.g. `POZ-2026-001_2026-12-06.csv`: no title, no person.
  Sent as a download, never cached (`no-store`).
- **Empty.** A position without applications (or all left out) gives a file with the heading row only; it is
  recorded with zero rows. The board's **Export CSV** button is shown only when the board lists at least one application
  (a *Draft* has no board, spec 0011).
- **A migration is needed.** The audit log's action list is checked by the database, so a new action and its counts
  need one (Constraints: it waits for spec 0020's migration to merge).

Self-critique (agent, delegated, ADR-0001, 2026-12-06). Gaps found and folded in above or below:
- export vs import order, and why one slice only;
- the exact columns, their order, date format and time zone, and what is never in the file;
- whether engine summaries may be exported (no: ranking risk);
- retention ended yesterday vs today; what the person is told;
- who may export (HR only), Hiring Manager, Administrator, Employee, other organization;
- the audit entry: content, timing against the file, refused exports, failed downloads, reconstructing an export;
- formula characters incl. tab, CR and full-width forms; quoting; line ends; byte-order mark; separator per language;
- an added language with a missing text; file name without personal data; caching;
- empty position, *Draft*, *Closed*, more than 500 applications;
- whether a migration is needed (yes) and the migration slot (after spec 0020 merges).

None left open.

## Requirements

1. On a position's Pipeline screen, an HR Specialist or HR Manager exports the position's applications as a CSV file,
   after a dialog that says what the file holds and that the export is recorded, choosing comma or semicolon.
2. The file holds one row per application of the board's set (active and archived, oldest first, at most 500), minus
   applications whose candidate's retention end has passed, with the columns of Clarify in their order, masked: no
   identity, contact, CV, free text or engine output.
3. Headings and product values are in the person's UI language with the product's fallback; ids, title and dates are
   not translated; dates are `YYYY-MM-DD` (UTC).
4. The file is UTF-8 with a byte-order mark, RFC 4180 quoting with CRLF row ends, and no cell can start a formula.
5. Every export that produces a file appends exactly one audit log entry (actor, time, action, position, rows written,
   rows left out), written before the file is sent; a refused export appends nothing.
6. Only HR Specialists and HR Managers export; the Hiring Manager, Administrators and Employees are refused before any
   lookup; another organization's or an unknown position answers "not found".
7. The person is told how many applications were exported and how many were left out for retention.
8. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Positions → a position → **Pipeline** (spec 0011): in the toolbar, after the position picker pill and spec 0017's
    **Compare candidates**, the secondary button **Export CSV** / **CSV olarak dışa aktar** (HR Specialists and HR
    Managers; only when the board lists at least one application).
  - The button opens the **Export applications as CSV** dialog (spec 0005's dialog):
    - what the file holds — "The file lists this position's applications masked: business id, stage, status, archive
      reason and dates. It holds no name, contact data, CV text, rationale, note or engine result." /
      "Dosya bu pozisyonun başvurularını maskeli listeler: iş kimliği, aşama, durum, arşivleme nedeni ve tarihler. Ad,
      iletişim bilgisi, özgeçmiş metni, gerekçe, not veya motor sonucu içermez.";
    - the retention line — "Applications whose candidate's retention period has ended are left out." / "Saklama süresi
      dolmuş adayların başvuruları dosyaya alınmaz.";
    - the notice (violet strip, as the board's) — "A file outside ANEW HR is no longer under its access rules or
      retention periods. Your export is recorded in the audit log." / "ANEW HR dışındaki bir dosya artık erişim
      kurallarına ve saklama sürelerine tabi değildir. Dışa aktarımınız denetim loguna kaydedilir.";
    - the radio group **Separator** / **Ayırıcı**: "Comma (,)" / "Virgül (,)" and "Semicolon (;) — for spreadsheet
      applications set to Turkish" / "Noktalı virgül (;) — Türkçe ayarlı tablo uygulamaları için", preselected by the
      UI language (Clarify);
    - the primary button **Export** / **Dışa aktar** (busy: "Exporting…" / "Dışa aktarılıyor…") and **Cancel** /
      **Vazgeç**.
  - On success the browser saves the file, the dialog closes, focus returns to **Export CSV** and the board's status
    line says "Exported {{count}} applications." / "{{count}} başvuru dışa aktarıldı." (singular "Exported 1
    application."), followed, when any were left out, by "{{count}} applications were left out because their retention
    period ended." / "Saklama süresi dolduğu için {{count}} başvuru dosyaya alınmadı." (singular forms likewise).
- **States.**
  - Pipeline toolbar: button shown (HR, at least one application) · absent (Hiring Manager; no applications; *Draft*).
  - Dialog: open with the language's separator preselected · the other separator chosen · exporting (both buttons
    disabled, a second press ignored) · error ("The export could not be completed. Nothing was downloaded." / "Dışa
    aktarma tamamlanamadı. Hiçbir dosya indirilmedi."; the dialog stays open, Export can be pressed again) · no
    permission ("You do not have permission to export these applications." / "Bu başvuruları dışa aktarma yetkiniz
    yok.") · not found (the board's "This position was not found.").
  - After export: count line · count line with the left-out line · zero rows ("Exported 0 applications." — the
    heading-only file).
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, **Screen 2** (p. 5, "İşe alım hattı"): the
  toolbar row with the picker pill and the violet notice strip with the lock. The brief draws no export control; the
  button is spec 0017's outlined secondary button beside **Compare candidates**, the dialog is spec 0005's dialog with
  spec 0011's notice strip and spec 0020's radio styling (**Move several**), in spec 0003's visual language. Nothing
  is invented beyond these. 360–1440 px, en and tr. The file itself has no visual design; its layout is Clarify's.
- **Accessibility.**
  - **Export CSV** is a real button named with its action; the dialog is labelled by its title, traps focus and
    returns it to the button.
  - The separator is a `fieldset` with a `legend` and two labelled radio inputs; the notice is ordinary text before
    the buttons.
  - The result and error lines are announced (`role="status"` / `role="alert"`); nothing is shown by colour alone;
    every control works from the keyboard.

## Constraints & out of scope

- Sensitive area: S3 — personal data & KVKK: data leaves the product; retention-ended candidates are left out; the
  notice tells the person the file is outside the product's rules.
- Sensitive area: S2 — masking: the file is masked for every exporter (business ids only).
- Sensitive area: S5 — access control: HR Specialists and HR Managers only; the Hiring Manager, Administrators and
  Employees refused before any lookup.
- Sensitive area: S6 — audit log: a new action, one entry per export, append-only, no free text or personal data.
- Sensitive area: S4 — tenant isolation: touched; every read and the entry are per organization.
- S1 (candidate decisioning) is deliberately not touched: no engine output and no rationale is exported.
- **Runs under spec 0012's least-privilege application identity**; the new audit detail table is append-only by a
  trigger named `<table>_append_only` (and `<table>_no_truncate`), like the other audit tables.
- **Migration: yes** — the audit log's action check gains the new action, and the counts are stored beside the entry
  (the plan decides the exact shape). Spec 0020 holds the migration slot (ADR-0002, one migration in flight) and also
  changes the audit entry, the audit log port and the Pipeline screen: **BUILD starts only after spec 0020 has merged**
  into `main`; this branch then merges `main` and generates its migration on top.
- **Depends on:** specs 0011 (board, archive reasons, audit log), 0010 (retention end), 0006 (texts, fallback), 0012
  (identities), 0017 (toolbar button) shipped; spec 0020 merged (above).
- **Limits:** one position, at most 500 applications (the board's limit, B-69). No size or rate limit beyond that: a
  file of 500 rows is a few tens of KB.
- **Not in this slice, and where it connects:**
  - importing candidates and applications from CSV (with CVs: B-95; duplicates: B-56) — backlog B-146, recommended as
    spec 0022;
  - an unmasked export (names, contact data) — B-147 (with B-59);
  - engine verdicts, match summaries, rationales, notes or interview data in an export — B-148 (with B-114, B-125);
  - the Hiring Manager exporting own positions — B-149;
  - exports across positions, of the candidate list, or as a spreadsheet file format — B-150;
  - an integration API for other systems — B-151;
  - a screen or export of the audit log itself, including these entries — B-65; recording reads — B-116.
- **Split:** not needed — one capability (export one position's applications) in 8 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager (English and Turkish UI) export a position (*Open*, and separately *Closed*) with applications in every stage, active and archived (each archive reason seen at least once): the file is named `POZ-YYYY-NNN_<UTC date>.csv`, starts with the UTF-8 byte-order mark, has one heading row and one row per application in the board's order (oldest first) with the nine columns of Clarify in their order; headings, stage names, *Active*/*Archived* and archive reasons are in the person's language; ids and the title are as stored; dates are `YYYY-MM-DD` (UTC; an application added at 23:30 UTC carries that UTC date); rows end with CRLF; with *Comma* the separator is `,` and with *Semicolon* `;`, and a standard CSV reader given that separator reads back exactly the values written (Turkish letters intact). The dialog preselects *Semicolon* for a Turkish UI and *Comma* for an English one. — *Evidence:* plan 0021, Criterion ↔ test map (AC-1) and VERIFY rounds 1–2 (AC-1, PASS; live 84/84 in each round — HR Specialist and HR Manager, en and tr, *Open* and *Closed*, comma and semicolon: 16 files read back by two CSV parsers and a spreadsheet reader; round 2 head `24de85b`, real browser downloads en `,` / tr `;` with BOM); deliberate breaks B7, B8, B13 caught
- [x] AC-2 — With a candidate whose name, e-mail and phone, a CV with a distinctive phrase, a move rationale, a move note, a human-verdict note, a kit question, a scorecard note and an assessment are seeded, the raw file holds none of them, no engine verdict or "n/m" summary, and no column beyond the nine; the answer is sent as a download with `Cache-Control: no-store`, `Content-Type: text/csv; charset=utf-8` and `X-Content-Type-Options: nosniff`; no log line holds the title or any of the seeded texts, and logs name the position and candidates by business id only. — *Evidence:* plan 0021, Criterion ↔ test map (AC-2) and VERIFY rounds 1–2 (AC-2, PASS; 19 seeded texts absent from the raw file, the three headers, Trace log clean on the export path — business ids only); deliberate breaks B9, B10, B11 caught; VERIFY r1 Info-2 (a title in spec 0008's create log, not the export path) triaged noise
- [x] AC-3 — A position title starting with each of `=`, `+`, `-`, `@`, a tab, a carriage return, `＝`, `＋`, `－`, `＠` is written with a leading `'`; a title holding a comma, a semicolon, a double quote and a line break is quoted with the quote doubled and reads back unchanged with either separator; an ordinary title is written unquoted and unprefixed. — *Evidence:* plan 0021, Criterion ↔ test map (AC-3) and VERIFY rounds 1–2 (AC-3, PASS; live 29/29 — each of the ten formula characters with both separators, the quoted title read back unchanged, the ordinary title plain); deliberate breaks B1, B2, B3, B14 caught
- [x] AC-4 — An application whose candidate's retention end was yesterday is absent from the file and counted as left out; one whose retention end is today is present. A position with 501 applications gives the 500 oldest. A position with no applications, and one whose only applications are left out, give the heading row only (zero rows written). — *Evidence:* plan 0021, Criterion ↔ test map (AC-4) and VERIFY rounds 1–2 (AC-4, PASS; live 5/5 — retention end yesterday absent and counted, today present, 501 → the 500 oldest, empty and all-left-out heading only with 0 rows); deliberate breaks B4, B12 caught
- [x] AC-5 — Each export that produces a file appends exactly one audit log entry with the actor, the time, the action *applications exported*, the position and the counts of rows written and left out — and no candidate id, title or other text; the database refuses to update or delete it (and its detail). A refused export (role, not found, invalid separator) appends nothing. When the entry cannot be written, the answer is an error and no file content is sent. — *Evidence:* plan 0021, Criterion ↔ test map (AC-5) and VERIFY rounds 1–2 (AC-5, PASS; live 10/10 — one entry and one detail per export, no candidate or text, update / delete / truncate refused, refused exports append nothing); review r1 L-3 fixed in fix round 1 (integration test: INSERT revoked → 500 problem, no file content, nothing kept; seen red); VERIFY round 2 re-checked both audit-failure paths live; deliberate break B5 caught
- [x] AC-6 — The position's Hiring Manager, an Administrator and an Employee are refused (403) before any lookup; another organization's position and an unknown id answer "not found" (404) to HR; a separator other than comma or semicolon is refused (400). The Hiring Manager's Pipeline shows no **Export CSV** button. — *Evidence:* plan 0021, Criterion ↔ test map (AC-6) and VERIFY rounds 1–2 (AC-6, PASS; live 18/18 — 403 before lookup for the Hiring Manager, Administrator and Employee, 404 for another organization and an unknown id, 400 for a bad separator; no Export CSV for the Hiring Manager); deliberate breaks B6, B15 caught
- [x] AC-7 — A person whose UI language is an organization-added language with the export texts partly translated gets the translated texts, the organization's default language for the missing ones, and English where that is missing too; no raw key appears in the file. — *Evidence:* plan 0021, Criterion ↔ test map (AC-7) and VERIFY rounds 1–2 (AC-7, PASS; live 5/5 — an added `az` partly translated, `de` the default: `az` → `de` → English, no raw key)
- [x] AC-8 — The **Export CSV** button and the dialog show every state listed in User experience (button shown / absent; separator preselected / changed; exporting with a second press ignored; error with retry; no permission; not found; result line, with the left-out line, and with zero rows) in English and Turkish within the brief's frame (Screen 2) at 360, 768, 1024 and 1440 px without page-level horizontal overflow; the dialog is labelled, traps and returns focus, the separator is a fieldset with a legend, the result and error lines are announced, every control works from the keyboard and nothing is shown by colour alone. Every new key sits in an `export.*` group of both locale files (placed as the catalogue test requires), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0021, Criterion ↔ test map (AC-8) and VERIFY rounds 1–2 (AC-8, PASS; 54 shots `0021-01` … `0021-54`, en + tr, every state at 1440 px and the main states at 360, 768, 1024 px, compared with brief §6 Screen 2; VERIFY r1 F-1 — the separator label cut at 360 px — fixed in fix round 1, round 2 24/24 fit checks, no overflow at any width, the other choice dialogs pixel-identical); `TextCatalogueTests.S0021_…`; deliberate break B16 caught

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed (`docs/security.md`: the export's rules and refusals; `docs/domain.md`; `docs/architecture.md`)
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (no acceptance criterion changed; amendments A-1 … A-9 are plan-only — R-07, no R-08) |
| Fix rounds | 1 (fix round 1: review round 1 and VERIFY round 1 — review L-1, L-2, L-3, I-2, I-4; VERIFY F-1, F-2; amendment A-9). Review round 2 re-reviewed it (sensitive area): clean, no finding at any severity. Review rounds: 2. VERIFY rounds: 2 (round 2: AC-1 … AC-8 PASS, F-1 fixed, no new finding) |
| Review findings: real / noise / deferred | 7 / 5 / 0 (12 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair or a multi-ID fold counts once — no fold here. Round 1 (review r1 + VERIFY r1): 12 rows — 7 real (review L-1, L-2, L-3, I-2, I-4; VERIFY F-1, F-2), 5 noise (review I-1, I-3; VERIFY Info-1, Info-2, Info-3). Round 2 (review r2 + VERIFY r2): 0 rows. VERIFY F-2 is a flaky assertion in spec 0020's shipped test, fixed here: counted as a finding of this triage, not as a regression of this spec) |
| Regressions introduced | 0 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review round 2 and VERIFY round 2 found nothing; VERIFY round 2 found the other users of the shared radio rule pixel-identical after F-1's scoped fix. VERIFY F-2 predates this spec (spec 0020's test) and is not a regression of 0021 |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 0 — the pull_request run on `752afcd` (BUILD evidence) was red once at `BulkMoveEndpointTests.S0020_AC7_…` (VERIFY F-2, spec 0020's flaky assertion, fixed in fix round 1 `c91868f`) and was not re-run: the next head superseded it. Every other run on the branch green on attempt 1 |
