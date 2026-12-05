using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// A person HR recorded (spec 0010): the least personal data that lets HR reach them (Clarify, data
/// minimization), where they came from, their KVKK consent and how long their data may be kept. Personal
/// data lives in <see cref="FullName"/>, <see cref="Email"/> and <see cref="Phone"/> only, so anonymizing
/// later (backlog B-57) changes this row and nothing else. No age, gender, photo or national ID exists here.
/// </summary>
public sealed class Candidate : ITenantOwned
{
    public const int FullNameMaxLength = 150;
    public const int EmailMaxLength = 254;
    public const int PhoneMinLength = 7;
    public const int PhoneMaxLength = 20;
    public const int PhoneMinDigits = 7;

    private Candidate()
    {
        BusinessId = FullName = string.Empty;
    }

    private Candidate(Guid id, Guid tenantId, int number, Guid createdByUserId, DateTimeOffset now)
        : this()
    {
        Id = id;
        TenantId = tenantId;
        Number = number;
        BusinessId = CandidateBusinessId.Format(number);
        CreatedByUserId = createdByUserId;
        CreatedAt = now;
    }

    /// <summary>
    /// A new candidate with the number the organization's counter gave it (AC-1). Name, e-mail and phone are
    /// trimmed; an empty e-mail or phone is none. Intake records <see cref="ConsentStatus.Given"/> with its date
    /// or <see cref="ConsentStatus.NotGiven"/> without one; the validator refused anything else before.
    /// </summary>
    public static Candidate Create(
        Guid id,
        Guid tenantId,
        int number,
        string fullName,
        string? email,
        string? phone,
        CandidateSource source,
        ConsentStatus consentStatus,
        DateOnly? consentDate,
        DateOnly retentionEndsOn,
        Guid createdByUserId,
        DateTimeOffset now)
    {
        if (consentStatus == ConsentStatus.Withdrawn || (consentStatus == ConsentStatus.Given) != consentDate.HasValue)
        {
            throw new ArgumentException("Intake records Given with its date, or Not given without one.", nameof(consentStatus));
        }

        string? trimmedEmail = Blank(email);
        string? trimmedPhone = Blank(phone);
        if (trimmedEmail is null && trimmedPhone is null)
        {
            throw new ArgumentException("A candidate has an e-mail or a phone.", nameof(email));
        }

        return new Candidate(id, tenantId, number, createdByUserId, now)
        {
            FullName = fullName.Trim(),
            Email = trimmedEmail,
            Phone = trimmedPhone,
            Source = source,
            ConsentStatus = consentStatus,
            ConsentDate = consentDate,
            RetentionEndsOn = retentionEndsOn,
        };
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary><c>A-NNNN</c>, unique in the organization; it never changes and is never reused (AC-1, AC-2).</summary>
    public string BusinessId { get; private set; }

    /// <summary>The candidate's number within the organization, from 1.</summary>
    public int Number { get; private set; }

    public string FullName { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public CandidateSource Source { get; private set; }

    public ConsentStatus ConsentStatus { get; private set; }

    /// <summary>The date the current status was given or withdrawn (UTC calendar date); none while Not given.</summary>
    public DateOnly? ConsentDate { get; private set; }

    /// <summary>The last day the candidate's data may be kept (UTC calendar date; S3).</summary>
    public DateOnly RetentionEndsOn { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    /// <summary>The retention end has passed: its last day is before <paramref name="today"/>; on that day itself it still runs (AC-6).</summary>
    public bool RetentionEnded(DateOnly today) => RetentionEndsOn < today;

    /// <summary>
    /// Records a consent change as the candidate made it (spec 0010, Requirement 5): Not given → Given,
    /// Given → Withdrawn, Withdrawn → Given; the date is never before the current one. Withdrawal changes
    /// nothing else (Clarify, Consent). Answers the status before.
    /// </summary>
    public ConsentStatus RecordConsent(ConsentStatus next, DateOnly date)
    {
        bool allowed = (ConsentStatus, next) is
            (ConsentStatus.NotGiven, ConsentStatus.Given) or
            (ConsentStatus.Given, ConsentStatus.Withdrawn) or
            (ConsentStatus.Withdrawn, ConsentStatus.Given);
        if (!allowed)
        {
            throw new ConsentChangeRefusedException(ConsentRefusal.Transition);
        }

        if (ConsentDate is { } current && date < current)
        {
            throw new ConsentChangeRefusedException(ConsentRefusal.DateBeforeCurrent);
        }

        ConsentStatus before = ConsentStatus;
        ConsentStatus = next;
        ConsentDate = date;
        return before;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Why the candidate refused a consent change (spec 0010, Requirement 5).</summary>
public enum ConsentRefusal
{
    /// <summary>The change is not one of the three allowed ones; recording the current status again is one of these.</summary>
    Transition,

    /// <summary>The date is before the date of the current status.</summary>
    DateBeforeCurrent,
}

/// <summary>A consent change the candidate does not allow; nothing was changed.</summary>
public sealed class ConsentChangeRefusedException(ConsentRefusal reason) : Exception($"The consent change was refused: {reason}.")
{
    public ConsentRefusal Reason { get; } = reason;
}
