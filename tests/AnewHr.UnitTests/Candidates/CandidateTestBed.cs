using AnewHr.Application.Features.Candidates;
using AnewHr.Application.Features.Candidates.Commands.AddApplication;
using AnewHr.Application.Features.Candidates.Commands.RecordCandidate;
using AnewHr.Application.Features.Candidates.Commands.RecordConsent;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Positions;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnewHr.UnitTests.Candidates;

/// <summary>An organization with its staff, positions and a signed-in HR Specialist, for the spec 0010 handlers.</summary>
public sealed class CandidateTestBed
{
    /// <summary>The clock starts here: 5 December 2026, 09:00 UTC.</summary>
    public static readonly DateTimeOffset Start = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    public CandidateTestBed()
    {
        Positions = new PositionTestBed();
        Positions.Time.SetUtcNow(Start);
        Store = new InMemoryCandidateStore(Positions.Store);
    }

    public PositionTestBed Positions { get; }

    public InMemoryCandidateStore Store { get; }

    /// <summary>Spec 0024: the events the write paths queue.</summary>
    public RecordingWebhookOutbox Webhooks { get; } = new();

    public Microsoft.Extensions.Time.Testing.FakeTimeProvider Time => Positions.Time;

    public Guid TenantId => Positions.TenantId;

    public FakeCurrentUser Actor
    {
        get => Positions.Actor;
        set => Positions.Actor = value;
    }

    public DateOnly Today => DateOnly.FromDateTime(Time.GetUtcNow().UtcDateTime);

    public static CancellationToken Ct => PositionTestBed.Ct;

    public CandidateManagement Management => new(Actor, Store, Store, Store, Store, Time);

    public FakeCurrentUser As(Role role) => Positions.As(Positions.AddStaff($"Staff {role}", role));

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public RecordCandidateCommand Command(
        string fullName = "Ayşe Yılmaz",
        string? email = "ayse@example.test",
        string? phone = null,
        string source = "Email",
        string consent = "Given",
        string? consentDate = "today",
        string? retentionEndsOn = "next-year") =>
        new(
            fullName,
            email,
            phone,
            source,
            consent,
            consentDate == "today" ? (consent == "Given" ? Iso(Today) : null) : consentDate,
            retentionEndsOn == "next-year" ? Iso(Today.AddYears(1)) : retentionEndsOn!);

    public RecordCandidateCommandHandler RecordHandler() =>
        new(Management, Store, Store, Store, Time, NullLogger<RecordCandidateCommandHandler>.Instance);

    public Task<RecordedCandidate> RecordAsync(RecordCandidateCommand? command = null) => RecordHandler().Handle(command ?? Command(), Ct);

    public Task<CandidateDetails> ConsentAsync(Guid candidateId, string status, DateOnly date, uint? version = null) =>
        new RecordConsentCommandHandler(Management, Time).Handle(
            new RecordConsentCommand(candidateId, status, Iso(date), version ?? Store.VersionOf(Store.Candidates.Single(c => c.Id == candidateId))), Ct);

    public Task<CandidateDetails> AddAsync(Guid candidateId, Guid positionId) =>
        new AddApplicationCommandHandler(Management, Store, Store, Store, Webhooks, Time).Handle(new AddApplicationCommand(candidateId, positionId), Ct);

    /// <summary>A saved candidate, numbered after the previous one.</summary>
    public Candidate Seed(ConsentStatus consent = ConsentStatus.Given, DateOnly? retentionEndsOn = null, string fullName = "Ayşe Yılmaz")
    {
        int number = Store.Candidates.Count + 1;
        Candidate candidate = Candidate.Create(
            Guid.NewGuid(), TenantId, number, fullName, $"c{number}@example.test", null, CandidateSource.Email,
            consent == ConsentStatus.NotGiven ? ConsentStatus.NotGiven : ConsentStatus.Given,
            consent == ConsentStatus.NotGiven ? null : Today.AddDays(-30),
            retentionEndsOn ?? Today.AddYears(1),
            Positions.Specialist.Id,
            Start.AddMinutes(number));
        if (consent == ConsentStatus.Withdrawn)
        {
            candidate.RecordConsent(ConsentStatus.Withdrawn, Today.AddDays(-10));
        }

        return Store.Seed(candidate);
    }
}
