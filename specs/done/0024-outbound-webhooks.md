# Spec 0024 — Outbound webhooks for application events

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07
- Mode: lite
- Plan: `specs/plans/0024-plan.md`
- Self-critique: done
- Branch / worktree: `feature/0024-webhooks` · `anew-hr-0024`
- Source: backlog B-171 (recommended as spec 0024 by spec 0023's analysis); approved roadmap item 7 (CSV/API); B-4
  (background worker, related: this spec builds the first one); B-9 (bounds before public exposure, related)

## Intent

Spec 0023 lets another system *read* the organization's positions and masked applications with an integration key —
but only when it asks, so a reporting warehouse or an intranet hiring dashboard polls on a timer and still learns of a
new application or a stage move late. A **System Administrator** wants to **register an HTTPS address of that other
system** — a *webhook endpoint* — so that the product **tells it at once, in a signed message, that an application was
added or changed stage**, carrying only the masked identifiers the integration API already gives out; the other system
then reads more through spec 0023's API if it needs to. Success means: the Administrator registers an endpoint with a
name, an address and the events it wants, after a current authenticator code, copies its signing secret once, and the
other system receives each event, can prove it came from this product and was not altered, and can drop a repeat by its
id; a receiver that is down gets the event again later, a bounded number of times; the Administrator sees each
delivery's status without its content; the product never calls an address inside its own network. It deliberately does
**not** send names, contact data, CVs, notes, rationales, move reasons or engine output (B-147, B-148 still hold), send
any event other than the two below (B-190), let anyone but an Administrator manage endpoints, or replay a delivery by
hand (B-192).

Why this slice (agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-07): webhooks bring three new sensitive surfaces
together — a destination an Administrator types (server-side request forgery into the installation's network), a
signing secret the product must *keep* (encrypted, unlike 0023's hashed key) and a durable delivery queue with
retries (the product has no background worker yet, B-4). Each is needed for even one event to be delivered safely, so
they ship together, on the **smallest event set that is useful**: the two moments an integrator acts on —
an application was added, an application changed stage. Rejected:
- **More events now** (archive, restore, position opened or closed, import finished): each is cheap once the pipe
  exists, but every event type is another payload to mask and prove; they wait for the pipe to be proven (B-190).
- **A test-event button and manual redelivery**: useful, but each is another way to make the product send on demand;
  after the pipe is reviewed (B-192).
- **A separate worker process**: a second deployable for self-hosters to run and watch; an in-process worker on a
  durable PostgreSQL queue gives the same guarantees in v1's one deployable (Clarify, Delivery).

Clarify decisions — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07 (sensitive areas S3, S4, S5, S6, S2:
asked, answered by the agent and written here, as ADR-0001 allows):

- **Who manages endpoints (S5).** Administrators only, as integration keys (spec 0023): the System Administrator
  persona owns the organization's configuration. Every other role gets "no permission" and sees no menu item. The
  escalation spec 0023 accepted applies here too (an Administrator cannot read the Pipeline, but chooses where masked
  application events go); every endpoint names its creator, and every change to it is recorded.
- **A fresh authenticator code to register or re-enable (S5).** Both open a channel for data to leave, so both need a
  current authenticator code (spec 0004), counted on the person's sign-in lock (5 failures, 15 minutes) — spec 0023's
  rule for creating a key. Disabling and deleting need no code (they only stop data leaving).
- **What an endpoint is.** A name (1–100 characters after trimming, no line break, unique among the organization's
  endpoints that are not deleted, case ignored), an **address**, the **events** it receives (one or both of the two
  below), its creator and creation time, and a status: *Active*, *Disabled* or *Deleted*. **At most 5 endpoints** per
  organization that are not deleted; a 6th is refused with a message.
- **The address (SSRF; S4, S5).** An absolute `https` address, at most 2048 characters, with a host (a DNS name or an
  IP literal) and an optional port; no user name or password in it, no fragment. Plain `http` is refused (the signature
  proves the sender, not secrecy). The product refuses any destination that is not a public internet address: at
  registration it resolves the host (at most 5 seconds) and refuses the address when the host does not resolve or when
  **any** address it resolves to lies in a refused range; an IP literal is checked the same way. **Refused ranges**
  (IANA special-purpose and private blocks): IPv4 `0.0.0.0/8`, `10.0.0.0/8`, `100.64.0.0/10`, `127.0.0.0/8`,
  `169.254.0.0/16` (link-local, including the cloud metadata address `169.254.169.254`), `172.16.0.0/12`,
  `192.0.0.0/24`, `192.0.2.0/24`, `192.168.0.0/16`, `198.18.0.0/15`, `198.51.100.0/24`, `203.0.113.0/24`,
  `224.0.0.0/4`, `240.0.0.0/4` (with `255.255.255.255`); IPv6 `::/128`, `::1/128`, `100::/64`, `2001:db8::/32`,
  `fc00::/7` (unique local, including the metadata address `fd00:ec2::254`), `fe80::/10`, `fec0::/10`, `ff00::/8`; and
  an IPv6 address that embeds an IPv4 one — IPv4-mapped `::ffff:0:0/96`, IPv4-compatible `::/96`, NAT64
  `64:ff9b::/96` — is judged by the IPv4 address it embeds; the tunnel prefixes 6to4 `2002::/16` and Teredo
  `2001::/32` are refused outright (their embedded address is not worth parsing for a receiver), and so is the local-use NAT64 prefix `64:ff9b:1::/48` (RFC 8215; R-08 wording, review round 1 L-4 — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07: a refused range added only strengthens AC-2). **At send time** the host is resolved again and every resolved address is checked again before
  connecting, and the connection goes to the address that was checked — so a name that later points inside the
  network (DNS rebinding) is refused at that attempt, recorded as *Address not allowed*. **No redirect is followed**: a
  `3xx` answer is a failed attempt. No proxy is used for these calls (a proxy would connect to the name itself, after
  the check). Rejected: an allow-list of private ranges for self-hosters whose receivers live on the same network
  (B-196: it needs an installation-level decision, not an organization's); restricting ports (the address check is
  what keeps calls out of the network; a public address on any port is the receiver's own).
- **Events (S2, S3).** Two event types, each chosen per endpoint:
  - `application.created` — an application was added to a position: by hand (spec 0010) or by a CSV import (spec
    0022; one event per application created).
  - `application.stage_changed` — an application moved one stage forward or back (spec 0011, 0020), or was moved in a
    bulk move (spec 0020; one event per application moved).
  Archive, restore, engine runs, kit and scorecard changes, consent changes and everything else send nothing (B-190).
- **What an event carries (S2, S3).** Only what the integration API (spec 0023) already gives out: the event's id
  (a UUID, unique, the receiver's idempotency key), its type, a payload format version (`1`), the time it happened
  (UTC, to the second), and data: the position's business id, the candidate's business id and the stage
  (`application.created`), or the stage before and after (`application.stage_changed`). Stages are the product's codes
  (`Screening`, `Interview`, `Offer`, `Outcome`), never translated. No name, contact data, CV, rationale, note, move
  reason, archive reason, kit, scorecard, engine verdict, actor, organization id or product text. The body is JSON, at
  most 16 KB (the product refuses to send a larger one; a body of these fields stays far below). Its exact shape is
  written for integrators in the repository's integration reference.
- **When an event is queued (S1 not touched).** In the same database transaction as the human action it reports: an
  action that is refused or rolled back queues nothing; an action that is saved has its event queued, one per
  subscribed *Active* endpoint of the organization at that moment. An organization with no subscribed endpoint queues
  nothing. Queuing never blocks, slows or changes the action, and nothing an endpoint answers ever changes an
  application (BR-01).
- **Signing.** Each endpoint has its own **signing secret**: 256 random bits generated by the product, with a fixed
  product marker, **shown once** in the register dialog (copy button, "Copy it now: it will not be shown again"),
  never shown, sent or retrievable again. The product must keep it to sign, so it is stored **encrypted** — AES-256-GCM
  under a subkey derived from the installation's secret key (as provider keys, spec 0013), bound to the organization
  and the endpoint, so a value copied to another endpoint or organization does not decrypt. Every delivery attempt sends
  three headers: the event id, a timestamp (Unix seconds at sending) and a signature `v1=` + hex HMAC-SHA256 under the
  secret over `<timestamp>.<body>`. Receivers are told to check the signature in constant time and refuse a timestamp
  older than 5 minutes. Deleting an endpoint destroys its stored secret. Rejected: rotating a secret with an overlap
  (B-191; delete and register again meanwhile); asymmetric signatures (no key infrastructure yet).
- **Delivery (B-4 decided for this feature).** A durable queue in PostgreSQL, worked by **a background worker inside
  the product's own process** (no second deployable, no message broker: `docs/architecture.md`). **At least once**: a
  delivery may arrive twice (a lost answer, a restart mid-send), never with a different id or body; the receiver drops
  repeats by the event id. Order is not guaranteed; each event carries its time. A delivery queued before a restart is
  sent after it. Several product processes never send one delivery at the same time (a claimed delivery is held for
  2 minutes; a claim not finished by then is taken again).
  - An attempt succeeds on any `2xx` answer. It fails on any other status, a `3xx`, no connection, a TLS failure, an
    address not allowed, or no answer within **10 seconds** (connecting at most 5 of them). The answer's body is never
    read or stored; only the status code is kept.
  - A failed delivery is tried again after 1 minute, 5 minutes, 30 minutes, 2 hours and 6 hours — **at most 6 attempts**
    over about 9 hours — then it is *Failed* and never sent again.
  - **Volume bounds:** at most 60 attempts per minute per endpoint (beyond that, deliveries wait for the next minute,
    they do not fail); endpoints are worked independently, so a slow or failing endpoint never delays another's
    deliveries. How (R-08 wording, plan A-20 — agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07; precise, AC-6
    unchanged): an endpoint is worked by **one lane at a time across every process**; an organization holds **at most
    2 lanes at any time**, counted across every process, with no exception (a lone organization uses at most 2);
    endpoints take turns, the least recently served first; an endpoint whose last attempt timed out takes 1 delivery
    per pass. So one slow endpoint holds one lane, and every other endpoint — of its own organization (the second lane,
    in turns) or of another (lanes of its own) — is served meanwhile; only when both of an organization's lanes are
    held by slow endpoints do its other endpoints wait for one of them — for one of the organization's own lanes, never
    for another organization's, while the process has a lane free (8 per process) (R-08 wording, review round 3 Low-2 —
    agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-07: the sentence states the bound `docs/security.md` states;
    AC-6 unchanged).
- **Disable, enable, delete.** *Disable* (after a confirmation): no new event is queued for the endpoint, and its
  waiting deliveries are *Cancelled* (never sent). *Enable* (with a fresh code): events are queued again from then on;
  nothing missed meanwhile is sent. *Delete* (after a confirmation, cannot be undone): as disable, and its signing
  secret is destroyed; it stays listed as *Deleted* with who and when, with its delivery log, and frees its name and
  its place in the limit of 5.
- **Delivery log (S6).** Per endpoint, the newest 100 deliveries, newest first: event id, event type, the time it
  happened, status (*Pending*, *Delivered*, *Failed*, *Cancelled*), attempts made, the last attempt's outcome (the HTTP
  status code, or *Timed out*, *Connection failed*, *TLS failed*, *Address not allowed*, *Redirect not followed*) and
  time, and for a pending one the next attempt's time. **Never the payload**, never an answer body. The list of
  endpoints shows each one's last delivery (time and status), or *None*.
- **Recorded (S6).** Registering, disabling, enabling and deleting an endpoint each append one change record (actor,
  time, endpoint, kind; no address, no secret). Every attempt appends one attempt record (delivery, time, outcome,
  status code, duration). Queued events are kept as written. These three are append-only; nothing in them is updated or
  deleted. A delivery's status, attempt count and next attempt change as it is worked (it is the queue, not a record).
  There is no screen for the change records and no retention period for these records yet (B-194, with B-174).
- **Secret and address handling.** The signing secret never appears in a log line (any level), an error, a record, a
  list or any answer but the registering one; that answer is never cached. The endpoint's address is shown to
  Administrators **without its query string** (shown as `?…` when one exists — receivers sometimes put a token there);
  it is stored as typed and never written to a log line or record: logs and records name the endpoint by its id.
  Outbound calls go through a client with no logging handlers.
- **Development receiver.** To try webhooks on a developer's machine, an installation setting may allow exactly one
  `https://localhost:<port>` destination; it is honoured only in the Development environment, and the product
  **refuses to start** with it set in any other environment. Nothing else relaxes the address rules.
- **A migration is needed** (endpoints, change records, events, deliveries, attempt records). Spec 0023 holds the
  migration slot (Constraints).

Self-critique (agent, delegated, ADR-0001, 2026-12-07) — the analyze checklist (`prompts/spec.md`,
`prompts/clarify.md`) read as a hostile developer, a security reviewer and an integrator. Gaps found and folded in
above or below:
- the slice: which events and why only two; test button, replay and a separate worker named and deferred;
- SSRF: every range written out (IPv4, IPv6, embedded IPv4, metadata addresses), any-of-the-resolved-addresses rule,
  unresolvable host, re-check at send time with the connection pinned to the checked address, no redirect, no proxy,
  IP literals, user-info and fragments, length bound; the development exception and its fail-closed start;
- the kept secret: generation, show once, encryption bound to organization and endpoint, destruction on delete,
  rotation deferred; signature base, header set, replay window advice;
- payload: exact fields, codes not texts, nothing personal, a size bound, the integrator reference;
- queuing in the action's transaction (no event for a refused action, no action blocked by a receiver);
- delivery: at-least-once, idempotency id, order, restart, two processes, timeout, what counts as success, retry
  schedule and limit, response bodies, per-endpoint rate and isolation between endpoints;
- disable / enable / delete semantics for waiting deliveries, missed events, names and the limit;
- what the Administrator sees (no payload), what is recorded, append-only, retention deferred;
- every UI state with en + tr texts; the design reference; migration and its slot; dependency on spec 0023.

None left open.

## Requirements

1. An Administrator lists the organization's webhook endpoints and registers one — name, `https` address, events,
   after a current authenticator code — and sees its signing secret exactly once.
2. The product never connects to a destination that is not a public internet address — checked when the endpoint is
   registered and again at every attempt — and never follows a redirect.
3. Adding an application and moving an application's stage each queue one event per subscribed active endpoint, in the
   same transaction as the action; nothing else queues an event.
4. An event carries only its id, type, version, time and the masked identifiers and stage codes of Clarify, signed with
   the endpoint's secret.
5. Queued deliveries are sent by a background worker at least once, with bounded time per attempt, bounded retries
   with backoff, surviving a restart, never by two processes at once.
6. Deliveries are limited to 60 attempts per minute per endpoint, and one endpoint never delays another.
7. An Administrator sees each endpoint's delivery log — status, attempts, outcome — without any payload; registering,
   disabling, enabling and deleting, every attempt and every queued event are recorded append-only.
8. An Administrator disables, enables (with a fresh code) and deletes an endpoint, with the effects of Clarify.
9. The signing secret is stored only encrypted and never appears in logs, records, errors or later answers; the
   address's query string is never shown or logged.
10. Every new screen text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Sidebar → **Webhooks** / **Webhook'lar** (Administrators only, after **Integration keys**, with its own icon) →
    the **Webhooks** screen.
  - The screen: an intro card — "Webhooks tell another system when an application is added or changes stage. Each
    message carries masked ids only and is signed. Addresses inside your network are not allowed." / "Webhook'lar, bir
    başvuru eklendiğinde ya da aşaması değiştiğinde başka bir sisteme haber verir. Her mesaj yalnızca maskeli
    kimlikler taşır ve imzalıdır. Ağınızın içindeki adreslere izin verilmez." — and the primary button **Add
    endpoint** / **Uç nokta ekle**; then the endpoints table (spec 0005's Users table, as spec 0023's keys table):
    **Name** / **Ad**, **Address** / **Adres** (without its query string), **Events** / **Olaylar**, **Created** /
    **Oluşturuldu** (date and creator), **Last delivery** / **Son gönderim** (time and status, or *None* / *Yok*),
    **Status** / **Durum** (badge: *Active* / *Etkin* green, *Disabled* / *Devre dışı* grey, *Deleted* / *Silindi* red,
    with who and when), and per endpoint **Deliveries** / **Gönderimler**, and for one not deleted **Disable** /
    **Devre dışı bırak** or **Enable** / **Etkinleştir**, and **Delete** / **Sil**. Endpoints not deleted first (newest
    first), then deleted ones (newest first).
  - Event names in the UI: **Application added** / **Başvuru eklendi**, **Stage changed** / **Aşama değişti**.
  - **Add endpoint** opens the **Add webhook endpoint** / **Webhook uç noktası ekle** dialog (spec 0005's dialog):
    **Name** / **Ad**; **Address (https)** / **Adres (https)**; the fieldset **Events** / **Olaylar** with the two
    checkboxes; **Authenticator code** / **Doğrulama kodu** (spec 0004's code field); the violet notice strip "Events
    leave this product for the address above. They hold masked ids only; the receiver keeps them under its own rules."
    / "Olaylar bu üründen yukarıdaki adrese gider. Yalnızca maskeli kimlikler taşırlar; alıcı onları kendi kurallarına
    göre saklar."; **Add** / **Ekle** (busy: "Checking the address…" / "Adres denetleniyor…") and **Cancel** /
    **Vazgeç**.
  - On success the dialog shows the **secret** step (spec 0023's shown-once step): "Signing secret" / "İmzalama
    anahtarı" in a read-only monospace field, **Copy** / **Kopyala** (then "Copied" / "Kopyalandı", announced), the
    line "Copy it now: it will not be shown again. The receiver uses it to check each message's signature." / "Şimdi
    kopyalayın: bir daha gösterilmeyecek. Alıcı her mesajın imzasını bununla denetler." and **Done** / **Tamam**;
    closing returns focus to **Add endpoint** and the table lists the new endpoint.
  - **Disable** opens a confirmation: "Disable {{name}}? No new events are sent to it, and waiting deliveries are
    cancelled." / "{{name}} devre dışı bırakılsın mı? Ona yeni olay gönderilmez ve bekleyen gönderimler iptal edilir."
    → **Disable** / **Devre dışı bırak** or **Cancel** / **Vazgeç**.
  - **Enable** opens a dialog with the code field: "Enable {{name}}? Events from now on are sent to it; missed events
    are not." / "{{name}} etkinleştirilsin mi? Bundan sonraki olaylar ona gönderilir; kaçırılanlar gönderilmez." →
    **Enable** / **Etkinleştir** or **Cancel** / **Vazgeç**.
  - **Delete** opens a confirmation: "Delete {{name}}? Its signing secret is destroyed and waiting deliveries are
    cancelled. This cannot be undone." / "{{name}} silinsin mi? İmzalama anahtarı yok edilir ve bekleyen gönderimler
    iptal edilir. Bu işlem geri alınamaz." → **Delete** / **Sil** (danger) or **Cancel** / **Vazgeç**.
  - **Deliveries** opens the **Delivery log** / **Gönderim kaydı** screen of that endpoint (back link to Webhooks): the
    endpoint's name, address and status, then a table of its newest 100 deliveries: **Event** / **Olay** (type and id),
    **Happened** / **Gerçekleşti**, **Status** / **Durum** (badge: *Delivered* / *Teslim edildi* green, *Pending* /
    *Bekliyor* violet with "Next attempt {{time}}" / "Sonraki deneme {{time}}", *Failed* / *Başarısız* red,
    *Cancelled* / *İptal edildi* grey), **Attempts** / **Deneme**, **Last outcome** / **Son sonuç** (status code, or
    *Timed out* / *Zaman aşımı*, *Connection failed* / *Bağlantı kurulamadı*, *TLS failed* / *TLS hatası*, *Address not
    allowed* / *Adrese izin verilmiyor*, *Redirect not followed* / *Yönlendirme izlenmedi*, with its time). A line
    under the table: "Message contents are not kept here." / "Mesaj içerikleri burada tutulmaz."
- **States.**
  - Webhooks screen: loading · no endpoints ("No webhook endpoints yet." / "Henüz webhook uç noktası yok.") · list with
    active, disabled and deleted endpoints · five endpoints (**Add endpoint** disabled with "At most 5 endpoints. Delete
    one to add another." / "En fazla 5 uç nokta olabilir. Yenisini eklemek için birini silin.") · error with retry · no
    permission (every role but Administrator: the screen's no-permission message, no menu item).
  - Add dialog: form · field errors (name empty / too long / already used; address empty / not `https` / not a valid
    address / too long / holds a user name or password or a fragment; no event chosen; code missing) · address refused
    ("This address is not allowed: it is not a public internet address." / "Bu adrese izin verilmiyor: herkese açık bir
    internet adresi değil.") · host not found ("The address's host could not be found." / "Adresin sunucusu
    bulunamadı.") · wrong code ("The code is not valid. Try the current code." / "Kod geçerli değil. Güncel kodu
    deneyin.") · locked (spec 0004's lock text) · checking (buttons disabled, a second press ignored) · limit reached
    meanwhile · server error · secret step (copy, copied).
  - Disable and delete dialogs: confirm · working · already changed meanwhile (the list reloads) · server error.
  - Enable dialog: form · code missing · wrong code · locked · working · already changed meanwhile · server error.
  - Delivery log: loading · no deliveries ("No deliveries yet." / "Henüz gönderim yok.") · list with delivered,
    pending, failed and cancelled deliveries · error with retry · not found (another organization's or unknown
    endpoint) · no permission.
  - Outgoing messages have no screen; their shape is Clarify's.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5. The brief draws no administration
  screen; this one follows spec 0023's **Integration keys** screen exactly (frame and card of spec 0003, spec 0005's
  Users table and dialog, the brief's pill badges with the word always shown, spec 0004's code field, the shown-once
  secret step, Screen 1's violet notice strip); the delivery log is the same table on its own screen. Nothing is
  invented beyond these. 360–1440 px, en and tr.
- **Accessibility.**
  - Every field is labelled; events are a fieldset with a legend; the address field says it must start with
    `https://`; the code field says it comes from the authenticator app.
  - The secret field is read-only and selectable; **Copy** is a real button; "Copied", refusals, errors and the result
    of disable, enable and delete are announced (`role="status"` / `role="alert"`).
  - Dialogs trap focus, close with Escape (the secret step asks nothing: closing it is **Done**) and return focus to the
    control that opened them; every action works from the keyboard; a status is never shown by colour alone; the
    delivery log's table has a caption and column headers.

## Constraints & out of scope

- Sensitive area: S3 — personal data & KVKK: data leaves the product for another system without anyone asking for
  each message; masked ids and stage codes only; once delivered it is outside the product's access rules and retention
  (the add dialog says so).
- Sensitive area: S4 — tenant isolation: an organization's events go only to its own endpoints; the worker reads
  queued deliveries before an organization is known (an allowed, listed bypass of the tenant filter); a secret is bound
  to its organization and endpoint; and the product's own network is never a destination (SSRF).
- Sensitive area: S5 — access control & authentication: Administrators only; a fresh code to register and to enable.
- Sensitive area: S6 — audit: new append-only change, event and attempt records.
- Sensitive area: S2 — masking: business ids and stage codes only, for every endpoint.
- S1 (candidate decisioning) is not changed: events report human actions after they are saved, and nothing a receiver
  answers changes an application (BR-01). S7 (LLM keys) is not touched.
- **Runs under spec 0012's least-privilege application identity**; the three record tables are append-only by triggers
  named `<table>_append_only` and `<table>_no_truncate`; the delivery queue is an ordinary table.
- **Migration: yes** — endpoints, endpoint change records, events, deliveries, attempt records. Spec 0023 holds the
  migration slot (ADR-0002, one migration in flight) and adds the code check, the Administrator integration screen, the
  integration reference and the sidebar entry this spec builds on: **BUILD starts only after spec 0023 has merged**
  into `main`; this branch then merges `main` and generates its migration on top.
- **Depends on:** specs 0004 (code, lock), 0005 (Administrators, table, dialog), 0006 (texts), 0010 (adding an
  application), 0011 and 0020 (moves, bulk move), 0012 (identities), 0013 (sealing with a derived subkey), 0022
  (import) shipped; spec 0023 merged (above).
- **Limits:** 5 endpoints (not deleted) per organization; 60 attempts per minute per endpoint; one lane per endpoint
  and 2 lanes per organization at any time, across every process (A-20); 6 attempts per delivery
  over about 9 hours; 10 seconds per attempt; bodies of at most 16 KB; addresses of at most 2048 characters; 100
  deliveries shown per endpoint.
- **Residuals (stated, accepted):** once delivered, an event is in another system (the dialog says so); an event of an
  application whose candidate's retention ends meanwhile may still be delivered within its retry window (masked ids
  only, at most about 9 hours later); a receiver that never answers is tried 6 times per event and the endpoint stays
  *Active* until an Administrator disables it (B-193); a receiver on the installation's own private network cannot be
  used (B-196); the delivery queue, events and attempt records grow until a retention period is decided (B-194).
- **Not in this slice, and where it connects:**
  - other event types (archive, restore, position opened or closed, import finished, consent changes) — B-190;
  - rotating a signing secret with an overlap — B-191;
  - a test-event button and redelivering a failed or cancelled delivery by hand — B-192;
  - disabling an endpoint automatically after sustained failures, and telling Administrators — B-193;
  - a retention period for events, deliveries and attempt records, and a screen for the change records — B-194 (with
    B-174, B-65);
  - ordered delivery per endpoint — B-195;
  - allowing receivers on private networks for self-hosted installations — B-196;
  - unmasked or engine data in events — B-147, B-148 still hold; the engine's own queue (B-4) may reuse this worker
    later, decided in its own spec.
- **Split:** considered — endpoint management, address safety, signing and delivery are four parts, but none can be
  verified or used without the others (an endpoint that receives nothing, a delivery with no safe destination or no
  signature); kept as one slice (agent, delegated, ADR-0001) in 10 criteria, with every further event and convenience
  split out (above).

## Acceptance criteria

- [x] AC-1 — An Administrator (English and Turkish UI) registers an endpoint with a name, an `https` address whose
  host resolves only to public addresses, one or both events and a current authenticator code: the answer shows the
  signing secret once (product marker and 256 random bits) with `Cache-Control: no-store`; the list then shows the
  name, the address without its query string, the events, creator, creation date, *None* and *Active*, and no later
  answer holds the secret; the database holds the secret only encrypted (no column holds its text), and the stored
  value copied to another endpoint or organization does not decrypt. Refused, with nothing stored: a blank,
  101-character or line-broken name; a name equal to another endpoint's that is not deleted (case ignored; a deleted
  one's is allowed); an empty, `http`, relative or 2049-character address, one with a user name or password, or with a
  fragment; no event; a missing or wrong code (a wrong code counts on the sign-in lock, and the 5th locks it for 15
  minutes); a 6th endpoint that is not deleted. — *Evidence:* plan 0024, Criterion ↔ test map (AC-1) and VERIFY rounds 1–3 (AC-1, PASS; en and tr and through the API: keys exactly `id` and `secret`, `anhr_whsec_` + 43 base64url characters, `no-store`; the list's fields with `?…` for the query, *None*, *Active*; only `w1.` sealed values, `pg_dump` clean; every refusal with nothing stored, the lock after 5 wrong codes, the cap before the code, parallel 5th / 6th; rounds 2–3 re-ran the 45 checks); deliberate break B9 caught
- [x] AC-2 — Registration refuses ("not allowed") a host that resolves to, and an IP literal in, at least one address
  of every refused range of Clarify — IPv4 and IPv6, `169.254.169.254` and `fd00:ec2::254`, and IPv4 private and
  loopback addresses written as IPv4-mapped, NAT64, 6to4 and Teredo IPv6 — and a host with one public and one private
  address; a host that does not resolve is refused as "not found"; `localhost` is refused. At send time: a host that
  resolved to a public address at registration and resolves to a private one now is not contacted and the attempt is
  recorded *Address not allowed* (the stub receiver gets no request); the connection is made to the address that was
  checked; a `301`/`302`/`307`/`308` answer is a failed attempt (*Redirect not followed*) and its location gets no
  request; no proxy is used. The development receiver setting is honoured only in the Development environment; set in
  any other environment, the product refuses to start. — *Evidence:* plan 0024, Criterion ↔ test map (AC-2) and VERIFY rounds 1–3 (AC-2, PASS; 91 registration probes in round 1, 106 in round 2 with review r1 L-4 and VERIFY F-4, every refused range as a resolving name and an IP literal, the metadata addresses, embedded IPv4, mixed public / private, `localhost`; send-time rebinding recorded *Address not allowed* with the stub untouched; 301 / 302 / 307 / 308 not followed; a logging proxy never used, a private-network canary never reached; the development receiver only in Development, start refused elsewhere; Info-2 triaged noise); deliberate breaks B1, B1c, B2, B2b, B2c, B3, B3b (F-1, fixed), L4, F4 caught
- [x] AC-3 — With endpoints subscribed to both events, one to each, one *Disabled*, one *Deleted*, and an endpoint of
  another organization: adding an application by hand, importing a CSV of 3 rows, a forward move, a step back and a bulk
  move of 2 queue exactly one event per application and action for each *Active* endpoint subscribed to its type, and
  none for the others; an archive, a restore, an engine run, a refused move and a refused import queue none; the event
  and its deliveries are saved in the action's transaction (a failure after queuing leaves neither the action nor the
  event); an organization with no subscribed endpoint queues no event; an endpoint whose receiver is down does not slow
  or change the action. — *Evidence:* plan 0024, Criterion ↔ test map (AC-3) and VERIFY rounds 1–3 (AC-3, PASS; add by hand, a CSV of 3, forward, back and a bulk move of 2: one event per application and action, one delivery per subscribed *Active* endpoint, none for disabled, deleted or another organization's; archive, restore, an engine run, refused move and import none; the rollback leaves neither; no subscriber none; a refusing receiver does not slow the add — 11–13 ms vs 12–15 ms); break B5 an equivalent change (Info-1, round 1)
- [x] AC-4 — The stub receiver gets, per delivery, a `POST` with `Content-Type: application/json`, the event-id,
  timestamp and signature headers, and a body holding exactly `id`, `type`, `version` (`1`), `occurred_at` (UTC, to the
  second) and `data` with the position's and candidate's business ids and `stage` (`application.created`) or `from` and
  `to` (`application.stage_changed`) as stage codes — no other field. With a candidate whose name, e-mail, phone, a CV
  with a distinctive phrase, a move rationale, a move note and a move reason are seeded, the raw body and headers hold
  none of them, no organization id and no product text. The signature equals hex HMAC-SHA256 under the shown secret over
  `<timestamp>.<body>`; a retried delivery keeps the same event id and body bytes with a new timestamp and signature;
  a body over 16 KB is refused before sending (unit test). — *Evidence:* plan 0024, Criterion ↔ test map (AC-4) and VERIFY rounds 1–3 (AC-4, PASS; `POST`, the exact header set, the body exactly `id`, `type`, `version`, `occurred_at`, `data`; none of the seeded personal texts, no organization id or product text in the raw bodies and headers; signatures verified independently; a retry keeps id and bytes with a new timestamp and signature); deliberate breaks B13, B14, B15 caught
- [x] AC-5 — A `2xx` answer makes the delivery *Delivered* after one attempt. A `500`, a `404`, a refused connection,
  a TLS failure and an answer later than 10 seconds each fail the attempt and are tried again 1 minute, 5 minutes,
  30 minutes, 2 hours and 6 hours later (not before; controlled clock); after the 6th failed attempt the delivery is
  *Failed* and never sent again; a receiver answering `200` on the 3rd attempt ends *Delivered* with 3 attempts. The
  answer's body (a large one with a distinctive phrase) is never read into memory beyond its headers and is stored
  nowhere. A delivery queued before the product stops is sent after it starts again; two workers running together send
  each delivery once; a claim not finished within 2 minutes is taken again (at-least-once, same id and body). — *Evidence:* plan 0024, Criterion ↔ test map (AC-5) and VERIFY rounds 1–3 (AC-5, PASS; 2xx *Delivered* after 1; 500, 404, refused connection, TLS failures, an 11 s answer each failed and retried at 60 s and 300 s live, stored 1800 / 7200 / 21600 s, *Failed* after 6 and never again; a body never read (round 2: 74,000 of 200 MB pushed before close); restart; lease takeover 121.2 s after a killed process with the same id and body; 250 + 105 deliveries sent once each by two processes; review r1 L-1, VERIFY F-3, F-5 fixed in fix round 1); deliberate breaks B6, B6b (F-2, fixed), B8, B8b, B16, B22 (F-3, fixed), L1, F5 caught
- [x] AC-6 — With 100 events queued for one endpoint, at most 60 attempts reach it within any one minute and the rest
  are delivered in the next minutes without counting as failures; while one endpoint's receiver takes the full 10
  seconds on every attempt, another endpoint of the same or another organization receives its deliveries in the same
  worker pass. — *Evidence:* plan 0024, Criterion ↔ test map (AC-6) and VERIFY rounds 1–3 (AC-6: PASS in round 1, FAIL in round 2 — F-8 = review r2 Low-1, fixed by A-20 in fix round 2 — PASS in round 3: 100 + 5 and 250 deliveries at most 60 in any 60 s window, the rest delivered later without failing; in F-8's scenario a third organization served in 4,009 ms with one process and 1,606 ms with two (round 2: 88.0 / 88.4 s), 232–3,998 ms in the triage's; never more than 2 endpoints held per organization, never one endpoint under two leases, one request in flight per endpoint); deliberate breaks B7, B7b, M1-cap, A20-held, A20-alone, A20-twolanes, M1-timedout, M1-nulls caught; M1-turns caught by `F9_…` (fix round 3, VERIFY r3 F-9); B6b now an equivalent change (Info-8)
- [x] AC-7 — The delivery log of an endpoint lists its newest 100 deliveries (of 105), newest first, each with event
  id, type, time, status, attempts, last outcome with its time and, for a pending one, the next attempt's time — and its
  raw answer holds no payload field, business id, signature or secret. The list's *Last delivery* shows the newest
  delivery's time and status, *None* before the first. Registering, disabling, enabling and deleting each append one
  change record (actor, time, endpoint, kind; no address or secret); each attempt appends one attempt record; the
  database refuses to update, delete or empty the change, event and attempt record tables. — *Evidence:* plan 0024, Criterion ↔ test map (AC-7) and VERIFY rounds 1–3 (AC-7, PASS; 100 of 105, newest first, the listed fields only, no payload field, business id, signature or secret, `no-store`; *Last delivery* the newest's time and status, *None* before; one change record per register, disable, enable, delete without address or secret; one attempt record per attempt; UPDATE / DELETE / TRUNCATE refused on the three record tables, and DELETE on endpoints and deliveries (VERIFY Info-5, fixed); VERIFY F-6 fixed)
- [x] AC-8 — Disabling an *Active* endpoint (no code) cancels its pending deliveries (none is sent afterwards) and
  queues no new event for it; enabling it needs a current code (wrong code counts on the lock) and queues only events
  after it; deleting (no code) cancels its pending deliveries, removes its encrypted secret from the database, shows
  *Deleted* with who and when and keeps its delivery log; a deleted endpoint cannot be enabled, disabled or deleted again
  (refused as already deleted). HR Specialists, HR Managers, Hiring Managers and Employees get 403 on every webhook
  request and see no **Webhooks** menu item; another organization's endpoint id answers 404 on every request, the
  delivery log included. — *Evidence:* plan 0024, Criterion ↔ test map (AC-8) and VERIFY rounds 1–3 (AC-8, PASS; disable without a code cancels waiting deliveries, none sent, nothing queued while disabled, again 409; enable without a code 400, wrong 401 counted on the lock, current 200, only later events sent; delete without a code cancels, removes the sealed secret, *Deleted* with who and when, log kept, every later action refused as already deleted; the four other roles 403 on every request and no menu item; another organization's endpoint 404 on every request, the log included); deliberate breaks B10, B11, B17, B19 caught; B12 an equivalent change (Info-1)
- [x] AC-9 — With logging at Trace level, across registering, a delivered, a failed, a redirected and a refused-address
  attempt, disabling, enabling and deleting, no log line, exception message, problem answer or record holds the signing
  secret, its encrypted value, the address's query string or the payload's business ids; outbound calls go through a
  client without logging handlers (an architecture test pins it, planted violation caught). — *Evidence:* plan 0024, Criterion ↔ test map (AC-9) and VERIFY rounds 1–3 (AC-9, PASS; Trace logs of every round — round 3: 463,061 + 131,486 lines — hold none of the shown secrets, sealed values or their parts, query tokens or business ids (603 in round 3), only EF's `@token=` parameter; records clean; VERIFY F-7 fixed in fix round 1, the framework's download-name line is B-198; `WebhookRulesTests` with planted violations); deliberate breaks B4, F7 caught
- [x] AC-10 — The **Webhooks** screen, the add dialog (with its secret step), the disable, enable and delete dialogs and
  the **Delivery log** screen show every state listed in User experience (loading; none; active, disabled and deleted
  endpoints; five endpoints; error with retry; no permission; form, each field error, address refused, host not found,
  wrong code, locked, checking with a second press ignored, limit reached meanwhile, server error, secret step with copy
  and copied; confirm, working, already changed meanwhile, server error; enable's code states; delivery log loading,
  none, delivered, pending with next attempt, failed, cancelled, error, not found) in English and Turkish within the
  brief's frame at 360, 768, 1024 and 1440 px without page-level horizontal overflow; dialogs are labelled, trap and
  return focus; the events fieldset has a legend; results and errors are announced; every control works from the
  keyboard and nothing is shown by colour alone. Every new key sits in a `webhooks.*` group of both locale files
  (placed as the catalogue test requires), uses only strict `{{name}}` placeholders, and is in the text catalogue. — *Evidence:* plan 0024, Criterion ↔ test map (AC-10) and VERIFY rounds 1–3 (AC-10, PASS; 156 shots `0024-01` … `0024-156`, en + tr, every listed state at 1440 px and the list, form, field errors, secret step, the three confirms and the delivery log at 360 / 768 / 1024 px, no page-level overflow, compared with the spec's design reference (the brief draws no administration screen); round 2 replaced 18 for fix round 1 (F-6, Info-3, Info-4a), round 3 replaced 10 for fix round 2 (Info-6: the endpoint name keeps its typed case); labels, legend, focus trap and return, announcements; `TextCatalogueTests`); deliberate breaks B19, B20, F6, Info4a caught

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed (`docs/security.md`: webhooks — destinations, signing,
  secret storage, delivery; `docs/domain.md`: terms; `docs/architecture.md`: the background worker, the module, the
  worker's listed bypass of A7, B-4's decision for this feature; the integration reference: events, headers,
  signature, retries; `docs/security.md` residuals: the lane bound while a send is cancelled, B-199, and the clock
  deployment assumption, B-205)
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 3, each R-08 wording, no acceptance criterion changed (fix round 1: the local-use NAT64 prefix `64:ff9b:1::/48` added to Clarify's refused ranges — review r1 L-4, a refused range only strengthens AC-2; fix round 2, A-20: Clarify's Volume bounds and Limits state the lane rules — one lane per endpoint, 2 per organization across every process, no exception; ship: Volume bounds' last sentence qualified as `docs/security.md` states it — "while the process has a lane free (8 per process)", review r3 Low-2). Amendments A-1 … A-20 are plan-only (R-07) |
| Fix rounds | 3 (fix round 1: review round 1 + VERIFY round 1 — M-1, L-1, L-2, L-3 = F-1, L-4, L-5, I-1, F-2 … F-7, Info-1 (doc), Info-3, Info-4a, Info-5; A-18, A-19; the unmerged migration edited in place. Fix round 2: review round 2 + VERIFY round 2 — Low-1 = F-8 (Medium, AC-6 FAIL live), Low-2, Low-3, Info-2, Info-3, Info-6; A-20, the cap rule's simplification. Fix round 3 (test only, at ship): VERIFY r3 F-9 — one test, no production code). Review rounds: 3. VERIFY rounds: 3 (round 1: AC-1 … AC-10 PASS with F-1 … F-7; round 2: AC-6 FAIL (F-8), the rest PASS; round 3: AC-1 … AC-10 PASS with F-9) |
| Review findings: real / noise / deferred | 25 / 6 / 3 (34 findings = the rows of the plan's triage tables. Counting rule: one row is one finding; a duplicate pair counts once — review r1 L-3 = VERIFY F-1 and review r2 Low-1 = VERIFY F-8 are one row each. Round 1 (review r1 + VERIFY r1): 20 rows — 17 real (M-1, L-1, L-2 — investigated, then real —, L-3 = F-1, L-4, L-5, I-1, F-2, F-3, F-4, F-5, F-6, F-7, Info-1 — real as documentation for the B5 claim, its B1b / B12 parts noise within the same row —, Info-3, Info-4a, Info-5), 2 noise (I-2, Info-2), 1 deferred (Info-4b → noted under B-194). Round 2 (review r2 + VERIFY r2): 8 rows — 6 real (Low-1 = F-8, Low-2, Low-3, Info-2 as documentation, Info-3, Info-6), 2 noise (Info-1, Info-7), 0 deferred. Round 3 (review r3 + VERIFY r3): 6 rows — 2 real (review r3 Low-2, VERIFY F-9), 2 noise (VERIFY Info-8, Info-9), 2 deferred (review r3 Low-1 → B-199, Info-1 → B-205)) |
| Regressions introduced | 2 — rule: a defect that a fix round's own change introduced, found by a later review or VERIFY round. (1) **Review r2 Low-1 = VERIFY F-8** (Medium, AC-6 FAIL live): fix round 1's A-19 lifted the per-organization lane cap when an organization was "alone" in the process; that exception let a briefly lone slow organization take every lane (a third organization waited 88 s). BUILD's claim had no fairness at all (M-1), but the "alone" exception and its failure mode are fix round 1's own — counted. (2) **VERIFY r3 F-9** (Low, test gap): fix round 2 replaced fix round 1's alone test, which was the only test that pinned turns across organizations, so the M1-turns break went green. No behaviour failed (the order is correct, as observed live and pinned now by `F9_…`), but the finding was triaged real and the lost pin is fix round 2's own change — counted, as a test-coverage regression rather than a product one. Review r3 Low-1 (a cancelled in-flight send leaves `held`) is not counted: it is a bounded gap in rules the fix rounds added (BUILD had no per-organization cap and no one-lane rule, so nothing that held before fails), multi-process only and at most one attempt per disable or delete; triaged defer, B-199, a residual in `docs/security.md` |
| Bugs escaped to production | 0 (not deployed yet) |
| CI re-runs | 0 — every CI run on the branch completed on attempt 1, each observed with `gh run view`; one pair failed for real and was fixed, not re-run: `e5f3499` (push 47748814114, pull_request 47748820696) failed at the secrets step on a test fixture (fixed in `9522dca`; the local step scanned 0 commits in a worktree, B-197). Through `1db278a` (push 47791523288, pull_request 47791530116) green. The ship head's two runs are recorded in the PR once they have completed, never before |
| Notes (process) | The cap rule for sensitive specs applied at fix round 2: after fix round 1's fairness change (A-19) left a Medium (F-8), the lane rules were simplified (A-20: one lane per endpoint and 2 per organization across every process, no exception) instead of patching the exception; round 3 found only Low / Info. Its stated cost: a lone organization drains through 2 lanes while others stay idle (about 12.6 requests a minute against 9.5 s receivers in VERIFY round 3). Fix round 3 is test-only and went straight to SHIP without another review or VERIFY round (the change is one test, seen red under the break and green on the code). For the human at SHIP: B-199 and B-205 matter only with several processes; B-197 makes the local secrets step a false green in a worktree, so CI is the scan of record |
