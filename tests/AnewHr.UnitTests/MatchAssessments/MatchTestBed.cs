using System.Security.Cryptography;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Services;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.CandidateCvs;
using AnewHr.UnitTests.Engine;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>
/// Spec 0016's write path, reading and human verdicts over in-memory ports, the real gateway with the fake provider
/// (spec 0013's engine test bed: no test reaches a provider) and the real evidence sealer under a random installation key.
/// One application with three criteria and a two-page masked CV; synthetic people only.
/// </summary>
public sealed class MatchTestBed
{
    public const string Page1 = "[NAME]\nSenior backend developer\n\nSix years of C# and .NET in production.\nLed a team of four engineers.";
    public const string Page2 = "Basic Docker knowledge.\nEnglish: fluent (C1).";

    public MatchTestBed(Role role = Role.HrSpecialist)
    {
        Hr = FakeCurrentUser.As(role, Engine.AdminA.TenantId);
        Engine.Actor = Hr;
        Engine.Seed(Engine.AdminA);
        Criteria =
        [
            new MatchCriterion(Guid.NewGuid(), "5+ years of C#", CriterionType.Required, "Experience section."),
            new MatchCriterion(Guid.NewGuid(), "Production Kubernetes", CriterionType.Required, "Ask about clusters."),
            new MatchCriterion(Guid.NewGuid(), "Fluent English", CriterionType.Preferred, "Interview in English."),
        ];
        CvId = Guid.NewGuid();
        Store.Subject = new MatchSubject(
            Guid.NewGuid(), Guid.NewGuid(), "A-0042", Today.AddDays(30), false, Guid.NewGuid(), PositionStatus.Open, 3, Criteria,
            new MatchSubjectCv(CvId, CvFormat.Pdf, CvTextState.TextRead));
        Text.Pages = [new MaskedCvPage(1, Page1), new MaskedCvPage(2, Page2)];
        Text.CvId = CvId;
    }

    public EngineTestBed Engine { get; } = new();

    public FakeCurrentUser Hr { get; set; }

    public InMemoryMatchStore Store { get; } = new();

    public FakeMaskedCvText Text { get; } = new();

    public IReadOnlyList<MatchCriterion> Criteria { get; }

    public Guid CvId { get; }

    public string Language { get; set; } = "tr";

    public MatchSubject Subject
    {
        get => Store.Subject!;
        set => Store.Subject = value;
    }

    public Guid ApplicationId => Subject.ApplicationId;

    public DateOnly Today => DateOnly.FromDateTime(Engine.Time.GetUtcNow().UtcDateTime);

    public AesGcmMatchEvidenceSealer Sealer { get; } = new(AesGcmCvSealerTests.Settings(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)));

    public FixedProductVersion ProductVersion { get; } = new("1.4.0+0123abc");

    public InMemoryStaffNames Staff { get; } = new();

    public static CancellationToken Ct => EngineTestBed.Ct;

    public MatchAssessmentRun Run => new(
        Hr, new PositionVisibility(Hr), Store, Store, Text, new FixedLanguage(() => Language), Engine.Gateway, Sealer, Store, Engine.Time, NullLogger<MatchAssessmentRun>.Instance);

    public MatchAssessmentReading Reading => new(
        new PositionVisibility(Hr), Store, Store, Sealer, Staff, ProductVersion, Engine.Time, NullLogger<MatchAssessmentReading>.Instance);

    /// <summary>Spec 0017: the comparison over the same store, reading every column through <see cref="Reading"/>.</summary>
    public MatchComparison Comparison => new(new PositionVisibility(Hr), Store, Reading, Engine.Time);

    public MatchHumanVerdicts Verdicts => new(Hr, new PositionVisibility(Hr), Store, Store, Store, Engine.Time, NullLogger<MatchHumanVerdicts>.Instance);

    /// <summary>An answer covering the three criteria: met with a real passage, not met with a real passage, uncertain without.</summary>
    public const string TypicalAnswer = """
        {"rows":[
          {"criterionNumber":1,"verdict":"met","explanation":"Altı yıl C# deneyimi belirtilmiş.","passages":["Six years of C# and .NET in production."]},
          {"criterionNumber":2,"verdict":"notMet","explanation":"Yalnızca temel Docker bilgisi var.","passages":["Basic Docker knowledge."]},
          {"criterionNumber":3,"verdict":"uncertain","explanation":"Sertifika beyanı yok; mülakatta sorulmalı.","passages":[]}
        ]}
        """;

    public void Answer(string text) => Engine.Provider.Answer(text);

    public async Task<Guid> AssessAsync(string answer = TypicalAnswer)
    {
        Answer(answer);
        return await Run.AssessAsync(ApplicationId, Ct);
    }

    public sealed class FakeMaskedCvText : IMaskedCvTextReader
    {
        public IReadOnlyList<MaskedCvPage> Pages { get; set; } = [];

        public Guid CvId { get; set; }

        public bool PagesNumbered { get; set; } = true;

        public int Reads { get; private set; }

        /// <summary>Set to answer as Recruiting does when the CV changed meanwhile.</summary>
        public bool Changed { get; set; }

        public Task<MaskedCvText> MaskedPagesAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken)
        {
            Reads++;
            return Changed || cvId != CvId
                ? throw new ConflictException(ConflictException.CvChanged)
                : Task.FromResult(new MaskedCvText(CvId, PagesNumbered, Pages));
        }
    }

    public sealed class FixedLanguage(Func<string> tag) : IAskerLanguage
    {
        public Task<string> TagAsync(CancellationToken cancellationToken) => Task.FromResult(tag());
    }

    public sealed class FixedProductVersion(string version) : IProductVersionProvider
    {
        public string Version { get; set; } = version;
    }

    public sealed class InMemoryStaffNames : IStaffDirectory
    {
        public Dictionary<Guid, string> Names { get; } = [];

        public Task<bool> IsActiveHiringManagerAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<StaffMember>> ListActiveHiringManagersAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StaffMember>>([]);

        public Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(Names.Where(n => userIds.Contains(n.Key)).ToDictionary());
    }
}
