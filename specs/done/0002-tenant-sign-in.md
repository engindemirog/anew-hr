# Spec 0002 — Tenant setup and sign-in

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0002)

## Intent

An organization that installs ANEW HR needs to set itself up, and its staff need to sign in, before
any HR work can start. Success means this: on a fresh installation, the first person creates the
organization (the tenant) and becomes its Administrator. Staff then sign in with e-mail and password,
and the system shows each person only their own organization. This is the first slice where access
is enforced, so it turns the walking skeleton's default-deny rule into real behaviour. It also makes
tenant isolation (BR-09) observable. It deliberately leaves out the one-time-code second factor,
adding and managing users, and managing languages; those follow as specs 0004, 0005 and 0006 (0003 is the visual design foundation).

Clarify decisions — agent (delegated, ADR-0001), 2026-12-04:
- **First tenant.** A one-time setup on a fresh installation creates it. Creating further tenants
  (SaaS operator) is out of scope (B-13).
- **E-mail addresses.** An e-mail address identifies one login across the whole installation, so
  sign-in needs no tenant field. Matching ignores letter case and surrounding spaces.
- **Passwords.** 12 to 128 characters, with no composition rules (current NIST guidance).
- **Repeated failures.** 5 consecutive failed sign-ins lock the login for 15 minutes.
- **Sessions.** A signed-in person stays signed in while they use the app. After 7 days without use
  they must sign in again. Signing out ends the session on that device.
- **This slice's screens.** The Administrator's user list is the only screen behind access control.
  It is enough to prove role checks and tenant isolation.

## Requirements

1. On an installation with no tenant, a person can run setup once. Setup takes an organization name, their
   own name, an e-mail address and a password. It creates the tenant and that person as its
   Administrator. Once a tenant exists, setup is no longer available.
2. A person signs in with e-mail and password. A wrong e-mail and a wrong password get the same
   message, which never reveals which one was wrong or whether the e-mail exists.
3. After 5 consecutive failed sign-ins, the login is locked for 15 minutes. During the lock even the
   correct password is refused, with a message to try again later. A successful sign-in resets the
   count. Failures are counted per e-mail address whether or not it belongs to a login, so the
   locked message never reveals whether an e-mail exists.
4. A signed-in person sees their name, their organization's name and their role. They stay signed
   in across reloads while they use the app, up to 7 days without use. Signing out ends the session
   on that device only (other devices stay signed in), and an ended session cannot be resumed.
5. The Administrator sees the list of their own organization's users: name, e-mail and role. They
   never see another organization's users. Other roles cannot open the list.
6. Every operation other than system status, setup, sign-in and continuing a session needs a
   signed-in person. It is refused without one, and refused when the person's role does not
   allow it.
7. Passwords are never shown, returned, written to logs, or stored in a readable form.
8. Every new text exists in English and Turkish, as in spec 0001 (BR-12).

## User experience

- **Flow.**
  1. Fresh installation: the web app opens on **Setup**. The person submits it, then lands on
     **Sign in** with a confirmation that the organization is ready.
  2. Installation with a tenant: the web app opens on **Sign in**. Signing in leads to **Home**,
     which shows the person's name, organization and role and a **Sign out** action. An
     Administrator also sees a **Users** link.
  3. **Users** shows the organization's users.
  4. **Sign out** returns to **Sign in**.
  5. The language switch and the system status from spec 0001 stay on every screen.
- **States.**
  - Setup: form · field errors · submitting · server error (try again).
  - Sign in: form · field errors · submitting · invalid credentials · locked (try later) ·
    server error.
  - Home: signed in.
  - Users: loading · list · error with retry · no permission (any role other than Administrator).
  - Session ended or expired: Sign in, with a message that the session ended.
- **Design reference.** None; the flow above is the design.
- **Accessibility.**
  - Every field has a visible label.
  - Field errors are tied to their field and announced. The invalid-credentials and locked messages
    are announced.
  - Every action works from the keyboard. After a failed submit, focus moves to the first field
    error or to the message.

## Constraints & out of scope

- Sensitive area: S4 — tenant isolation (BR-09)
- Sensitive area: S5 — access control (RBAC) & authentication
- **Out of scope:**
  - One-time-code second factor. It is mandatory for `Admin` and `HrManager` (docs/security.md) and
    comes in spec 0004. Until 0004 ships, the product is not deployed to production.
  - Adding, editing and deactivating users, and changing roles (spec 0005).
  - Password reset and e-mail delivery.
  - Language management (spec 0006).
  - Creating further tenants (B-13).
  - Candidate sign-in (B-1).
- **Split:** the Tenancy + Identity foundation is split into 0002 (setup, sign-in, isolation),
  0004 (OTP), 0005 (user management) and 0006 (languages); renumbered when 0003 became the visual design foundation (ADR-0002 era, owner feedback) — agent (delegated, ADR-0001), 2026-12-04.
  Each is one user capability within about 10 criteria.

## Acceptance criteria

- [x] AC-1 — On an installation with no tenant, setup with valid data creates the tenant and its Administrator. That person can then sign in, and Home shows their name, the organization name and the role Administrator.
- [x] AC-2 — Once a tenant exists, setup is refused and the web app opens on Sign in. When two setups are submitted at the same time on a fresh installation, exactly one succeeds and exactly one tenant exists.
- [x] AC-3 — Setup refuses, each with a message on the field concerned:
  - a password of 11 characters (12 and 128 are accepted) or of 129 characters;
  - an invalid e-mail address;
  - an empty or whitespace-only organization name or person name, or one longer than 100 characters.

  Nothing is created when setup is refused.
- [x] AC-4 — Sign-in succeeds with the e-mail written in any letter case and with surrounding spaces. A wrong password and an unknown e-mail produce the same response and the same message.
- [x] AC-5 — After 5 consecutive failed sign-ins the login is locked:
  - The correct password is refused with the locked message at 14 min 59 s after the 5th failure, and accepted at 15 min 0 s.
  - 4 failures followed by a success reset the count.
  - An unknown e-mail gets the same locked message after 5 failures.
- [x] AC-6 — A signed-in person stays signed in across a reload, and past the short-lived part of the session, without signing in again. After 7 days without use, the next action leads to Sign in with the session-ended message.
- [x] AC-7 — Sign out returns to Sign in. A session that was signed out, or one that was already used to continue, cannot be used again; the attempt is refused.
- [x] AC-8 — An Administrator's user list contains exactly the users of their own tenant, never one of another tenant's. A signed-in person with any other role is refused and sees the no-permission state. A request without a session is refused.
- [x] AC-9 — Every operation other than status, setup, sign-in and continuing a session is refused without a valid session. The default-deny architecture rule from 0001 still fails on an undeclared request. A test proves that a secured request reaches its handler only when the role check passes.
- [x] AC-10 — The Setup, Sign in, Home and Users screens show every state listed in User experience, in English and in Turkish. Every field is labelled, errors and messages are announced, and every action works from the keyboard.
- [x] AC-11 — No response, log entry or stored value contains a password in readable form. A stored password cannot be compared as plain text.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 after approval (Constraints text only: follow-up spec numbers after 0003 became the visual foundation) |
| Fix rounds | 3 (each re-reviewed: rounds 2–4) |
| Review findings: real / noise / deferred | 15 / 4 / 4 (review r1 12/1/2, r2 2/0/0, r3 clean, VERIFY 1/3/0, r4 0/0/1; B-16, B-17, B-18; builder doubts B-14/B-15 fixed in fix-1) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed; deployment waits for 0004 OTP) |
