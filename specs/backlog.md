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
