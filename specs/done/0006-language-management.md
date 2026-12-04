# Spec 0006 — Language management

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-04
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0006)

## Intent

The product owner requires a fully multilingual system. The Administrator adds and removes
languages; English and Turkish exist by default; code and data stay in English (BR-12). Today the
product ships English and Turkish texts only, and the language choice lives in one browser. An
organization whose people work in a third language cannot use the product in it.

Success means:
- an Administrator can add a language, translate the product's texts into it, make any language the
  organization's default, and remove a language again;
- every person sees the product in their own language on every device after signing in;
- a text that is not yet translated never appears as a raw key.

It deliberately leaves out:
- editing the built-in English and Turkish texts;
- importing or exporting translation files;
- right-to-left languages;
- translating user content (BR-12c) and engine output (BR-12d, a later engine spec).

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04:
- **What "adding a language" means.** The Administrator adds a language and then translates the
  product's texts into it on a translation screen, text by text, with the English text beside each
  field. English and Turkish come built in and cannot be edited in this spec. Enabling languages
  from a shipped catalogue was rejected: it cannot add a language nobody shipped. Overrides of the
  built-in texts were rejected: they do not add a language.
- **What the Administrator types for a new language.** Two things:
  - a language tag, such as `de`, `de-AT` or `pt-BR`;
  - the language's name in that language, such as "Deutsch".
- **Untranslated texts.** A missing text falls back to the organization's default language, then to
  English. A raw key is never shown (BR-12b).
- **Removal.**
  - English cannot be removed, because it is the last fallback and is complete.
  - The organization's default cannot be removed; another language must be made the default first.
  - Every other language, Turkish included, can be removed. People who chose a removed language see
    the organization's default from their next screen on. Its translations are kept and come back
    if the same tag is added again (BR-12e).
- **Whose language.** A signed-in person's choice is saved with their account and follows them to
  every device. Before sign-in, the browser's choice applies, as in spec 0001, among the
  organization's languages.
- **The switch.** With two languages it stays the two-option switch of specs 0001 and 0003. With
  more, it becomes a list control showing each language's own name.
- **Scope of a language.** Languages belong to the organization (BR-12b, per tenant). One
  organization per installation in v1 (B-13), but one organization's languages and translations
  are never visible to another (BR-09).
- **Who.** Only the Administrator manages languages and translations (docs/domain.md, System
  Administrator). Everyone else is refused, by default deny (spec 0002).
- **Right-to-left.** Out of scope. Tags of right-to-left languages (Arabic, Hebrew, Persian, Urdu
  and similar) are refused with a message saying they are not supported yet.

## Requirements

1. An organization starts with English and Turkish, with English as the default language.
2. An Administrator can add a language by giving a language tag and the language's name in itself.
   The tag is a language subtag of 2–3 letters, optionally followed by a 4-letter script and/or a
   region of 2 letters or 3 digits. Letter case is normalized (`de-at` becomes `de-AT`).
   - The name is 1–50 characters after trimming.
   - A tag already present in the organization is refused, ignoring case.
   - A right-to-left language tag is refused.
3. An Administrator can translate each product text into an added language. The translation screen:
   - shows every text with its English original;
   - shows how many texts are translated out of how many;
   - can filter to untranslated texts and search by text.

   Clearing a translation makes that text fall back again.
4. A translation is refused when:
   - it is longer than 1000 characters;
   - it does not contain exactly the placeholders of the English original (for example
     `{{name}}`).

   Translations are always shown as plain text, never interpreted as markup.
5. A text missing in the chosen language is shown in the organization's default language, then in
   English. A raw key is never shown.
6. An Administrator can make any of the organization's languages the default. The default language
   and English cannot be removed. This holds even when one Administrator changes the default while
   another removes the old default at the same moment.
7. A signed-in person's language choice is saved with their account. It applies on every device
   after sign-in. Before sign-in, the browser's stored choice applies if that language still exists;
   otherwise the organization's default does.
8. Removing a language:
   - takes it out of every language switch;
   - moves people who chose it to the organization's default from their next screen on;
   - keeps its translations, so adding the same tag again brings them back.
9. With more than two languages, the language switch is a list control. It shows every language by
   its own name and marks the selected one by more than colour. It is in the top bar and in the
   Setup and Sign in card.
10. Languages and translations of one organization are never visible to, or changeable by, another.
    Another organization's language answers "not found".
11. Every new text exists in English and Turkish (BR-12).

## User experience

- **Flow.**
  - Sidebar → **Languages** (Administrator only): the list of languages, with:
    - each language's name and tag;
    - "Default" marked;
    - a translated count for added languages.
  - Actions on the Languages screen:
    - **Add language** dialog: tag and name → the new language appears with 0 translated.
    - **Translate** an added language → the translation screen.
    - **Make default** on any language.
    - **Remove** (not English, not the default) → a confirmation dialog naming the language → it
      leaves the list.
  - Translation screen: a search field, an "untranslated only" filter and the progress count. One
    row per text shows the English original and an editable translation. Each row saves on its own.
  - Any screen → language switch (top bar, or the card on Setup and Sign in) → the screen changes
    language, and for a signed-in person the choice is saved.
- **States.**
  - Languages: loading · list · error with retry · no permission (any other role).
  - Add language dialog: form · field errors (tag invalid, tag already present, right-to-left not
    supported, name empty or too long) · saving · server error.
  - Remove dialog: confirm · removing · server error.
  - Translation screen:
    - loading · list with progress · nothing matches the search or filter;
    - a row while it saves · a row saved (announced);
    - a row refused (too long, placeholder mismatch) · server error with retry.
  - Language switch: two options · list with more than two.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, in spec 0003's visual
  language:
  - the Languages screen is a table card like Users;
  - dialogs follow spec 0005's dialog;
  - the translation screen is a card with one row per text.
- **Accessibility.**
  - Every field is labelled. Each translation field is named by its English original.
  - Dialogs trap focus and return it on close.
  - Saves and errors are announced.
  - Everything works from the keyboard, including the list switch.
  - The selected language is marked by more than colour.
  - The translation field and the page declare the language they are written in, so screen readers
    pronounce them correctly.

## Constraints & out of scope

- Sensitive areas:
  - S4 — tenant isolation: languages and translations are per organization.
  - S5 — access control (RBAC) & authentication: Administrator only, default deny.
- Translations are untrusted input from a privileged user. They are rendered only as text (no HTML),
  so a translation cannot inject markup or script into anyone's screen.
- **Depends on:**
  - spec 0003 shipped (visual language, switch, frame);
  - spec 0005 shipped before BUILD starts:
    - its dialog pattern and its Users table come first;
    - both specs touch the sidebar, the locale files and the app routes;
    - ADR-0002 allows one migration in flight, and 0005's is in flight now.

  PLAN may be written meanwhile. BUILD merges `main` after 0005 ships.
- **Out of scope** (backlog entries are written at plan time):
  - editing the built-in English and Turkish texts;
  - importing or exporting translation files;
  - right-to-left languages and mirrored layout;
  - translating reference data that does not exist yet (leave types, stage names: their specs make
    them translatable);
  - e-mail templates (no e-mail yet);
  - a record of language changes in the audit log (BR-08 does not list them);
  - a limit on the number of languages (expected well under ten).
- **Split:** proposed as two specs: "languages and personal language" (0006) and "translation
  screen" (follow-up). Kept as one — agent (delegated, ADR-0001), 2026-12-04. Adding a language
  without a way to translate it delivers nothing to anyone, and the removal rules need the personal
  language choice in the same release.

## Acceptance criteria

- [x] AC-1 — A new organization lists English (default) and Türkçe on the Languages screen. Only an Administrator sees the Languages item and screen. Any other role is refused every language-management operation and sees the no-permission state.
- [x] AC-2 — Adding `de` / "Deutsch" shows it with 0 translated and offers it in every language switch, including Setup and Sign in. `de-at` is stored as `de-AT`. Each of these is refused at its field with nothing created: an invalid tag (`d`, `deutsch`, `de_DE`, `x-private`), a present tag in any case (`EN`, `tr`), a right-to-left tag (`ar`, `he`), and an empty or 51-character name.
- [x] AC-3 — The translation screen lists every product text with its English original and a translated count ("n of m"). The untranslated filter and the search narrow the list, and an empty result shows the "nothing matches" state. A saved translation raises the count and is used the next time a person of that language opens a screen. A cleared translation lowers it.
- [x] AC-4 — A translation of 1000 characters is saved and one of 1001 is refused. A translation missing or adding a placeholder of the English original is refused. A translation containing `<b>` or `<script>` is shown as those literal characters everywhere it appears.
- [x] AC-5 — With Deutsch partly translated and Türkçe as the default, a Deutsch user sees Deutsch where it is translated, Turkish where it is not, and English only where Turkish is also missing. No screen ever shows a raw key.
- [x] AC-6 — Any language can be made the default. English and the current default offer no Remove, and the operation is refused if attempted. When one Administrator makes Deutsch the default while another removes Türkçe (the old default) at the same moment, the organization still has exactly one default that was never removed.
- [x] AC-7 — A signed-in person who switches to Deutsch sees Deutsch after signing in on another browser. Before sign-in, a browser's stored choice is used if that language exists; otherwise the organization's default is used.
- [x] AC-8 — Removing Deutsch takes it out of every switch. A person who chose it sees the default from their next screen on, without signing out. Adding `de` again brings back every Deutsch translation saved before.
- [x] AC-9 — With two languages the switch is the two-option control of specs 0001 and 0003, unchanged. With three or more it is a list control in the top bar and in the Setup and Sign in card. It shows each language's own name, marks the selected one by more than colour, and works from the keyboard.
- [x] AC-10 — A language or translation of one organization is neither listed nor changeable from another. Addressing it from another organization answers "not found".
- [x] AC-11 — Languages, the Add language dialog, the Remove dialog and the translation screen show every state listed in User experience, in English and Turkish. Fields are labelled, dialogs trap and return focus, saves and errors are announced, and every action works from the keyboard.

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
| Fix rounds | 3 (each re-reviewed: rounds 2–4); VERIFY 3 rounds |
| Review findings: real / noise / deferred | 17 / 11 / 7 (review and VERIFY; B-39, B-43, B-44, B-45, notes on B-13, B-31, B-40) |
| Regressions introduced | 1 — fix-2 sign-in adoption saved languages nobody picked (review round 3, M-1), fixed before merge |
| Bugs escaped to production | 0 (not deployed yet) |
