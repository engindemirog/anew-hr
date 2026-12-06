using System.Security.Cryptography;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.CandidateCvs;
using AnewHr.UnitTests.MatchAssessments;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>
/// Spec 0018's services over spec 0016's test bed: one application with four criteria assessed as the AC-1 example — an
/// engine-<i>Uncertain</i> row, a <i>Met</i> row with a human <i>Uncertain</i>, an engine-<i>Uncertain</i> row with a human
/// <i>Met</i>, and a <i>Not met</i> row — the real gateway with the fake provider and the real sealers. Synthetic people only.
/// </summary>
public sealed class KitTestBed
{
    public const string AssessmentAnswer = """
        {"rows":[
          {"criterionNumber":1,"verdict":"uncertain","explanation":"The CV does not say how long C# was used in production.","passages":["Six years of C# and .NET in production."]},
          {"criterionNumber":2,"verdict":"met","explanation":"A team lead role is stated.","passages":["Led a team of four engineers."]},
          {"criterionNumber":3,"verdict":"uncertain","explanation":"No language level is given.","passages":[]},
          {"criterionNumber":4,"verdict":"notMet","explanation":"Only basic container knowledge is stated.","passages":["Basic Docker knowledge."]}
        ]}
        """;

    /// <summary>Two questions for criterion 1, one for criterion 2.</summary>
    public const string KitAnswer = """
        {"suggestions":[
          {"criterionNumber":1,"question":"Which production C# services did you own, and for how long?","listenFor":"Names services, years and their own part."},
          {"criterionNumber":1,"question":"How did you profile a slow .NET service last time?","listenFor":"Describes tools and a measured result."},
          {"criterionNumber":2,"question":"How did you grow the engineers you led?","listenFor":"Gives a concrete coaching example."}
        ]}
        """;

    public KitTestBed(Role role = Role.HrSpecialist)
    {
        Match = new MatchTestBed(role);
        Criteria =
        [
            new MatchCriterion(Guid.NewGuid(), "5+ years of C#", CriterionType.Required, "Experience section."),
            new MatchCriterion(Guid.NewGuid(), "Team leadership", CriterionType.Required, "Ask for an example."),
            new MatchCriterion(Guid.NewGuid(), "Fluent English", CriterionType.Preferred, "Interview in English."),
            new MatchCriterion(Guid.NewGuid(), "Production Kubernetes", CriterionType.Required, "Ask about clusters."),
        ];
        Match.Subject = Match.Subject with { Criteria = Criteria };
        Kits = new InMemoryKitStore(Match.Store);
        Uow = new KitUnitOfWork(Match.Store, Kits);
        Match.Staff.Names[Match.Hr.UserId!.Value] = "Deniz Örnek";
    }

    public MatchTestBed Match { get; }

    public IReadOnlyList<MatchCriterion> Criteria { get; }

    public InMemoryKitStore Kits { get; }

    public KitUnitOfWork Uow { get; }

    public AesGcmKitSuggestionSealer Sealer { get; } = new(AesGcmCvSealerTests.Settings(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)));

    public Guid ApplicationId => Match.ApplicationId;

    public DateOnly Today => Match.Today;

    public static CancellationToken Ct => MatchTestBed.Ct;

    public FakeCurrentUser Actor
    {
        get => Match.Hr;
        set
        {
            Match.Hr = value;
            Match.Engine.Actor = value;
        }
    }

    public SuggestQuestionsFlow Flow => new(
        Actor, new PositionVisibility(Actor), Match.Store, Match.Reading, Match.Store, Kits, Match.Text, new MatchTestBed.FixedLanguage(() => Match.Language),
        Match.Engine.Gateway, Sealer, Uow, Match.Engine.Time, NullLogger<SuggestQuestionsFlow>.Instance);

    public InterviewKitEditing Editing => new(Actor, new PositionVisibility(Actor), Match.Store, Kits, Sealer, Uow, Match.Engine.Time, NullLogger<InterviewKitEditing>.Instance);

    public InterviewScorecards Scorecards => new(Actor, new PositionVisibility(Actor), Match.Store, Kits, Uow, Match.Engine.Time, NullLogger<InterviewScorecards>.Instance);

    public InterviewKitReading Reading => new(
        Actor, new PositionVisibility(Actor), Match.Store, Match.Reading, Kits, Sealer, Match.Staff, Match.Engine.Time, NullLogger<InterviewKitReading>.Instance);

    /// <summary>Assesses the application as the AC-1 example: row 2 overruled to Uncertain, row 3 to Met by a person.</summary>
    public async Task<Guid> AssessAsync()
    {
        FakeCurrentUser asker = Actor;
        Guid assessment = await Match.AssessAsync(AssessmentAnswer);
        await Match.Verdicts.RecordAsync(assessment, Criteria[1].Id, MatchVerdict.Uncertain, "Team size alone says little.", Ct);
        await Match.Verdicts.RecordAsync(assessment, Criteria[2].Id, MatchVerdict.Met, "Spoke English in the phone screen.", Ct);
        Actor = asker;
        return assessment;
    }

    public async Task<Guid> SuggestAsync(string answer = KitAnswer)
    {
        Match.Answer(answer);
        return await Flow.SuggestAsync(ApplicationId, Ct);
    }

    /// <summary>The newest run's stored suggestions in order.</summary>
    public IReadOnlyList<InterviewQuestionSuggestion> NewestSuggestions =>
        [.. Kits.Suggestions.Where(s => s.RunId == Kits.Runs.OrderByDescending(r => r.Sequence).First().Run.Id).OrderBy(s => s.Place)];

    public IReadOnlyList<ScorecardFindingTemplate> AllNotCovered => [.. Criteria.Select(c => new ScorecardFindingTemplate(c.Id, InterviewFinding.NotCovered, null))];

    public Task<Guid> SubmitAsync(DateOnly date, Guid? replaces, IReadOnlyList<ScorecardFindingTemplate> findings) =>
        Scorecards.SubmitAsync(ApplicationId, date, replaces, [.. findings.Select(f => new SubmittedFinding(f.CriterionId, f.Finding, f.Note))], Ct);

    public sealed record ScorecardFindingTemplate(Guid CriterionId, InterviewFinding Finding, string? Note);
}
