using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// One engine answer of interview questions for an application (spec 0018, Clarify, Stored as made; BR-10): the match
/// assessment it read, the CV upload that assessment read, the model and engine version that answered, the question
/// language, who asked and when, and how many suggestions were set aside, by reason. Stored once and never changed (the
/// table is append-only). The suggestions' words are not here: they are sealed in
/// <see cref="InterviewQuestionSuggestionText"/>, which goes with the CV (S3). The newest run of an application (highest
/// <see cref="Sequence"/>) is the shown list.
/// </summary>
public sealed class InterviewQuestionRun : ITenantOwned
{
    public const int MaxSuggestions = 30;

    private InterviewQuestionRun()
    {
        Model = EngineVersion = Language = string.Empty;
    }

    public static InterviewQuestionRun Create(
        Guid id,
        Guid tenantId,
        Guid applicationId,
        Guid assessmentId,
        Guid cvId,
        string model,
        string engineVersion,
        string language,
        int setAsideByRules,
        int setAsideProtected,
        Guid requestedByUserId,
        DateTimeOffset requestedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(engineVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentOutOfRangeException.ThrowIfNegative(setAsideByRules);
        ArgumentOutOfRangeException.ThrowIfNegative(setAsideProtected);
        return new InterviewQuestionRun
        {
            Id = id,
            TenantId = tenantId,
            ApplicationId = applicationId,
            AssessmentId = assessmentId,
            CvId = cvId,
            Model = model,
            EngineVersion = engineVersion,
            Language = language,
            SetAsideByRules = setAsideByRules,
            SetAsideProtected = setAsideProtected,
            RequestedByUserId = requestedByUserId,
            RequestedAt = requestedAt.ToUniversalTime(),
        };
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid ApplicationId { get; private set; }

    /// <summary>The match assessment whose <i>Uncertain</i> rows the engine read.</summary>
    public Guid AssessmentId { get; private set; }

    /// <summary>The CV upload that assessment read. No foreign key: the CV may be gone, the record stays.</summary>
    public Guid CvId { get; private set; }

    public string Model { get; private set; }

    public string EngineVersion { get; private set; }

    /// <summary>The language tag the questions were asked in: the asker's (BR-12d).</summary>
    public string Language { get; private set; }

    /// <summary>Suggestions set aside by the rules: unknown criterion, length, line break, ambiguous character, quote, repeat, limit.</summary>
    public int SetAsideByRules { get; private set; }

    /// <summary>Suggestions set aside because they hold a listed protected-characteristic word.</summary>
    public int SetAsideProtected { get; private set; }

    public Guid RequestedByUserId { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>Orders an application's runs (database identity): the highest is the newest.</summary>
    public long Sequence { get; private set; }

    public override string ToString() => $"{nameof(InterviewQuestionRun)} {{ Id = {Id}, ApplicationId = {ApplicationId} }}";
}

/// <summary>
/// One kept suggestion of a run (spec 0018): which criterion it is for and its place in the engine's order. No words: they
/// are sealed in <see cref="InterviewQuestionSuggestionText"/>. Append-only, never changed (BR-10).
/// </summary>
public sealed class InterviewQuestionSuggestion : ITenantOwned
{
    private InterviewQuestionSuggestion()
    {
    }

    public InterviewQuestionSuggestion(Guid id, Guid tenantId, Guid runId, Guid criterionId, int place)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(place, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(place, InterviewQuestionRun.MaxSuggestions);
        Id = id;
        TenantId = tenantId;
        RunId = runId;
        CriterionId = criterionId;
        Place = place;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid RunId { get; private set; }

    public Guid CriterionId { get; private set; }

    /// <summary>Its place in the engine's order among the kept suggestions, from 1.</summary>
    public int Place { get; private set; }

    public override string ToString() => $"{nameof(InterviewQuestionSuggestion)} {{ Id = {Id}, CriterionId = {CriterionId} }}";
}

/// <summary>
/// A suggestion's words — question and listen-for line — sealed with a key outside the database and bound to the
/// organization, the run and the suggestion (spec 0018, Clarify, Stored as made; S3). CV-derived (they may quote a passage):
/// never changed, deleted with the CV upload the run's assessment read (<see cref="CvId"/>, a cascade), so the CV's words
/// never outlive the CV. The suggestion and its decision stay.
/// </summary>
public sealed class InterviewQuestionSuggestionText : ITenantOwned
{
    private InterviewQuestionSuggestionText()
    {
        Sealed = [];
    }

    public InterviewQuestionSuggestionText(Guid suggestionId, Guid tenantId, Guid cvId, byte[] sealedValue)
    {
        ArgumentNullException.ThrowIfNull(sealedValue);
        SuggestionId = suggestionId;
        TenantId = tenantId;
        CvId = cvId;
        Sealed = sealedValue;
    }

    public Guid SuggestionId { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>The CV upload the words rest on; deleting that CV deletes this row.</summary>
    public Guid CvId { get; private set; }

    public byte[] Sealed { get; private set; }

    public override string ToString() => $"{nameof(InterviewQuestionSuggestionText)} {{ SuggestionId = {SuggestionId} }}";
}
