# Spec 0007 — Second-factor reset

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-04
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0007)
- Branch / worktree: `feature/0007-second-factor-reset` · `anew-hr-0007`

## Intent

A person who loses their phone and their recovery codes cannot sign in again. For an Administrator
or HR Manager the second factor is mandatory, so today that person is locked out for good. And if
someone else has put their own authenticator on a person's account (backlog B-21), nobody can take
it off. An Administrator needs to reset another person's second factor: the old authenticator and
recovery codes stop working at once, the person's sessions end, and they set up a new one. Success
means:
- a locked-out colleague is back at work after one Administrator action and their own new enrolment;
- an authenticator someone else enrolled is gone after the reset;
- every reset is on record: who did it, to whom, and when.

It deliberately leaves out self-service recovery, notifying the person (no e-mail exists yet), a
way back in for an organization's only Administrator, and stopping a hijacked session from
enrolling in the first place (B-21's prevention). Split out of spec 0005 (its Constraints, "Split").

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04 (sensitive area: answered by the
agent and written here, as ADR-0001 allows):
- **Who may reset.** Only an Administrator, like every user-management change of spec 0005. Every
  other role is refused.
- **Whose.** Any other user of the same organization whose second factor is on, whatever their role
  and whether *Active* or *Deactivated*. Resetting a deactivated user lets an Administrator clear a
  lost phone before reactivating them. An *Invited* user never has one.
- **Not their own.** An Administrator cannot reset their own second factor, as with role and
  deactivation in spec 0005. Their own way back is their recovery codes, or another Administrator.
- **Other Administrators.** An Administrator may reset another Administrator. The role stays, so
  the "at least one active Administrator" rule of spec 0005 is not touched. The person must enrol
  again at their next sign-in.
- **What it does.** The authenticator and every recovery code of that person stop working, and
  every session of theirs ends, including a sign-in waiting for its code. At the next sign-in an
  Administrator or HR Manager is taken to enrolment (spec 0004's mandatory flow). Anyone else signs
  in with the password alone and may switch the second factor on again in My security.
- **Nothing to reset.** If the person's second factor is off (never enrolled, an enrolment started
  but not completed, already reset, or switched off), the reset is refused with a message and
  nothing changes. A started enrolment is replaced anyway when the person starts again.
- **The sign-in lock is untouched.** A reset neither counts toward nor clears spec 0002's lock; a
  locked login stays locked for its 15 minutes.
- **Confirmation.** Always confirmed in a dialog that names the person and the effect.
- **Record.** Each reset adds one entry to spec 0005's append-only record of changes: who, when,
  which user, "second factor reset". A refused reset adds none.
- **No re-entry of the Administrator's own code.** The reset alone does not let anyone into the
  account: the person's password is still needed. Asking the Administrator for a fresh code is
  left out of v1 (Constraints, Risks).

## Requirements

1. An Administrator can reset the second factor of another user of their organization whose second
   factor is on. After the reset:
   - that user's authenticator codes and every recovery code are refused;
   - their second factor shows as off.
2. The reset ends every session of that user at once, including a sign-in waiting for its code or
   one started at that very moment. Their next request is refused with "session ended".
3. At their next sign-in, an Administrator or HR Manager whose second factor was reset reaches only
   enrolment (spec 0004) and gets new recovery codes when it completes. A user of any other role
   signs in with the password alone and may switch the second factor on again.
4. The reset is refused, and nothing changes, when:
   - the target is the Administrator themselves;
   - the target's second factor is off;
   - the acting Administrator was demoted or deactivated a moment before.

   When two Administrators reset the same person at the same moment, one succeeds and the other is
   told the second factor is already off.
5. Only an Administrator may reset. Every other role is refused. A user of another organization is
   never found (S4, BR-09).
6. Each successful reset is recorded with who did it, when, and which user. The record only grows,
   and it never holds an authenticator secret or a recovery code.
7. User details shows every user's second-factor state (on or off), and offers the reset only for
   another user whose second factor is on.
8. Every new text exists in English and Turkish (BR-12).

## User experience

- **Flow.** Users → choose a user → **User details**:
  1. The details show **Second factor: On** (or **Off**).
  2. For another user whose second factor is on: **Reset second factor**.
  3. Confirmation dialog: it names the person and says:
     - their authenticator app and recovery codes stop working and their sessions end;
     - an Administrator or HR Manager: they set up a new authenticator at their next sign-in;
     - any other role: they sign in with their password until they switch it on again.
  4. Confirm → the details show **Second factor: Off**, and a notice "Second factor of <name> was
     reset" is announced.
- **States** (User details, in addition to spec 0005's):
  - second factor on, with the reset action · second factor off, no action · own details: the
    state is shown, no action;
  - confirmation · saving · reset done (notice) · refused because it is already off (message, details
    reloaded) · server error (message, details unchanged).
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, in the visual language of
  specs 0003 and 0005: one more row in the User details list, a pill status badge (on green, off
  grey), a danger-styled action button and spec 0005's confirmation dialog.
- **Accessibility.**
  - The state is text in its badge, never colour alone.
  - The dialog traps focus, closes with Escape and returns focus; after a reset, focus goes to the
    page heading because the button is gone (spec 0005, L-4).
  - The notice and every message are announced; every action works from the keyboard.

## Constraints & out of scope

- Sensitive area: S4 — tenant isolation (BR-09)
- Sensitive area: S5 — access control (RBAC) & authentication
- Sensitive area: S6 — audit log (BR-08): one more kind of append-only change record
- **Depends on:** specs 0004 and 0005, both shipped. No database change is needed (plan). It runs in
  parallel with spec 0006, which owns the only migration in flight (ADR-0002).
- **Backlog effects:**
  - B-21 stays open. The reset is the remedy after the fact (an Administrator removes an
    authenticator someone else enrolled). Preventing that enrolment, by asking for the password
    again, is still to do. The entry is updated to name this spec.
  - B-20 stays open for self-service new recovery codes. The mandatory roles now get a new set
    through a reset and re-enrolment.
- **Known risk.** After a reset of an Administrator or HR Manager, whoever next signs in with that
  password enrols the second factor (spec 0004's trust on first use). An Administrator resets when
  the person is ready to sign in; the confirmation says they set it up at their next sign-in.
- **Out of scope:**
  - A way back in for an organization's only Administrator who lost both phone and recovery codes
    (an operator-side reset). Recorded as a backlog item at plan.
  - Asking the Administrator for a fresh code of their own before a reset (step-up).
  - Telling the person by e-mail; self-service recovery; new recovery codes without a reset (B-20).
  - Password reset (B-25); viewing the record of changes (audit screens); bulk resets.
- **Limits:** none new. The reset is one Administrator action on one user.
- **Self-critique** (agent, delegated, ADR-0001, 2026-12-04), every gap folded in:
  - an enrolment started but not completed counts as off (Clarify, "Nothing to reset");
  - the reset leaves the sign-in lock alone (Clarify);
  - the concurrent cases are named in the criteria (a sign-in started at the same moment, two
    Administrators at once, an Administrator demoted meanwhile), so each gets a deliberate test;
  - the record of a refused reset: none (AC-4, AC-6).

## Acceptance criteria

- [x] AC-1 — An Administrator resets the second factor of another *Active* or *Deactivated* user whose second factor is on. Afterwards that user's current authenticator code and every unused recovery code are refused, and User details shows the second factor as off.
- [x] AC-2 — The reset ends every session of that user at once, a sign-in waiting for its code and one started at the same moment included: their next request is refused with "session ended". Other users' sessions are untouched.
- [x] AC-3 — After a reset, an Administrator or HR Manager who signs in with the correct password reaches only enrolment, and completing it gives 10 new recovery codes. A user of any other role signs in with the password alone and can switch the second factor on again.
- [x] AC-4 — The reset is refused, and nothing changes or is recorded, for the Administrator's own second factor, for a user whose second factor is off, and for an Administrator demoted or deactivated a moment before. Two Administrators resetting the same person at the same moment: one succeeds and the other is told it is already off.
- [x] AC-5 — Every other role is refused the reset and never sees it. A user id of another organization answers "not found", exactly as an unknown id, and changes nothing there.
- [x] AC-6 — Each successful reset writes exactly one record with actor, time, user and the kind "second factor reset". No record can be changed or removed, and none holds an authenticator secret or a recovery code.
- [x] AC-7 — User details shows the second-factor state for every user and offers the reset only for another user whose second factor is on. The confirmation names the person and the effect for their role. Every state listed in User experience shows in English and Turkish; the dialog traps and returns focus, messages are announced, and every action works from the keyboard.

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
| Fix rounds | 1 (re-reviewed: round 2 clean); VERIFY 1 round |
| Review findings: real / noise / deferred | 5 / 1 / 2 (review and VERIFY; B-38, B-40) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
