# Spec 0023 — Integration API keys and a read-only recruiting API

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-06
- Mode: lite
- Plan: `specs/plans/0023-plan.md`
- Self-critique: done
- Branch / worktree: `feature/0023-integration-api` · `anew-hr-0023`
- Source: approved roadmap item 7 (CSV/API), second half; backlog B-151 (integration API), B-9 (rate limiting before
  public exposure, related), B-116 (recording reads, related), B-146 / B-95 (import, related: a write API is later)

## Intent

Organizations run other systems next to ANEW HR — a reporting warehouse, an intranet hiring dashboard, a scheduling
tool — and today the only way to get recruiting data into them is a person downloading spec 0021's CSV file by hand,
one position at a time. A **System Administrator** wants to **give one of those systems its own, limited, revocable
credential** — an *integration key* — so that the system can **read the organization's open and closed positions and
each position's applications, masked exactly as the CSV export is**, on its own schedule. Success means: the
Administrator creates a named key with a short list of read permissions and an expiry, copies it once, and the other
system reads pages of masked data with it; the key can be revoked at any moment and stops working at once; every answered
call is recorded; no key can do anything a person's sign-in does; and the key itself is never stored, logged or shown
again. It deliberately does **not** let another system write anything (no import, no stage move — B-170), send events
out of the product (webhooks — B-171, recommended as spec 0024), read names, contact data, CVs, notes or engine output
(B-147, B-148 still hold), or give a key to anyone but an Administrator.

Why this slice (agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-06): an integration needs a **non-human identity**
the product does not have (B-151's deferral reason). Building that identity on the smallest useful surface — reading
data the product already lets HR export, masked — proves the credential model (issue, show once, hash, scope, expire,
revoke, record, rate-limit, tenant from the key) before any key can change data or reach outside the product. Rejected:
- **Webhooks first or together.** Outbound calls add their own sensitive surfaces: a destination URL an Administrator
  types (server-side request forgery into the installation's network), a signing secret that must be *kept* (encrypted,
  not hashed), retries and a delivery queue (the product has no background worker yet, B-4), an event catalogue, and
  data leaving without anyone asking. Together they would exceed ten criteria and double the risk of one review.
  Webhooks reuse this slice's key model, records and masking: spec 0024 (B-171).
- **A write API first** (import through the API). It inherits every risk of spec 0022's import plus machine-speed
  volume; it waits for 0022 to ship and for this credential model (B-170).
- **Keys only, no endpoint.** A credential that opens nothing cannot be verified end to end and delivers no value.

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-06 (sensitive areas S5, S4, S3, S6, S2:
asked, answered by the agent and written here, as ADR-0001 allows):

- **Who manages keys (S5).** Administrators only — the System Administrator persona owns the organization's
  configuration (users, languages, engine provider). Every other role gets "no permission" and sees no menu item.
  *Escalation stated:* an Administrator cannot read the Pipeline on screen, but a key lets the system they configure
  read masked applications. Accepted, because the data is masked (pseudonymous business ids, stages, dates — the CSV
  export's columns) and an Administrator can already give anyone an HR role; every key names its creator and every
  call is recorded. Rejected: HR Managers manage keys (credentials are configuration, not hiring work; it would put a
  credential screen in HR's menu); a second person approving each key (no approval flow exists; B-176).
- **Creating a key needs a fresh second-factor code (S5).** The Administrator types a current authenticator code
  (spec 0004) in the create dialog. A stolen Administrator session would otherwise turn into a credential that outlives
  the session by up to a year. Wrong codes count on the person's sign-in lock (5 failures, 15 minutes), as when
  switching the second factor off. Revoking needs no code (it only removes access).
- **What a key is.** A name (1–100 characters after trimming, no line break, unique among the organization's
  *active* keys, case ignored), one or more **permissions** from a fixed product list, an **expiry**, the creator and
  the creation time. The secret is **shown once**, in the create dialog, with a copy button and the line "Copy it now:
  it will not be shown again"; it is never shown, sent or retrievable again. The key text starts with a fixed product
  marker and a short public identifier (shown in the list, so a person or a secret scanner can recognise a leaked key),
  followed by 256 random bits. The product stores the public identifier and a one-way hash of the secret only.
- **Permissions (fixed list).** *Read positions* — the organization's *Open* and *Closed* positions; *Read
  applications* — the applications of one such position. Both read only; no write permission exists in this slice.
  Rejected: permissions per position or per unit (B-173); a "full access" permission.
- **Expiry.** Required, chosen from 30, 90 (preselected), 180 or 365 days from creation; a key is refused from its
  expiry time on. Rejected: keys that never expire (a forgotten key would stay valid forever); renewing a key (create a
  new one and revoke the old: B-172).
- **At most 10 active keys** per organization (an 11th is refused with a message); revoked and expired keys stay listed
  and do not count.
- **Revoke.** After a confirmation, immediate: the next call with that key is refused. A revoked key cannot be
  re-activated or deleted; it stays listed as *Revoked* with who revoked it and when.
- **What the other system reads (S2, S3).** Exactly the CSV export's data, as machine values, never translated:
  - positions: business id, title as written, status (`Open` / `Closed`), opened and closed dates; no unit, hiring
    manager, posting text or criteria; *Draft* positions are not listed and are "not found";
  - applications of one position (named by its business id): the candidate's business id, stage, `Active` /
    `Archived`, archive reason, applied / in-stage-since / archived dates — the board's set, oldest first; an
    application whose candidate's retention end has passed (from the day after, as spec 0010) is left out; no name,
    contact data, CV, rationale, note, move reason, kit, scorecard or engine output.
  Dates are `YYYY-MM-DD` (UTC), as in the export. Values are the product's codes (`Screening`, `DoesNotMeetCriteria`),
  documented for integrators; no product text is sent.
- **Pages.** Both lists come in pages of 1–100 items (50 when not asked), each with a continuation marker for the next
  page; following the markers returns every item once, in order, even while applications are added meanwhile (a new
  application appears at the end). A marker that is malformed or was not issued for that list is refused. Rejected:
  page numbers (items shift between pages while a system walks them); no paging (an unbounded answer).
- **Who is calling (S4, S5).** The organization is always the key's, never anything the caller sends: another
  organization's position answers "not found", exactly as an unknown one. A key is accepted only on the integration
  API, sent in the request's authorization header; a person's sign-in is not accepted there, and a key is not accepted
  anywhere else — so a key never acts as any staff role, never reaches key management, and never reaches a screen's
  data. A key in the address (query string) is never read (addresses reach server and proxy logs).
- **Refusals (401 vs 403).** A missing, malformed, unknown, wrong, revoked or expired key gets one identical "not
  authenticated" answer (no hint which), with no data. A valid key without the permission the call needs gets "not
  permitted" (403). A position not found: 404. Invalid page input: 400. Too many calls: 429 with the time to wait.
- **Rate limit.** At most 60 calls per minute per key; beyond it, refused until the minute has passed. One key's
  traffic never slows another key. Rejected: no limit (B-9 asks for one before public exposure); a limit per
  organization only (one misbehaving system would block the others).
- **Recorded (S6).** Every call that returns data appends one **integration call record**: the key, the time, which
  list was read, the position (for applications) and the number of items returned — no item, no business id, no key
  text. Creating and revoking a key each append one change record (actor, time, key, kind). Both are append-only;
  nothing in them is updated or deleted. Refused calls are not recorded (they returned nothing); refused calls of a
  verified key are rate-limited (they count on its limit); unverified ones (401) are B-180 (wording corrected in fix
  round 1, R-08: no criterion changes). The key list shows each key's **last used** time (its newest call record), or
  *Never*. There is no screen for the call records yet (B-174).
- **Secret handling.** The key text never appears in a log line (any level), an error, a record, a list or any answer
  but the creating one; that answer is never cached. The check compares hashes in constant time. A failed check takes
  the same work whether or not the public identifier exists.
- **Versioned.** The integration API carries its version (1) in every address; an incompatible change later gets a
  new version beside it. Its reference (addresses, permissions, fields, codes, refusals, limits) is written for
  integrators in the repository's docs.
- **A migration is needed** (keys, change records, call records). Spec 0022 holds the migration slot (Constraints).

Self-critique (agent, delegated, ADR-0001, 2026-12-06) — the analyze checklist (`prompts/spec.md`, `prompts/clarify.md`)
read as a hostile developer and security reviewer. Gaps found and folded in above or below:
- the slice: keys + read API vs webhooks vs write API, and why keys alone are not a slice;
- who issues keys, the Administrator's data-access escalation, and the step-up code against a stolen session;
- key format, what is stored, shown once, never retrievable; name bounds and uniqueness; the 10-key cap;
- permission list, expiry choices and the exact moment of expiry; revoke semantics, no re-activation, no deletion;
- the exact fields of both lists, *Draft* handling, retention-ended applications, codes vs translated texts;
- paging bounds, defaults, stability while data changes, a forged or foreign continuation marker;
- 401 vs 403 vs 404 vs 400 vs 429, one indistinguishable 401 for every key failure, key in the query string;
- a key on a staff endpoint and a staff token on the integration API; tenant never from input;
- what is recorded, what is not (refused calls), last used, append-only; no key text anywhere; constant time;
- rate limit per key, per minute, isolation between keys; versioning and the integrator reference;
- every UI state with en + tr texts; the design reference; migration and its slot.

None left open.

## Requirements

1. An Administrator lists the organization's integration keys and creates one — name, permissions from the fixed list,
   expiry, after a current authenticator code — and sees its secret exactly once.
2. An Administrator revokes an active key after a confirmation; from then on the key is refused.
3. Another system, presenting an active key with *Read positions*, reads the organization's *Open* and *Closed*
   positions in pages, with the fields of Clarify.
4. Another system, presenting an active key with *Read applications*, reads one position's applications in pages,
   masked and without retention-ended candidates, with the fields of Clarify.
5. Every key failure gets the same "not authenticated" answer; a missing permission gets "not permitted"; another
   organization's position is "not found"; the organization is always the key's.
6. A key is accepted only on the integration API and a person's sign-in is not accepted there.
7. Every call that returns data is recorded; key creation and revocation are recorded; records are append-only; each
   key shows when it was last used.
8. Each key is limited to 60 calls per minute.
9. The key's secret is stored only as a hash and never appears in logs, records, errors or later answers.
10. Every new screen text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Sidebar → **Integration keys** / **Entegrasyon anahtarları** (Administrators only, after **Engine provider**, with
    its own icon) → the **Integration keys** screen.
  - The screen: an intro card — "Integration keys let another system read this organization's positions and masked
    applications. Each call is recorded. A key never signs in as a person." / "Entegrasyon anahtarları başka bir
    sistemin bu kuruluşun pozisyonlarını ve maskeli başvurularını okumasını sağlar. Her çağrı kaydedilir. Bir anahtar
    asla bir kişi olarak oturum açmaz." — and the primary button **Create key** / **Anahtar oluştur**; then the keys
    table (spec 0005's Users table): **Name** / **Ad**, **Key** / **Anahtar** (the public identifier followed by
    "…"), **Permissions** / **İzinler**, **Created** / **Oluşturuldu** (date and creator), **Expires** / **Bitiş**,
    **Last used** / **Son kullanım** (date and time, or *Never* / *Hiç*), **Status** / **Durum** (badge: *Active* /
    *Etkin* green, *Expired* / *Süresi doldu* grey, *Revoked* / *İptal edildi* red, with who and when), and per active
    key **Revoke** / **İptal et**. Active keys first (newest first), then the others (newest first).
  - **Create key** opens the **Create integration key** / **Entegrasyon anahtarı oluştur** dialog (spec 0005's
    dialog): **Name** / **Ad**; the fieldset **Permissions** / **İzinler** with two checkboxes **Read positions** /
    **Pozisyonları okuma** and **Read applications (masked)** / **Başvuruları okuma (maskeli)**; the radio group
    **Expires after** / **Geçerlilik süresi** (30, 90, 180, 365 days / gün; 90 preselected); **Authenticator code** /
    **Doğrulama kodu** (spec 0004's code field); the violet notice strip "The key is shown once. Anyone holding it can
    read this data until it expires or is revoked." / "Anahtar yalnızca bir kez gösterilir. Anahtara sahip olan herkes,
    süresi dolana ya da iptal edilene kadar bu verileri okuyabilir."; **Create** / **Oluştur** (busy: "Creating…" /
    "Oluşturuluyor…") and **Cancel** / **Vazgeç**.
  - On success the dialog shows the **secret** step (spec 0004's shown-once pattern, as the recovery codes): the key in
    a read-only monospace field, **Copy** / **Kopyala** (then "Copied" / "Kopyalandı", announced), the line "Copy it now:
    it will not be shown again." / "Şimdi kopyalayın: bir daha gösterilmeyecek." and **Done** / **Tamam**; closing
    returns focus to **Create key** and the table lists the new key.
  - **Revoke** opens a confirmation dialog: "Revoke {{name}}? Systems using this key lose access at once. This cannot
    be undone." / "{{name}} iptal edilsin mi? Bu anahtarı kullanan sistemler erişimini hemen kaybeder. Bu işlem geri
    alınamaz." → **Revoke** / **İptal et** (danger) or **Cancel** / **Vazgeç**.
- **States.**
  - Screen: loading · no keys ("No integration keys yet." / "Henüz entegrasyon anahtarı yok.") · list with active,
    expired and revoked keys · ten active keys (**Create key** disabled with "At most 10 active keys. Revoke one to
    create another." / "En fazla 10 etkin anahtar olabilir. Yenisini oluşturmak için birini iptal edin.") · error with
    retry · no permission (every role but Administrator: the screen's no-permission message, no menu item).
  - Create dialog: form · field errors (name empty / too long / already used by an active key; no permission chosen;
    code missing) · wrong code ("That code is not correct. Check the app and try again." / "Bu kod doğru değil.
    Uygulamayı kontrol edip tekrar deneyin." — spec 0004's code step text) · locked ("Too many failed attempts.
    Please try again later." / "Çok fazla başarısız deneme. Lütfen daha sonra tekrar deneyin." — spec 0002's locked
    message, as spec 0004's code step shows it; wording corrected in fix round 1, R-08: no criterion changes) ·
    creating (buttons disabled, a second press ignored) · limit reached meanwhile · server error · secret step (copy,
    copied).
  - Revoke dialog: confirm · revoking · already revoked meanwhile (the list reloads) · server error.
  - The integration API has no screen; its answers are Clarify's.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5. The brief draws no administration
  screen; this one follows its frame like spec 0006's Languages and spec 0013's Engine provider screens: the frame and
  card of spec 0003, spec 0005's Users table and dialog, the brief's pill badges (word always shown), spec 0004's code
  field and shown-once secret step, and Screen 1's violet notice strip. Nothing is invented beyond these. 360–1440 px,
  en and tr.
- **Accessibility.**
  - Every field is labelled; permissions and expiry are fieldsets with legends; the code field says it comes from the
    authenticator app.
  - The secret field is read-only and selectable; **Copy** is a real button; "Copied", refusals, errors and the
    revoke result are announced (`role="status"` / `role="alert"`).
  - Dialogs trap focus, close with Escape (the secret step asks nothing: closing it is **Done**) and return focus to
    the control that opened them; every action works from the keyboard; a status is never shown by colour alone.

## Constraints & out of scope

- Sensitive area: S5 — access control & authentication: a new, non-human credential; Administrators only manage keys,
  with a fresh second-factor code to create; a key never acts as a staff role and a staff sign-in is not accepted on
  the integration API; 401 / 403 semantics.
- Sensitive area: S4 — tenant isolation: the organization comes from the key alone; the key lookup happens before an
  organization is known (an allowed, listed bypass of the tenant filter, like sign-in's).
- Sensitive area: S3 — personal data & KVKK: data leaves the product to another system; masked; retention-ended
  candidates left out.
- Sensitive area: S2 — masking: business ids only, for every key.
- Sensitive area: S6 — audit: new append-only call and change records.
- S1 (candidate decisioning) and S7 (LLM keys) are not touched: nothing is written, no engine output is read.
- **Runs under spec 0012's least-privilege application identity**; the new record tables are append-only by triggers
  named `<table>_append_only` and `<table>_no_truncate`.
- **Migration: yes** — keys, key change records, integration call records. Spec 0022 holds the migration slot
  (ADR-0002, one migration in flight) and also touches the audit and locale files: **BUILD starts only after spec 0022
  has merged** into `main`; this branch then merges `main` and generates its migration on top.
- **Depends on:** specs 0004 (second-factor code, lock), 0005 (Administrators, users table, dialog), 0006 (texts),
  0008 (positions), 0010 (retention end), 0011 (board, archive reasons), 0012 (identities), 0013 (Administrator
  screen pattern), 0021 (export's masked fields) shipped; spec 0022 merged (above).
- **Limits:** 10 active keys per organization; 60 calls per minute per key; pages of 1–100 items. The rate limit is
  counted per serving process (one deployable in v1); several processes behind a balancer each count their own
  (B-177).
- **Residuals (stated, accepted):** once read, the data is in another system, outside the product's access rules and
  retention (the create dialog says so); a leaked key reads masked data until it expires or is revoked (the list's
  *Last used* shows activity); key traffic from unknown addresses is not restricted (B-175).
- **Not in this slice, and where it connects:**
  - writing through the API (import candidates, move a stage) — B-170 (after 0022 ships; with B-146, B-95);
  - outbound webhooks — B-171, recommended as spec 0024;
  - renewing or rotating a key with an overlap — B-172;
  - permissions narrowed to positions or units — B-173;
  - a screen or export of the call and key records — B-174 (with B-65, B-116);
  - restricting a key to network addresses — B-175;
  - a second person approving a new key, or e-mailing Administrators when one is created — B-176;
  - a shared rate limit across several serving processes — B-177;
  - unmasked or engine data through the API — B-147, B-148 still hold.
- **Split:** considered — key management and the read API are two capabilities, but a key without a call it opens
  cannot be verified or used, and the read API needs the key; kept as one slice (agent, delegated, ADR-0001) in 10
  criteria. Webhooks and writes are split out (above).

## Acceptance criteria

- [x] AC-1 — An Administrator (English and Turkish UI) creates a key with a name, one or both permissions, each expiry
  choice once, and a current authenticator code: the answer shows the key once (product marker, public identifier, 256
  random bits) with `Cache-Control: no-store`; the list then shows the name, public identifier, permissions, creator,
  creation date, expiry date (creation + the chosen days), *Never* and *Active*, and no later answer holds the secret;
  the database holds the public identifier and a hash, and no column holds the key text. Refused, with nothing stored:
  a blank, 101-character or line-broken name; a name equal to an active key's (case ignored; equal to a revoked key's is
  allowed); no permission; an expiry outside the list; a missing or wrong code (a wrong code counts on the sign-in lock,
  and the 5th locks it for 15 minutes); an 11th active key. — *Evidence:* plan 0023, Criterion ↔ test map (AC-1) and VERIFY rounds 1–2 (AC-1, PASS; keys for 30 / 90 / 180 / 365 days with each permission set, the key format and `no-store`, the list's fields, only the public id and the SHA-256 in the row, no key text in a `pg_dump --data-only`; every refusal 400 with nothing stored, the name taken 409, the wrong code counted and the 5th locking — Info-6; round 2: 60 and 364 refused over HTTP after fix round 1, VERIFY r1 F-5); deliberate breaks B7b, B8b, B9 caught (B7 → F-5, fixed and pinned)
- [x] AC-2 — An Administrator revokes an active key: it shows *Revoked* with who and when, the next call with it is
  refused as "not authenticated", and revoking it again is refused as already revoked; an expired key shows *Expired*
  and is refused from its expiry time on (one second before it, the call succeeds). Creating and revoking each append
  one change record (actor, time, key, kind; no key text); the database refuses to update, delete or empty the change
  and call record tables. HR Specialists, HR Managers, Hiring Managers and Employees get 403 on every key management
  request and see no **Integration keys** menu item; another organization's key id answers 404. — *Evidence:* plan 0023, Criterion ↔ test map (AC-2) and VERIFY rounds 1–2 (AC-2, PASS; revoke 200, then the 401 byte-identical to no key, again 409; *Revoked* with who and when; change records *Created* / *Revoked* without key text; 18 UPDATE / DELETE / TRUNCATE on the record tables refused; expiry ~1.2 s before 200, ~0.3 s after the identical 401; four other roles 403 and no menu item; another organization's key 404; round 2: `integration_keys_revocation_final` refuses any change to a revoked row and any delete for every identity, 42 of 42 checks — review r1 I-4); deliberate breaks B10, B11, B12, g1, g2, g3 caught
- [x] AC-3 — A key with *Read positions* reads the organization's positions: only *Open* and *Closed* ones (no
  *Draft*), each with business id, title as written, status, opened and closed dates (`YYYY-MM-DD`, UTC), in business-id
  order, and no other field (no unit, hiring manager, posting text, criteria); 120 positions come in pages of 50, 50, 20
  by default and of 100 and 20 with a page size of 100; following the continuation markers returns every position
  once; a page size of 0 or 101, a malformed marker or a marker issued for another list is refused (400). — *Evidence:* plan 0023, Criterion ↔ test map (AC-3) and VERIFY rounds 1–2 (AC-3, PASS; 120 positions in 50 / 50 / 20 and 100 / 20, each once in business-id order, exactly 5 fields, no *Draft*, no other organization's; every page-size and marker refusal 400, an applications marker on the positions list included; Info-2 and Info-4 triaged noise); deliberate breaks B5p, B13 caught
- [x] AC-4 — A key with *Read applications* reads one *Open* or *Closed* position's applications by its business id:
  each with the candidate's business id, stage, `Active` / `Archived`, archive reason (empty when active), applied,
  in-stage-since and archived dates, oldest first, in pages as AC-3; walking the pages while new applications are added
  returns every earlier application exactly once and the new ones after them; an application whose candidate's
  retention end was yesterday is absent and one whose retention end is today is present. With a candidate whose name,
  e-mail, phone, a CV with a distinctive phrase, a move rationale, a move note, a human-verdict note, a kit question, a
  scorecard note and an assessment are seeded, the raw answers hold none of them, no engine verdict or "n/m" summary,
  and no field beyond the listed ones; every answer carries `Cache-Control: no-store`. A *Draft*, an unknown and another
  organization's position answer 404 alike. — *Evidence:* plan 0023, Criterion ↔ test map (AC-4) and VERIFY rounds 1–2 (AC-4, PASS; exactly 7 fields, oldest first, `no-store`; equal row by row to a real spec 0021 CSV export of the same positions; retention ended yesterday absent, ends today present; none of 28 seeded texts and no n/m summary in the raw answers; *Draft*, unknown and another organization's position 404 alike; the walk during inserts); deliberate breaks B5, B6, B13, B14 caught
- [x] AC-5 — Each of these gets the same 401 answer (identical status, headers and body; no data): no authorization
  header, a malformed key, an unknown public identifier, a known public identifier with a wrong secret, a revoked key, an
  expired key, and an active key sent only in the query string. An active key lacking the call's permission gets 403
  with no data. The organization is the key's: a key of organization A naming organization B's position gets 404, and an
  organization id or tenant-like value sent in any header or parameter changes nothing. — *Evidence:* plan 0023, Criterion ↔ test map (AC-5) and VERIFY rounds 1–2 (AC-5, PASS; the same 401 — status, headers but `Date`, body, no `traceId` — for every listed case and more shapes, none recorded; a key lacking the permission 403; the order 401 → 429 → 403 → 400, round 2 over HTTP for invalid page input — review r1 L-4; another organization's position 404; tenant-like headers and parameters change nothing); deliberate breaks B2, B10, B15 caught
- [x] AC-6 — A key sent to staff requests (the Pipeline, the positions screen's list, user management, key management)
  is refused as not signed in (401) and reaches no data; a staff access token of every role, the Administrator's
  included, sent to the integration API is refused (401). An architecture test proves that every integration request
  declares its permission and none is a staff (`ISecuredRequest`) request, and that no staff request accepts a key
  (planted violations caught). — *Evidence:* plan 0023, Criterion ↔ test map (AC-6) and VERIFY rounds 1–2 (AC-6, PASS; a key on 11 staff requests 401 with no data; staff tokens of every role, the Administrator's included, the identical 401 on both lists; round 2: a staff token and a key together refused with the uniform 401 and the key's organization winning — review r1 L-3; `IntegrationRequestTests` with planted violations); deliberate breaks B16, t1, t2b caught
- [x] AC-7 — Each call that returns data appends exactly one call record (key, time, list read, position for
  applications, items returned; no item, business id or key text); a refused call (400, 401, 403, 404, 429) appends
  none. The key list's *Last used* shows the newest call record's time, and *Never* before the first. — *Evidence:* plan 0023, Criterion ↔ test map (AC-7) and VERIFY rounds 1–2 (AC-7, PASS; one record per answered call and page with key, time, list, position and count; refused 400 / 401 / 403 / 404 / 429 none; *Last used* = the newest record, *Never* before); deliberate break B17d caught
- [x] AC-8 — A key's 61st call within one minute gets 429 with the time to wait (`Retry-After`) and no data, and is not
  recorded; after the wait the key is answered again; meanwhile a second key of the same organization is answered
  normally. — *Evidence:* plan 0023, Criterion ↔ test map (AC-8) and VERIFY rounds 1–2 (AC-8, PASS; 60 calls all 200, the 61st 429 `integration.rate-limited` with `Retry-After`, no data, not recorded; a second key answered meanwhile; after 60 s 200 again); deliberate breaks B18, B19 caught. Calls refused as unauthenticated (401) are not limited: B-180, deferred and linked to B-9 as one gate before public exposure
- [x] AC-9 — With logging at Trace level, across creating a key, a successful call, each 401 case of AC-5 and a revoke,
  no log line, exception message, problem answer, change record or call record holds the key text or its secret part;
  the key check compares hashes in constant time (an architecture or unit test pins the fixed-time comparison) and does
  the same hashing work for an unknown public identifier as for a known one. — *Evidence:* plan 0023, Criterion ↔ test map (AC-9) and VERIFY rounds 1–2 (AC-9, PASS; round 1: the whole Trace log searched for 19 keys in 8 forms — every case the criterion lists clean, 9 lines from extra probes → F-1 = review r1 L-2, fixed in fix round 1, A-15; round 2: those three shapes and many more clean in a 13-million-line Trace log; the secret split off on its own or a damaged marker is the documented residual F-6 = review r2 L-1, B-181, `docs/security.md`; `FixedTimeEquals` pinned and unknown / known ids take the same hashing work); deliberate breaks B3, B4, B20, s1b, s2, s3, s4, s5, s7 caught
- [x] AC-10 — The **Integration keys** screen, the create dialog (with its secret step) and the revoke dialog show every
  state listed in User experience (loading; no keys; active, expired and revoked keys; ten active keys; error with retry;
  no permission; form, field errors, wrong code, locked, creating with a second press ignored, limit reached meanwhile,
  server error, secret step with copy and copied; revoke confirm, revoking, already revoked, server error) in English and
  Turkish within the brief's frame at 360, 768, 1024 and 1440 px without page-level horizontal overflow; dialogs are
  labelled, trap and return focus; fieldsets have legends; results and errors are announced; every control works from
  the keyboard and nothing is shown by colour alone. Every new key sits in an `integrationKeys.*` group of both locale
  files (placed as the catalogue test requires), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0023, Criterion ↔ test map (AC-10) and VERIFY rounds 1–2 (AC-10, PASS; 84 shots `0023-01` … `0023-84`, en + tr, every state at 1440 px and list, form, field errors, secret step and revoke confirm at 360 / 768 / 1024 px, no page-level overflow, compared with the spec's design reference (the brief draws no administration screen); round 2 re-took all 84 and replaced 20 for fix round 1 — the reused wrong-code and lock texts (F-3 = review r1 L-1), focus on the heading after a revoke (F-4), the table fitting its card at 1440 px (Info-5); labels, legends, focus trap and return, `role=alert` announcements; `TextCatalogueTests`); deliberate breaks B21, B22b caught

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed (`docs/security.md`: integration keys and API;
  `docs/domain.md`: terms; `docs/architecture.md`: the integration request kind, the key directory bypass of A7;
  the integrator reference `docs/integration-api.md`; `docs/conventions.md`: Known trap on the address scrub;
  `docs/security.md` residuals incl. the damaged or split key, B-181)
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (fix round 1, A-15: two sentences corrected as wording — Clarify, Recorded: "refused calls of a verified key are rate-limited (they count on its limit); unverified ones (401) are B-180" (review r1 I-1 = VERIFY F-2); User experience: the dialog's wrong-code and lock texts are the code step's and the sign-in lock's (review r1 L-1 = VERIFY F-3). No acceptance criterion changed, no R-08; amendments A-1 … A-15 are plan-only — R-07) |
| Fix rounds | 1 (fix round 1: review round 1 and VERIFY round 1 — L-1 = F-3, L-2 = F-1, L-3, L-4, I-2, I-3, I-4; VERIFY F-4, F-5, Info-1 (B1, doc), Info-5; amendment A-15; the branch's unmerged migration edited in place). Review round 2 re-reviewed it (sensitive area): 1 Low, 1 Info — documents only, no fix round 2. Review rounds: 2. VERIFY rounds: 2 (round 1: AC-1 … AC-10 PASS with F-1 … F-5; round 2: AC-1 … AC-10 PASS with F-6) |
| Review findings: real / noise / deferred | 11 / 7 / 2 (20 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair counts once — review r1 L-1 = VERIFY F-3, L-2 = F-1, I-1 = F-2 and review r2 L-1 = VERIFY F-6 are one row each. Round 1 (review r1 + VERIFY r1): 17 rows — 11 real (L-1 = F-3, L-2 = F-1, L-3, L-4, I-2, I-3, I-4, F-4, F-5, Info-1 — real as documentation for B1, its B8 / B22 parts noise within the same row — and Info-5), 5 noise (Info-2, Info-3, Info-4, Info-6, Info-7), 1 deferred (I-1 = F-2 → B-180, linked to B-9). Round 2 (review r2 + VERIFY r2): 3 rows — 0 real, 2 noise (review r2 I-1, VERIFY Info-8), 1 deferred (review r2 L-1 = VERIFY F-6 → B-181, a documented residual)) |
| Regressions introduced | 0 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. Review r2 L-1 = VERIFY F-6 is not one: the damaged or split key was not recognised by the original design either — BUILD's scrub matched only the marker after one decoding, so `?a=anhr_<id>&b=_<secret>` dropped `a` and kept `b` exactly as now; fix round 1 widened what is recognised (key shape, several decodings, path segments, the integration allow-list) and made no shape that was clean before leak (VERIFY round 2 re-ran round 1's 12 address and 5 header probes: clean). It is a pre-existing residual of a pattern-based scrub, found later. Review r2 I-1 (fix round 1 rewrites staff paths too) is a change fix round 1 introduced, but triaged noise with no current impact, so not a defect. No product behaviour regressed (VERIFY round 2 re-ran round 1's live scripts) |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 0 — every CI run on the branch before the ship commit, through `6d0b50b` (push 47734819051, pull_request 47734823312), completed green on attempt 1, each observed with `gh run view`; the ship head's two runs are recorded in the PR once they have completed, never before |
| Notes (process) | Every Low / Info only; the sensitive-spec practice applied at round 2: the scrub is a heuristic, so its remaining shapes were written as a residual with a structured alternative (B-181) instead of a fix round 2 with another pattern. For the human at SHIP: B-180 and B-9 together are a gate before any public self-host or SaaS exposure of the integration API; B-181 is the structured scrub |
