# Spec 0022 — Import candidates and applications from a CSV file

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-06
- Mode: lite
- Plan: `specs/plans/0022-plan.md`
- Self-critique: done
- Branch / worktree: `feature/0022-csv-import` · `anew-hr-0022`
- Source: approved roadmap item 7 (CSV/API), second slice; backlog B-146 (recommended by spec 0021's analysis), B-56
  (duplicates), B-95 (CVs by import), B-58 (no retention policy), B-69 (500 applications per board)

## Intent

An organization that starts with ANEW HR already has its applicants somewhere else — a spreadsheet, a job board's
download, another system's export. Today an HR Specialist types each of them into **New candidate** and then **Add to
position**, one by one. An **HR Specialist or HR Manager** wants to **create the applicants of one open position from a
CSV file in one step**: each row becomes a new candidate with the same data spec 0010 asks for by hand (name, contact
data, source, consent with its date, retention end) and an application on that position in *Screening*, masked. Success
means: a file of up to 500 rows lands in one action; **either every row is created or none is**, and a refused file
comes back with every problem by row and column — never echoing a value; nothing the candidate did not give is invented
(consent and retention come from the file, row by row, and the person confirms them); the same person is not created
twice by importing a file again; the file cannot carry a formula or a malformed payload past the parser; every import
is recorded in the audit log. It deliberately does **not** attach CVs (B-95 stays open: each CV is uploaded later
through spec 0015's path), update or merge existing candidates, import into other stages or several positions at once,
offer a preview step, or open an integration API (B-151).

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-06 (sensitive areas S2, S3, S4, S5, S6, with
S1 touched: asked, answered by the agent and written here, as ADR-0001 allows):

- **Who imports (S5).** HR Specialists and HR Managers — the roles that record candidates by hand (spec 0010) and answer
  for KVKK. The position's Hiring Manager, Administrators and Employees are refused **before the file is read** (as CV
  uploads, spec 0015: the role check runs before the body is read; nobody else makes the server parse a file).
  Rejected: Administrators (they manage the organization, not candidates; they see no candidate today).
- **Into which position and stage (S1).** One position per file, the one whose Pipeline the import is started from; it
  must be *Open* (spec 0010: only an Open position takes applications), checked again when the import is saved (a
  position closed meanwhile refuses the whole import). Every application starts in ***Screening***, masked, as a
  hand-added one — the domain has no separate "Applied" stage (spec 0010, Applications). Rejected: a stage column
  (placing a person past *Screening* is a move, which needs a human reason per application, BR-01); several positions
  per file (one confirmation must fit one position). The import is a human action: the person chooses the file,
  confirms it and starts it; no engine runs, no stage changes.
- **The file's columns.** A heading row, then one row per candidate. The headings are fixed product keys, matched
  ignoring letter case and surrounding spaces, in any order; **exactly these seven**, each once — a missing, unknown or
  repeated heading refuses the file:
  1. `full_name` — required, at most 150 characters after trimming;
  2. `email` and 3. `phone` — each may be empty in a row, **at least one** per row; e-mail and phone follow spec
     0010's rules (e-mail at most 254, one `@` with text either side, no spaces; phone 7–20 characters of digits,
     spaces, `+`, `-`, `(`, `)` with at least 7 digits);
  4. `source` — `Email`, `Referral`, `JobBoard` or `Other`;
  5. `consent_status` — `Given` or `NotGiven` (as at intake: *Withdrawn* is refused);
  6. `consent_date` — required when `Given`, empty when `NotGiven`; not in the future, at most two years back;
  7. `retention_end` — required; after today, at most two years ahead.
  Code values (`source`, `consent_status`) match ignoring letter case. Dates are `YYYY-MM-DD` or `DD.MM.YYYY` (the form
  a spreadsheet set to Turkish writes); every other form (`01/15/2027`, a time of day, a serial number) is refused.
  Values are trimmed and stored as written otherwise, exactly as the New candidate form stores them. Rejected:
  translated headings or values (one fixed key list is unambiguous across languages; the dialog lists them in the
  person's language); optional columns (a missing consent or retention column would have to be defaulted).
- **Consent and retention are never invented (S3).** Each row carries its own consent status, consent date and
  retention end; a row without them is refused. There is no organization default and no "apply to all" (the
  organization has no retention policy yet, B-58; a default would put a date on a person that nobody decided for them).
  Before importing, the person ticks a required confirmation: "I confirm that these people applied to this position and
  that each row's consent and retention end are as recorded with them." An import sent without it is refused. Rejected:
  a prefilled retention end as on the form (on a file of hundreds that is a default nobody reads).
- **Duplicates (B-56, minimal rule).** An import only creates **new** people. A row is refused when:
  - its e-mail (trimmed, letter case ignored — exactly: the letters A–Z match their lower case, every other character
    only itself, so `İLKER@…` and `ilker@…` are different addresses; fix round 1, the same rule in the file and on
    file) or its phone (its digits only — `+90 (555) 111 22 33` equals
    `905551112233`) appears in **another row of the same file** — every such row is refused; or
  - it matches a candidate **already on file in the organization** by the same e-mail or phone — "already on file: add
    them from their candidate record" (spec 0010's **Add to position**), whatever positions they applied to.
  Matching never reaches another organization's candidates, and the refusal names no business id (it would tie a row
  of the file — a name — to a masked id; HR finds the person on the Candidates screen). Importing the same file twice
  therefore creates nothing the second time. Rejected: merging or updating the existing candidate (the file's name,
  consent or retention would silently overwrite what was recorded — a correction is B-60's own recorded change);
  creating a second candidate as spec 0010 allows by hand (an import would create hundreds of duplicate identities in one
  action, against data minimization); refusing only when the match already applied to this position (a re-import into
  another position would still duplicate the person). The rule is a guard against double import, not duplicate
  detection: a person with a changed e-mail and phone is not recognized (B-56 stays open for the talent pool's
  detection; re-using or merging a known person: B-152). Residual: "already on file" tells HR that a person is
  recorded — HR sees every candidate of the organization anyway (spec 0010).
- **No CV.** Imported applications have no CV, exactly like a hand-added one: the Application screen's Evidence shows
  "No CV on file" and the match matrix stays unavailable until HR uploads a CV through spec 0015's path. Nothing new is
  shown. Bulk CV attachment stays B-95.
- **Limits.** At most **1 MB** and **500 candidate rows** per file (the board shows 500 applications per position,
  B-69), and the position may not hold more than 500 applications after the import — otherwise the whole import is
  refused with the number of places left. A field of more than 1,000 characters refuses the file. A file with a
  heading and no row is refused ("no rows"). Fully empty rows (a blank line, or every field empty after trimming) are
  skipped wherever they are and do not count towards the 500; row numbers still count them, as a spreadsheet does. The
  500 applications count active and archived ones, as the board does.
- **All or nothing.** Every row is checked before anything is created; one refused row refuses the import and nothing
  is created, no business id is taken and nothing is recorded. The answer lists **every** problem as "Row <n> —
  <column>: <reason>" (row 1 is the heading, as a spreadsheet numbers it; one line per row and column), in row order and, within a row, in the order of
  the seven columns above, at most 100 lines followed by "… and <m> more". A value that fails its own rule is not
  checked for duplicates. The file is chosen again after fixing it. Rejected: creating the valid rows and
  reporting the rest (a partial import leaves HR reconciling which half of a file exists — the same reason as spec
  0020's bulk move); a separate preview step (the refusal list is the check, and a successful import is the same action
  with nothing refused; a preview: backlog B-155).
- **Parser hardening (S3, S4).** The file is read as data only and never evaluated:
  - **Encoding:** UTF-8, with or without a byte-order mark. Any byte sequence that is not valid UTF-8 — a spreadsheet's
    "CSV" saved in a Windows code page with Turkish letters, a UTF-16 file — refuses the file with "Save the file as CSV
    UTF-8". A NUL byte in the heading row marks a UTF-16 file without a byte-order mark and is refused the same way;
    elsewhere it is a control character (below). The file's name and declared type are never read, stored or logged;
    content decides.
  - **Separator:** comma or semicolon, detected from the heading row (the headings contain neither; exactly one of the
    two must separate them, otherwise the file is refused). Spec 0021's export writes either; the same rule reads both.
  - **Quoting (RFC 4180):** a field may be quoted; a doubled quote inside is one quote; separators and line breaks
    inside quotes belong to the field. An unterminated quote or text after a closing quote refuses the file at that
    row. Rows end with CRLF or LF; a lone CR outside quotes refuses the file. A row with more or fewer fields than the
    heading is refused.
  - **Characters:** a field holding a control character (line breaks included, which only a quoted field can carry),
    a bidirectional formatting character (U+202A–U+202E, U+2066–U+2069) or a byte-order mark inside the text is refused
    at its row and column.
  - **Formulas (OWASP CSV injection), consistent with spec 0021:** a field starting with `'` followed by one of `=`,
    `+`, `-`, `@`, `＝`, `＋`, `－`, `＠` loses that one apostrophe first — the form spec 0021's export writes — so a
    value round-trips (`'+90 555 111 22 33` is stored as `+90 555 111 22 33`); any other leading apostrophe is kept.
    Then a `full_name` or `email` starting with one of those characters is refused ("starts with a formula
    character"): no name or address starts with one, and such a value in a file is the signature of an injection
    attempt. A phone may start with `+` (its own rule); a code or date column refuses anything outside its rule anyway.
    Nothing stored is ever evaluated by the product; a value that later leaves the product leaves through spec 0021's
    guard.
- **Masking in the answer (S2, S3).** Neither the answer nor the dialog nor any log line holds a value of the file: a
  refusal names the row number, the column key and the reason only. A success answers the number of candidates created.
  The board then shows the new applications masked, like any other (`#A-NNNN`, "[Masked profile]").
- **Business ids.** Created candidates get consecutive business ids in the file's row order, continuing the
  organization's sequence; a refused import takes none (spec 0010's rule).
- **Recorded (S6, BR-08).** A successful import appends **one** audit log entry: actor, time, action *candidates
  imported*, the position and the number of candidates created — no file name, value or text. Each created candidate
  and application also gets its usual record of change (spec 0010: *created*, consent status, stage *Screening*), and
  each of those records names the import's entry, so a candidate's origin can be told: their record shows "Added by CSV
  import" beside the date added. A refused import appends nothing (no personal data was stored; logs say an import was
  refused and how many lines the list held). Append-only, as every audit table.
- **Two people at once.** Two imports (or an import and a hand recording) in one organization at the same moment get
  distinct, consecutive business ids; two imports whose files share a person: one is created whole, the other is refused
  whole with "already on file" for those rows. An import racing a close of its position either lands while the position
  is open or is refused whole as "not open".
- **Tenant isolation (S4).** The position, the duplicate check and every created row belong to the person's
  organization; another organization's position answers "not found", exactly as an unknown one.

Self-critique (agent, delegated, ADR-0001, 2026-12-06). Gaps found and folded in above or below:
- the stage an import creates (the domain has *Screening*, not "Applied") and why no stage column;
- whether headings and code values are translated, matched by case, or ordered;
- dates a Turkish spreadsheet writes (`DD.MM.YYYY`) vs ambiguous slashed dates;
- whether consent or retention may default, and what the person confirms;
- duplicates within the file vs against the organization; phone comparison by digits; why no business id is named;
- what the refusal list may show (no value) and how long it may get (100 lines);
- the board's 500 limit against a position that already has applications;
- empty rows, a heading-only file, a field count that differs, a lone CR, an unterminated quote;
- non-UTF-8 files from a spreadsheet's default "CSV" save; UTF-16; a byte-order mark inside a field;
- the round-trip of spec 0021's apostrophe and which columns refuse a formula-leading value;
- bidirectional formatting characters (a name that displays reversed);
- the file name and declared type (never read);
- what a refused import records (nothing) and what a candidate's record shows after an import;
- two imports at once, an import vs a hand recording, an import vs a position close;
- applications without a CV: what the screens show (unchanged).

None left open.

## Requirements

1. On an *Open* position's Pipeline, an HR Specialist or HR Manager imports a CSV file of up to 500 rows, after a
   dialog that lists the columns and their rules and asks for the confirmation of Clarify; each row becomes a new
   candidate (consecutive business ids in row order) with an application on that position in *Screening*, masked.
2. The file's headings, row values, dates, encoding, separators, quoting and characters follow Clarify; formula-leading
   names and e-mails are refused and spec 0021's apostrophe round-trips.
3. A row whose e-mail or phone repeats another row's, or matches a candidate already on file in the organization, is
   refused.
4. The import is all or nothing: one refused row or file rule refuses everything, creates nothing and takes no number;
   the answer lists every problem by row number, column and reason (at most 100 lines and a count of the rest), and
   never a value.
5. A successful import appends exactly one audit log entry (actor, time, action, position, count) and the usual records
   of change for every candidate and application, each naming the import; a refused import appends nothing. A
   candidate's record shows that they were added by import.
6. Only HR Specialists and HR Managers import; others are refused before the file is read; another organization's or an
   unknown position answers "not found"; a position that is not *Open*, or would hold more than 500 applications, refuses
   the import.
7. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Positions → an *Open* position → **Pipeline** (spec 0011): in the toolbar, after spec 0021's **Export CSV**, the
    secondary button **Import CSV** / **CSV'den içe aktar** (HR Specialists and HR Managers; *Open* positions only;
    shown also on an empty board).
  - It opens the **Import candidates from CSV** / **CSV'den aday içe aktar** dialog (spec 0005's dialog), titled with the
    position's business id:
    - what happens — "Each row creates a new candidate and an application in Screening on this position, masked.
      Nothing is created unless every row is valid." / "Her satır bu pozisyonda yeni bir aday ve Ön değerlendirme
      aşamasında maskeli bir başvuru oluşturur. Tüm satırlar geçerli olmadıkça hiçbir şey oluşturulmaz.";
    - **Columns** / **Sütunlar**: a list of the seven keys, each with its rule in the person's language ("`full_name` —
      required, at most 150 characters"; "`retention_end` — required, after today, at most two years ahead,
      YYYY-MM-DD or DD.MM.YYYY"; …), and "UTF-8, comma or semicolon, at most 1 MB and 500 rows. People already on file
      are refused: add them from their candidate record." / Turkish alongside;
    - the file field **CSV file** / **CSV dosyası** (a native file input, `.csv` suggested, any file accepted — content
      decides);
    - the required checkbox **"I confirm that these people applied to this position and that each row's consent and
      retention end are as recorded with them."** / **"Bu kişilerin bu pozisyona başvurduğunu ve her satırdaki açık rıza
      ile saklama sonunun kendileriyle kayıtlı olduğu gibi olduğunu onaylıyorum."**;
    - the notice (violet strip, as the board's) — "Your import is recorded in the audit log. CVs are not imported:
      upload each from the candidate's record." / "İçe aktarımınız denetim loguna kaydedilir. Özgeçmişler içe
      aktarılmaz: her birini adayın kaydından yükleyin.";
    - **Import** / **İçe aktar** (busy: "Importing…" / "İçe aktarılıyor…") and **Cancel** / **Vazgeç**.
  - On success the dialog closes, focus returns to **Import CSV**, the board shows the new applications in *Screening*
    and the status line says "Imported {{count}} candidates into Screening." / "{{count}} aday Ön değerlendirme
    aşamasına aktarıldı." (singular forms likewise).
  - **Candidate record** (spec 0010): the contact card's "Added on <date>" line reads "Added on <date> · by CSV import" /
    "Eklenme <tarih> · CSV içe aktarımıyla" for an imported candidate.
- **States.**
  - Pipeline toolbar: **Import CSV** shown (HR, *Open* position, with or without applications) · absent (Hiring
    Manager; *Draft*; *Closed*).
  - Dialog: open, nothing chosen (Import unavailable: "Choose a file and confirm" announced as its hint) · file chosen,
    not confirmed · ready · file over 1 MB (refused in the browser before sending: "The file is larger than 1 MB.") ·
    importing (both buttons disabled, a second press ignored) · **file refused** (one message: not UTF-8, separator,
    headings, damaged quoting at row n, no rows, more than 500 rows, field too long, too many applications for the
    position with the places left, position not open) · **rows refused** (the list "Row <n> — <column>: <reason>", at
    most 100 lines and "… and <m> more", announced and focused; the file field is cleared and the confirmation kept) ·
    error ("The import could not be completed. Nothing was created.") · no permission · not found.
  - After import: the status line · the Candidate record's "by CSV import".
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, **Screen 2** (p. 5, "İşe alım hattı"): the
  toolbar row with the picker pill and the violet notice strip with the lock; the new cards land in the board's first
  column as the brief's masked cards. The brief draws no import control: the button is spec 0017's outlined secondary
  button beside spec 0021's **Export CSV**, the dialog is spec 0005's dialog with spec 0011's notice strip, spec 0021's
  dialog layout and spec 0020's refusal list (**Move several**), in spec 0003's visual language; the Candidate record
  line follows spec 0010's contact card. Nothing is invented beyond these. 360–1440 px, en and tr.
- **Accessibility.**
  - **Import CSV** is a real button named with its action; the dialog is labelled by its title, traps focus, closes
    with Escape and returns focus to the button.
  - The file input and the checkbox are labelled; the column list is a real list; the hint for the unavailable
    Import is text, not colour.
  - The refusal list is a list announced (`role="alert"`) and focused; the success line is announced
    (`role="status"`); every control works from the keyboard; nothing is shown by colour alone.

## Constraints & out of scope

- Sensitive area: S3 — personal data & KVKK: identity, contact data, consent and retention dates enter from an outside
  file; nothing is defaulted; the person confirms; no value of the file is echoed or logged; duplicates are refused.
- Sensitive area: S2 — masking: the board and every answer stay masked; refusals name rows, never values or business ids.
- Sensitive area: S5 — access control: HR Specialists and HR Managers only, refused for others before the file is read.
- Sensitive area: S6 — audit log: a new action, one entry per import, and the import's reference on the records of
  change; append-only, no free text or personal data in an entry.
- Sensitive area: S4 — tenant isolation: the position, the duplicate match and every created row are per organization.
- Sensitive area: S1 — candidate decisioning: touched; applications are created in *Screening* by a human action, the
  same initial state as by hand; no stage changes, no engine.
- **Runs under spec 0012's least-privilege application identity**; a new audit detail table is append-only by triggers
  named `<table>_append_only` and `<table>_no_truncate`.
- **Migration: yes** — the audit log's action check gains *candidates imported*, its count is stored beside the entry,
  and the candidate and application records of change gain the import's reference (the plan decides the exact shape).
  **Spec 0021 holds the migration slot** (ADR-0002) and also changes the audit entry, the audit log port and the
  Pipeline toolbar: **BUILD starts only after spec 0021 has merged** into `main`; this branch then merges `main` and
  generates its migration on top.
- **Depends on:** specs 0010 (candidates, applications, field rules, business ids), 0011 (board), 0012 (identities),
  0015 (no-CV state, upload limits pattern), 0017 (toolbar button), 0020 (refusal list) shipped; spec 0021 merged
  (above; its export guard and separator rules are the counterpart of this spec's parser).
- **Limits:** 1 MB, 500 rows, 1,000 characters per field; at most 500 applications per position after the import;
  at most 100 refusal lines listed.
- **Not in this slice, and where it connects:**
  - attaching CVs by import (B-95);
  - updating, merging or re-using existing candidates from a file, and duplicate detection beyond exact e-mail or phone
    (B-56, B-60; backlog B-152);
  - translated headings or code values, other date forms, other encodings or a spreadsheet file format (B-153);
  - a downloadable template file (B-154);
  - a preview / dry-run step before importing (B-155);
  - importing into another stage, archived, or into several positions per file (B-156);
  - a screen listing imports and the candidates each created (with the audit log screen, B-65; B-157);
  - an integration API (B-151).
- **Out of scope:** the Hiring Manager importing; importing users, positions or criteria; scheduling or recurring
  imports; notices to candidates; anonymization (B-57).
- **Split:** not needed — one capability (create one position's applicants from a file) in 9 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager (English and Turkish UI) each import into an *Open* position a file of 1 row and a file of 500 rows that together cover: comma and semicolon; with and without a byte-order mark; CRLF and LF; headings in another order and letter case; quoted fields holding the separator, a doubled quote and surrounding spaces; Turkish letters; `Given` with a date and `NotGiven` without; both date forms; code values in other letter case; e-mail only, phone only and both; a fully empty row in the middle and at the end (skipped); `'+90 555 111 22 33` (stored without the apostrophe) and a name starting with `'A` (an apostrophe not followed by a formula character is kept). Every row becomes a candidate with consecutive business ids in row order and the values as written (trimmed), and an application in *Screening*; the board shows them masked; the Candidates list and each record show the data, with "by CSV import" on the record; the Application screen shows the no-CV Evidence state as for a hand-added candidate; the result line states the count. — *Evidence:* plan 0022, Criterion ↔ test map (AC-1) and VERIFY rounds 1–2 (AC-1, PASS; an HR Specialist in English and an HR Manager in Turkish each imported a 1-row and a 500-row file covering every listed shape — BOM and none, comma and semicolon, CRLF and LF, shuffled mixed-case headings, quoting, Turkish letters, both consent cases, both date forms, contact combinations, empty rows skipped; a real spec 0021 export's `'+…` cell stored without the apostrophe, `'Avery` kept; consecutive ids in row order, values trimmed, *Screening*, board masked; shots `0022-45`…`0022-50`: success line, "by CSV import" on the record, no-CV Evidence); deliberate break B16 caught
- [x] AC-2 — A row is refused, listed as "Row <n> — <column>: <reason>" with nothing created, for each of spec 0010's field refusals (empty or 151-character name; no e-mail and no phone; e-mail without `@` or of 255 characters; phone of 6 or 21 characters, with a letter, or with 6 digits; unknown source; missing consent status or `Withdrawn`; `Given` without a date; `NotGiven` with a date; consent date tomorrow or two years and a day back; retention end today, missing, or two years and a day ahead); a date as `01/15/2027`, `2027-1-5` or with a time; a field with a control character, a line break, U+202E or U+FEFF; a `full_name` or `email` starting with `=`, `+`, `-`, `@`, `＝`, `＋`, `－` or `＠` (also after a removed apostrophe); a row with one field more or less than the heading. 150- and 254-character values, 7- and 20-character phones, a consent date today and exactly two years back and a retention end tomorrow and exactly two years ahead are accepted. — *Evidence:* plan 0022, Criterion ↔ test map (AC-2) and VERIFY rounds 1–2 (AC-2, PASS; one file of 57 refused rows, one per rule, answered 409 `import.rows-refused` in row and column order with nothing created; every boundary accepted; round 2: a NUL inside a field refused at its row and column after fix round 1, VERIFY r1 F-2); deliberate breaks B3, B4, B17, B18 caught
- [x] AC-3 — Two rows of one file with the same e-mail (other letter case, surrounding spaces) or the same phone digits (`+90 (555) 111 22 33` and `905551112233`) are both refused; a row matching a candidate already on file in the organization by e-mail or by phone is refused "already on file", whether or not that candidate applied to this position; a candidate with that e-mail in **another** organization refuses nothing. Importing a successfully imported file again refuses every row and creates nothing. No refusal names a business id. — *Evidence:* plan 0022, Criterion ↔ test map (AC-3); VERIFY round 1 FAIL (F-1 = review M-1: a byte-identical re-import with a capital `İ` was not detected), fixed in fix round 1 (A-12: one ASCII-only e-mail key, `EmailKey.Of` / `lower(email COLLATE "C")`, tests seen red); VERIFY round 2 PASS (the `İ` re-import refused on file, in-file and on-file combinations exactly as the duplicate rule states, the other organization refuses nothing, a re-imported file refuses every row, no business id named); deliberate breaks B1, B2, B13 caught. The rule's A–Z fold and its residual: Clarify, Duplicates, and B-161
- [x] AC-4 — The file is refused whole, with one reason and nothing created, when it is larger than 1 MB (the dialog refuses it before sending; the server refuses a larger body sent directly), has 501 rows, a heading only, no heading row, a missing, unknown or repeated heading, both or neither separator in the heading row, invalid UTF-8 (a Windows-1254 file with Turkish letters; a UTF-16 file; a PDF renamed `.csv`), an unterminated quote, text after a closing quote, a lone CR, or a field over 1,000 characters (1,000 accepted by the parser); when the confirmation is not sent; when the position is *Draft* or *Closed* (also closed after the dialog opened); and when the position would hold more than 500 applications (the answer states the places left; exactly 500 accepted). A file with any name or declared type is read by its content. — *Evidence:* plan 0022, Criterion ↔ test map (AC-4) and VERIFY rounds 1–2 (AC-4, PASS; every file refusal with one reason and nothing created, 1,048,576 bytes accepted and one more refused, bodies sent directly answered 400 `import.too-large` in 7–10 ms, UTF-16 / UTF-32 without a byte-order mark refused, *Draft*, *Closed* and closed meanwhile 409, `placesLeft` stated, exactly 500 accepted, name and type ignored; adversarial 1 MB inputs answered in at most 60 ms; shots `0022-11`…`0022-34`); review M-2 fixed in fix round 1 (capacity counted after the counter, concurrency test seen red); deliberate breaks B5, B6, B15, B19, B20, B21 caught
- [x] AC-5 — All or nothing: a 500-row file whose last row is refused creates no candidate, application, record or entry and takes no business id (the next hand-recorded candidate gets the next number); a failure forced during the save leaves the same nothing. The refusal list names every refused row and column, at most 100 lines followed by "… and <m> more" with the right count; no answer, dialog state or log line holds any value of the file (names, e-mails, phones, dates seeded as distinctive strings are absent from the raw answers and the log capture) or its file name. — *Evidence:* plan 0022, Criterion ↔ test map (AC-5) and VERIFY rounds 1–2 (AC-5, PASS; a 500-row file refused at its last row created nothing and took no number; failures forced during the save — a trigger on row 250, INSERT revoked on the detail and on the application records — left nothing; the cap at 99 / 100 / 101 / 150 / 500 lines; no value of 88 files and no file name in the Trace log, refusals logged as code and line count); deliberate breaks B7, B8, B9, B10 caught
- [x] AC-6 — Two imports in one organization at the same moment with files sharing a person: exactly one is created whole, the other is refused whole with "already on file" for the shared rows; business ids are distinct and consecutive with no gap. An import and a hand recording at the same moment get distinct, consecutive ids. An import racing a close of its position either lands entirely while the position is open or is refused whole as "not open". — *Evidence:* plan 0022, Criterion ↔ test map (AC-6) and VERIFY rounds 1–2 (AC-6, PASS; two imports sharing a person: one created whole, the other refused whole on file, waiters seen on the counter; an import racing hand recordings: contiguous ids; an import racing a close: all or nothing in 8 runs each round); review M-2 (two 300-row imports exceeding 500 together) fixed in fix round 1, re-run live in round 2; deliberate break B14 caught
- [x] AC-7 — A successful import appends exactly one audit log entry with actor, time, the action *candidates imported*, the position and the count — no file name, value or text — and one record of change per candidate (*created*, consent status) and per application (*created*, *Screening*), each naming that entry; the database refuses to update, delete or truncate the entry, its detail and the records. A refused import (any rule of AC-2 to AC-5, a role refusal, not found) appends nothing. — *Evidence:* plan 0022, Criterion ↔ test map (AC-7) and VERIFY rounds 1–2 (AC-7, PASS; one `CandidatesImported` entry with the position only and its detail with the count, 500 candidate and 500 application records naming it, hand-recorded records naming none, 26 UPDATE / DELETE / TRUNCATE statements refused, refused imports appended nothing); `NoSilentStageChangeTests` (planted writer found)
- [x] AC-8 — The position's Hiring Manager, an Administrator and an Employee are refused (403) before the body is read (a 1 MB body from them is not parsed: no parse in the log, same answer as an empty one); another organization's position and an unknown id answer "not found" (404) to HR. The Hiring Manager's Pipeline shows no **Import CSV**; neither does a *Draft* or *Closed* position's for HR. — *Evidence:* plan 0022, Criterion ↔ test map (AC-8) and VERIFY rounds 1–2 (AC-8, PASS; the Hiring Manager, another Hiring Manager, the Administrator, the Employee and another organization's Hiring Manager got the same 403 before the body — no parse line, a held body answered after 64 KB — and HR got the same 404 for another organization's and an unknown position; no Import CSV for the Hiring Manager, on *Draft* or *Closed*: shots `0022-51`…`0022-56`); deliberate breaks B11, B12, B23 caught
- [x] AC-9 — **Import CSV** and the dialog show every state listed in User experience (button shown / absent; nothing chosen, not confirmed, ready; over 1 MB in the browser; importing with a second press ignored; each file refusal; the rows-refused list with and without "… and <m> more"; error; no permission; not found; the success line) and the Candidate record's "by CSV import", in English and Turkish within the brief's frame (Screen 2) at 360, 768, 1024 and 1440 px without page-level horizontal overflow; the dialog is labelled, traps and returns focus, the file input and checkbox are labelled, the refusal list is announced and focused, every control works from the keyboard and nothing is shown by colour alone. Every new key sits in an `import.*` group of both locale files (placed as the catalogue test requires), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0022, Criterion ↔ test map (AC-9) and VERIFY rounds 1–2 (AC-9, PASS; 86 shots `0022-01` … `0022-86`, en + tr, every state at 1440 px and the main states at 360, 768 and 1024 px, compared with brief §6 Screen 2, no page-level overflow; round 2 re-ran all 28 states at 1440 px and replaced `0022-17`/`18` and `0022-37`/`38` with the fix round 1 texts; focus trap and return, labels, `role=alert` focused refusal list; 62 `import.*` keys in both locale files, strict placeholders); `TextCatalogueTests.S0022_…`; deliberate breaks B21, B22, B24 caught

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed (`docs/security.md`: the import's rules, refusals and residuals; `docs/domain.md`; `docs/architecture.md`; `docs/conventions.md`: Known trap on `ToLowerInvariant` vs `lower()`)
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (fix round 1, wording in Clarify only: the duplicate rule states the A–Z fold exactly — review M-1 = VERIFY F-1, residual B-161 — and the Encoding bullet states the NUL rule — VERIFY F-2; no acceptance criterion changed, no R-08; amendments A-1 … A-12 are plan-only — R-07) |
| Fix rounds | 1 (fix round 1: review round 1 and VERIFY round 1 — review M-1 = VERIFY F-1, M-2, L-1, I-1, I-3, I-4, I-5; VERIFY F-2, Info-5, Info-6; amendment A-12; the branch's unmerged migration edited in place). Review round 2 re-reviewed it (sensitive area): 1 Low, 3 Info — L-1 and I-2 fixed in the ship commit (documents and one comment, no behaviour). Review rounds: 2. VERIFY rounds: 2 (round 1: AC-3 FAIL, F-1; round 2: AC-1 … AC-9 PASS, no finding) |
| Review findings: real / noise / deferred | 12 / 7 / 2 (21 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair or a multi-ID fold counts once — review M-1 and VERIFY F-1 are one fold, one row. Round 1 (review r1 + VERIFY r1): 17 rows — 10 real (M-1 = F-1, M-2, L-1, F-2, I-1, I-3, I-4, I-5, Info-5, Info-6), 5 noise (I-7, Info-1, Info-2, Info-3, Info-4), 2 deferred (I-2 → note on B-153, I-6 → B-160). Round 2 (review r2 + VERIFY r2): 4 rows — 2 real (L-1, I-2), 2 noise (I-1, I-3); VERIFY round 2 had no finding) |
| Regressions introduced | 1 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review r2 I-2: the reader's class summary written in fix round 1 (`68a84c2`) said "past the seventh" where the code checks past the eighth — a comment only, no behaviour; fixed at ship. No product behaviour regressed: VERIFY round 2 re-ran round 1's live checks and found none |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 0 — every CI run on the branch before the ship commit, through `9d8d07e` (push 47709443232, pull_request 47709450691), completed green on attempt 1, each observed with `gh run view`; the ship head's two runs are recorded in the PR once they have completed, never before |
| Notes (process) | Process defect, not a product regression: fix round 1's evidence (`dee5333`) recorded a full check of "856 s" that was not an observed run and wrote its CI line as success before the runs had finished; the fix round 1 report cited CI run ids (47708150307 / 47708154811) that do not exist (review r2 L-1). Corrected at ship in the plan's `### Fix round 1` and the PR body with the observed `CHECK GREEN (full, 11 steps, 654 s)` and runs 47707212043 / 47707216425 (`a615425`) and 47707337214 / 47707328987 (`dee5333`), all success. Rule kept from here: a CI result is written only after the run is seen completed. For the human at SHIP: the e-mail duplicate rule folds A–Z only (review r2 I-1: `İLKER@…` and `ilker@…` are different addresses; B-161) |
