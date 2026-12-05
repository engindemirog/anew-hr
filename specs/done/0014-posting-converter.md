# Spec 0014 — Posting-to-criteria converter

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0014-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0014)
- Branch / worktree: `feature/0014-posting-converter` · `anew-hr-0014`

## Intent

Writing a position's criteria by hand (spec 0009) is slow, and a job posting already holds most of
them in prose. An HR Specialist or HR Manager wants the engine to read a draft position's posting text
and suggest criteria — each a short requirement, *Required* or *Preferred*, with a note on how it can
be checked and the passage of the posting it comes from — and then decide on each suggestion: accept
it, change it and accept it, or dismiss it. This is the first engine feature of the product and the
first caller of spec 0013's gateway. Success means:
- HR gets usable criteria from a posting in one step, and nothing becomes a criterion without a human
  accepting it;
- every suggestion shows the posting passage it rests on, and a suggestion whose passage is not in the
  posting is never shown;
- only the posting text leaves the organization, to the organization's own provider, and every call is
  on the audit log;
- the engine's suggestion and the human's decision are kept apart, so later reports can say how often
  people changed what the engine proposed (BR-10).

It deliberately does not suggest criteria for an open position, does not score candidates (the match
matrix, B-74), offers no bulk "accept all", and does not count tokens or cost (B-77).

Clarify decisions — agent (delegated, ADR-0001), 2026-12-05 (sensitive areas S1 and S7, with S4, S5
and S6 touched: answered by the agent and written here, as ADR-0001 allows):
- **Who.** HR Specialists and HR Managers, with the same rights, as for criteria (spec 0009). The
  position's Hiring Manager reads its criteria (0009) but neither asks for nor sees suggestions.
  Administrators and Employees get no access. Positions the user may not see answer "not found", as in
  spec 0008. No role is a superuser.
- **Which text is read: the position's saved posting text, nothing pasted aside.** The posting text
  field of the draft (spec 0008) is where HR pastes the posting; the converter reads what is saved
  there. Rejected: a separate paste box (two texts for one position; the passages could no longer be
  checked against the text the position keeps and later evidence rests on). Asking needs a *Draft*,
  a posting text that is not empty, and fewer than 30 criteria (0009's limit; at 30 nothing could be
  accepted).
- **What is sent (S7).** Only the posting text, as data apart from the instructions (spec 0013's
  prompt boundary: a prompt input of one posting text). No title, unit, hiring manager, criteria,
  names or ids are sent. The posting text is HR's own content and may hold what HR wrote into it; the
  card says plainly that the posting text is sent to the organization's engine provider. Rejected:
  filtering personal data out of the posting at call time (0013: a filter misses; B-3 stays open).
- **What a suggestion holds.** A text, a type (*Required* / *Preferred*), a verifiability note, and the
  **posting passage** it rests on, quoted exactly. The engine writes them in **the language of the
  posting**: once accepted, a criterion is user content kept as written (BR-12c), and its passage is
  never translated (BR-12c, BR-02). The product's own texts around them (type badges, buttons) follow
  the user's language. Rejected: suggestions in the user's interface language (a Turkish criterion
  resting on an English passage would mix languages inside one row, and candidates' CVs are later
  checked against the criteria's wording; BR-12d's "rationales in the user's language" is about
  explanations, and a suggestion is a proposed criterion, not an explanation).
- **Which suggestions are shown (BR-02 spirit, BR-05).** The answer must match its declared shape
  exactly, or it is re-asked and finally *Engine unavailable* (spec 0013's gateway). An answer stopped
  at the output limit ends the call at once as *Engine unavailable* (invalid answer), with no re-ask:
  asking again would spend the same limit on the same posting. Of a shape-valid
  answer, a suggestion is **set aside, never shown and never repaired** when: its passage is empty,
  longer than 500 characters, or not found in the posting text (compared exactly, after Unicode NFC normalization and white-space
  collapsing: runs of spaces and line breaks count as one space); its text is empty, longer than 200 characters or holds a
  line break; its note is empty or longer than 500 characters; or its text repeats an earlier
  suggestion of the same answer (letter case and surrounding spaces ignored). At most 30 are kept, in
  the engine's order; any beyond are set aside. The card says how many were set aside. An answer with
  no suggestions is valid: "The engine found no criteria in this posting."
- **Stored, not transient.** Suggestions are kept with the position: the model that made them, the
  engine version, who asked and when. Reasons: a call costs the organization money, so a reload must
  not lose it; the engine's suggestion must stay apart from what the human made of it (BR-10); and
  the decision must point at what was suggested. A suggestion never changes once stored.
- **Deciding.** Each suggestion is decided on its own, once:
  - **Accept** adds it as a criterion as suggested (text, type, note), last in the order, under all of
    spec 0009's rules (Draft only, 30 at most, no duplicate text, "changed meanwhile").
  - **Edit and accept** opens spec 0009's criterion dialog filled with the suggestion; saving adds the
    criterion as the human wrote it. If text, type or note differs (after trimming) it is recorded as
    *accepted with changes*, else as *accepted*. The suggestion itself keeps the engine's words.
  - **Dismiss** takes it off the list, with no rationale (it is a proposal about a requirement, not a
    decision about a person) and no confirmation; it cannot be undone.
  - A criterion added from a suggestion shows "From engine suggestion" on the Criteria card, to
    everyone who sees the criteria. Editing or removing it later is an ordinary criteria change
    (0009's record), which later reports can join to the suggestion.
  - No bulk accept: every criterion passes one person's look (backlog).
- **Asking again.** HR may ask again at any time while the position is a draft. The newest answer
  becomes the list. Suggestions of earlier answers that were not decided are **replaced**: kept, no
  longer shown and no longer decidable. When some are still undecided, a confirmation names how many
  will be replaced. Decided ones stay as decided. Two people asking at once each pay for a call; the
  answer that finishes last becomes the list (rare; the button shows the request is running).
- **Engine unavailable.** No set-up, a refused key or model, an unreachable or busy provider, the time
  limit, or an invalid answer (0013's reasons) each show their own message; the earlier list stays as
  it was and nothing is stored. *Not configured* tells HR that an Administrator sets up the engine
  provider (HR cannot reach that screen).
- **Waiting.** The call is made while HR waits (queued calls stay backlog B-4); a typical posting
  answers within a minute, the worst case is three attempts of 120 s. Leaving the screen cancels the
  call (0013 records it as *Cancelled*).
- **After the position opens.** Criteria freeze (0009), so the suggestions card is no longer shown and
  no suggestion can be decided. Undecided ones simply stay undecided.
- **Audit and records (S6, BR-08, BR-10).** Every call — answered, unavailable or cancelled — appends
  exactly one engine entry to the audit log through the gateway, with the purpose *Criteria
  suggestion* (no prompt, no answer). Every decision is kept in its own append-only record: who,
  when, which suggestion, accepted / accepted with changes / dismissed, and the criterion it created.
  No free text is copied into it. An accepted suggestion also writes 0009's "added" criterion record
  as any added criterion does. The gateway runs outside any database transaction, and nothing the
  caller has not saved yet is written by it (backlog B-85).
- **Real provider.** No automated test reaches a provider (0013). The converter's handling of answers
  is proven on the engine evaluation set: synthetic postings in English and Turkish with replayed
  answers. One manual real-key check with a synthetic posting is added to `docs/testing.md`.

Self-critique (agent, delegated, ADR-0001, 2026-12-05). Gaps found and folded in above or below:
- whether a separate pasted text or the saved posting text is read (saved);
- the language of suggestions (the posting's);
- a passage that is not verbatim, and how whitespace is compared;
- suggestions that would break criterion rules (set aside, counted, never repaired);
- more than 30 suggestions, and asking when the position already has 30 criteria;
- an empty answer;
- what happens to undecided suggestions when asking again, and to suggestions when the position opens;
- two people asking at once; deciding a suggestion that another person just decided or replaced;
- whether "edit and accept" with no change counts as a change (no);
- whether the Hiring Manager sees suggestions (no);
- the call's duration and leaving the screen;
- what the *Not configured* message can tell an HR user;
- the posting text changing after suggestions were made (passages stay as quoted; backlog);
- whether decisions go to the audit log or their own record (own record; the engine call is in the log).

None left open.

## Requirements

1. An HR Specialist or HR Manager asks for criteria suggestions on a *Draft* position whose posting
   text is not empty and which has fewer than 30 criteria. Asking is refused, with its reason, on an
   *Open* or *Closed* position, with an empty posting text, or at 30 criteria.
2. The engine receives the position's posting text and nothing else, through spec 0013's gateway.
3. Suggestions are shown with text, type, verifiability note, the posting passage, the model and the
   time they were made. Suggestions that break the rules of Clarify, *Which suggestions are shown*,
   are set aside and counted, never shown or repaired; at most 30 are shown.
4. When the engine is unavailable, the reason is shown, nothing is stored, and the earlier list stays.
5. HR accepts a suggestion, edits and accepts it, or dismisses it. Accepting adds a criterion under
   all of spec 0009's rules and marks it as coming from an engine suggestion. Each suggestion is
   decided at most once. The suggestion keeps the engine's words.
6. Asking again replaces the undecided suggestions of earlier answers, after a confirmation when any
   remain; decided ones stay decided. A replaced suggestion cannot be decided.
7. Only HR Specialists and HR Managers ask, see and decide suggestions. Every other role is refused,
   and positions of another organization answer "not found" (S4, S5).
8. Every engine call appends one audit entry with purpose *Criteria suggestion* (spec 0013). Every
   decision is kept in an append-only record apart from the suggestion (BR-10); refused actions
   record nothing.
9. Every new text exists in English and Turkish (BR-12) and lands in spec 0006's text catalogue.

## User experience

- **Flow.**
  - Sidebar → **Recruiting** → **Positions** → a title → **Position details** → the **Criteria** card
    (spec 0009). For HR on a *Draft*, the card's header holds **Suggest from posting** beside **Add
    criterion**.
  - **Suggest from posting** → (when undecided suggestions remain: a confirmation "4 suggestions not
    yet reviewed will be replaced. Accepted and dismissed ones stay as they are." → **Suggest again**)
    → the button shows it is running ("Reading the posting… this can take a minute") → the **Engine
    suggestions** card, directly below the Criteria card.
  - The **Engine suggestions** card:
    - heading "Engine suggestions · 6 to review", with "Suggested by Claude Opus 5.5 · 5 Dec 2026,
      14:02" under it, and when some were set aside: "2 suggestions were set aside: their passage is
      not in the posting or they break the criterion rules.";
    - one row per suggestion, drawn like the Criteria card's rows: the text in bold with its type
      badge and the violet **ENGINE SUGGESTION** pill on the left; the note in muted italic on the
      right; under it "From the posting: “…passage…”" in the muted evidence style;
    - the row's actions: **Accept** (primary), **Edit and accept**, **Dismiss** (secondary);
    - at the bottom, the violet notice strip: "The engine only suggests. Nothing becomes a criterion
      until you accept it. Only the posting text is sent to your organization's engine provider."
  - **Accept** → the criterion appears last on the Criteria card with "From engine suggestion"; the row
    leaves the suggestions card; the counts update.
  - **Edit and accept** → spec 0009's criterion dialog, titled "Edit and accept suggestion", filled
    with the suggestion → **Accept** → as Accept.
  - **Dismiss** → the row leaves the card at once.
- **States.**
  - Suggest button: available · unavailable with its reason (empty posting text; 30 criteria) ·
    running · not shown (position not a *Draft*; Hiring Manager).
  - Engine suggestions card: none yet (card not shown) · list · all reviewed ("All suggestions are
    reviewed: 4 accepted, 2 dismissed.") · none found ("The engine found no criteria in this posting.")
    · set-aside line · loading (with the details) · load error with retry.
  - Engine unavailable (shown on the card, announced, the earlier list kept below it): *Not configured*
    ("The engine is not set up. An Administrator sets up the engine provider.") · *Key rejected* and
    *Model not available* ("The engine provider refused the request. Ask an Administrator to check the
    engine provider.") · *Provider unreachable* · *Rate limited* · *Time limit* ("…Try again later.") ·
    *Invalid answer* ("The engine's answer could not be used; nothing was suggested. Try again.") ·
    server error.
  - Replace confirmation dialog: confirm · cancelled.
  - Accept and dismiss on a row: working (the row's buttons wait) · refused, announced with reload:
    changed meanwhile · no longer a draft · limit of 30 reached · same text as an existing criterion ·
    already decided · replaced by newer suggestions.
  - Edit-and-accept dialog: spec 0009's criterion dialog states (form, field errors, saving, limit
    reached, changed meanwhile, no longer a draft, server error) plus already decided and replaced.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, pp. 4–5. The brief draws no
  converter screen. This one follows: Screen 1's criterion–evidence rows, as spec 0009's Criteria card
  draws them (bold text and pill on the left, muted italic on the right), with the passage in the
  evidence column's muted style; Screen 2's engine-labelled suggestions for the violet ENGINE
  SUGGESTION pill (violet = process state, `docs/conventions.md` Badges; never the green, amber or red
  of a verdict); Screen 1's violet notice strip; spec 0005's dialog. At 360 px a row stacks (text,
  note, passage, actions); at 1440 px it uses the two columns of the Criteria card. Visuals are not
  invented beyond these.
- **Accessibility.**
  - Row buttons name the suggestion ("Accept '5+ years backend'").
  - The running request, its result, set-aside count, refusals and errors are announced.
  - After a row leaves, focus goes to the next row's **Accept**, or to the card heading when none is
    left. Dialogs trap focus, close with Escape and return focus to the control that opened them.
  - Every action works from the keyboard. A type or the engine pill is never shown by colour alone.

## Constraints & out of scope

- Sensitive area: S1 — candidate decisioning: engine output (suggestions) reviewed by a human; no
  engine output becomes a criterion on its own (BR-01 spirit, BR-05, BR-10).
- Sensitive area: S7 — prompt boundary: the first product caller of the gateway; only the posting
  text reaches the prompt.
- Sensitive area: S4 — tenant isolation (BR-09): suggestions and decisions are per organization, and
  a call uses only the organization's own set-up (0013).
- Sensitive area: S5 — access control (RBAC): new HR-only requests.
- Sensitive area: S6 — audit log (BR-08): engine calls with a new purpose; a new append-only record.
- **Depends on:**
  - spec 0013 (LLM provider and prompt boundary, `feature/0013-llm-provider`), in review. This spec
    uses its gateway, prompt input, task and audit types, so its **BUILD starts only after 0013
    ships**: it merges `main` first.
  - **Migration slot (ADR-0002):** this spec needs **one migration** (stored suggestions, the
    decision record, the criterion's suggestion link, the new audit purpose). 0013 holds the slot
    until it ships; this spec takes it then.
  - spec 0012 (least-privilege database role), shipping now: the new append-only tables carry the
    `<table>_append_only` trigger and are covered by its rights run.
  - specs 0006, 0008, 0009 (text catalogue, positions, criteria), shipped.
- **Where later specs connect.** The match matrix (B-74) evaluates the criteria, whatever their
  origin. The transparency report (B-6) counts accepted / accepted with changes / dismissed from the
  decision record.
- **Out of scope:** suggestions for an *Open* or *Closed* position (B-46); bulk accept; a reason for
  dismissing; undoing a dismissal; marking suggestions made from an earlier posting text; queued
  calls (B-4); response caching (B-8); token and cost reporting or spend limits (B-77); recorded
  real-provider answers in the evaluation set (backlog); suggestions in another language than the
  posting's; the 400 `invalid_request_error` mapping (B-47's note) — checked by the manual real-key
  check and decided from its result.
- **Limits:** at most 30 suggestions shown per answer; passage ≤ 500 characters; text ≤ 200; note ≤
  500; posting text ≤ 20,000 (spec 0008); one engine call per request (0013's three attempts).
- **Split:** "ask for suggestions" and "decide suggestions" were weighed; **kept as one** — agent
  (delegated, ADR-0001): suggestions nobody can act on ship nothing usable, and together they fit ten
  criteria.

## Acceptance criteria

- [x] AC-1 — On a *Draft* with a posting text and fewer than 30 criteria, an HR Specialist or HR Manager asks for suggestions and sees them in the engine's order, each with text, type badge, note, the quoted posting passage and the ENGINE SUGGESTION pill, under the model and time; a reload shows the same list; no criterion is added. Asking is refused with its reason on an *Open* or *Closed* position, with an empty or spaces-only posting text, and at 30 criteria (29 is allowed).
- [x] AC-2 — The request sent to the provider holds the position's posting text as its only data, apart from the instructions, which ask for suggestions in the posting's language with exact passages; no title, unit, criterion, name or id is sent. The prompt input is a single posting text (A9 holds).
- [x] AC-3 — Of a shape-valid answer, a suggestion is set aside and counted — never shown, never repaired — when its passage is empty, over 500 characters or not in the posting (compared exactly, after Unicode NFC normalization and white-space collapsing: runs of spaces and line breaks count as one space; case counts); its text is empty, over 200 characters or holds a line break; its note is empty or over 500 characters; or its text repeats an earlier suggestion of the answer. Passages of exactly 500, texts of 200 and notes of 500 characters are kept; of 31 valid suggestions the first 30 are kept and one is counted; an answer of no suggestions shows "no criteria found". Proven on the engine evaluation set (synthetic English and Turkish postings, replayed answers).
- [x] AC-4 — *Accept* adds the suggestion as a criterion (text, type, note) last in the order, shown with "From engine suggestion", and records *accepted*; *Edit and accept* adds the criterion as edited and records *accepted with changes* when text, type or note differs after trimming, else *accepted*; the stored suggestion keeps the engine's words either way. Accepting is refused, with nothing changed, under spec 0009's rules (no longer a draft, 30 criteria, same text as an existing criterion, field rules, changed meanwhile).
- [x] AC-5 — *Dismiss* takes the suggestion off the list and records *dismissed*, adding no criterion. A suggestion already decided (also by another person meanwhile) is refused "already decided"; of two decisions at the same moment one succeeds.
- [x] AC-6 — Asking again shows the new answer's suggestions; undecided suggestions of earlier answers are replaced (no longer shown; deciding one is refused "replaced") and decided ones stay decided. When undecided ones remain, the confirmation names their number and cancelling it sends nothing. Once the position opens, the card is not shown and every decision is refused "no longer a draft".
- [x] AC-7 — When the engine is *Not configured*, *Key rejected*, *Model not available*, *Provider unreachable*, *Rate limited*, at its *Time limit*, or gives an *Invalid answer*, its message is shown and announced, nothing is stored, and the earlier list stays unchanged.
- [x] AC-8 — Hiring Managers (also of the position), Administrators and Employees are refused asking, reading and deciding suggestions and see neither the button nor the card; a position or suggestion of another organization answers "not found"; organization A's request uses only A's set-up (with A set up and B not, B gets *Not configured*).
- [x] AC-9 — Every request that reaches the gateway appends exactly one audit entry with purpose *Criteria suggestion*, whether answered, unavailable or cancelled; every decision appends exactly one record (actor, time, suggestion, kind, criterion created) with no free text, which can be neither changed nor removed, nor can a stored suggestion; an accept also writes spec 0009's "added" record; refused requests record nothing. The engine call is made with no open database transaction and no unsaved changes (B-85), proven by a test that fails when it is.
- [x] AC-10 — The Suggest button, the Engine suggestions card and its dialogs show every state listed in User experience, in English and Turkish, at 360 and 1440 px, within the brief's frame (Design reference). Row buttons carry the suggestion's text in their names, focus moves as described, results and errors are announced, every action works from the keyboard, and nothing is shown by colour alone. Every new key is at the end of both locale files, uses strict `{{name}}` placeholders, and is in the text catalogue.

## Change log
- **Revision 1** (fix round 1, review round 1 L-4; agent, delegated by Engin Demiroğ, ADR-0001, 2026-12-05) — AC-3 and
  Clarify (*Which suggestions are shown*): a passage is compared "exactly, after Unicode NFC normalization and white-space
  collapsing" instead of "exactly" with white space collapsed, so a posting pasted in decomposed form matches a passage
  written composed. The comparison only: the stored passage stays as the engine sent it. Also Clarify (*Which
  suggestions are shown*), from review round 1 M-1 as built in fix round 1 and named by review round 2 Low-1: an answer
  stopped at the output limit ends the call at once as *Engine unavailable* (invalid answer), with no re-ask — recorded
  in the same revision (fix rounds 1–2), no new one. Spec revisions: 1.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (revision 1: NFC passage comparison from review round 1 L-4, and the cut-off answer named in Clarify from review round 2 Low-1, both in fix rounds 1–2) |
| Fix rounds | 2 (fix-1 re-reviewed and re-verified; fix-2, Low and Info only, goes to a final independent review of its diff before merge); review 2 rounds, VERIFY 2 rounds |
| Review findings: real / noise / deferred | 18 / 2 / 3 (review rounds 1–2 and VERIFY rounds 1–2 per the plan's triage; VERIFY round 1 Info-1 merged into review L-2, counted once; noise: VERIFY round 1 Info-4, Info-6; deferred: VERIFY round 1 L-2 → B-110, Info-5 → B-111, VERIFY round 2 Info-2 → B-113. Builder rows not counted: B-112, a test-infrastructure flake seen in BUILD) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
