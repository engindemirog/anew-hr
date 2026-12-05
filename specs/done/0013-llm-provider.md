# Spec 0013 — LLM provider (BYO-key) and the prompt boundary

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0013-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0013)
- Branch / worktree: `feature/0013-llm-provider` · `anew-hr-0013`

## Intent

The Evidence-Based Candidate Engine needs a language model, and ANEW HR brings none of its own: each
organization brings its own provider account and key (BYO-key), so its data goes only to a provider it
chose and pays for. A System Administrator needs to set up that provider once — which provider, which
model, which key — check that it works, and replace or remove the key later, without the key ever being
readable again by anyone, in the product, its logs or its database. Before any engine feature exists,
the product also needs one guarded door through which every engine call must pass: it lets only
permitted, masked fields reach the model, accepts only answers that match their expected shape (and
says "engine unavailable" instead of guessing), and leaves an audit entry for every call. Success
means:
- an Administrator sets up Claude with their key in a minute and sees at once whether it works;
- after saving, the key is never shown, returned, logged or stored readable — only its last four
  characters are shown;
- no code path can put a candidate's name, contact data or consent dates into a prompt, and the build
  fails if one tries;
- every engine call is in the audit log, with the model that answered and no prompt content.

It deliberately does not build any engine feature — the posting-to-criteria converter (backlog B-47)
and the match matrix (backlog B-74) are the next specs and use what this one builds. Other providers
than Anthropic Claude, usage and cost reporting, and an installation-wide key are later work.

Clarify decisions — agent (delegated, ADR-0001), 2026-12-05 (sensitive area S7, with S2, S4, S5 and S6
touched: answered by the agent and written here, as ADR-0001 allows):
- **Who.** Only Administrators see and change the provider set-up and run a connection test (the
  System Administrator persona, `docs/domain.md`). HR roles, Hiring Managers and Employees get no
  access, not even to whether a provider is set up. No role is a superuser.
- **One provider per organization.** Each organization has at most one provider set-up: provider,
  model, key. Its engine calls use only its own key; no organization's key is ever used for another
  (S4). There is **no installation-wide key** and no fallback: without a set-up, engine features say
  "engine not configured" (backlog B-78 for an operator-provided key). Rejected: an installation key
  in configuration (it would bill one account for every organization and send every organization's
  data under it).
- **Providers and models.** The product offers a fixed list, so the engine version stamped on every
  result names a model the product was built and checked against. This slice offers one provider,
  **Anthropic (Claude)**, with two models: **Claude Opus 5.5** (`claude-opus-5-5`, the default) and
  **Claude Sonnet 5.5** (`claude-sonnet-5-5`). The provider is a choice in the set-up, not a fixed
  part of the product, so OpenAI, Azure OpenAI or a local Ollama model can follow as additions
  (backlog B-75). Rejected: a free-text model name (a typo or a retired model would only fail at the
  first real call, and results would carry unverified model names); offering a cheaper model now (no
  evaluation yet shows it holds the evidence quality; backlog B-79).
- **The key.**
  - It is entered once, in a password field, and is **never shown again**: no answer of any request
    carries it, only its **last four characters** ("•••• 7Qx2"). The audit log does not even carry
    those.
  - It is stored **encrypted** with the installation's secret key (the one that already protects the
    second-factor secrets, spec 0004), bound to its organization, so a stored key copied to another
    organization cannot be decrypted. Rejected for now: ASP.NET Data Protection, which
    `docs/security.md` names today — its key ring is a second secret store on a volume that must be
    backed up and, on Linux, is unencrypted by default; one installation key with one backup rule is
    simpler and as strong. `docs/security.md` is updated with this decision; a KMS for SaaS and
    rotating the installation key are backlog B-76 (with B-19). Losing the installation key loses the
    stored provider keys; an Administrator enters the key again (unlike second factors, nothing is
    locked out).
  - Accepted keys: 20 to 300 characters after trimming, with no spaces or control characters. No
    provider-specific prefix is checked (formats change); the connection test is the real check.
  - **Replacing** the key asks for the new one; the old one is overwritten. Changing only the model
    keeps the key. **Removing** the set-up (after a confirmation) deletes the stored key for good.
  - The key never appears in a log line at any level, an error answer, an audit entry or telemetry —
    including while saving, while testing and when the provider refuses it (S7).
- **Connection test.** A button on the set-up screen. It asks the provider whether the key works and
  the chosen model is available — **without sending a prompt or any organization data**, so it costs
  nothing. Outcomes: *Connected*, *Key rejected*, *Model not available*, *Provider unreachable*
  (including no answer within 15 seconds), *Rate limited*. The screen keeps the last outcome with its
  time; a new key or model resets it to *Not tested*. A result is kept only for the key and model it
  tested: if the set-up changed while the test ran, the tester sees the result but it is not kept.
  Saving does not require a passing test (the provider may be briefly down); the screen shows the
  state instead.
- **The prompt boundary (S2, S7).** Every engine call of the product goes through **one gateway**;
  nothing else may talk to a provider. What a call may send is written as a *prompt input* made only
  of permitted parts: texts from listed sources (today: a position's posting text, a criterion's text
  and note; later: evidence passages, each added by name), numbers, choices from fixed lists, and
  business ids. Free text of an unlisted source, dates, and anything about a person's identity — name,
  e-mail, phone, consent and its dates, age, gender, photo — **cannot be written as a prompt input at
  all**, and the build fails (an architecture rule with a planted violation) if a prompt input tries,
  or if any code other than the gateway reaches a provider. Prompt data is sent separated from the
  instructions, as data (`docs/security.md`, Prompt injection). Rejected: filtering personal data out
  of free text at call time (a filter misses; a type that cannot hold it cannot leak it). Identity
  leaking through evidence text itself ("I was CTO at X") stays backlog B-3.
- **Answers (BR-05).** Each engine task declares the exact shape of its answer. An answer that is not
  exactly that shape — not JSON, a missing or extra field, a value outside its list, plain prose — is
  **rejected and asked again, at most twice** (three attempts). After the third, the result is
  **Engine unavailable** (invalid answer). A shape-valid answer on the second or third attempt is
  accepted. Nothing is ever filled in, defaulted or guessed. A provider failure gives *Engine
  unavailable* with its reason — not configured, key rejected, model not available, unreachable, rate
  limited, time limit (each attempt at most 120 seconds) — after at most two quick retries for the
  passing ones (unreachable, rate limited) and none for the others. *Engine unavailable* is a result
  the caller shows to a human; it never changes an application (BR-01).
- **Audit (S6, BR-08).** Every engine call — a connection test or a gateway call — appends exactly one
  entry to the organization's audit log (spec 0011): who started it, when, its purpose (today
  *Connection test*; later *Criteria suggestion*, *Match assessment*), the provider, the model, the
  engine version (the product version and the version of the task's instructions), the outcome, the
  number of attempts and the duration. It holds **no prompt, no answer, no key, and no personal
  data**. Setting up the provider, replacing the key, changing the model and removing the set-up each
  append one entry too (provider and model only). The log only grows (0011).
- **Tests and the real provider.** No automated test sends anything to a real provider: every test
  uses a fake provider, and a request that would leave the process fails the test. One manual check
  with a real key — set up the provider on a running development installation and press *Test
  connection* — is written down in `docs/testing.md` for whoever holds a key. The shape of the request
  the product sends to Claude (model, schema, data separated from instructions) is checked offline.
- **Two Administrators at once.** A change based on an outdated view of the set-up is refused with
  "changed meanwhile", as elsewhere in the product.

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- whether "last four" also goes to the audit log (no);
- what a connection test sends and costs (no prompt, nothing);
- a test racing a key replacement (result shown, not kept);
- whether a cheap model is offered (not yet, B-79);
- whether saving requires a passing test (no);
- transient provider errors against the BR-05 retry budget (separate, both bounded);
- the per-attempt time limit and the test's limit;
- what the engine does with no set-up (engine unavailable, not configured);
- whether an installation key may stand in (no);
- what losing the installation secret key means for provider keys;
- whether a dated field could slip into a prompt as text (no free `string`, no dates);
- that the gateway has no product caller yet, so its criteria are proved by tests;
- that the screen is not drawn in the brief.

None left open.

## Requirements

1. An Administrator sets up the organization's engine provider: provider (*Anthropic*), model (*Claude
   Opus 5.5*, preselected, or *Claude Sonnet 5.5*) and key. Afterwards they see the provider, the model,
   the key as its last four characters, and the last connection test with its time (or *Not tested*).
2. An Administrator replaces the key (entering the new one), changes the model (keeping the key) or
   removes the set-up after a confirmation; removal deletes the stored key for good. A change based on
   an outdated view is refused with "changed meanwhile".
3. Saving is refused, with the reason at its field and nothing changed, for an unknown provider or
   model, or a key that is empty, shorter than 20 or longer than 300 characters after trimming, or holds
   a space or control character.
4. The key is never returned, shown, logged or written to telemetry or the audit log, and is stored
   only encrypted, bound to its organization (Clarify, The key).
5. An Administrator runs a connection test; it sends no prompt and no organization data and ends in one
   of the outcomes of Clarify, Connection test, kept with its time only for the key and model it tested.
6. Only Administrators may read or change the set-up or test it. Every other role is refused. Each
   organization's set-up and key are used only for its own engine calls (S4, BR-09).
7. Every engine call passes one gateway, which sends only a prompt input built from permitted parts
   (Clarify, The prompt boundary), with data separated from instructions. Verification fails when a
   prompt input could hold anything else, or when other code reaches a provider.
8. The gateway accepts only answers of the task's declared shape, re-asks at most twice, and otherwise
   gives *Engine unavailable* with a reason; provider failures and a missing set-up give *Engine
   unavailable* too (Clarify, Answers). It never fills in or guesses a value.
9. Every engine call and every set-up change appends exactly one audit log entry as in Clarify, Audit,
   with no prompt, answer, key or personal data; refused actions append none.
10. No automated test reaches a real provider; the manual real-key check is documented.
11. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Sidebar → **Engine provider** (Administrators only, after Languages, with its own icon) → the
    **Engine provider** screen.
  - *Not set up:* a card explains that the candidate engine needs a provider account of the
    organization's own, that the key is stored encrypted and never shown again, and that candidate
    identity never reaches the provider; a form with **Provider** (a list holding *Anthropic*), **Model**
    (a list, *Claude Opus 5.5* preselected) and **API key** (a password field, no autofill) →
    **Save** → the set-up card.
  - *Set up:* a key-value card (as brief Screen 1's "Değerlendirme bilgisi" card): provider, model, key
    "•••• 7Qx2", last test (outcome badge and time, or *Not tested*), last changed. Actions:
    **Test connection** (primary), **Change model**, **Replace key**, **Remove**.
    - **Test connection** → the button shows it is running → the outcome badge and time, announced.
    - **Change model** opens a dialog with the model list → **Save**.
    - **Replace key** opens a dialog with an empty password field → **Save**; the card shows the new last
      four and *Not tested*.
    - **Remove** opens a confirmation dialog ("The stored key is deleted for good; engine features stop
      until a provider is set up again") → **Remove** → the not-set-up state.
- **States.**
  - Screen: loading · not set up (form) · set up (card) · error with retry · no permission (every role
    but Administrator).
  - Set-up form and dialogs: form · field errors · saving · changed meanwhile (with reload) · server
    error.
  - Connection test: running · *Connected* · *Key rejected* · *Model not available* · *Provider
    unreachable* · *Rate limited* · *Not tested* · server error.
  - Remove dialog: confirm · removing · changed meanwhile · server error.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5. The brief draws no
  administration screen; this one follows its frame like spec 0006's Languages screen: the key-value
  card of Screen 1 for the set-up, the brief's pill badges for the test outcome (*Connected* green,
  *Rate limited* and *Not tested* amber/grey, the refusals red; the word always shown), spec 0005's
  dialog, and Screen 1's violet notice strip for the line "Candidate identity never reaches the
  provider." Visuals are not invented beyond these.
- **Accessibility.**
  - Every field is labelled; the key field says that the key is not shown again.
  - Dialogs trap focus, close with Escape and return focus to the control that opened them.
  - A running test, its outcome, saves, refusals and errors are announced; every action works from the
    keyboard.
  - An outcome is never shown by colour alone.

## Constraints & out of scope

- Sensitive area: S7 — LLM provider keys (BYO-key) and the prompt boundary: key storage and display,
  what data may reach the prompt.
- Sensitive area: S2 — masking (BR-04): the prompt boundary keeps identity out of every prompt.
- Sensitive area: S4 — tenant isolation (BR-09): set-ups and keys are per organization.
- Sensitive area: S5 — access control (RBAC): new Administrator-only requests.
- Sensitive area: S6 — audit log (BR-08): engine calls and set-up changes append to spec 0011's log.
- Sensitive area: S1 — candidate decisioning (BR-01, BR-05): touched only in that *Engine unavailable*
  and every engine answer are results for a human; nothing here changes an application.
- **Depends on:**
  - spec 0011 (pipeline stages and the audit log, `feature/0011-stages`), in BUILD and holding the
    migration slot (ADR-0002). This spec appends to 0011's audit log and adds its own migration, so its
    **BUILD starts only after 0011 ships**: it merges `main`, then generates its migration on top of
    0011's;
  - spec 0012 (least-privilege database role, `feature/0012-app-db-role`), approved, waiting: no order
    needed. Whichever ships second merges the other; a new append-only table carries the trigger and is
    covered by 0012's rights run;
  - specs 0003, 0004, 0005 and 0006 (visual language, the installation secret key, dialogs, the text
    catalogue), shipped.
- **Where later specs connect.**
  - **Posting-to-criteria converter** (backlog B-47): the first product caller of the gateway, with a
    prompt input built from a position's posting text; it adds the first real-provider check of
    structured answers.
  - **Match matrix** (backlog B-74): the gateway with criteria and evidence passages, Labels with their
    quotes (BR-02, BR-03), stamped with the engine version.
  - **Queued evaluation** (backlog B-4) and **caching** (backlog B-8) wrap the gateway; neither is
    needed for a single call.
- **Out of scope:** any engine feature (converter, matrix, interview kit); providers other than
  Anthropic (B-75); more models (B-79); an installation-wide or operator key (B-78); usage, token and
  cost reporting or spend limits (B-77); a KMS or rotating the installation key (B-76, B-19); response
  caching (B-8); queued calls (B-4); a screen to read the audit log (0011's B-65); streaming answers.
- **Limits:** one set-up per organization; key 20–300 characters; connection test 15 seconds; each
  gateway attempt 120 seconds; three attempts per answer.
- **Split:** proposed "0013a provider set-up" and "0013b gateway"; **kept as one** — agent (delegated,
  ADR-0001): the gateway cannot run without a set-up, the connection test is the first audited engine
  call, and the two share the S7 rules; together they fit ten criteria.

## Acceptance criteria

- [x] AC-1 — An Administrator saves a set-up (Anthropic, Claude Opus 5.5 preselected or Claude Sonnet 5.5, a key) and sees provider, model, the key as "••••" + its last four characters, and *Not tested*. They change the model (the key stays, the test resets to *Not tested*), replace the key (the new last four, *Not tested*), and remove the set-up after confirming (the not-set-up state; the stored key is gone from the database). A change from an outdated view is refused with "changed meanwhile" and the other change stays.
- [x] AC-2 — Saving or replacing is refused, with the reason at the field and nothing changed, for: an unknown provider; an unknown model; an empty key; a key of 19 or 301 characters after trimming; a key holding a space, a tab or another control character. Keys of 20 and 300 characters are accepted; leading and trailing spaces are trimmed.
- [x] AC-3 — The key never leaves: no answer of any request (save, read, replace, test, errors) contains it — only the last four characters; the stored value is not the key and decrypts only for its own organization (a value copied to another organization's set-up fails as "key rejected" without reaching the provider); no log line at any level, no error answer, no telemetry attribute and no audit entry holds the key or its last four, while saving, testing, and when the provider refuses the key.
- [x] AC-4 — *Test connection* ends in *Connected*, *Key rejected*, *Model not available*, *Provider unreachable* (also when the provider does not answer within 15 seconds) or *Rate limited*, shown and kept with its time. It sends no prompt and no organization data. A test with no set-up is refused. A test that ran while the key or model changed shows its outcome but does not keep it.
- [x] AC-5 — HR Specialists, HR Managers, Hiring Managers and Employees are refused every set-up request (read, save, change model, replace key, remove, test), see no Engine provider entry, and see the no-permission state on its address. Organization A's Administrator never sees or changes organization B's set-up, and an engine call of organization A uses only A's key; with A set up and B not, B's engine call is *Engine unavailable* (not configured).
- [x] AC-6 — Every engine call goes through the one gateway, whose input is a prompt input of permitted parts only, sent separated from the instructions. Verification fails — each proved by a planted violation — when a prompt input holds a plain text, a date or time, or a member named like a name, e-mail, phone, consent, birth date, age, gender or photo; when a prompt input refers to a candidate, user or other entity; and when any code other than the gateway reaches a provider client.
- [x] AC-7 — A gateway call whose answer is not JSON, misses a field, has an extra field, holds a value outside its list, or is prose, is re-asked; a valid answer on the second or third attempt is accepted as given; three invalid answers give *Engine unavailable* (invalid answer) and no value. A missing set-up gives *Engine unavailable* (not configured), a refused key or model (key rejected, model not available) after one attempt; unreachable and rate limited after at most two retries; an attempt past 120 seconds gives *Engine unavailable* (time limit). No outcome changes an application.
- [x] AC-8 — Every connection test and every gateway call appends exactly one audit log entry with actor, time, purpose, provider, model, engine version, outcome, attempts and duration; saving, changing the model, replacing the key and removing each append exactly one entry with provider and model; a refused request appends none. No entry holds a prompt, an answer, the key, its last four, or personal data, and no entry can be changed or removed.
- [x] AC-9 — No automated test reaches a real provider: every test runs against a fake provider, and a test fails when a provider request would leave the process. The request the product sends to Claude is checked offline: the chosen model, the declared answer shape, and the prompt input as data apart from the instructions. `docs/testing.md` documents the manual real-key check (set up, *Test connection*, expected outcomes).
- [x] AC-10 — The Engine provider screen, its form and its dialogs show every state listed in User experience, in English and Turkish, within the brief's frame (Design reference). The key field is a password field that is never prefilled; fields are labelled, dialogs trap and return focus, the test and its outcome are announced, every action works from the keyboard, and an outcome is never shown by colour alone. Every new key is at the end of both locale files, uses only strict `{{name}}` placeholders, and is in the text catalogue.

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
| Fix rounds | 3 (fix-1 and fix-2 re-reviewed; fix-3, Low only, goes to a final independent review of its diff before merge); review 3 rounds, VERIFY 2 rounds |
| Review findings: real / noise / deferred | 19 / 7 / 4 (review rounds 1–3 and VERIFY rounds 1–2 per the plan's triage; VERIFY round 1 L-3, L-4 and Info-6 merged into review L-1, L-2 and L-3, counted once; deferred: review I-2 → B-85, review I-4 → appended to B-47, VERIFY round 2 Info-1 → B-99, Info-3 → B-100. Builder rows not counted: the secrets allowances, A-8) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
