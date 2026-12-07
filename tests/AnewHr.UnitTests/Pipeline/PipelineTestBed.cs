using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ArchiveApplication;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplication;
using AnewHr.Application.Features.Pipeline.Commands.RestoreApplication;
using AnewHr.Application.Features.Pipeline.Queries.GetApplication;
using AnewHr.Application.Features.Pipeline.Queries.GetPositionPipeline;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Candidates;
using AnewHr.UnitTests.Support;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// An organization with staff, an Open position naming Hilal as its Hiring Manager, and applications added
/// through spec 0010's handler (so each has its "added" record), for the spec 0011 handlers.
/// </summary>
public sealed class PipelineTestBed
{
    public const string Rationale = "Strong backend experience, matches the criteria.";

    public PipelineTestBed()
    {
        Candidates = new CandidateTestBed();
        Log = new InMemoryAuditLog(Candidates.Store, Candidates.Positions.Store);
        Position = Candidates.Positions.Seed(PositionStatus.Open, hiringManager: Candidates.Positions.Hilal.Id);
    }

    public CandidateTestBed Candidates { get; }

    public InMemoryAuditLog Log { get; }

    public Position Position { get; }

    public Microsoft.Extensions.Time.Testing.FakeTimeProvider Time => Candidates.Time;

    public FakeCurrentUser Actor
    {
        get => Candidates.Actor;
        set => Candidates.Actor = value;
    }

    public static CancellationToken Ct => CandidateTestBed.Ct;

    public DateOnly Today => Candidates.Today;

    public ApplicationViews Views => new(Log, Candidates.Positions.Store, Time);

    public PipelineDecisions Decisions => new(Actor, Candidates.Positions.Visibility, Log, Log, Views, Log, Candidates.Webhooks, Time, Microsoft.Extensions.Logging.Abstractions.NullLogger<PipelineDecisions>.Instance);

    public FakeCurrentUser As(Role role) => Candidates.As(role);

    public FakeCurrentUser AsHilal() => Candidates.Positions.As(Candidates.Positions.Hilal);

    /// <summary>A candidate added to <paramref name="position"/> (the bed's Open one by default), as HR would; answers the application.</summary>
    public async Task<JobApplication> ApplyAsync(Position? position = null, DateOnly? retentionEndsOn = null)
    {
        FakeCurrentUser actor = Actor;
        Actor = Candidates.Positions.As(Candidates.Positions.Specialist);
        Candidate candidate = Candidates.Seed(retentionEndsOn: retentionEndsOn);
        await Candidates.AddAsync(candidate.Id, (position ?? Position).Id);
        Actor = actor;
        Time.Advance(TimeSpan.FromMinutes(1));
        return Candidates.Store.Applications.Single(a => a.CandidateId == candidate.Id);
    }

    public uint VersionOf(JobApplication application) => Log.VersionOf(application);

    /// <summary>
    /// A move as the screen sends it: forward with the first reason of the target's list (spec 0020) and the rationale
    /// as its note, back with the rationale and no reason. A skip forward also carries a reason, so 0011's refusals
    /// stay what they were.
    /// </summary>
    public Task<ApplicationView> MoveAsync(JobApplication application, ApplicationStage to, string rationale = Rationale, uint? version = null) =>
        MoveWithAsync(application, to, to > application.Stage && MoveReasons.For(to).Count > 0 ? MoveReasons.For(to)[0].ToString() : null, rationale, version);

    /// <summary>A move with exactly the reason and rationale given (spec 0020).</summary>
    public Task<ApplicationView> MoveWithAsync(JobApplication application, ApplicationStage to, string? reason, string? rationale, uint? version = null) =>
        new MoveApplicationCommandHandler(Decisions).Handle(new MoveApplicationCommand(application.Id, to.ToString(), reason, rationale, version ?? VersionOf(application)), Ct);

    public Task<ApplicationView> ArchiveAsync(JobApplication application, ArchiveReason reason = ArchiveReason.DoesNotMeetCriteria, string rationale = Rationale, uint? version = null) =>
        new ArchiveApplicationCommandHandler(Decisions).Handle(new ArchiveApplicationCommand(application.Id, reason.ToString(), rationale, version ?? VersionOf(application)), Ct);

    public Task<ApplicationView> RestoreAsync(JobApplication application, string rationale = Rationale, uint? version = null) =>
        new RestoreApplicationCommandHandler(Decisions).Handle(new RestoreApplicationCommand(application.Id, rationale, version ?? VersionOf(application)), Ct);

    public Task<ApplicationView> GetAsync(Guid applicationId) =>
        new GetApplicationQueryHandler(Candidates.Positions.Visibility, Log, Views).Handle(new GetApplicationQuery(applicationId), Ct);

    public Task<PositionPipelineView> PipelineAsync(Guid positionId) =>
        new GetPositionPipelineQueryHandler(Candidates.Positions.Visibility, Candidates.Positions.Store, Log, Time).Handle(new GetPositionPipelineQuery(positionId), Ct);

    /// <summary>The application's stage and archive state, to show that a refusal changed nothing.</summary>
    public static (ApplicationStage Stage, DateTimeOffset? StageChangedAt, DateTimeOffset? ArchivedAt, ArchiveReason? Reason) StateOf(JobApplication application) =>
        (application.Stage, application.StageChangedAt, application.ArchivedAt, application.ArchiveReason);
}
