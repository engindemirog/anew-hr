# Backlog — deferred findings

Findings a human triaged as **defer**: real, but fixed later by decision (`workflows/feature-development.md`,
step 7). Nothing lands here without that decision; noise is rejected in the triage record, not parked here.

- A criterion moved out at the ship gate (R-08, `→ moved to B-<n>`) lands here too, by the
  human's ship decision; the entry names the spec and criterion.
- One entry per finding, newest last. Delete the entry in the commit of the work that closes it.
- An entry that grows into new behavior becomes a spec (`specs/active/`), not a fix.

<!-- Format (labels stay English):
- **B-<n>** — <finding, one line> — Source: spec <NNNN>, review round <n> (<file:line>) — Severity: <…>
  — Recommendation: <the reviewer's action> — Deferred by: <name>, <YYYY-MM-DD>, <why>
  A decision deferred at bootstrap (its REPORT) uses Source: bootstrap <YYYY-MM-DD>.
-->

- **B-1** — Candidate portal richness: form only or candidate account? — Source: bootstrap 2026-12-04 (domain brief §9) — Severity: open decision
  — Recommendation: form + one-time e-mail magic link for status and deletion requests; no passwords (meets KVKK rights, small attack surface) — Deferred by: Engin Demiroğ, 2026-12-04, decided in the ATS spec's ANALYZE (week 3)
- **B-2** — CV parsing depth; LinkedIn-style import, how far legally? — Source: bootstrap 2026-12-04 (domain brief §9) — Severity: open decision
  — Recommendation: v1 parses PDF, DOCX, TXT only; no LinkedIn scraping/import; a candidate may give a profile link as text — Deferred by: Engin Demiroğ, 2026-12-04, decided in the ATS spec's ANALYZE (weeks 3–4)
- **B-3** — Masking limits: identity leaking through free text ("I was CTO at X") — Source: bootstrap 2026-12-04 (domain brief §9) — Severity: open decision (S2)
  — Recommendation: v1 redaction pass for name, e-mail, phone, URL; company names stay (they are evidence); residual risk stated in the UI — Deferred by: Engin Demiroğ, 2026-12-04, decided in the engine spec's ANALYZE (week 6)
- **B-4** — Engine evaluation synchronous or queued? — Source: bootstrap 2026-12-04 (domain brief §9) — Severity: open decision
  — Recommendation: queued, Postgres outbox + background worker (no extra infrastructure; cost and volume stay controllable) — Deferred by: Engin Demiroğ, 2026-12-04, decided in the engine spec's ANALYZE (week 6)
- **B-5** — Feature differences between self-host and SaaS? — Source: bootstrap 2026-12-04 (domain brief §9) — Severity: open decision
  — Recommendation: none in code, configuration only (SaaS offers a managed LLM as one provider option) — Deferred by: Engin Demiroğ, 2026-12-04, decided in the infrastructure spec's ANALYZE (weeks 1–2)
- **B-6** — Transparency report: does the override rate count labels or decisions? — Source: bootstrap 2026-12-04 (domain brief §9) — Severity: open decision
  — Recommendation: two rates, label-level (human-changed rows / all rows) and decision-level (decisions against the engine ranking / all decisions) — Deferred by: Engin Demiroğ, 2026-12-04, decided in the reporting spec's ANALYZE (week 9)
- **B-8** — Double caching: nArchitecture pipeline cache vs MEAI `UseDistributedCache` — Source: bootstrap 2026-12-04 (interview, architecture) — Severity: open decision
  — Recommendation: cache LLM responses only in MEAI (key: candidate + criterion + prompt template + engine version); record as an ADR — Deferred by: Engin Demiroğ, 2026-12-04, decided in the first engine spec
- **B-9** — The anonymous status endpoint attempts a database connection on every request; while the database hangs, cancelled attempts may linger — Source: spec 0001, review round 1 (I-3, `src/AnewHr.WebAPI/Controllers/SystemController.cs`) — Severity: Info
  — Recommendation: short output caching (e.g. 5 s) or rate limiting on the status endpoint before any public self-host/SaaS exposure — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no exposure in this slice
- **B-10** — The 3 s probe limit is held by behaviour only relative to `DatabaseProbeLimit` (a 4 s limit keeps behavioural tests green), and the integration timeout test checks no leak on its body — Source: spec 0001, VERIFY (QA findings 1–2, `tests/AnewHr.IntegrationTests/SystemStatusEndpointTests.cs`) — Severity: Low
  — Recommendation: add an absolute upper bound (elapsed < 3 s + 1.5 s) and the no-leak assertions to `Degraded_within_five_seconds_when_database_does_not_answer` — Deferred by: agent (delegated, ADR-0001), 2026-12-04, the unit pin `Probe_limit_is_three_seconds` holds the boundary today
- **B-11** — The default-deny rule considers only class request types; a `record struct` request would escape it — Source: spec 0001, VERIFY (QA finding 3, `tests/AnewHr.ArchitectureTests/ArchitectureRules.cs`) — Severity: Info
  — Recommendation: include value types and plant a struct request in the self-test — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no struct request exists
- **B-13** — Creating further tenants on one installation (SaaS operator onboarding); spec 0002 only creates the first tenant by one-time setup — Source: spec 0002, clarify — Severity: open decision
  — Recommendation: an operator-only flow, decided together with B-5 (self-host vs SaaS) — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no SaaS operator in v1 yet
  — Also (spec 0006, review round 1, I-1): the anonymous language list and texts (`GET /api/v1/languages`, `GET /api/v1/languages/{tag}/texts`) assume one organization per installation. Before a second organization exists, they must choose the organization per request (by host or sign-in link). The answer must then carry `Vary` on whatever chooses it, or be `private`, and the ETag must include the organization, so that no cache serves one organization's list to another.
- **B-16** — A start-up migration that fails (database down) heals only on restart; status then reports healthy while setup/sign-in fail — Source: spec 0002, review round 1 (L-1, `src/AnewHr.WebAPI/Program.cs`) — Severity: Low
  — Recommendation: retry the migration in a background service, or report pending migrations in status — Deferred by: agent (delegated, ADR-0001), 2026-12-04, self-host operators restart after an outage today
- **B-17** — `sign_in_throttles` keeps one row per sprayed e-mail forever — Source: spec 0002, review round 1 (L-2) — Severity: Low
  — Recommendation: purge rows with no failures and no lock older than 24 h, in a scheduled job — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no scheduler exists yet
- **B-18** — The log-capture self-test probes only a category without its own appsettings rule; a future category- or provider-named rule could hide framework Debug lines unseen — Source: spec 0002, review round 4 (I-1, `tests/AnewHr.IntegrationTests/Auth/PasswordSecrecyTests.cs`) — Severity: Info
  — Recommendation: also log Debug/Trace under `Microsoft.AspNetCore.Probe` in the same self-test when the file is next touched — Deferred by: agent (delegated, ADR-0001), 2026-12-04, correct today by provider-first rule order
- **B-19** — Rotating `Auth:SecretKey`: the stored secrets carry a key id (`k1.`), but no flow re-encrypts them under a new key — Source: spec 0004, PLAN (Risks, secret at rest) — Severity: Low
  — Recommendation: accept several keys by id, encrypt with the newest, re-encrypt on the next successful code; document the operator steps. Recovery codes are keyed from the same secret with no key id (review round 2, I-c): rotation must re-issue them or keep the old key for verifying; derive the AES key through HKDF too — Deferred by: agent (delegated, ADR-0001), 2026-12-04, one key per installation until the first operator asks
- **B-20** — Showing new recovery codes (regenerate) without switching the second factor off and on — Source: spec 0004, BUILD — Severity: Info
  — Recommendation: a "new recovery codes" action in My security that takes a current code and replaces the set — Deferred by: agent (delegated, ADR-0001), 2026-12-04, switching off and on gives a new set for the optional roles; the mandatory roles get a new set through an Administrator's reset and re-enrolment (spec 0007); self-service stays open
- **B-21** — Switching the second factor on needs only a live session; a hijacked session could enrol its own authenticator for an optional-role user — Source: spec 0004, review round 1 (L-2) — Severity: Low
  — Recommendation: require the password (or a sign-in within N minutes) to switch it on; meanwhile spec 0007's Administrator reset removes such an authenticator after the fact (remedy, not prevention: stays open) — Deferred by: agent (delegated, ADR-0001), 2026-12-04, a hijacked session already acts as the user
- **B-22** — The code step consumes a recovery code and resets the failure series before the pending session completes; a race can burn a code without signing in — Source: spec 0004, review round 1 (L-3) — Severity: Low
  — Recommendation: complete the session first, or run the three statements in one transaction — Deferred by: agent (delegated, ADR-0001), 2026-12-04, needs a parallel request on the same pending token
- **B-23** — After a parallel enrolment restart, confirming answers `second-factor.already-on` although the factor is still pending, and the web shows a generic error — Source: spec 0004, review round 2 (I-a) — Severity: Info
  — Recommendation: a distinct `second-factor.enrolment-restarted` code that the web answers by restarting enrolment — Deferred by: agent (delegated, ADR-0001), 2026-12-04, needs two enrolment screens of one person at once; never enables a wrong secret
- **B-25** — No forgotten-password flow for active users; an Administrator's deactivate and reactivate keeps the old password — Source: spec 0005, ANALYZE (Out of scope) — Severity: open decision
  — Recommendation: an Administrator-issued reset link reusing the setup link (single use, 72 h, hash at rest), which also ends the user's sessions; self-service reset by e-mail once e-mail sending exists — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no e-mail sending in v1; spec 0005 covers invited users only
- **B-27** — `.recovery-code-list` uses `list-style: none`, which drops the list role in WebKit/VoiceOver — Source: spec 0004, review round 5 (I-1) — Severity: Info
  — Recommendation: `role="list"` on the `<ol>` — Deferred by: agent (delegated, ADR-0001), 2026-12-04, label and codes are still read
- **B-29** — The built-in English and Turkish texts cannot be edited by an organization — Source: spec 0006, ANALYZE (Out of scope) — Severity: open decision
  — Recommendation: an organization override per key on top of the bundled text, reusing the translation screen — Deferred by: agent (delegated, ADR-0001), 2026-12-04, the product texts are maintained with the product
- **B-30** — No import or export of translation files — Source: spec 0006, ANALYZE (Out of scope) — Severity: open decision
  — Recommendation: export and import a flat key → text JSON per language, validated like the translation screen — Deferred by: agent (delegated, ADR-0001), 2026-12-04, the screen covers about 250 texts
- **B-31** — Right-to-left languages (Arabic, Hebrew, …) are refused; the layout is not mirrored — Source: spec 0006, ANALYZE (Out of scope) — Severity: open decision
  — Recommendation: `dir="rtl"` on the document for such a language, logical CSS properties throughout, then lift the refusal — Deferred by: agent (delegated, ADR-0001), 2026-12-04, needs a layout pass of every screen
  — Note (spec 0006, review round 1, I-2): the right-to-left subtag list is incomplete. It misses `prs`, `pnb`, `sdh`, `lrc`, `mzn`, `glk`, `bal`, `azb` and `nqo`, so those are accepted today and shown left to right. `ku` is refused even with `-Latn`, although Kurmanji is written left to right. When this is taken up, judge direction by the likely script (CLDR) rather than a hand-kept list.
- **B-32** — Language changes (add, remove, default, translations) are not in the audit log — Source: spec 0006, ANALYZE (Out of scope) — Severity: open decision
  — Recommendation: append records like 0005's change record if BR-08 is extended to settings — Deferred by: agent (delegated, ADR-0001), 2026-12-04, BR-08 does not list them
- **B-33** — No limit on the number of languages an organization adds — Source: spec 0006, ANALYZE (Out of scope) — Severity: Info
  — Recommendation: a configurable limit (for example 20) refused at Add — Deferred by: agent (delegated, ADR-0001), 2026-12-04, expected well under ten
- **B-34** — Change records written in the same instant have no total order (`Guid.CreateVersion7` is random within a millisecond) — Source: spec 0005, review round 1 (I-1) — Severity: Info
  — Recommendation: a `bigint` identity sequence column for order, when the record screens are built — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no screen reads the order yet
- **B-35** — The app connects as the table owner, which can disable the append-only trigger — Source: spec 0005, review round 1 (I-2) — Severity: Low
  — Recommendation: a least-privilege application role (DML only), migrations under the owner — Deferred by: agent (delegated, ADR-0001), 2026-12-04, needs deployment-time role setup
- **B-36** — At 360 px the Users table caption sits inside the scroll region and scrolls out of view when the table is scrolled right — Source: spec 0005, VERIFY round 2 — Severity: Low
  — Recommendation: move the caption text to the card heading outside `.table-scroll`, keeping the region's accessible name — Deferred by: agent (delegated, ADR-0001), 2026-12-04, cosmetic, no content lost
- **B-37** — An organization's only Administrator who lost both phone and recovery codes has no way back in: nobody else may reset their second factor — Source: spec 0007, ANALYZE (Out of scope) — Severity: open decision
  — Recommendation: an operator-side reset run on the host (a WebAPI command line verb taking the e-mail), writing the change record with an operator actor; documented for self-host operators — Deferred by: agent (delegated, ADR-0001), 2026-12-04, needs an operator actor in the record of changes; v1 organizations are advised to keep two Administrators
- **B-38** — `SecondFactorRepository.TryResetAsync` takes its row lock without requiring a current transaction; a future caller outside one would lose the lock and the atomicity of its two deletes — Source: spec 0007, review round 2 (Info-2) — Severity: Info
  — Recommendation: the same `CurrentTransaction is null` guard as `AdministratorGuard`, and run the repository tests inside a transaction — Deferred by: agent (delegated, ADR-0001), 2026-12-04, the one production caller is inside a transaction
- **B-39** — The web app has no error boundary: any throw during render blanks the whole app — Source: spec 0006, review round 1 (agent) — Severity: Low
  — Recommendation: a top-level error boundary with a styled, translated fallback (and a way to reload) — Deferred by: agent (delegated, ADR-0001), 2026-12-04; M-1 removes the known trigger
- **B-40** — While a dialog saves, the focused confirm button is disabled and focus drops to `<body>` (shared `Dialog`, spec 0005) — Source: spec 0007, VERIFY round 1 (Info-1) — Severity: Info
  — Recommendation: keep focus on the busy button (`aria-disabled` instead of `disabled` while busy) or move it to the dialog — Deferred by: agent (delegated, ADR-0001), 2026-12-04, focus stays inside the dialog's frame and returns on close
- **B-41** — A position's unit is plain text until a Workforce module owns Units — Source: spec 0008, ANALYZE (Clarify, Unit) — Severity: open decision
  — Recommendation: the Workforce (org chart) spec introduces Unit records, maps each organization's distinct position unit texts to units in its migration, and replaces the text with a reference — Deferred by: agent (delegated, ADR-0001), 2026-12-04, no Workforce module exists; designing the org chart in passing was rejected
- **B-42** — Changing an *Open* position (posting text, hiring manager) is not possible in spec 0008 — Source: spec 0008, ANALYZE (Constraints) — Severity: open decision
  — Recommendation: decide together with criteria extraction and applications: a posting-text change re-runs the converter and flags existing assessments as made against an older text; a hiring manager change is allowed and recorded — Deferred by: agent (delegated, ADR-0001), 2026-12-04, its effect on criteria and applications belongs to those specs
  — Also (spec 0008, review round 1, I-4): open, close and reopen do not re-check the hiring manager, so opening a position whose hiring manager is no longer eligible is allowed in 0008; decide this in B-42 — Deferred by: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- **B-43** — Text input containing U+0000 reaches PostgreSQL and is refused there (SQLSTATE 22021, answered 500); A-11's "no stored text holds the nesting marker" rests on the database — Source: spec 0006, review round 2 (Info-1) — Severity: Info
  — Recommendation: refuse control characters in every free-text field at validation (400), including `Placeholders.IsPlainText` and its client mirror — Deferred by: agent (delegated, ADR-0001), 2026-12-04, not exploitable; applies to every text field, not only translations
- **B-44** — The page's `lang` follows the chosen language while fallback text is in another language: CSS uppercase gives "SISTEM" for Turkish under `lang=de`, and screen readers use the wrong voice — Source: spec 0006, VERIFY round 1 (Info) — Severity: Info
  — Recommendation: set `lang` on elements whose text came from a fallback language (i18next `resolvedLanguage` per key), or limit uppercase to tags whose language matches — Deferred by: agent (delegated, ADR-0001), 2026-12-04, partial translations are a transient state
- **B-45** — With two tabs and a reload, the tab's language-picked marker can adopt a language other than the one shown at sign-in (`LanguagesProvider` adoption guard) — Source: spec 0006, review round 4 (L-1, I-1, I-2) — Severity: Low
  — Recommendation: add `picked === i18n.language` to the adoption guard with one test; reword the stale comment at `LanguagesProvider.tsx:93`; in the "default" no-save test, wait for the marker to clear before the sentinel round trip — Deferred by: agent (delegated, ADR-0001), 2026-12-04, narrow (two tabs + reload) and the language was still picked in that tab
- **B-49** — Position change records have no deterministic tie-breaker: records written in the same instant have no defined order for a future reader — Source: spec 0008, review round 2 (Info-1) — Severity: Info
  — Recommendation: when a history or audit reader of position change records is specified, it orders with a deterministic tie-breaker such as a sequence or insertion order, never Kind — Deferred by: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05, no reader of the records exists in 0008
- **B-50** — At 360 px the native hiring-manager select cuts off the long Turkish "(artık işe alım yöneticisi değil)" label of a draft whose hiring manager is no longer eligible (S-09 tr 360) — Source: spec 0008, VERIFY round 1 (Info-4) — Severity: Info
  — Recommendation: when the form is next touched, show the no-longer-eligible note as text beside or under the select instead of inside the option label, so it wraps at any width; the field's error text already names the problem — Deferred by: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05, platform rendering of a native select, the error below the field still says what is wrong
