# Spec 0005 — User management

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-04
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0005)

## Intent

Today an organization has exactly one person: the Administrator created at setup. Nobody else can
sign in, so no HR work can start. The Administrator needs to add colleagues with the right role,
change a role when someone's job changes, and stop a leaver from signing in at once. They must do
this without ever learning or choosing anyone else's password. Success means:
- an Administrator brings a colleague into the organization in under a minute;
- the colleague sets their own password;
- a role change or a deactivation takes effect immediately;
- the organization can never end up with no active Administrator;
- every change is on record: who made it, and when.

It deliberately leaves out sending e-mail, self-registration, deleting users, and an Administrator
resetting someone's second factor. The second-factor reset is split into a follow-up spec (see
Constraints).

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04:
- **Who manages users.** Only the Administrator role (docs/domain.md: "System Administrator —
  tenant/role management"). No other role sees user management.
- **Roles that can be given.** All five staff roles of docs/domain.md: Administrator, HR Manager,
  HR Specialist, Hiring Manager, Employee.
- **How a colleague gets in.** The Administrator enters name, e-mail and role. The installation
  sends no e-mail yet, so the product shows the Administrator a one-time setup link to hand over.
  The colleague opens it and sets their own password. Rules for the link:
  - it works once, for 72 hours;
  - issuing a new link for the same person cancels the old one;
  - it is shown only at the moment it is issued and is not readable afterwards.
- **Role change.** It ends the person's current sessions, so the new role applies from their next
  sign-in. No session keeps working under the old role.
- **Deactivation.** It ends the person's sessions at once. From then on their sign-in gets the same
  answer as a wrong password, so nobody can tell whether an account exists. Reactivation restores
  sign-in with their existing password. Users are never deleted: their name stays on past records.
- **Guard rails.**
  - The last active Administrator can be neither demoted nor deactivated.
  - Administrators cannot deactivate themselves or change their own role.
- **Record of changes.** Every change to a user is written to an append-only record: who, when,
  which user, what changed. The record is never edited or deleted (BR-08's principle). Viewing it
  belongs to the later audit screens; this spec only writes it.
- **E-mail uniqueness.** One login per e-mail across the installation (spec 0002). An address
  already in use is refused. With one organization per installation in v1 (B-13), this reveals
  nothing about another organization.

## Requirements

1. An Administrator can add a user by giving a full name, an e-mail address and one role. The user
   is then *Invited*, and the Administrator sees a one-time setup link once, ready to copy.
2. Adding a user is refused when:
   - the name is empty or longer than 100 characters;
   - the e-mail address is not a valid address;
   - the e-mail address is already used by any user.

   Each reason is shown at its field, and nothing is created.
3. The setup link lets its holder set a password, 12–128 characters as in spec 0002. After that the
   user is *Active* and signs in with that password.
   - The link works once and for 72 hours.
   - A used, expired or replaced link shows "this link is no longer valid" and sets nothing.
   - An Administrator can issue a new link for an *Invited* user, which cancels the previous one.
4. An *Invited* user cannot sign in. The answer is the same as for a wrong password.
5. An Administrator can change an *Active* or *Invited* user's role. The change ends every session of
   that user, and their next sign-in carries the new role.
6. An Administrator can deactivate a user.
   - Every session of that user ends immediately, and their next request is refused.
   - Their sign-in gets the same answer as a wrong password.
   - A deactivated user's setup link no longer works.
   - Reactivation makes the user *Active* again with their existing password. A user who never set
     a password returns to *Invited*.
7. The organization always keeps at least one active Administrator:
   - demoting or deactivating the last one is refused with a message;
   - this holds even when two Administrators act at the same moment.

   Administrators can neither change their own role nor deactivate themselves.
8. Only an Administrator may list, add or change users or issue links. Every other role is refused.
   A user of another organization is never found (S4, BR-09).
9. Each of these changes is recorded with who did it, when, which user and what changed: adding a
   user, issuing a link, a password set through a link, a role change, a deactivation and a
   reactivation.
   - The record only grows; no entry is ever changed or removed.
   - It never contains a password or a setup link.
10. The setup link is never stored, logged or shown again in readable form after it is issued.
11. Every new text exists in English and Turkish (BR-12).

## User experience

- **Flow.**
  - Users → **Add user**:
    1. Fill in name, e-mail and role.
    2. Save.
    3. **Setup link** panel: copy the link, then Done.
    4. The new row shows *Invited*.
  - Users → choose a user → **User details**:
    - change role → confirm;
    - deactivate → confirm, or reactivate;
    - for an *Invited* user: new setup link.
  - The invited person opens the link → **Set your password**: password and repeat → Sign in with
    the "Your account is ready" notice.
- **States.**
  - Users list: loading · list with status badges (*Invited* amber, *Active* green, *Deactivated*
    grey) and role badges · error with retry · no permission.
  - Add user: form · field errors · saving · server error.
  - Setup link panel: link shown with copy · copied (announced).
  - User details: details · saving · refused by a guard rail (message) · server error · not found.
  - Confirmations: role change, deactivate and reactivate each name the person and the effect
    ("their sessions end").
  - Set your password: form · field errors (length, the two entries differ) · saving · link no
    longer valid · server error.
- **Design reference.** `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6, in the visual language of
  spec 0003. Users, Add user and User details are cards inside the frame. Set your password is a
  centred card like Sign in. Confirmations are dialogs. Badges use the 0003 pill styles.
- **Accessibility.**
  - Every field is labelled.
  - Dialogs trap focus, close with Escape and return focus to the control that opened them.
  - The link can be copied from the keyboard, and the copy is announced.
  - Messages are announced, and every action works from the keyboard.

## Constraints & out of scope

- Sensitive area: S4 — tenant isolation (BR-09)
- Sensitive area: S5 — access control (RBAC) & authentication
- Sensitive area: S6 — audit log (BR-08): this spec writes the first append-only records
- **Depends on:**
  - spec 0002 (sign-in, sessions, lock) and spec 0003 (visual language), both shipped;
  - spec 0004 (second factor, PR #4). New Administrators and HR Managers enrol at their first
    sign-in through 0004's flow. This spec adds nothing to that flow, but its BUILD starts after
    0004 ships so that the sign-in code is settled.
- **Split:** proposed 0005 (user lifecycle, this spec) and a follow-up spec: an Administrator
  resets someone's second factor, which forces re-enrolment. That follow-up resolves B-21's remedy
  and depends on 0004 shipping. Its number is reserved when it is written. Kept apart because 0005
  already has 12 criteria and the reset changes 0004's flow — agent (delegated, ADR-0001),
  2026-12-04.
- **Out of scope:**
  - Sending e-mail, and self-registration.
  - Deleting a user.
  - Editing someone else's name or e-mail. People fix their own details later in self-service.
  - Bulk import.
  - Viewing the record of changes (audit screens).
  - Further organizations (B-13).
  - A forgotten-password flow for active users. Meanwhile an Administrator can deactivate and
    reactivate them, but that keeps the old password. Recorded as a backlog item at plan.
- **Limits:**
  - Setup link valid for 72 hours, single use, at least 128 random bits, stored only as a hash.
  - Users list: up to 500 users per organization shown without paging in v1.

## Acceptance criteria

- [x] AC-1 — An Administrator adds a user with name, e-mail and role. The user appears as *Invited* with that role, and the setup link is shown exactly once.
- [x] AC-2 — Adding is refused, with the reason at its field and nothing created, for an empty or 101-character name, an invalid e-mail, and an e-mail already used by any user (letter case and spaces ignored).
- [x] AC-3 — The setup link sets a 12–128-character password once. Afterwards the user is *Active* and signs in with it. 11 or 129 characters, or two entries that differ, are refused.
- [x] AC-4 — A used link, a link 72 hours or more after issue, a link replaced by a newer one, and a deactivated user's link each show "no longer valid" and set nothing. A link just under 72 hours old still works.
- [x] AC-5 — An *Invited* or deactivated user's sign-in gets exactly the answer a wrong password gets, including the lock count of spec 0002.
- [x] AC-6 — A role change ends every session of that user: their next request is refused with "session ended", and their next sign-in carries the new role.
- [x] AC-7 — Deactivation ends every session of that user at once. Reactivation restores sign-in with the existing password, or returns a user without a password to *Invited*.
- [x] AC-8 — Demoting or deactivating the last active Administrator is refused, even when two Administrators act at the same moment. Administrators cannot change their own role or deactivate themselves.
- [x] AC-9 — Every other role is refused on every user-management action and sees the no-permission state. A user id of another organization answers "not found".
- [x] AC-10 — Adding a user, issuing a link, setting a password through a link, a role change, a deactivation and a reactivation each write one record with actor, time, user and change. No record can be changed or removed. No record holds a password or link.
- [x] AC-11 — The setup link appears in no later response, log entry or stored value in readable form.
- [x] AC-12 — Users, Add user, Setup link, User details, the confirmations and Set your password show every state listed in User experience, in English and Turkish. Fields are labelled, dialogs trap and return focus, messages are announced, and every action works from the keyboard.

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
| Fix rounds | 3 (each re-reviewed: rounds 2–4); VERIFY 2 rounds |
| Review findings: real / noise / deferred | 14 / 3 / 2 (review and VERIFY; B-34, B-36) |
| Regressions introduced | 1 — fix-1 lock created a deadlock (review round 2, M-1), fixed before merge |
| Bugs escaped to production | 0 (not deployed yet) |
