# Spec 0025 — Connector intake: another recruiting system pushes candidates into a position

- Status: Approved
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07
- Mode: lite
- Plan: `specs/plans/0025-plan.md`
- Self-critique: done
- Branch / worktree: `feature/0025-connectors` · `anew-hr-0025`
- Source: approved roadmap item "connectors to other recruiting systems" (after CSV/API); backlog B-170 (writing
  through the integration API, recommended by spec 0023's analysis), B-146 / B-95 (import, related), B-152, B-155
  (related, stay open), B-180 / B-181 (integration residuals, related)

## Intent

Organizations that adopt ANEW HR keep collecting applicants elsewhere for a while — a careers site, a job board
integration, an older recruiting system that exposes a documented REST API. Spec 0022 lets an HR Specialist bring
those people in as a CSV file, and spec 0023 lets another system *read* positions with an integration key; nothing
yet lets that other system *hand applicants over* on its own. A **System Administrator** wants to **give an external
recruiting system a key that may add the applicants of an open position**, and that system wants to **send them as
one JSON request** and get back, for each person, the candidate business id the product gave them. Success means: the
external system pushes up to 100 people per call into one *Open* position; each becomes a new candidate with an
application in *Screening*, masked — under **exactly spec 0022's rules** (consent and retention from each item, never
defaulted; duplicates refused; all or nothing; the position's limit of 500; recorded in the audit log); a retry of a
call whose answer was lost returns the first answer and creates nothing twice; the records say a **key**, not a
person, added them; and the request cannot reach anything a person's sign-in or another organization reaches. It
deliberately does **not** let the product call out to other systems on a schedule (a pull connector — B-200), hand
hires out to another system (B-201), attach CVs (B-95), update or merge existing candidates (B-152), place anyone
past *Screening* (BR-01) or keep the other system's own record ids (B-202).

Why this slice (agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-07). Two shapes of "connector" were weighed:

- **Push (chosen): a write call on the integration API.** The external system calls the product with an integration
  key. It **reuses** what is shipped and reviewed — spec 0023's credential (issue, show once, hash, scope, expire,
  revoke, rate limit, organization from the key, uniform 401) and spec 0022's import rules (fields, duplicates, all or
  nothing, capacity, records) — so the new surface is small: one permission, one request shape, an idempotency key and
  a non-human actor on the records. **Security:** no outbound call, so no destination check, no kept external
  credential, no worker; the inbound path is already hardened. **Provability:** every criterion runs against the real
  endpoint with test keys and synthetic data; no stub server is needed. It is also the vendor-neutral shape: any
  system able to send an HTTPS request with a header can use it, and the reference is written once
  (`docs/integration-api.md`).
- **Pull (rejected for now): the product fetches applicants from an external system's REST API or a JSON/CSV feed on
  a schedule.** It needs everything spec 0024 builds for webhooks (an Administrator-typed destination and its
  server-side request forgery rules, a background worker, retries) **plus** a kept credential *for the other system*
  (stored encrypted, used by the product), a mapping from each system's field names onto the product's, paging and
  change tracking per source, and a decision on what happens when a scheduled run is refused — data entering with no
  person or call answering for it. Each external API differs, so a generic pull needs a mapping language; a specific
  one names a vendor. It waits for spec 0024's worker and destination rules to ship and for this slice's intake rules
  to be proven (B-200).
- **Handing hires out** (an *Outcome* sent to a payroll or workforce system) has no "hired" decision to send yet: the
  decision package is not built; spec 0024's events and spec 0023's reads already let another system follow stages
  (B-201).

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07 (sensitive areas S3, S5, S4, S6, S2,
with S1 touched: asked, answered by the agent and written here, as ADR-0001 allows):

- **A new permission (S5).** The fixed permission list of spec 0023 gains **Import candidates** (`ImportCandidates`):
  add new candidates with an application in *Screening* to one *Open* position. It may be chosen alone or with the
  read permissions; it grants no read of the lists, and the read permissions grant no import. Existing keys gain
  nothing (a key's permissions never change after creation). Rejected: a permission per position or unit (B-173);
  letting the key move stages or archive (a stage change is a human action with its reason, BR-01; B-170's move part
  stays out).
- **Who grants it, and what they confirm (S3, S5).** Administrators create keys (spec 0023, with a fresh authenticator
  code). Choosing **Import candidates** in the create dialog shows a **required confirmation**: "I confirm that the
  system using this key sends only people who applied to the position it names, each with their consent and retention
  end as recorded with them." A key with the permission cannot be created without it. **Each call** also carries
  `"confirmed": true` — the sending system's statement for that call, as spec 0022's checkbox is the person's for one
  file; a call without it is refused. *Escalation stated:* an Administrator cannot see candidates, yet authorises a
  system to create them. Accepted, as spec 0023 accepted the read escalation: an Administrator can already give anyone
  an HR role; every created candidate names the key, the key names its creator, and HR sees "by integration key
  <name>" on the record. Rejected: HR Managers granting the permission (credentials stay configuration, spec 0023); a
  per-position opt-in by HR (a setting on every position for one channel; B-173 narrows keys instead).
- **The call.** One position per call, named by its business id (as the read API names it); one JSON object with
  exactly two members: `confirmed` (the JSON value `true`) and `candidates` — an array of **1 to 100** items. Each
  item is an object with exactly the seven fields of spec 0022, in camelCase: `fullName`, `email`, `phone`, `source`,
  `consentStatus`, `consentDate`, `retentionEnd`; each present, a string or `null` (`null` where spec 0022 allows an
  empty value: `email` or `phone` — not both —, and `consentDate` with `NotGiven`; an empty or blank string there is refused — absence is `null`). Machine values only: `source` is
  exactly `Email`, `Referral`, `JobBoard` or `Other`; `consentStatus` exactly `Given` or `NotGiven`; dates exactly
  `YYYY-MM-DD` (the CSV's tolerance for letter case and `DD.MM.YYYY` is for people's spreadsheets). Every other rule of
  a value is spec 0022's, unchanged: trimming, lengths, e-mail and phone forms, consent and retention dates against
  the UTC day, control, bidirectional and byte-order characters refused, the leading-apostrophe step and the formula
  refusal for `fullName` and `email`. Values are stored trimmed and otherwise as sent.
- **The body is read strictly (S3, S4).** `Content-Type: application/json` (UTF-8) only; at most **512 KB** (a larger
  body is refused before it is parsed, whatever length it declares); valid UTF-8; no byte-order mark, comment or
  trailing comma; no member that is unknown or repeated; no value of another JSON type (a number for a string, a
  string `"true"` for `confirmed`). A body that breaks one of these is refused whole with one reason; inside an item
  the reason names the item's number, never a value or a property name the caller sent.
- **The answer.** Success is `201` with `created` (the count) and `items`: for each item, in the order sent, the
  candidate's business id and the stage (`Screening`) — nothing the caller sent is echoed. The external system maps its
  own records to the business ids by that order. Created candidates get consecutive business ids in item order.
- **Duplicates (B-56, spec 0022's rule, unchanged).** An item is refused when its e-mail (trimmed, A–Z folded) or
  phone digits repeat another item of the call, or match a candidate already on file in the organization ("already on
  file: add them from their candidate record") — whatever positions they applied to; another organization's
  candidates are never matched; no business id is named.
- **All or nothing, with every problem listed.** Every item is checked before anything is created. One refused item
  refuses the call: `422` `integration.items-refused` with every problem as *item number, field, reason code*, in item
  order and, within an item, in the field order above (at most 7 × 100 lines, so none is cut). No value is ever in a
  refusal. Nothing is created, no business id is taken, nothing is recorded.
- **Position and capacity (S1).** The position must be *Open*, checked again when the call is saved (`409`
  `integration.position-not-open`; a *Draft*, unknown or another organization's position is `404`, as on the read
  API). After the call it may hold at most **500** applications (`409` `integration.position-full` with the places
  left). Every application starts in *Screening*, masked; no engine runs, no stage changes; the import is the sending
  system's action under the Administrator's grant, exactly the initial state a person's import gives.
- **Retrying safely: an idempotency key.** Every call carries an `Idempotency-Key` header: 8–64 characters of `A–Z`,
  `a–z`, `0–9`, `-`, `_` (a missing or malformed one is `400` before the body is read). Scoped to the integration key
  and kept for as long as the import it names: when a call **succeeded** with an idempotency key, a later call of the
  same integration key with the same idempotency key and a **byte-identical body** gets the **first answer again**
  (`201`, same `created` and `items`, header `Idempotent-Replayed: true`) and creates nothing; with a different body it
  is `409` `integration.idempotency-key-reused`. A refused call stores nothing, so its idempotency key may be used
  again for the corrected body. Two calls with the same integration key and idempotency key at the same moment: one is
  carried out, the other gets its answer as a replay (or `409` if its body differs). The same idempotency key value
  from another integration key is unrelated. Rejected: an optional key (a lost answer would otherwise leave the
  external system unable to learn the business ids — the retry is refused as "already on file"); expiry after 24 hours
  (a window adds a clock rule without making anything safer; storage per successful import is small — retention with
  B-203).
- **Order of checks (S5).** As spec 0023, the body is not read before the caller is known: `401`
  `integration.key-invalid` (the same uniform answer for every key failure) → `429` `integration.rate-limited` (the
  call counts on the key's 60 calls per minute, shared with reads) → `403` `auth.forbidden` (no *Import candidates*) →
  `415` (not JSON) → `400` idempotency key → `413` (over 512 KB) → `404` position → replay or `409` reuse → `400`
  `integration.body-invalid` → `409` not open → `422` items refused → `409` position full. A person's sign-in is not
  accepted, and the key is not accepted on spec 0022's staff import.
- **Who is recorded as having done it (S6).** The **integration key** is the actor, never a person: the key's
  creator is not recorded as the one who added these candidates. An accepted call appends **one** audit entry
  (action *candidates imported*, as spec 0022's, actor the key, the position, the count), the usual records of change
  for every candidate (*created*, consent status) and application (*created*, *Screening*) — each naming that entry
  and the key as actor — and **one integration call record** (key, time, *import*, position, items created). A
  replayed answer appends one call record and nothing else (it answered, it created nothing). A refused call appends
  nothing (spec 0023's rule; logs say which refusal and how many lines, never a value). HR sees "Added on <date> · by
  integration key <name>" on the candidate's record.
- **Masking and secrecy (S2, S3).** No answer, refusal or log line (any level) holds a value of the body or the key
  text. The board shows the new applications masked, like any other.
- **Two at once (S4).** Calls, CSV imports and hand recordings in one organization at the same moment get distinct,
  consecutive business ids; two calls sharing a person: one is created whole, the other refused whole as "already on
  file"; a call racing a close of its position lands whole while it is open or is refused whole.
- **Events (spec 0024).** Spec 0024 queues an `application.created` event per application a CSV import creates; this
  intake creates applications through the same import path, so each application it creates queues that event for
  every subscribed *Active* endpoint in the same transaction, and a refused call or a replay queues none.
- **No CV, no engine, no notice.** Applications have no CV, exactly like an imported or hand-added one (B-95 stays).
- **A migration is needed** (the permission, the key as an actor on the audit entry, the records of change, the
  candidate and the application, the call record's *import* kind, the idempotency keys). Spec 0024 holds the
  migration slot (Constraints).

Self-critique (agent, delegated, ADR-0001, 2026-12-07) — the analyze checklist (`prompts/spec.md`,
`prompts/clarify.md`) read as a hostile developer, a security reviewer and an integrator. Gaps found and folded in
above or below:
- push vs pull vs hand-out of hires, and why push is the smallest slice that proves a connector without new outbound
  surfaces;
- whether the import permission implies a read, whether existing keys gain it, whether stage moves are included;
- who stands behind consent and retention when no person ticks a box per file: the Administrator at grant time and
  the caller per call; the escalation written down;
- the exact JSON shape, `null` vs empty string, strict types, unknown and repeated members, byte-order mark, size
  before parse, the 100-item bound and why it is lower than the CSV's 500 rows;
- which spec 0022 tolerances do not apply to machines (letter case of codes, `DD.MM.YYYY`) and which rules stay
  identical (apostrophe step, formula refusal, control and bidirectional characters, A–Z fold);
- how the caller maps its records without the product storing its ids (item order) and without echoing values;
- the lost-answer retry: idempotency key format, scope, lifetime, byte-identical body, refused calls not consuming it,
  concurrent use, cross-key independence;
- the full order of refusals, the body never read before the key is verified, and the codes integrators see;
- the actor on every record (a key, not its creator), what a replay and a refusal record, HR's line on the record;
- interaction with spec 0024's events (created through the same path; none on refusal or replay);
- concurrency with CSV imports, hand recordings and a position close; tenant from the key only;
- every UI state with en + tr texts; the design reference; migration and its slot behind spec 0024.

None left open.

## Requirements

1. An Administrator can give an integration key the *Import candidates* permission, only after confirming what the
   sending system will send; the permission grants no read, and the read permissions grant no import.
2. A system presenting a key with that permission adds 1–100 new candidates, each with an application in *Screening*,
   masked, to one *Open* position in one call, and learns each candidate's business id in the order sent.
3. Each item follows spec 0022's field and duplicate rules with machine values only; the body is read strictly and
   bounded in size.
4. A call is all or nothing: any refused item refuses it, creates nothing, takes no number, and the answer lists every
   problem by item, field and reason, never a value; the position's state and its limit of 500 are respected.
5. A call repeated with the same idempotency key and the same body returns the first answer and creates nothing; with
   another body it is refused.
6. The caller is verified, rate-limited and permission-checked before the body is read; the organization is always
   the key's; a person's sign-in is not accepted, and the key is not accepted on the staff import.
7. An accepted call is recorded with the key as the actor — one audit entry, the records of change and one call
   record — and HR sees that the candidate was added by that key; a refused call records nothing.
8. Nothing of the body or the key appears in answers or logs; concurrent calls, imports and recordings keep business
   ids consecutive and each call whole.
9. Every new screen text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue; the integrator
   reference describes the call.

## User experience

- **Flow.**
  - Sidebar → **Integration keys** (spec 0023) → **Create key**: the **Permissions** / **İzinler** fieldset gains a
    third checkbox **Import candidates** / **Aday içe aktarma**, with the hint "Adds new candidates to an open
    position, in Screening, masked. Grants no read." / "Açık bir pozisyona Ön değerlendirme aşamasında, maskeli yeni
    adaylar ekler. Okuma izni vermez."
  - When it is ticked, a required checkbox appears under the fieldset: **"I confirm that the system using this key
    sends only people who applied to the position it names, each with their consent and retention end as recorded
    with them."** / **"Bu anahtarı kullanan sistemin yalnızca adı geçen pozisyona başvurmuş kişileri, her birinin açık
    rızası ve saklama sonu kendileriyle kayıtlı olduğu gibi göndereceğini onaylıyorum."** Unticking the permission
    hides and clears it.
  - The rest of the dialog, the secret step and the list are spec 0023's; the list's **Permissions** column shows
    **Import candidates** / **Aday içe aktarma** for such a key.
  - **Candidate record** (spec 0010): the contact card's "Added on <date>" line reads "Added on <date> · by
    integration key {{name}}" / "Eklenme <tarih> · {{name}} entegrasyon anahtarıyla" for a candidate a call created.
  - The call itself has no screen; its shape is Clarify's and `docs/integration-api.md`'s.
- **States.**
  - Create dialog: *Import candidates* not ticked (no confirmation shown) · ticked, confirmation not ticked (field
    error on **Create**: "Confirm what the system will send." / "Sistemin ne göndereceğini onaylayın.", announced) ·
    ticked and confirmed · spec 0023's other states unchanged.
  - Keys list: a key with *Import candidates* alone, and with read permissions.
  - Candidate record: "by integration key {{name}}" (also for a key revoked or expired since).
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5. The brief draws no administration
  screen; the dialog is spec 0023's **Create integration key** dialog (spec 0005's dialog, fieldset with legend,
  checkboxes) with one more checkbox and spec 0022's confirmation checkbox pattern; the record line follows spec
  0022's "by CSV import" on spec 0010's contact card. Nothing is invented beyond these. 360–1440 px, en and tr.
- **Accessibility.**
  - The new checkbox sits in the labelled **Permissions** fieldset with its hint tied to it; the confirmation is a
    labelled checkbox that appears right after the fieldset in the tab order; its error is announced
    (`role="alert"`) and tied to the checkbox.
  - Every control works from the keyboard; nothing is shown by colour alone.

## Constraints & out of scope

- Sensitive area: S3 — personal data & KVKK: identity, contact data, consent and retention enter from another system
  without a person checking each call; nothing is defaulted; the Administrator and the caller confirm; no value is
  echoed or logged; duplicates are refused.
- Sensitive area: S5 — access control & authentication: a first write permission for a non-human credential; checked
  before the body is read; never a stage move.
- Sensitive area: S4 — tenant isolation: the position, the duplicate match and every created row belong to the key's
  organization.
- Sensitive area: S6 — audit log: a non-person actor on the audit entry and the records of change; a new call record
  kind; append-only.
- Sensitive area: S2 — masking: answers carry business ids and stage codes only; the board stays masked.
- Sensitive area: S1 — candidate decisioning: touched; applications start in *Screening* as by hand; no stage change,
  no engine (BR-01). S7 (LLM keys) is not touched.
- **Runs under spec 0012's least-privilege application identity**; record tables stay append-only by their triggers;
  the idempotency table is append-only too (`<table>_append_only`, `<table>_no_truncate`).
- **Migration: yes** — the *Import candidates* permission on keys, the key as an actor (audit entry, candidate and
  application records of change, candidate and application), the call record's *import* kind, the idempotency keys.
  **Spec 0024 holds the migration slot** (ADR-0002, one migration in flight) and also changes the import command (its
  event queuing), the integration reference and the Administrator screens: **BUILD starts only after spec 0024 has
  merged** into `main`; this branch then merges `main` and generates its migration on top.
- **Depends on:** specs 0010 (candidates, applications, field rules), 0012 (identities), 0022 (import rules and
  records), 0023 (keys, integration API) shipped; spec 0024 merged (above).
- **Limits:** 1–100 items and 512 KB per call; 60 calls per minute per key (shared with reads); 500 applications per
  position after the call; idempotency keys of 8–64 characters, one use per integration key.
- **Residuals (stated, accepted):** the product cannot tell whether the people a system sends really applied — the
  confirmation is a statement, and every candidate names the key that added them; a person whose e-mail and phone
  both changed is created again (spec 0022's rule; B-56, B-161); calls refused as unauthenticated are not limited
  (B-180 still holds, now also for this call).
- **Not in this slice, and where it connects:**
  - a pull connector: the product fetching applicants from an external system's REST API or a JSON/CSV feed on a
    schedule — B-200;
  - handing hires or outcomes out to another system — B-201;
  - keeping the external system's own record id per candidate or application — B-202;
  - a retention period for idempotency keys — B-203;
  - more than 100 items per call, or an asynchronous batch with a status to poll — B-204;
  - CVs through the call (B-95); updating, merging or re-using existing candidates (B-152); a dry run (B-155); other
    stages or several positions per call (B-156); narrowing a key to positions (B-173); stage moves by a key (B-170's
    remaining part, BR-01).
- **Split:** considered — the permission in the key dialog and the call are two parts, but a permission that opens
  nothing cannot be verified and the call needs the permission; kept as one slice (agent, delegated, ADR-0001) in 10
  criteria. Pull, hand-out and conveniences are split out (above).

## Acceptance criteria

- [ ] AC-1 — An Administrator (English and Turkish UI) creates a key with *Import candidates* alone and one with it and
  both read permissions, each after ticking the confirmation; the list shows the permission. Creating one with *Import
  candidates* but without the confirmation is refused with nothing stored; a key without it needs no confirmation. An
  *Import candidates*-only key gets `403` on both read lists; a key with both read permissions only gets `403` on the
  import call; keys created before this spec have no import permission.
- [ ] AC-2 — A key with *Import candidates* sends 1 item and 100 items to an *Open* position, covering `email` only,
  `phone` only, both, `Given` with a date, `NotGiven` with `null`, Turkish letters, surrounding spaces and a `fullName`
  starting with `'A`: the answer is `201` with `created` and one item per item sent, in order, holding exactly the
  candidate business id (consecutive, continuing the organization's sequence) and `Screening`, and no value sent; each
  candidate holds the values trimmed and otherwise as sent with an application in *Screening*; the board shows them
  masked; the candidate record shows "by integration key <name>" (en, tr) and the no-CV Evidence state.
- [ ] AC-3 — An item is refused, listed as item number, field and reason code with `422` and nothing created, for each
  of spec 0022's field refusals (its AC-2 list, with `null` in place of an empty value) and for: a code in another
  letter case (`given`, `jobboard`), a date as `15.01.2027`, a member missing, `null` `fullName`, `source` or
  `retentionEnd`, an empty or blank string where `null` is meant (`email: ""` or `"  "` beside a valid phone), and a `fullName` or `email`
  starting with a formula character (also after a removed apostrophe). Spec 0022's boundary values are accepted.
  Problems are listed in item and field order, all of them, with no value or sent property name.
- [ ] AC-4 — Two items of one call with the same e-mail (other A–Z case, spaces) or the same phone digits are both
  refused; an item matching a candidate already on file in the organization by e-mail or phone is refused "already on
  file", whatever positions that candidate applied to; a candidate with that e-mail in another organization refuses
  nothing; the same body sent again with a new idempotency key refuses every item. No refusal names a business id.
- [ ] AC-5 — Refused whole, with one reason and nothing created: a body over 512 KB (also when it declares a smaller
  length or none; not parsed — no parse line in the log), `0` and `101` items, malformed JSON, a byte-order mark, a
  comment, a trailing comma, a repeated or unknown member at the top or in an item, a number for a string, `confirmed`
  missing, `false` or `"true"`, a content type other than JSON (`415`), a *Closed* position (also closed after the call
  began: `409`), a *Draft*, unknown and another organization's position (`404` alike), and a call that would put the
  position over 500 applications (`409` with the places left; exactly 500 accepted). All or nothing: 100 items whose
  last is refused, and a failure forced during the save, leave no candidate, application, record, entry, call record
  or idempotency key and take no business id.
- [ ] AC-6 — Idempotency: a successful call repeated with the same idempotency key and byte-identical body answers
  `201` with the same `created` and `items` and `Idempotent-Replayed: true`, creates nothing and appends one call
  record only (also after the position closed); with one byte changed it is `409`
  `integration.idempotency-key-reused`; a missing, 7- or 65-character or otherwise malformed idempotency key is `400`
  before the body is read (8 and 64 accepted); a refused call's idempotency key works for the corrected body; two
  simultaneous calls with the same key and body create once and answer both with the same items; the same idempotency
  key from another integration key creates its own candidates.
- [ ] AC-7 — Before the body is read (a 1 MB body from them is not parsed): every key failure of spec 0023's AC-5 gets
  its uniform `401`; a key without *Import candidates* gets `403`; the key's 61st call within a minute — reads and
  imports counted together — gets `429` with `Retry-After`. A staff access token of every role is `401` on the import
  call, and an import key is `401` on spec 0022's staff import. A tenant-like header or parameter changes nothing.
  The refusal order is Clarify's (each adjacent pair shown by one call that breaks both).
- [ ] AC-8 — An accepted call appends exactly one audit entry (*candidates imported*, actor the key and no person, the
  position, the count), one record of change per candidate (*created*, consent status) and per application (*created*,
  *Screening*), each naming that entry with the key as actor and no user, and one call record (key, time, *import*,
  position, count); no record holds a value of the body. The database refuses to update, delete or truncate the
  entry, its detail, the records, the call record and the idempotency rows, and refuses an actor that is both a
  person and a key, or neither. Refused calls (every case of AC-3 to AC-7) append nothing. With spec 0024's endpoints
  subscribed, each created application queues one `application.created` event per subscribed *Active* endpoint; a
  refused call and a replay queue none.
- [ ] AC-9 — With logging at Trace level, across accepted, refused (items, body, position, capacity), replayed and
  unauthenticated calls, no log line, exception message, problem answer or record holds a value of the body (names,
  e-mails, phones and dates seeded as distinctive strings, decoded JSON checked) or the key text. Concurrency: two
  calls sharing a person — one created whole, the other refused whole as on file; a call racing a CSV import and a
  hand recording — distinct, consecutive business ids with no gap; a call racing a close of its position — whole while
  open or refused whole.
- [ ] AC-10 — The create dialog shows its new states (permission unticked with no confirmation, ticked without
  confirmation with the announced field error, ticked and confirmed), the keys list shows a key with *Import
  candidates* alone and with the read permissions, and the candidate record shows "by integration key <name>" — in
  English and Turkish within the brief's frame at 360, 768, 1024 and 1440 px without page-level horizontal overflow;
  the checkbox and its hint are in the labelled fieldset, the confirmation is labelled, follows it in the tab order and
  its error is announced; every control works from the keyboard; nothing is shown by colour alone. Every new key sits
  in the `integrationKeys.*` and candidate record groups of both locale files (placed as the catalogue test requires),
  uses only strict `{{name}}` placeholders and is in the text catalogue. `docs/integration-api.md` documents the call,
  its fields, codes, limits, idempotency and refusal order with synthetic examples only.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed (`docs/security.md`: the write permission, the body
  reader, idempotency, the key as actor; `docs/domain.md`: terms; `docs/architecture.md`: the shared import path and
  A6's import overload with a key actor; `docs/integration-api.md`: the call)
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
| CI re-runs | |
| Notes (process) | |
