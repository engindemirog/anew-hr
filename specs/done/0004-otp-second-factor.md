# Spec 0004 — One-time-code second factor

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0004)

## Intent

Administrators and HR Managers hold the keys to a whole organization's hiring and staff data. A
stolen password alone must not be enough to act as them. docs/security.md makes a second factor
mandatory for those two roles and optional for everyone else, and spec 0002 promised the product is
not deployed until this exists. Success means:
- an Administrator or HR Manager cannot reach anything after their password until they have proved
  a one-time code from their own authenticator app;
- anyone else may switch the same protection on;
- a lost phone is survivable through recovery codes.

It deliberately leaves out codes by e-mail or SMS, and an administrator resetting another person's
second factor, which belongs to user management (spec 0005).

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04:
- **Codes.** Time-based codes from a standard authenticator app: 6 digits, a new one every 30
  seconds, and one step of clock drift accepted either way. The installation sends no e-mail or
  SMS yet, and app codes need no delivery channel.
- **Enrolment of the two mandatory roles.** It happens at their next sign-in. Until it is done, the
  person reaches nothing else.
- **Recovery codes.** 10 single-use recovery codes are shown once at enrolment.
- **Wrong codes.** A wrong code counts toward the same 5-failure lock as a wrong password (spec 0002).
- **Repeated codes.** A code that was already accepted cannot be used again, even within its
  30-second window.

## Requirements

1. After a correct password, a person with the second factor switched on must enter a current
   one-time code, or one unused recovery code, before they are signed in. No part of the system
   other than this step and sign-out is reachable in between.
2. An Administrator or HR Manager without the second factor is taken, after a correct password,
   straight to enrolment and cannot skip it.
3. Enrolment shows a code for the authenticator app, both as a scannable image and as a typed key.
   It is complete only after the person enters a current code from the app. It then shows 10
   recovery codes once, and the person confirms they have saved them.
4. Every other role may switch the second factor on through the same enrolment from their own
   security page, and switch it off again by entering a current code.
5. A one-time code is accepted only within its time step or one step either side, and only once. A
   recovery code is accepted only once. The remaining recovery codes are shown as a count.
6. Wrong codes count toward the 5-failure, 15-minute lock of spec 0002, with the same messages. They
   never reveal whether the password was right on a later attempt.
7. The authenticator secret and the recovery codes are never stored, logged or returned in readable
   form after enrolment ends.
8. Every new text exists in English and Turkish (BR-12).

## User experience

- **Flow.**
  - Sign in → correct password, then either:
    - second factor switched on → **Code**: enter a code or use a recovery code → Home; or
    - mandatory role without it → **Enrol**: scan the code or type the key → enter a code →
      **Recovery codes**: shown once, confirm saved → Home.
  - Home → **My security**: switch the second factor on or off, and see how many recovery codes
    remain.
- **States.**
  - Code: form · wrong code · locked · server error · switching to the recovery-code mode.
  - Enrol: key shown (image and typed) · wrong code · server error.
  - Recovery codes: list shown · confirmation required before continuing.
  - My security: second factor off · on, with the remaining count · switching off with a code ·
    wrong code.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, in the visual language of
  spec 0003: a centred card for Code and Enrol, and a card inside the frame for My security.
- **Accessibility.**
  - The code field is labelled, accepts digits only, and supports one-time-code autofill.
  - The scannable image has a text alternative that points to the typed key.
  - The recovery codes can be copied as text.
  - Every message is announced, and every step works from the keyboard.

## Constraints & out of scope

- Sensitive area: S5 — access control (RBAC) & authentication
- **Depends on:** spec 0002 shipped (sign-in, sessions, lock). The visual language comes from spec
  0003. Whichever of the two ships second applies the other's look.
- **Out of scope:**
  - Codes by e-mail or SMS.
  - Hardware keys and passkeys.
  - "Remember this device".
  - An administrator resetting someone's second factor (spec 0005).
- After this spec ships, the product may be deployed (spec 0002, Constraints).

## Acceptance criteria

- [x] AC-1 — An Administrator or HR Manager without the second factor who signs in with the correct password reaches only Enrol. Every other operation is refused until enrolment completes.
- [x] AC-2 — Enrolment completes only with a current code from the shown key. It then shows exactly 10 distinct recovery codes once; a second look never shows them again.
- [x] AC-3 — A person with the second factor switched on is signed in only after a correct code. Before that, any operation other than the code step and sign-out is refused.
- [x] AC-4 — Codes are accepted at the current time step and one step either side, and refused two steps away. An accepted code is refused if used again.
- [x] AC-5 — A recovery code signs the person in once and is then refused. The remaining count drops by one.
- [x] AC-6 — 5 consecutive wrong codes, or wrong passwords and codes mixed, lock the login for 15 minutes with spec 0002's locked message.
- [x] AC-7 — A role other than Administrator or HR Manager can switch the second factor on through enrolment and off with a current code. After switching off, sign-in needs only the password.
- [x] AC-8 — No response after enrolment, no log entry and no stored value contains the authenticator secret or a recovery code in readable form.
- [x] AC-9 — Code, Enrol, Recovery codes and My security show every state listed in User experience, in English and Turkish. Fields are labelled, messages are announced, and every action works from the keyboard.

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
| Fix rounds | 4 (each re-reviewed: rounds 2–5) |
| Review findings: real / noise / deferred | 10 / 9 / 7 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
