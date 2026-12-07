namespace AnewHr.Application.Common.Errors;

/// <summary>The operation collides with the current state (e.g. setup on an installation that already has a tenant).</summary>
public sealed class ConflictException(string code) : Exception(code)
{
    public const string SetupAlreadyDone = "setup.already-done";
    public const string Concurrent = "conflict";

    /// <summary>Enrolment was asked for while the second factor is already on (spec 0004).</summary>
    public const string SecondFactorAlreadyOn = "second-factor.already-on";

    /// <summary>Confirmation or switching off was asked for while there is nothing to confirm or switch off.</summary>
    public const string SecondFactorOff = "second-factor.off";

    /// <summary>An Administrator or HR Manager cannot switch the second factor off (spec 0004, Requirement 4).</summary>
    public const string SecondFactorMandatory = "second-factor.mandatory";

    /// <summary>The e-mail address is already used by a user of any organization (spec 0005, Requirement 2).</summary>
    public const string EmailTaken = "users.email-taken";

    /// <summary>The change would leave the organization without an active Administrator (spec 0005, Requirement 7).</summary>
    public const string LastAdministrator = "users.last-administrator";

    /// <summary>Administrators neither change their own role nor deactivate themselves (spec 0005, Requirement 7).</summary>
    public const string SelfChange = "users.self-change";

    /// <summary>A setup link is issued only for an invited user (spec 0005, Requirement 3).</summary>
    public const string NotInvited = "users.not-invited";

    /// <summary>The user is deactivated: no role change, no second deactivation (spec 0005, Requirements 5 and 6).</summary>
    public const string Deactivated = "users.deactivated";

    /// <summary>Only a deactivated user is reactivated.</summary>
    public const string NotDeactivated = "users.not-deactivated";

    /// <summary>The setup link is used, expired, replaced or its user deactivated: one answer for all (spec 0005, AC-4).</summary>
    public const string SetupLinkInvalid = "setup-link.invalid";

    /// <summary>The organization already offers this language tag, in any letter case (spec 0006, AC-2).</summary>
    public const string LanguageTagTaken = "languages.tag-taken";

    /// <summary>English and the default language are never removed (spec 0006, BR-12c, AC-6).</summary>
    public const string DefaultOrEnglish = "languages.default-or-english";

    /// <summary>A person chose a language the organization does not offer (any more) (spec 0006, AC-8).</summary>
    public const string LanguageNotFound = "languages.not-found";

    /// <summary>The position changed since it was loaded: the change is refused, nothing is overwritten (spec 0008, Requirement 7).</summary>
    public const string PositionChanged = "positions.changed";

    /// <summary>Only a draft position is edited (spec 0008, Requirement 5).</summary>
    public const string PositionNotDraft = "positions.not-draft";

    /// <summary>The status change is not allowed from the position's status (spec 0008, Requirement 6).</summary>
    public const string PositionTransition = "positions.transition";

    /// <summary>A draft opens only with a posting text that is not blank (spec 0008, Requirement 6).</summary>
    public const string PostingTextRequired = "positions.posting-text-required";

    /// <summary>The hiring manager is not an active Hiring Manager of the organization (spec 0008, Requirement 2).</summary>
    public const string HiringManagerInvalid = "positions.hiring-manager-invalid";

    /// <summary>Another criterion of the position has the same text, ignoring case and surrounding spaces (spec 0009, Requirement 2).</summary>
    public const string CriterionDuplicate = "criteria.duplicate";

    /// <summary>The position already has 30 criteria (spec 0009, Requirement 3).</summary>
    public const string CriteriaLimit = "criteria.limit";

    /// <summary>The first criterion does not move up, nor the last down (spec 0009, Requirement 4).</summary>
    public const string CriterionCannotMove = "criteria.cannot-move";

    /// <summary>The candidate changed since it was loaded: the consent change is refused, nothing is overwritten (spec 0010, Requirement 5).</summary>
    public const string CandidateChanged = "candidates.changed";

    /// <summary>The consent change is not one of Not given → Given, Given → Withdrawn, Withdrawn → Given (spec 0010, Requirement 5).</summary>
    public const string ConsentTransition = "candidates.consent-transition";

    /// <summary>The consent date is before the date of the current consent status (spec 0010, Requirement 5).</summary>
    public const string ConsentDateOrder = "candidates.consent-date-order";

    /// <summary>Only an Open position takes applications (spec 0010, Requirement 6).</summary>
    public const string PositionNotOpen = "applications.position-not-open";

    /// <summary>The candidate already applied to this position (spec 0010, Requirement 6).</summary>
    public const string AlreadyApplied = "applications.already-applied";

    /// <summary>The candidate's retention end has passed: they are added to no position (spec 0010, Requirement 6).</summary>
    public const string RetentionEnded = "applications.retention-ended";

    /// <summary>The application changed since it was loaded: the decision is refused, nothing is changed (spec 0011, Requirement 2, AC-5).</summary>
    public const string ApplicationChanged = "applications.changed";

    /// <summary>The move skips a stage, leaves the four stages or targets the current one (spec 0011, Requirement 2).</summary>
    public const string StageTransition = "applications.stage-transition";

    /// <summary>The application is archived: it is not moved or archived again (spec 0011, Requirements 2 and 3).</summary>
    public const string ApplicationArchived = "applications.archived";

    /// <summary>Only an archived application is restored (spec 0011, Requirement 4).</summary>
    public const string ApplicationNotArchived = "applications.not-archived";

    /// <summary>The engine provider set-up changed (or was removed) since it was loaded: nothing is overwritten (spec 0013, Requirement 2).</summary>
    public const string EngineProviderChanged = "engine-provider.changed";

    /// <summary>The organization already has an engine provider set-up; it is changed by its own commands (spec 0013, Requirement 1).</summary>
    public const string EngineProviderExists = "engine-provider.exists";

    /// <summary>There is no engine provider set-up to test (spec 0013, AC-4).</summary>
    public const string EngineProviderNotConfigured = "engine-provider.not-configured";

    /// <summary>Criteria are suggested only from a posting text that is not blank (spec 0014, Requirement 1).</summary>
    public const string SuggestionPostingEmpty = "criteria-suggestions.posting-empty";

    /// <summary>The suggestion is already accepted or dismissed, also by someone else meanwhile (spec 0014, AC-5).</summary>
    public const string SuggestionDecided = "criteria-suggestions.decided";

    /// <summary>The suggestion belongs to an earlier answer: a newer one replaced it (spec 0014, AC-6).</summary>
    public const string SuggestionReplaced = "criteria-suggestions.replaced";

    /// <summary>The candidate already has a CV: replace it instead (spec 0015, Requirement 2, AC-6).</summary>
    public const string CvAlreadyExists = "cvs.already-exists";

    /// <summary>The CV the screen showed was replaced or removed meanwhile: nothing is changed (spec 0015, Requirement 6).</summary>
    public const string CvChanged = "cvs.changed";

    /// <summary>The candidate's retention end has passed: a CV is only removed, never uploaded, replaced, shown or downloaded (spec 0015, Requirement 6).</summary>
    public const string CvRetentionEnded = "cvs.retention-ended";

    /// <summary>The CV has no masked evidence text: no text was found in it (spec 0015, Requirement 3).</summary>
    public const string CvNoText = "cvs.no-text";

    /// <summary>The application is archived: it is not assessed (spec 0016, Requirement 3).</summary>
    public const string MatchArchived = "match.archived";

    /// <summary>The candidate's retention end has passed: no assessment, no evidence shown (spec 0016, Requirements 3 and 6).</summary>
    public const string MatchRetentionEnded = "match.retention-ended";

    /// <summary>Only an application of an Open position is assessed (spec 0016, Requirement 3).</summary>
    public const string MatchPositionNotOpen = "match.position-not-open";

    /// <summary>The position has no criteria to assess against (spec 0016, Requirement 3).</summary>
    public const string MatchNoCriteria = "match.no-criteria";

    /// <summary>The candidate has no CV (spec 0016, Requirement 3).</summary>
    public const string MatchNoCv = "match.no-cv";

    /// <summary>The candidate's CV has no text to read (spec 0016, Requirement 3).</summary>
    public const string MatchNoText = "match.no-text";

    /// <summary>An assessment of the application is already running (spec 0016, Requirement 3, AC-4).</summary>
    public const string MatchRunning = "match.running";

    /// <summary>
    /// What the request rests on changed meanwhile: the CV, the position or the application changed during the engine call,
    /// or a human verdict targets an assessment that is no longer the newest or whose evidence was deleted (spec 0016, AC-6).
    /// </summary>
    public const string MatchChanged = "match.changed";

    /// <summary>The application is archived: no questions are suggested, decided, added or removed and no scorecard is recorded (spec 0018).</summary>
    public const string KitArchived = "kit.archived";

    /// <summary>The candidate's retention end has passed: nothing of the kit is shown or recorded (spec 0018, Requirement 8).</summary>
    public const string KitRetentionEnded = "kit.retention-ended";

    /// <summary>Questions are suggested only for an application of an <i>Open</i> position (spec 0018, Requirement 3).</summary>
    public const string KitPositionNotOpen = "kit.position-not-open";

    /// <summary>The application has no match assessment yet (spec 0018, Requirement 3).</summary>
    public const string KitNoAssessment = "kit.no-assessment";

    /// <summary>The newest assessment's evidence was deleted with its CV (spec 0018, Requirement 3).</summary>
    public const string KitEvidenceDeleted = "kit.evidence-deleted";

    /// <summary>No row of the newest assessment is <i>Uncertain</i> as a person sees it (spec 0018, Requirement 3).</summary>
    public const string KitNoUncertain = "kit.no-uncertain";

    /// <summary>A question request for the application is already running (spec 0018, Requirement 3, AC-4).</summary>
    public const string KitRunning = "kit.running";

    /// <summary>What the request rests on changed meanwhile (spec 0018): the assessment, CV, application, a question or a scorecard.</summary>
    public const string KitChanged = "kit.changed";

    /// <summary>The suggestion was already decided (spec 0018, AC-6).</summary>
    public const string KitDecided = "kit.decided";

    /// <summary>The suggestion belongs to an earlier answer: a newer one replaced it (spec 0018, AC-5, AC-6).</summary>
    public const string KitReplaced = "kit.replaced";

    /// <summary>The kit already holds 40 questions (spec 0018, Limits).</summary>
    public const string KitFull = "kit.full";

    /// <summary>An active key of the organization already has this name, case ignored (spec 0023, AC-1).</summary>
    public const string IntegrationKeyNameTaken = "integration-keys.name-taken";

    /// <summary>The organization already has 10 active keys (spec 0023, AC-1).</summary>
    public const string IntegrationKeyLimit = "integration-keys.limit";

    /// <summary>The key is already revoked, also by someone else meanwhile (spec 0023, AC-2).</summary>
    public const string IntegrationKeyAlreadyRevoked = "integration-keys.already-revoked";

    /// <summary>The organization already has 5 webhook endpoints that are not deleted (spec 0024, AC-1).</summary>
    public const string WebhookLimit = "webhooks.limit";

    /// <summary>An endpoint of the organization that is not deleted already has this name, case ignored (spec 0024, AC-1).</summary>
    public const string WebhookNameTaken = "webhooks.name-taken";

    /// <summary>The endpoint's status changed meanwhile: the change does not apply to its status now (spec 0024, AC-8).</summary>
    public const string WebhookAlreadyChanged = "webhooks.already-changed";

    /// <summary>The endpoint is deleted: it is not enabled, disabled or deleted again (spec 0024, AC-8).</summary>
    public const string WebhookDeleted = "webhooks.deleted";

    public string Code { get; } = code;
}
