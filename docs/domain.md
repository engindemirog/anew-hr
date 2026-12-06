# Domain

> The shared language between business, humans, and agents. Source: `docs/brief/anew-hr-domain-brief.pdf`
> v1.0 (Dec 2026) + bootstrap interview 2026-12-04. If a term isn't here, expect the AI to invent
> its own meaning for it.

## Product

**ANEW HR** is an open-source HR product focused on the *decision quality* of hiring. Its one
claim: **every decision has evidence.** The candidate engine produces a criterion-by-criterion
evidence matrix, not a black-box score; first screening is masked; **no candidate is ever
rejected automatically** — the engine ranks and explains, a human decides.

**Scope line:** everything touching money and regulation is out (payroll axis); everything
touching decisions and evidence is in (hiring axis).

- **In scope (v1, 10 weeks):** hiring pipeline (ATS) · Evidence-Based Candidate Engine · talent
  pool · core employee record · leave management · self-service + reporting · infrastructure
  (multi-tenant isolation, KVKK data minimization, append-only audit log) · full localization (BR-12).
- **Roadmap candidates (v2+, not promised):** onboarding, performance cycles, light training
  tracking, offboarding, pulse surveys.
- **Permanently out of scope:** payroll / timekeeping / SGK and official filings (integration
  point only) · shift and overtime planning · fringe benefits · automatic screening-out or
  rejection (EU AI Act high-risk + KVKK right to object to automated decisions) · national ID and
  health data · emotion analysis / video interview scoring.
- **Secondary goal:** the public proof of the ANEW method — a 10-week community challenge
  (Monday spec session → weekday community BUILD → Friday live REVIEW + triage → CHECK GREEN release).

## Personas

| Persona | Needs |
|---|---|
| HR Specialist | Opens positions, sharpens criteria, reviews engine suggestions, interviews with the kit, records the decision with its evidence package. |
| HR Manager | Funnel metrics (time-to-hire, conversion), engine transparency report, leave approvals; documented answers to audit/management. |
| Hiring Manager | Follows own positions' pipeline, fills interview rubrics, approves offers. |
| Employee | Self-service: own record, leave requests, team leave calendar. |
| Candidate (external) | Application form, KVKK explicit consent, application status, data deletion request. |
| System Administrator | Tenant/role management, LLM provider configuration (BYO-key), retention policies, languages. |

## Ubiquitous language

Code, database and API use the **English** term. Turkish is the UI translation (BR-12).

| Term | Meaning | Notes / not to be confused with |
|---|---|---|
| Tenant | An organization using the system; the isolation boundary (BR-09). | TR: Kiracı |
| Unit | An organizational unit inside a tenant. | TR: Birim |
| User / Role | A login; roles: `HrSpecialist`, `HrManager`, `HiringManager`, `Employee`, `Admin`. | A Candidate is not a User. |
| User status | `Invited` (added by an Administrator, no password yet) → `Active` (set their password through a setup link) ↔ `Deactivated` (cannot sign in; reactivation restores `Active`, or `Invited` if no password was ever set). Spec 0005. | TR: Davet edildi · Etkin · Devre dışı |
| Setup link | A one-time link (72 hours, single use) with which an invited person sets their own password. | TR: Kurulum bağlantısı. Not a password reset (backlog B-25). |
| Second-factor reset | An Administrator clears another user's authenticator and recovery codes and ends their sessions; an Administrator or HR Manager enrols again at the next sign-in. Spec 0007. | TR: İkinci adımı sıfırlama. Never one's own. |
| Position | An open job, business id `POZ-YYYY-NNN` (organization-wide, numbered per UTC year from 001, never reused; past 999 it grows to four digits), with title, unit, hiring manager, status, posting text. Spec 0008. | TR: Pozisyon. The posting text is kept exactly as written (BR-12c). |
| Position status | `Draft` (editable) → `Open` (needs posting text) → `Closed` ↔ `Open` (reopen); a draft can be closed without opening. Only a draft is edited. | TR: Taslak · Açık · Kapalı |
| Hiring manager (of a position) | The active `HiringManager` user a position names, or none. They read the positions naming them, nothing else, and change nothing. | TR: İşe alım yöneticisi |
| Posting-to-criteria converter | Engine step that turns a Draft's posting text into suggested Criteria (spec 0014). Asked by HR on a Draft with a posting text and fewer than 30 criteria; the engine reads the posting text only and answers suggestions in the posting's language. Nothing it answers becomes a criterion by itself (BR-01). | TR: İlan→kriter dönüştürücü |
| Engine suggestion | One suggested criterion of an engine answer: text, type, verifiability note and the posting passage it rests on, kept exactly as the engine wrote them. A suggestion is set aside (counted, never shown, never repaired) when its passage is empty, over 500 characters or not in the posting (compared in Unicode NFC; runs of white space count as one space; case counts), its text is empty, over 200 characters or holds a line break, its note is empty or over 500, or its text repeats a suggestion kept earlier in the answer (trimmed, case ignored); beyond 30 the rest are set aside. Answers and suggestions are append-only; the newest answer of a position is its list, and the undecided suggestions of older answers are *replaced*. Spec 0014. | TR: Motor önerisi. Shown with the ENGINE SUGGESTION pill (MOTOR ÖNERİSİ). |
| Suggestion decision | A human's decision on one engine suggestion: *accepted*, *accepted with changes* (text, type or note differs after trimming) or *dismissed* — actor, time, suggestion and the criterion created; no free text. One per suggestion, append-only (BR-10); counted by the transparency report (B-6). Spec 0014. | TR: Öneri kararı · Kabul edildi · Değiştirilerek kabul edildi · Reddedildi |
| Criterion origin | Whether a criterion was accepted from an engine suggestion (`criteria.suggestion_id`, at most one criterion per suggestion). Shown as "From engine suggestion" to everyone who sees the criteria. Spec 0014. | TR: Motor önerisinden |
| Criterion | A verifiable requirement of a Position; type `Required` or `Preferred`, with a verifiability note. One line of at most 200 characters, unique per position (trimmed, case ignored); note at most 500. At most 30 per position, in an order 1..n moved one place at a time. Added, edited, moved and removed only while the position is a Draft; frozen once it opens. A removal keeps the row (`removed_at`) for its records, and the rest close the gap. Spec 0009. | TR: Kriter. Type shown as "Olmazsa olmaz" / "Olsa iyi olur" (TR), "Must-have" / "Nice-to-have" (EN); the values stay `Required` / `Preferred` (2026-12-05). Text and note are kept as written (BR-12c). |
| Candidate | A person recorded by HR, business id `A-NNNN` (per organization from `A-0001`, consecutive, never reused; past 9999 it grows to five digits). Full name (≤ 150), e-mail (≤ 254) and/or phone (7–20 characters, ≥ 7 digits), source (`Email`, `Referral`, `JobBoard`, `Other`), consent with its date, retention end. Name, e-mail and phone live only in the candidate row; no age, gender, photo or national ID is asked. Only HR Specialists and HR Managers see a candidate. Spec 0010. | TR: Aday. Duplicates are allowed when recorded by hand (B-56); an import refuses them (spec 0022, Candidate import); contact data is not corrected yet (B-60). |
| Consent status | `NotGiven` → `Given` → `Withdrawn` → `Given`; a new candidate starts `Given` (with its date) or `NotGiven` (no date). Each change has a date: not in the future, at most two years back, not before the current consent date. Consent gates the talent pool only, not an application. Spec 0010. | TR: Verildi · Verilmedi · Geri çekildi |
| Retention end | The date until which a candidate's data may be kept, set at intake: after today, at most two years ahead (prefilled one year ahead). On that day it is still running; from the next day "Retention period ended" shows and the candidate cannot be added to a position. "Today" is the UTC date until organizations have a time zone. Anonymization at the end is B-57. Spec 0010. | TR: Saklama sonu · Saklama süresi doldu |
| Application | A Candidate applying to a Position; has a Stage, mask state, optional archive reason. In spec 0010 HR adds one to an **Open** position only, once per candidate and position, in `Screening`, masked, with the time it was added; never once the candidate's retention has ended. Since spec 0011 HR moves it one stage forward or back, archives it with a reason and restores it, each with a rationale (Pipeline, Application screen); since spec 0020 a forward move records a move reason instead, and HR can move 1–50 of one stage forward at once (Bulk move); nothing else changes it. Every view of a position's applications is masked by the server for every role (business id, "[Masked profile]", stage, applied date); HR sees a candidate's own applications on the candidate's record. Code type `JobApplication`, table `applications`. | TR: Başvuru |
| Stage | Pipeline step: `Screening → Interview → Offer → Outcome`. Changed only by a human (BR-01), one step at a time forward or back — since spec 0020 a forward move with a move reason, a step back with a rationale; not on an archived application nor once the candidate's retention has ended. Closing a position, a consent change and time change no stage. Spec 0011. | TR: Aşama · Ön değerlendirme · Mülakat · Teklif · Sonuç |
| Archive / Archive reason / Restore | HR takes an application out of the pipeline with a reason (`DoesNotMeetCriteria`, `CandidateWithdrew`, `NoResponse`, `OfferDeclined`, `PositionClosedOrFilled`, `Other`) and a rationale; it keeps its stage and shows under *Archived*. Allowed after the retention end. Restore returns it to that stage (not after the retention end). Nothing is sent to the candidate. Spec 0011. | TR: Arşivle · Arşivleme nedeni · Geri yükle. Not a rejection notice (B-67). |
| Rationale | The human reason for a step back, archive or restore (and, as its *note*, the optional text of a forward move — spec 0020): 10–1000 characters after trimming, stored trimmed and shown as written (text only, line breaks kept), in its own row beside its audit log entry. Read by HR and the position's Hiring Manager. Spec 0011. | TR: Gerekçe |
| Move reason / Note | Spec 0020: why a forward move was made, chosen from a fixed product list for its target stage — to *Interview*: `MeetsMustHaves`, `PointsToClarify`; to *Offer*: `InterviewPositive`, `ReferencesChecked`; to *Outcome*: `OfferAccepted`, `ProcessCompleted`; each list also `Other`. Stored as a code on the move's audit entry, shown in the reader's language. A reason of another stage's list, or on a step back, is refused. The optional *note* (required with `Other`) follows the rationale's bounds and is kept like one. Organization-defined reasons: B-129. | TR: Taşıma nedeni · Not |
| Candidate import | Spec 0022: HR imports a position's applicants from a CSV file (UTF-8, comma or semicolon, at most 1 MB and 500 rows) into an *Open* position: every row — seven fixed columns `full_name`, `email`, `phone`, `source`, `consent_status`, `consent_date`, `retention_end` — becomes a **new** candidate with consecutive business ids in row order and an application in *Screening*, masked; all or nothing. Consent and retention come from each row, never a default, and the person confirms they are as recorded. A row whose e-mail (letter case ignored) or phone digits appear in another row of the file or in a candidate already on file in the organization is refused (*already on file*: added from their record instead); a refusal names row, column and reason only. One audit entry per import (actor, time, position, count) and the usual records of change, each naming it; the record reads "Added on <date> · by CSV import". No CV is imported; no engine runs. | TR: CSV'den içe aktarma. Not a merge or update of an existing candidate. |
| Pipeline export | Spec 0021: HR downloads a position's applications as a CSV file, masked — position id and title, application business id, stage, Active/Archived, archive reason, applied / in-stage-since / archived dates (UTC) — in the person's language, comma or semicolon separated, formula-guarded; applications whose candidate's retention ended are left out and counted; each export is recorded in the audit log before the file is sent. Not for the Hiring Manager. | TR: Dışa aktarma |
| Bulk move | Spec 0020: HR moves 1–50 active applications of one position and one stage one step forward at once, with one move reason and an optional note: all move or none — a refusal names every application that could not move and why. Each application gets its own audit entry (and note row), sharing one bulk reference; its history shows the batch size. Locks the applications in id order. Bulk archive, restore and step back: B-130, B-131. | TR: Toplu taşıma |
| Match matrix / MatchAssessment | The engine's per-criterion evaluation of an Application against its position's criteria (spec 0016): asked by HR on an application of an Open position with criteria, a CV whose text was read, not archived, within the retention period; one at a time per application. The engine reads the CV's masked evidence text (spec 0015) and the criteria only. Stamped with model, engine version (`<product>/match-1`), criteria revision, the CV upload read and the explanation language. Append-only; the newest is shown, a re-run starts without the earlier human verdicts. A summary ("7/9 criteria met"), never a single score; nothing it says changes a stage (BR-01). | TR: Kriter eşleşmesi (screen) · Eleme matrisi. Not a score. |
| Label / Verdict | A matrix row's verdict: `Met`, `NotMet`, `Uncertain` — never "partly". The engine's verdict is stored as given; the verdict *shown* is `Uncertain` when a `Met` / `NotMet` has no passage the server finds in the CV (BR-02), with "passage not found" said on the row. Each row has an explanation of at most 500 characters in the asker's language. Spec 0016. | TR UI: KARŞILIYOR / KARŞILAMIYOR / BELİRSİZ |
| Evidence quote + source reference | The verbatim passage (CV sentence, project description) a Label rests on, and where it came from. Spec 0016: 10–500 characters measured after the comparison's normalization (NFC, white-space runs as one space, trimmed), found in one page of the masked CV text (Unicode NFC, runs of white space as one space, case counts), at most three per row; shown as the CV has it, with "CV, page N" (a DOCX has no page) worked out by the product, never the engine. Sealed at rest and deleted with the CV upload it came from (replace, remove); the verdicts stay. | TR: Kanıt alıntısı + kaynak ("özgeçmiş, sayfa N"). Never translated (BR-12c). |
| Human override / Human verdict | A human correction of a Label or suggestion, stored separately from engine output (BR-10). Spec 0016: HR records a *human verdict* (`Met` / `NotMet` / `Uncertain`) on a row of the newest assessment with a note of 10–1000 characters (its own row); the engine's verdict is never changed; the newest human verdict of a row is shown beside the engine's and counted in the summary ("1 by a person"). Append-only. | Feeds the transparency report. TR: İnsan kararı |
| Comparison / Effective verdict | Spec 0017: two to four applications of one position side by side — the position's current criteria as rows (every *Must-have* before every *Nice-to-have*, each group in the position's order), the applications as columns in the order they were added (never by verdicts). A pure read of each application's newest assessment as its Criteria match card shows it; a cell shows the *effective verdict*: the row's newest human verdict, else the verdict shown for the engine's row, with the card's passages and explanation on demand. Masked for every role; columns whose evidence was deleted or whose retention ended show their state and no verdict. Evidence, not a ranking: no score, total, sort or "best" (BR-01). | TR: Adayları karşılaştır · etkin karar. Not a ranking. |
| Masked screening / Unmask | First evaluation with name, age, gender, photo hidden / revealing them after a human-approved interview decision. | TR: Maskeli ilk değerlendirme · Maskenin açılması |
| Interview kit / Rubric | Spec 0018: an application's interview questions, grouped by criterion — each a *kit question* (10–500 characters, no line break) with an optional *listen-for* line (10–300; what a good answer shows), from an accepted or edited engine *suggestion* or written by HR; at most 40 per application; removing one keeps it on record. Suggestions are asked by HR for the criteria a person sees as `Uncertain` (newest human verdict, else the shown verdict) of the newest assessment; the engine reads those rows' criteria, explanations and accepted passages only; at most three per criterion and thirty per answer are kept, the rest set aside by the rules or as touching a protected characteristic (counted, never shown). Each suggestion gets one decision (accepted, accepted with changes, dismissed). A *scorecard* records, per criterion in order, a *finding* — `Met`, `NotMet`, `StillUnclear`, `NotCovered` — with a note (10–1000 characters, required for Met / Not met); one shown per person, replaced with the earlier kept. Nothing in the kit or a scorecard changes a stage or the matrix (BR-01). Append-only; nothing is shown after the retention end. | TR: Mülakat kiti · Rubrik · Değerlendirme formu. Not a score. |
| Candidate summary / Still open / Findings differ | Spec 0019: one application's recorded evidence on one page for HR and the position's Hiring Manager (the same answer) — the masked head, *at a glance* (the Criteria match card's line, the count of interviews and the latest date), one block per current criterion (every *Must-have* first, then the position's order) with the card's effective verdict and evidence, the kit's questions and each shown scorecard's finding with interviewer, date and note, then the interviews. Composed by fixed rules from stored records on each read: no engine call, no write, no audit entry. A criterion is *still open* when its CV verdict is `Uncertain` or absent and no shown scorecard has `Met` or `NotMet` for it; *findings differ* when `Met` and `NotMet` both appear among its effective verdict and findings. Words, never a score, tally, majority or recommendation (BR-01); a scorecard recorded before the newest assessment is marked, never dropped; after the retention end only the head is shown. | TR: Aday özeti · Hâlâ açık · Bulgular farklı. Not a recommendation. |
| Decision evidence package | The hiring decision record: decision (`Offer`/`Archive`), rationale, decider, time. | TR: Karar kanıt paketi |
| Talent pool | Searchable (semantic, embeddings) set of consenting candidates, with duplicate detection. | TR: Yetenek havuzu |
| Consent | KVKK explicit consent, with date; prerequisite for pool membership. | TR: Açık rıza |
| Retention period | How long candidate data is kept; at its end the candidate is anonymized. | TR: Saklama süresi |
| Transparency report / Override rate | Dashboard of how often humans change engine output (definition: backlog B-6). | TR: Şeffaflık raporu · Değiştirilme oranı |
| Silent rejection | Any path that removes a candidate without a human action and rationale. **Forbidden.** | TR: Sessiz eleme |
| Employee / LeaveRequest | Core employee record (no national ID) / a leave request with approval and balance. | TR: Çalışan · İzin talebi |
| Audit log | Append-only record of human decisions: since spec 0011 one entry per move, archive and restore (actor, time, action, application, candidate business id, position, stage before and after, reason), in a total order (`sequence`); since spec 0020 a forward move's entry holds its move reason (database-checked against its from → to step), and the entries of one bulk move share a bulk reference; since spec 0021 one entry per CSV export (actor, time, position, rows written and left out); since spec 0022 one entry per candidate import (actor, time, position, candidates created), named by each record of change it caused; no free text or personal data in an entry. Since spec 0013 also one entry per engine call and engine provider set-up change (actor, time, action, provider, model, purpose, engine version, outcome, attempts, duration — no prompt, answer or key). `attempts` counts the gateway's attempts (at most three: the first and up to two re-asks after an invalid answer), not HTTP requests: the provider SDK's own quick retries within one attempt are not counted; an answer stopped at the output limit is not asked again (spec 0014). Unmasks append later. Shown as an application's history. | TR: Denetim logu. Screen and export: B-65. |
| Engine provider / Provider key | The language model provider an organization sets up for the candidate engine (Anthropic; model Claude Opus 5.5 or Claude Sonnet 5.5), with its own API key, stored encrypted and shown only as its last four characters (spec 0013). | TR: Motor sağlayıcısı · Sağlayıcı anahtarı. BYO-key: never an installation-wide key. |
| Connection test | A check of the provider set-up that sends no prompt: Connected, Key rejected, Model not available, Provider unreachable or Rate limited. | TR: Bağlantı testi |
| Engine unavailable | The result of an engine call that gave no valid answer (not set up, key rejected, model not available, unreachable, rate limited, time limit, invalid answer). A result for a human; it changes nothing. | TR: Motor kullanılamıyor. Never a silent rejection. |
| Prompt input / Prompt text | What an engine call may send: a typed input holding only prompt texts from listed sources (posting text, criterion text, criterion note), numbers, flags and lists — never identity (A9). | TR: İstem girdisi |
| Language / Translation / Resource key / Default language | A tenant-enabled UI language / the text of a key in a language / the stable key `<module>.<screen>.<element>` / the tenant's fallback language. | BR-12 |
| CV | The one current file (PDF or DOCX) a candidate's record holds, uploaded by HR; replaced or removed, never versioned (spec 0015). Its text state is *Text read* (at least 50 letters or digits found) or *No text found* (a scan or image: kept, but the engine cannot use it). | TR: Özgeçmiş · Metin okundu · Metin bulunamadı |
| Masked evidence text | A CV's text with the recorded name (and its variants), contact data, links, national ids, address and personal details (labelled lines, table rows, personal-details blocks, a birth date in the header) replaced by markers (`[name]`, `[e-mail]`, `[phone]`, `[link]`, `[address]`, `[personal detail]`), page by page for a PDF; the only CV text the engine may use (spec 0016). Other identifying details may remain. | TR: Maskelenmiş kanıt metni |
| Evidence (Application screen) | Whether the candidate has a CV on file and its text was read, with the upload date; never the CV's content (spec 0015). | TR: Kanıt |

## Business rules

- **BR-01:** No engine output changes an Application's state. Stage changes and archiving are human actions only, and each records its reason: a forward move a reason from the fixed list for its target stage (with an optional note; *Other* needs one); a step back, an archive and a restore a written rationale (an archive also its archive reason). Reworded by spec 0020 (owner-approved).
- **BR-02:** A Label without an evidence quote and source reference is a system error; such a row is never shown. Refined by spec 0016: a `Met` or `NotMet` whose passage the server does not find in the CV is shown as `Uncertain` with "passage not found" (the engine's verdict is kept for the record); `Uncertain` needs no passage.
- **BR-03:** `Uncertain` is a valid value. The engine never fills it in; `Uncertain` rows become interview questions.
- **BR-04:** In first screening name, age, gender and photo are hidden. Unmask happens only after a human-approved interview decision, requires the unmask permission, and is audited.
- **BR-05:** Engine structured output that does not match its schema is rejected and re-requested (bounded retries); free text is never accepted; after the limit the result is `EngineUnavailable` — the engine never guesses.
- **BR-06:** No rejection notice is sent without human approval.
- **BR-07:** No candidate enters the talent pool without consent. When the retention period ends, the candidate is anonymized.
- **BR-08:** Stage changes, unmasks and engine calls are written to the append-only audit log; entries are never updated or deleted.
- **BR-09:** Data of one tenant is never visible to another.
- **BR-10:** Human overrides are stored separately from engine output, never overwriting it; the transparency report is computed from them.
- **BR-11:** Annual leave entitlement follows the basic accrual rule; overlapping leave within a team raises a **warning**, not a block.
- **BR-12 — Localization:**
  - a. System texts (UI, e-mails, rejection-notice templates) and reference data (leave types, stage names, rubric templates) are translatable: resource key + language code. No user-facing text is hard-coded. Code, database and identifiers are English.
  - b. The System Administrator adds/removes languages per tenant; `en` and `tr` exist by default. Each tenant has a default language, which cannot be removed (make another default first). Missing translation → tenant default → `en`; a raw key is never shown.
  - c. User content (posting text, CVs, interview notes) is stored in its original language and never translated — a translated quote is no longer evidence (BR-02).
  - d. Engine output: evidence quotes stay in the source language; rationales and interview questions are generated in the requesting user's language. Users choose their UI language; candidates choose the portal language.
  - e. Removing a language moves its users to the tenant default; its translations are deactivated, not deleted, and return if the language is re-added.

## Key domain invariants

- The engine ranks and explains; **only a human decides** (BR-01, BR-06). No silent rejection.
- Every Label shown has its evidence (BR-02); `Uncertain` is asked, never guessed (BR-03, BR-05).
- Engine output and human overrides never overwrite each other (BR-10).
- The audit log only grows (BR-08). Tenants never see each other (BR-09).
- An organization always keeps at least one active Administrator; Administrators neither change their own role nor deactivate themselves (spec 0005).
- No national ID, health data or raw photos are stored (data minimization, `docs/conventions.md`).

## Sensitive areas

A spec touching one of these says so in Constraints (`Sensitive area: <name>`).

| Id | Area | Why |
|---|---|---|
| S1 | **Candidate decisioning** — engine output, stage changes, rejection, decision package (BR-01, 03, 05, 06, 10) | EU AI Act high-risk class; KVKK right to object to automated decisions; the product's core claim. |
| S2 | **Masking & unmasking** (BR-04) | Identity leakage → discrimination risk; voids the masked-screening claim. |
| S3 | **Personal data & KVKK** — consent, retention, anonymization, deletion requests, data minimization (BR-07) | Legal obligation; irreversible. |
| S4 | **Tenant isolation** (BR-09) | One leak = cross-organization disclosure. |
| S5 | **Access control (RBAC) & authentication** | Bypassing it breaks S1–S4. |
| S6 | **Audit log** (BR-08) | Append-only is the basis of auditability. |
| S7 | **LLM provider keys (BYO-key) & prompt boundary** — key storage, what data reaches the prompt | Key leakage; unmasked data reaching the LLM. |

Not sensitive (normal flow): leave management, org chart, reporting screens, localization, talent
pool search UI (its consent/retention part is S3).
