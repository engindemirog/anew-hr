# Spec 0015 — CV upload and text extraction

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0015-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0015)
- Branch / worktree: `feature/0015-cv-upload` · `anew-hr-0015`
- Source: backlog B-2 (CV parsing depth), product direction of 2026-12-05 (evidence layer next to existing ATSs)

## Intent

HR teams already keep CVs in their ATS or inbox; what they lack is evidence they can point to. The
coming match matrix (backlog B-74) must quote the candidate's own words with their source (BR-02), so
the product first needs the CV itself. An HR Specialist or HR Manager uploads a candidate's CV (PDF or
DOCX) on the candidate's record; the product reads its text on the server without running anything in
the file, and keeps beside the original a **masked evidence text** — the same text with name, contact
data, links, address and personal-detail lines replaced by markers — which is the only form of the CV
the engine will ever receive. Success means: HR attaches, replaces and removes a CV in a few clicks and
sees at once whether its text could be read; the original is visible only to HR; every masked screen
stays masked; a copy of the database alone does not reveal a CV; and a later import (CSV/API from an
ATS) can attach a CV through the same path. It deliberately leaves out OCR, the matrix itself, any
engine call, malware scanning, deletion at the retention end by a job, and other document kinds.

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05 (sensitive areas S2, S3,
S4, S5, S6; answered by the agent and written here, as ADR-0001 allows):

- **Whose CV.** A CV belongs to the **candidate**, not to an application: one current CV per candidate,
  used for every application of that candidate. Spec 0010's note "attach to an application" is
  revised: the same person applying to two positions has one CV, an import from an ATS delivers a
  person with a CV, and the matrix will stamp which CV (each upload is a new one) an assessment read.
  Rejected: a CV per application (duplicates the richest personal data per position).
- **Formats.** **PDF and DOCX** only, recognized by their content, never by the file name or the
  browser's type. Refused: DOC, RTF, ODT, TXT, images, a DOCX carrying macros, anything else
  (backlog B-94). `docs/security.md` allows TXT too; this slice uses a subset.
- **Limits.** At most **5 MB** per file; a PDF of at most **20 pages**; extracted text of at most
  **100,000 characters**. A DOCX (a zip archive) is refused when unpacked it would exceed **25 MB**, has
  more than **1,000 entries**, or any entry expands more than **100 times**; an XML part that declares a
  document type is refused. Reading a file stops after **10 seconds** and the file is refused. An
  empty file is refused. A PDF that is password-protected or encrypted — an owner password with only
  usage restrictions included — is refused as protected, and HR is told to ask for an unprotected copy
  (Revision 1). A damaged file is refused. A refused file is
  not kept and writes no record.
- **Extraction (no execution).** Text is read with managed code only: no native library, no external
  process, no scripts, forms, attachments, links or macros in the file are followed or run. Images are
  never read. Library choice (confirmed with its version and release date in the plan,
  `docs/security.md`, Dependencies): **PdfPig** for PDF — Apache-2.0, pure managed C#, no native
  dependencies, actively released (0.1.16 stable on nuget.org, 0.1.15 pre-releases dated April–June
  2026). Rejected: iText (AGPL), PDFium wrappers such as Docnet (native code), `pdftotext` (external
  native process, GPL), PDFsharp (MIT, weak text extraction). **DOCX** is read with the .NET base
  library only (the zip reader and an XML reader with document types prohibited): the limits above are
  checked on the archive before any part is read, and no package is added. Rejected: Open XML SDK
  (MIT, maintained, but a large surface for reading paragraph text, and its own package handling would
  still need our zip checks first). PDF text keeps its page numbers; DOCX text keeps paragraph order,
  tables and text boxes, without headers and footers (where contact lines usually sit).
- **No text found.** No OCR in this slice (backlog B-93). A file whose text has fewer than **50 letters
  or digits** (a scanned PDF, a DOCX holding only an image) is **kept** with the state **No text
  found**: HR can still open the original, and the record says the engine cannot use it. No masked
  evidence text exists for it.
- **What is kept (data minimization, S3).** The **original file** (needed as the source a quote points
  back to and for HR to read) and the **masked evidence text**. The unmasked extracted text is **not
  stored**: it is used only while masking and discarded; masking can be rerun from the original. The
  uploaded file name is **not stored** (it often holds the person's name); a download is named
  `A-NNNN-cv.pdf` / `.docx`. Kept beside them: format, size, page count (PDF), text state, uploaded
  on and by whom. Both the original and the masked evidence text are **encrypted at rest** with a key
  outside the database (derived from the installation secret key, as the provider keys of spec 0013 and
  the second-factor secrets of spec 0004), bound to their organization and candidate, so a database
  copy or backup alone reveals no CV, and a row moved to another candidate does not decrypt. They are
  stored in the database, not on a file volume: one transaction with the record, one backup, the
  organization filter, and a removal that is a real deletion. Losing the installation secret key loses
  every stored CV (stated in `docs/security.md` as for the other protected values).
- **The masked evidence text (S2, S7).** Deterministic redaction, no engine, no guessing; the same file
  and the same candidate data always give the same text. Replaced, each by a marker naming its kind
  (`[name]`, `[e-mail]`, `[phone]`, `[link]`, `[address]`, `[personal detail]`):
  - the candidate's **recorded full name** and each of its parts of two or more letters, as whole
    words, ignoring case and Turkish and Latin diacritics (*Şahin* = *Sahin* = *ŞAHİN*, *Işık* = *Isik*);
  - every **e-mail address**, and the candidate's recorded e-mail and phone wherever they appear;
  - **phone numbers** in Turkish and international forms (`+90 5xx xxx xx xx`, `0 (5xx) …`, `+44 …`,
    with spaces, dots, dashes, parentheses; at least 7 digits);
  - **links**: URLs with or without a scheme (`https://…`, `www.…`, `linkedin.com/in/…`,
    `github.com/…`), and `@handles`;
  - **address lines**: a line carrying a Turkish or English address marker (*Mahallesi/Mah.*,
    *Caddesi/Cad.*, *Sokak/Sk.*, *No:*, *Daire*, *Apt*, a five-digit postal code beside a city;
    *Street/St.*, *Avenue/Ave.*, *Road*, *Apt*, a postcode) is replaced whole;
  - **personal-detail lines**: a line labelled with date of birth, age, gender, marital status,
    nationality, military service, place of birth, driving licence class, religion, health or photo
    (*Doğum tarihi*, *Yaş*, *Cinsiyet*, *Medeni hal*, *Uyruk*, *Askerlik*, *Doğum yeri*, …, in Turkish
    and English) is replaced whole — BR-04 hides age and gender, and military service is a gender
    proxy.
  Employers, schools, titles, skills, projects, languages and dates of work stay: they are the
  evidence. Each passage keeps its source (page *n* of the PDF; paragraph order of the DOCX) so a later
  quote can name it (BR-02). Identity leaking through other free text ("I founded X", a reference's
  name) stays a known residual risk (backlog B-3); the record shows HR a line saying so. HR reads the
  masked evidence text on the candidate's record to check it before the engine uses it; correcting it
  by hand is backlog B-97. The engine reading it (a new named prompt source, spec 0013's prompt
  boundary) is the match matrix (B-74), not this spec.
- **Who sees what (S2, S5).** Only **HR Specialists and HR Managers** upload, replace, remove, download
  the original and read the masked evidence text — on the candidate's record, which is already their
  unmasked screen (spec 0010). The **Hiring Manager never** reaches the original or any CV text in
  this slice; what they will see of it (quotes in the matrix) is decided with B-74 (backlog B-96).
  Administrators and Employees: nothing. On the **masked** screens (the Application screen of spec
  0011), HR and the Hiring Manager see only the evidence state: *CV on file — text read*, *CV on file —
  no text found*, or *No CV*, with the upload date. No size, no page count, no file name, no text.
- **Consent and retention (S3, BR-07).** As in spec 0010, consent gates the talent pool only: a CV can
  be uploaded whatever the consent status. Once the candidate's retention end has passed, upload and
  replace are refused, and the original and the masked evidence text are no longer shown or downloaded;
  **Remove** stays available. Deleting CVs automatically at the retention end belongs to the
  anonymization job (backlog B-57, extended by B-91): no scheduler exists, and the candidate's own name
  stays until then too.
- **Replace and remove.** One current CV. **Replace** uploads a new file in place of the current one;
  the old original and its masked text are deleted in the same step. **Remove** deletes both after a
  confirmation. Both are real deletions (no soft delete, `docs/conventions.md` Data rule 5). Each acts
  on the CV the screen showed: if another person replaced or removed it meanwhile, the action is refused
  with "changed meanwhile". Uploading when a CV already exists is refused ("replace it instead"), so two
  uploads at once leave exactly one CV.
- **Record (S6).** Upload, replace and remove each append one record to the candidate's **CV record**:
  actor, time, candidate, kind (*Uploaded*, *Replaced*, *Removed*), how it arrived (*Upload* today;
  *Import* later), format and text state — never the file, its name, its size or any text. It only
  grows; the database refuses to change or delete it. A refused upload writes none. Reading or
  downloading a CV is not recorded in this slice (backlog B-98). These are records of changes like
  specs 0005–0010's, not the decision audit log of spec 0011 (BR-08 lists decisions, unmasks and engine
  calls; an upload is none of them).
- **Malware.** No virus scanning in this slice (backlog B-92). What protects instead: content
  recognition, the limits, extraction without execution, and a download that the browser saves rather
  than renders (sent as an attachment, its type fixed by the recognized format, content sniffing off,
  not cached).
- **Import later.** Attaching a CV is one capability independent of the screen: given a candidate, the
  file bytes and how it arrived, it checks, reads, masks, stores and records. A later import (backlog
  B-95) calls the same path with *Import*.
- **Synchronous.** The upload reads and masks the file before it answers (within the limits above), so
  HR sees "text read" or "no text found" at once. Rejected for now: a queued extraction (a 5 MB,
  20-page file is read well inside the time limit).

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- CV per candidate or per application (0010 hinted application);
- TXT is allowed by `docs/security.md` but not asked for;
- exact limits and the boundary values each criterion tests;
- what happens to a scanned PDF (kept or refused);
- PDFs with an owner password only; macro-enabled DOCX; DTD/external entities in DOCX XML;
- whether the unmasked text and the original file name are stored;
- headers and footers of a DOCX;
- name matching across Turkish dotted/dotless i and diacritics;
- military service and other gender/age proxies;
- what the Hiring Manager sees, and what masked screens show;
- what the retention end does without a scheduler;
- two uploads or a replace and a remove at the same moment;
- where the record lives (change record vs decision audit log);
- what a download looks like to the browser;
- that the masked text needs its page for a later evidence quote (BR-02).

None left open.

## Requirements

1. An HR Specialist or HR Manager uploads a PDF or DOCX for a candidate who has no CV. The product
   recognizes the format by content, reads the text without running anything in the file, and keeps
   the original and the masked evidence text, encrypted. The candidate's record then shows the CV:
   format, size, page count (PDF), uploaded on and by whom, and its text state (*Text read* or *No text
   found*).
2. An upload is refused, with its reason and nothing kept or recorded, when the file is empty, over 5
   MB, not a PDF or DOCX by content (including DOC, TXT, images, executables and macro-carrying DOCX),
   a PDF over 20 pages, a PDF that is password-protected or encrypted, damaged, a DOCX outside the archive limits or with
   a document type declaration, takes longer than 10 seconds to read, or yields more than 100,000
   characters; when the candidate already has a CV; or when the candidate's retention end has passed.
3. A file whose text has fewer than 50 letters or digits is kept with the state *No text found*, and no
   masked evidence text exists for it.
4. The masked evidence text replaces, by markers naming the kind, the candidate's recorded name and its
   parts, e-mail addresses, phone numbers, links and handles, address lines and personal-detail lines,
   in Turkish and English CVs; it keeps everything else as written (never translated, BR-12c) and the
   page each passage came from. The same input always gives the same output.
5. HR downloads the original exactly as uploaded, as a file named after the candidate's business id,
   and reads the masked evidence text on the candidate's record with the residual-risk line.
6. HR replaces the CV (the old original and text are deleted) or removes it after confirming (both
   deleted). An action on a CV that changed meanwhile is refused and changes nothing. After the
   retention end only removal is possible, and nothing of the CV is shown or downloaded.
7. Only HR Specialists and HR Managers reach any of this. Hiring Managers, Administrators and Employees
   are refused every CV action and read, before any lookup. Anything of another organization answers
   "not found" (S4).
8. The Application screen shows HR and the position's Hiring Manager the evidence state (*CV on file —
   text read*, *CV on file — no text found*, *No CV*) and the upload date, and nothing else of the CV.
   No masked answer holds anything from the CV.
9. Upload, replace and remove each append exactly one CV record (actor, time, candidate, kind, how it
   arrived, format, text state) in the same transaction; a refusal appends none; the database refuses to
   change or delete a record. No record, log line or error answer holds the file, its name or its text;
   logs name a candidate by business id only.
10. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Candidates → a candidate → **Candidate record** (spec 0010): a new **CV** card between the KVKK card
    and the Applications card.
    - No CV: "No CV yet" and **Upload CV** (a file button accepting `.pdf` and `.docx`, with the line
      "PDF or DOCX, up to 5 MB and 20 pages"). Choosing a file uploads it at once; the card shows
      "Uploading and reading…".
    - CV on file: a key–value list — Format (PDF / DOCX), Size, Pages (PDF), Uploaded "<date> by
      <name>", Text (badge *Text read* green or *No text found* amber, with "The engine cannot read this
      CV. Upload a text-based PDF or DOCX." under the amber one). Actions: **Download original**,
      **Show masked evidence text** (expands the text below the card's list, as written, line breaks
      kept, with "Page n" headings for a PDF and the residual-risk line "Name, contact data, links,
      address and personal details are replaced automatically. Other identifying details may remain —
      check before use."), **Replace** (file button; uploads at once), **Remove** (confirmation dialog:
      "Remove the CV of A-NNNN? The file and its evidence text are deleted." **Remove** / **Cancel**).
    - Retention ended: the card says "Retention period ended — the CV can only be removed"; only
      **Remove** is offered.
  - Positions → a position → Pipeline → an application → **Application** screen (spec 0011): the
    *Assessment information* card gains a row **Evidence**: "CV on file — text read · <date>", "CV on
    file — no text found · <date>" or "No CV".
- **States.**
  - CV card: loading (with the record) · no CV · uploading · CV with text read · CV with no text found ·
    masked text shown / hidden · refused upload or replace (each reason of Requirement 2 by its own
    message) · changed meanwhile (with Reload) · retention ended · server error with retry.
  - Remove dialog: confirm · removing · changed meanwhile · server error.
  - Application screen Evidence row: the three values above.
  - No permission: the CV card never renders for other roles (the record itself is HR-only, spec 0010).
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5: the brief draws no CV
  screen; the card follows Screen 1's key–value "Değerlendirme bilgisi" card (as spec 0010's KVKK
  card), the outlined secondary and violet primary buttons, badges by meaning (`docs/conventions.md`:
  green read, amber no text), and spec 0005's dialog. The Evidence row is one more key–value row in
  0011's Assessment information card. Nothing new is invented; 360–1440 px, en and tr.
- **Accessibility.**
  - The file buttons are real buttons labelled "Upload CV" / "Replace CV" with the accepted formats in
    their description; the upload progress and every result or refusal are announced politely.
  - "Show masked evidence text" is a disclosure button (`aria-expanded`); the text region is labelled.
  - The remove dialog traps focus, closes with Escape, and returns focus to Remove (or to the card
    heading when the CV is gone).
  - Text state is never shown by colour alone: the badge carries its words.

## Constraints & out of scope

- Sensitive area: S3 — personal data & KVKK: a CV is the richest personal data the product holds;
  minimization (no unmasked text, no file name), encryption at rest, real deletion, retention gate.
- Sensitive area: S2 — masking (BR-04): the masked evidence text is introduced; masked screens show the
  evidence state only.
- Sensitive area: S5 — access control: HR-only CV rights; the Hiring Manager is refused.
- Sensitive area: S4 — tenant isolation: CVs and records are per organization; encryption binds a CV to
  its organization and candidate.
- Sensitive area: S6 — records of changes: a new append-only CV record (trigger named
  `<table>_append_only`, `docs/conventions.md` Data rule 9, so the application identity of spec 0012 can
  only read and add to it).
- Sensitive area: S7 — touched, not changed: nothing reaches a prompt in this slice; the masked evidence
  text is built to be the CV's only future prompt source (spec 0013's named sources, B-74).
- **Runs under spec 0012's least-privilege application identity:** the CV store is an ordinary table
  (replace and remove delete rows); the CV record is append-only.
- **Migration slot (ADR-0002).** Spec 0013 holds the one migration in flight; spec 0014 is next. This
  spec adds a migration, so its **BUILD waits for its slot**: after 0013 and 0014 have shipped (or 0014
  has released the slot), it merges `main` and generates its migration on top. ANALYZE and PLAN run now.
- **Depends on** specs 0010 (candidate record, retention end, masked application view) and 0011
  (Application screen), shipped; spec 0004's installation secret key. Not on 0013 or 0014's code.
- **Not in this slice, and where it connects:**
  - deleting CVs at the retention end — the anonymization job (B-57; backlog B-91);
  - virus scanning and out-of-process extraction — backlog B-92;
  - OCR of scanned CVs — backlog B-93;
  - TXT, DOC, ODT, RTF and further documents per candidate (cover letter, portfolio) — backlog B-94;
  - CV import from an ATS (CSV/API) — backlog B-95, through this spec's attach path;
  - what the Hiring Manager sees of a CV (matrix quotes) — backlog B-96, with B-74;
  - HR correcting the masked evidence text by hand — backlog B-97;
  - a record of who read or downloaded a CV — backlog B-98;
  - the engine reading the masked text, the match matrix and evidence quotes — B-74;
  - re-masking after a name or contact correction — with B-60.
- **Limits:** file 5 MB; PDF 20 pages; text 100,000 characters; DOCX unpacked 25 MB, 1,000 entries,
  ratio 100; reading 10 s; "no text" below 50 letters or digits.
- **Split:** proposed — (a) upload, storage, replace, remove; (b) the masked evidence text. Kept as one —
  agent (delegated, ADR-0001), 2026-12-05: (a) alone stores a CV nobody can safely use as evidence, and
  (b) needs (a)'s file; one capability, "attach a CV as evidence", in 10 criteria.

## Acceptance criteria

- [x] AC-1 — An HR Specialist and an HR Manager each upload, for candidates without a CV (consent *Given*, *Not given* and *Withdrawn*), a text-based English PDF, a Turkish PDF and a Turkish DOCX; each candidate's record then shows format, size, pages (PDF only), uploaded date and uploader, and *Text read*; the download is byte-identical to the uploaded file, named `A-NNNN-cv.pdf` / `.docx`, sent as an attachment with its recognized type, content sniffing off and no caching. A 5 MB file and a 20-page PDF are accepted.
- [x] AC-2 — An upload is refused with its own reason, and afterwards the candidate has no CV and no new record: an empty file; 5 MB + 1 byte; an executable, a PNG, a TXT, a DOC and a renamed file whose extension says PDF but whose content is not; a macro-carrying DOCX; a 21-page PDF; a PDF that is password-protected or encrypted (an owner password with only usage restrictions included); a truncated PDF and a truncated DOCX; a DOCX expanding past 25 MB, one with 1,001 entries, one with an entry expanding more than 100 times, and one whose XML declares a document type (no external entity is fetched); a file yielding 100,001 characters; a file whose reading exceeds the time limit (time limit lowered in the test); a candidate who already has a CV; a candidate whose retention end was yesterday (today still accepted).
- [x] AC-3 — An image-only PDF and a DOCX holding only an image are kept with *No text found* and the engine notice; they have no masked evidence text and their original downloads; a file with exactly 50 letters or digits is *Text read*, 49 is *No text found*.
- [x] AC-4 — For Turkish and English CV fixtures (at least four, PDF and DOCX), the masked evidence text contains none of: the candidate's recorded full name or any of its parts in any case or diacritic form (incl. *İ/ı/I/i*, *Ş/S*, *Ğ/G*), any e-mail, the recorded phone and Turkish and international phone forms, URLs with and without a scheme and `@handles`, address lines, and lines labelled date of birth, age, gender, marital status, nationality, military service or photo; each is replaced by the marker of its kind. Named employers, schools, skills and work dates remain verbatim; PDF passages keep their page number; DOCX header and footer text is absent; running the masking twice gives identical text.
- [x] AC-5 — HR shows the masked evidence text on the candidate's record, with page headings for a PDF, line breaks kept, markup shown as written, and the residual-risk line.
- [x] AC-6 — HR replaces a CV: the record shows the new one and the old original and masked text no longer exist in the database. HR removes a CV after confirming: the record shows "No CV yet" and neither exists any more. A replace or remove based on a CV that was replaced or removed meanwhile is refused with "changed meanwhile" and changes nothing; two uploads at the same moment leave exactly one CV and one *Uploaded* record. After the retention end, upload and replace are refused, the original and the masked text are neither shown nor downloaded, and remove works.
- [x] AC-7 — Hiring Managers, Administrators and Employees are refused upload, replace, remove, download and the masked text (403, before any lookup), and nothing changes; any CV action or read with a candidate id of another organization answers "not found" to HR. No answer to a Hiring Manager — pipeline, application, history, masked application view — contains a distinctive phrase seeded in the CV, its name, e-mail or phone; the Application screen's Evidence row shows *CV on file — text read*, *CV on file — no text found* or *No CV* with the date to HR and the Hiring Manager.
- [x] AC-8 — The stored original and masked evidence text are encrypted: the database bytes neither equal the file nor contain a distinctive phrase of it; a stored CV moved to another candidate's row fails to open and is answered as an error, never as another person's file. The whole flow works when the product connects as spec 0012's application identity.
- [x] AC-9 — Each successful upload, replace and remove appends exactly one CV record (actor, time, candidate, kind, *Upload*, format, text state) in its transaction; a refused action appends none; the database refuses to update, delete or truncate CV records (trigger `<table>_append_only`), and the application identity may only read and add them. No record, log line or error answer contains the file's bytes, its uploaded file name or any extracted text; logs name the candidate by business id only.
- [x] AC-10 — The CV card, the remove dialog and the Evidence row show every state listed in User experience in English and Turkish, within the brief's frame, at 360, 768, 1024 and 1440 px without horizontal overflow. File buttons and the disclosure are labelled and keyboard-operable, results and refusals are announced, the dialog traps and returns focus, and no state is shown by colour alone. Every new key is at the end of both locale files, uses only strict `{{name}}` placeholders, and is in the text catalogue.

## Change log
- **Revision 1** (fix round 2, review round 2 M-1; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06) — AC-2,
  Requirement 2 and Clarify (*Limits*): every encrypted PDF is refused as protected, an owner password with only usage
  restrictions included, instead of reading a PDF that opens without a password. An encrypted file's streams cannot be
  measured before PdfPig decrypts them, so the decompression limit could not be enforced on it; the refusal message tells
  HR to ask the candidate for an unprotected copy. AC-1 is unchanged in text (it never named such a file). Spec
  revisions: 1.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (revision 1: every encrypted PDF refused as protected, owner-password-only included — fix round 2, review round 2 M-1) |
| Fix rounds | 7 (review 8 rounds, VERIFY 5 rounds; fix rounds 4, 6 and 7 under R-06 with the root cause written before code; VERIFY round 5 re-measured AC-4 after fixes 5–6 and its two findings were fixed in round 7) |
| Review findings: real / noise / deferred | 49 / 5 / 5 (59 findings = the rows of the plan's triage tables, rounds 1–8, from 72 raised IDs. Counting rule: one row is one finding — a duplicate pair (review r1 L-4 = VERIFY F1, review r2 L-1 = VERIFY R2-F1, review r2 I-1 = VERIFY R2-F8, review r5 L-2 = VERIFY R4-F1) counts once, and a multi-ID fold (review r1 H-1 · VERIFY F2 · F3, review r1 M-1 · I-1, review r2 M-1 · I-2 · I-4, VERIFY R2-F2…F5 · review r2 I-3) counts once. Per round: 14 / 11 / 8 / 6 / 7 / 3 / 6 / 4. Noise: review r1 I-3, I-5, review r8 I-1, I-2, I-3. Deferred: VERIFY F4 → B-134, review r1 I-2 → B-135, VERIFY R2-F9 → B-136, VERIFY R3-F2 → B-137, review r8 L-1 → B-3 and a documented residual) |
| Regressions introduced | 2 — review round 6 M-1: fix round 5's uncapped references block ran past inflected or synonym core-section headings (`Deneyimlerim`, `Experiences`) and past a job's `Referans:` label, so the evidence after it was masked; fixed in fix round 6 under R-06. And review round 3 M-2: fix round 2's heading-like block end let an institution (`Orta Doğu Teknik Üniversitesi`, `Open University`) or a label line (`Work permit`) end a references or personal block, so the referee or value after it was kept; fixed in fix round 3, and its recurring shape (review round 4 M-1) settled under R-06 in fix round 4. Round 7 found none (VERIFY R5-F2: the round-4 head masked the same lines; review r7 Low-1: a nested contact heading reset a references block to 12 lines before fix round 5 too; Low-2: before fix round 6 a singular `Reference:` opened no block at all, so no referee after it was masked) |
| Bugs escaped to production | 0 (not deployed yet) |
