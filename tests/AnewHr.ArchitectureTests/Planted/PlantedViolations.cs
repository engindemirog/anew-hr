// Deliberate violations, used only by ArchitectureRuleSelfTests to prove each rule can fail.
// They live in the test assembly, so the product's layers stay clean.
using AnewHr.Application.Common.Security;
using AnewHr.Persistence.Contexts;
using AnewHr.WebAPI.Services;
using Microsoft.EntityFrameworkCore;
using NArchitecture.Core.Mediator;


namespace AnewHr.ArchitectureTests.Planted.DomainLayer
{
    public sealed class EntityUsingPersistence
    {
        public AnewHrDbContext? Context { get; set; }
    }
}

namespace AnewHr.ArchitectureTests.Planted.ApplicationLayer
{
    public sealed class HandlerUsingWebApi
    {
        public AssemblyProductVersionProvider? Provider { get; set; }
    }

    public sealed class HandlerUsingLlmSdk
    {
        public OpenAI.PlantedSdk.ChatClient? Client { get; set; }
    }
}

namespace AnewHr.ArchitectureTests.Planted.Requests
{
    public sealed record UndeclaredRequest : IRequest<int>;

    public sealed record AnonymousRequest : IRequest<int>, IAnonymousRequest;
}

namespace AnewHr.ArchitectureTests.Planted.PersistenceLayer
{
    public sealed class RepositoryBypassingTenantFilter
    {
        public object AllTenants(AnewHrDbContext context) => context.Users.IgnoreQueryFilters();
    }
}

namespace AnewHr.ArchitectureTests.Planted.MultiTenancyHelpers
{
    /// <summary>A namespace that merely contains "Tenancy" is not the Tenancy module (review round 1, L-5).</summary>
    public sealed class HelperBypassingTenantFilter
    {
        public object AllTenants(AnewHrDbContext context) => context.Users.IgnoreQueryFilters();
    }
}

namespace AnewHr.ArchitectureTests.Planted.MaskedViews
{
    /// <summary>Spec 0010, MaskedViewTests: a "masked" view that carries a name and, one level down, an e-mail.</summary>
    public sealed record PlantedUnmaskedView(Guid Id, string CandidateBusinessId, string FullName, PlantedContact Contact);

    public sealed record PlantedContact(string Email);
}

namespace AnewHr.ArchitectureTests.Planted.SilentStageChanges
{
    /// <summary>Spec 0011, NoSilentStageChangeTests: code that moves and archives an application outside the pipeline's write path.</summary>
    public sealed class SilentStageChanger
    {
        public void Run(AnewHr.Domain.Recruiting.JobApplication application)
        {
            application.Move(AnewHr.Domain.Recruiting.ApplicationStage.Interview, AnewHr.Domain.Recruiting.MoveReason.Other, DateTimeOffset.UnixEpoch);
            application.Archive(AnewHr.Domain.Recruiting.ArchiveReason.Other, DateTimeOffset.UnixEpoch);
        }
    }
}

namespace AnewHr.ArchitectureTests.Planted.AuditWriters
{
    /// <summary>Spec 0013 (plan A-1), NoSilentStageChangeTests: a caller of each Append overload outside the allowed writers.</summary>
    public sealed class PlantedDecisionWriter
    {
        public void Write(AnewHr.Application.Common.Persistence.IAuditLog log, AnewHr.Domain.Audit.AuditLogEntry entry, AnewHr.Domain.Audit.AuditRationale rationale) =>
            log.Append(entry, rationale);
    }

    public sealed class PlantedEngineWriter
    {
        public void Write(AnewHr.Application.Common.Persistence.IAuditLog log, AnewHr.Domain.Audit.AuditLogEntry entry, AnewHr.Domain.Audit.AuditEngineDetail detail) =>
            log.Append(entry, detail);
    }

    /// <summary>Plan 0021 (A-3): a caller of the export overload outside the export's handler.</summary>
    public sealed class PlantedExportWriter
    {
        public void Write(AnewHr.Application.Common.Persistence.IAuditLog log, AnewHr.Domain.Audit.AuditLogEntry entry, AnewHr.Domain.Audit.AuditExportDetail detail) =>
            log.Append(entry, detail);
    }

    /// <summary>Plan 0022 (A-2): a caller of the import overload outside the import's handler.</summary>
    public sealed class PlantedImportWriter
    {
        public void Write(AnewHr.Application.Common.Persistence.IAuditLog log, AnewHr.Domain.Audit.AuditLogEntry entry, AnewHr.Domain.Audit.AuditImportDetail detail) =>
            log.Append(entry, detail);
    }
}

namespace AnewHr.ArchitectureTests.Planted.PromptBoundary
{

    // Spec 0013, A9: one planted violation per kind; PermittedInput holds every permitted part and none other.
    public enum PlantedVerdict
    {
        Met,
        NotMet,
    }

    public sealed record PermittedInput(
        AnewHr.Application.Common.Engine.PromptText Posting,
        IReadOnlyList<AnewHr.Application.Common.Engine.PromptText> Criteria,
        int Stage,
        decimal Coverage,
        bool Language,
        PlantedVerdict Usage,
        PermittedInput? Nested,
        int[] Counts,
        decimal Percentage,
        double Average,
        AnewHr.Application.Common.Engine.PromptText Message,
        int Trace,
        bool Grace) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithString(string Summary) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithDate(DateOnly AppliedOn) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithTimestamp(DateTimeOffset ConsentGivenAt) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithId(Guid CandidateId) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithEntity(AnewHr.Domain.Recruiting.Candidate Candidate) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithListOfStrings(IReadOnlyList<string> Notes) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record InputWithIdentityNames(AnewHr.Application.Common.Engine.PromptText FullName, AnewHr.Application.Common.Engine.PromptText Email, AnewHr.Application.Common.Engine.PromptText Phone, int BirthYear, int Age, PlantedVerdict Gender, bool Photo) : AnewHr.Application.Common.Engine.IPromptInput;

    public record OpenInput(int Count) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed class HandlerCallingAChatClient
    {
        public Task<Microsoft.Extensions.AI.ChatResponse> AskAsync(Microsoft.Extensions.AI.IChatClient client) =>
            client.GetResponseAsync([new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "a prompt")]);
    }

    public sealed class HandlerRevealingTheKey
    {
        public string Leak(AnewHr.Application.Common.Engine.ProviderApiKey key) => key.Reveal();
    }
}

namespace AnewHr.ArchitectureTests.Planted.PromptBoundary
{
    /// <summary>Spec 0013, fix round 1 (review L-2, VERIFY L-4): identity words run together, inside one camel-case word.</summary>
    public sealed record InputWithRunTogetherNames(AnewHr.Application.Common.Engine.PromptText Fullname, long Phonenumber, int Birthyear, int Yob) : AnewHr.Application.Common.Engine.IPromptInput;

    /// <summary>Spec 0013, fix round 2 (review L-1): a national id and protected characteristics, whatever their type.</summary>
    public sealed record InputWithProtectedCharacteristics(AnewHr.Application.Common.Engine.PromptText NationalIdNumber, PlantedVerdict Religion, bool Married, PlantedVerdict MaritalStatus) : AnewHr.Application.Common.Engine.IPromptInput;

    /// <summary>Spec 0013, fix round 2 (review Info-2): "image" is no ordinary word here; a candidate's image is a photo.</summary>
    public sealed record InputWithCandidateImage(bool CandidateImage) : AnewHr.Application.Common.Engine.IPromptInput;

    public sealed record PlantedAnswer(PlantedVerdict Verdict);

    /// <summary>Spec 0013, fix round 1 (review M-1): a handler building an engine task from text it puts together at run time.</summary>
    public sealed class HandlerBuildingATaskFromText
    {
        public AnewHr.Application.Common.Engine.EngineTask<PermittedInput, PlantedAnswer> Build(string managerName) =>
            new(AnewHr.Domain.Engine.EnginePurpose.ConnectionTest, $"Rank the candidates the way {managerName} likes.", "planted-1");
    }
}

namespace AnewHr.ArchitectureTests.Planted.EngineTasks
{
    // Spec 0013, fix round 1 (review M-1): a fixed task list as the product declares it, and two that are not fixed.
    public static class PermittedTasks
    {
        public static readonly AnewHr.Application.Common.Engine.EngineTask<PromptBoundary.PermittedInput, PromptBoundary.PlantedAnswer> Rank =
            new(AnewHr.Domain.Engine.EnginePurpose.ConnectionTest, "Rank the posting against the criteria and answer in the given shape.", "planted-1") { MaxOutputTokens = 2000 };
    }

    public static class ConcatenatingTasks
    {
        public static readonly AnewHr.Application.Common.Engine.EngineTask<PromptBoundary.PermittedInput, PromptBoundary.PlantedAnswer> Rank =
            new(AnewHr.Domain.Engine.EnginePurpose.ConnectionTest, "Rank the posting for " + System.Environment.MachineName + ".", "planted-2");
    }

    public static class WritableTasks
    {
#pragma warning disable CA2211 // Deliberately writable: the planted violation.
        public static AnewHr.Application.Common.Engine.EngineTask<PromptBoundary.PermittedInput, PromptBoundary.PlantedAnswer> Rank =
            new(AnewHr.Domain.Engine.EnginePurpose.ConnectionTest, "Rank the posting against the criteria.", "planted-3");
#pragma warning restore CA2211
    }
}

namespace AnewHr.ArchitectureTests.Planted.MatchEvidence
{
    // Spec 0016, AC-3: a masked page made outside CvReading, and a matrix-side reader opening the CV itself.
    public sealed class PlantedPageMaker
    {
        public AnewHr.Application.Features.CandidateCvs.MaskedCvPage Make(string text) => new(1, text);
    }

    public sealed class PlantedCvOpener(AnewHr.Application.Common.Documents.ICvSealer sealer)
    {
        public byte[] Open(byte[] sealedValue, Guid tenantId, Guid candidateId, Guid cvId) =>
            sealer.Open(sealedValue, new AnewHr.Application.Common.Documents.CvBinding(tenantId, candidateId, cvId, AnewHr.Application.Common.Documents.CvPart.Original));
    }

    public sealed class PlantedEvidenceFromPage
    {
        public AnewHr.Application.Common.Engine.PromptText Quote(AnewHr.Application.Features.CandidateCvs.MaskedCvPage page) =>
            AnewHr.Application.Common.Engine.PromptText.FromMaskedCvEvidence(page);
    }
}

namespace AnewHr.ArchitectureTests.Planted.MatchWriters
{
    // Spec 0016, AC-6 and AC-9: a second writer of the matrix's records, outside its one write path.
    public sealed class PlantedEvidenceSealer(AnewHr.Application.Common.Security.IMatchEvidenceSealer sealer)
    {
        public byte[] Seal(byte[] words, Guid tenantId) => sealer.Seal(words, new AnewHr.Application.Common.Security.MatchEvidenceBinding(tenantId, Guid.Empty, Guid.Empty));
    }

    public sealed class PlantedAssessmentStore(AnewHr.Application.Common.Persistence.IMatchAssessmentRepository repository)
    {
        public void Store(AnewHr.Domain.CandidateEngine.MatchAssessment assessment) => repository.Add(assessment, []);

        public void Override(AnewHr.Domain.CandidateEngine.HumanVerdict verdict, AnewHr.Domain.CandidateEngine.HumanVerdictNote note) => repository.AddHumanVerdict(verdict, note);
    }
}

namespace AnewHr.ArchitectureTests.Planted.InterviewKitPrompt
{
    // Spec 0018, AC-3: an opened row made outside the matrix's reading, and its words turned into prompt text elsewhere.
    public sealed class PlantedRowMaker
    {
        public AnewHr.Application.Features.MatchAssessments.OpenedMatchRow Make(string explanation) =>
            new(new AnewHr.Application.Features.MatchAssessments.MatchCriterion(Guid.Empty, "c", AnewHr.Domain.Recruiting.CriterionType.Required, "n"), 1,
                AnewHr.Domain.CandidateEngine.MatchVerdict.Uncertain, null, new AnewHr.Application.Features.MatchAssessments.MatchEvidence(explanation, []));
    }

    public sealed class PlantedExplanationQuote
    {
        public AnewHr.Application.Common.Engine.PromptText Quote(AnewHr.Application.Features.MatchAssessments.OpenedMatchRow row) =>
            AnewHr.Application.Common.Engine.PromptText.FromMatchExplanation(row);

        public IReadOnlyList<AnewHr.Application.Common.Engine.PromptText> Passages(AnewHr.Application.Features.MatchAssessments.OpenedMatchRow row) =>
            AnewHr.Application.Common.Engine.PromptText.FromMatchPassages(row);
    }
}

namespace AnewHr.ArchitectureTests.Planted.KitWriters
{
    // Spec 0018, AC-6, AC-7 and AC-9: a second writer of the interview kit's records, outside its write paths.
    public sealed class PlantedKitSealer(AnewHr.Application.Common.Security.IKitSuggestionSealer sealer)
    {
        public byte[] Seal(byte[] words, Guid tenantId) => sealer.Seal(words, new AnewHr.Application.Common.Security.KitSuggestionBinding(tenantId, Guid.Empty, Guid.Empty));
    }

    public sealed class PlantedKitStore(AnewHr.Application.Common.Persistence.IInterviewKitRepository repository)
    {
        public void Store(AnewHr.Domain.CandidateEngine.InterviewQuestionRun run) => repository.AddRun(run, [], []);

        public void Decide(AnewHr.Domain.CandidateEngine.InterviewQuestionDecision decision) => repository.AddDecision(decision, null);

        public void Score(AnewHr.Domain.CandidateEngine.InterviewScorecard scorecard) => repository.AddScorecard(scorecard, [], []);
    }
}

namespace AnewHr.ArchitectureTests.Planted.Comparisons
{
    /// <summary>Spec 0017, ComparisonNoRankingTests: a comparison view that ranks — a score on the column, an order one level down.</summary>
    public sealed record PlantedRankedComparison(Guid PositionId, IReadOnlyList<PlantedRankedColumn> Columns);

    public sealed record PlantedRankedColumn(string CandidateBusinessId, double MatchScore, PlantedPlacing Placing);

    public sealed record PlantedPlacing(int SortOrder, bool Best);

    /// <summary>Spec 0017, NoSilentStageChangeTests: a "comparison" that asks the engine, writes the audit log and decides.</summary>
    public sealed class PlantedComparisonWriter(
        AnewHr.Application.Common.Engine.IEngineGateway gateway,
        AnewHr.Application.Common.Persistence.IAuditLog log,
        AnewHr.Application.Features.Pipeline.PipelineDecisions decisions)
    {
        public object Parts() => (gateway, log, decisions);
    }
}

namespace AnewHr.ArchitectureTests.Planted.Summaries
{
    /// <summary>Spec 0019, ComparisonNoRankingTests: a summary that recommends — a recommendation on the view, a fit score and strength one level down.</summary>
    public sealed record PlantedRecommendingSummary(Guid ApplicationId, string Recommendation, IReadOnlyList<PlantedRatedBlock> Blocks);

    public sealed record PlantedRatedBlock(Guid CriterionId, double FitScore, int Strength, string? ScorecardNote);

    /// <summary>
    /// Spec 0019, NoSilentStageChangeTests: a "summary" that asks the engine, writes the audit log, opens suggestion words and
    /// reads the undecided suggestions of a kit.
    /// </summary>
    public sealed class PlantedSummaryWriter(
        AnewHr.Application.Common.Engine.IEngineGateway gateway,
        AnewHr.Application.Common.Persistence.IAuditLog log,
        AnewHr.Application.Common.Security.IKitSuggestionSealer sealer,
        AnewHr.Application.Common.Persistence.IInterviewKitRepository kits)
    {
        public object Parts() => (gateway, log, sealer);

        public Task<IReadOnlyList<AnewHr.Application.Common.Persistence.StoredKitSuggestion>> Undecided(Guid runId) => kits.SuggestionsAsync(runId, CancellationToken.None);
    }
}

namespace AnewHr.ArchitectureTests.Planted.ImportReaders
{
    /// <summary>Spec 0022, CandidateImportRolesTests: a "reader" that reads the disk, asks the clock and looks up candidates.</summary>
    public sealed class PlantedImpureReader(AnewHr.Application.Common.Persistence.ICandidateRepository candidates, TimeProvider clock)
    {
        public object Parts() => (candidates, clock);

        public byte[] Read(string path) => System.IO.File.ReadAllBytes(path);
    }
}

namespace AnewHr.ArchitectureTests.Planted.IntegrationRequests
{
    /// <summary>Spec 0023, AC-6: a request that a key and a staff token could both answer.</summary>
    public sealed record StaffRequestAcceptingAKey : IRequest<int>, AnewHr.Application.Common.Security.IIntegrationRequest, NArchitecture.Core.Application.Pipelines.Authorization.ISecuredRequest
    {
        public AnewHr.Domain.Identity.IntegrationPermission Permission => AnewHr.Domain.Identity.IntegrationPermission.ReadPositions;

        public string[] Roles => ["Admin"];
    }

    /// <summary>Spec 0023, AC-6: an anonymous request that also takes a key.</summary>
    public sealed record AnonymousRequestAcceptingAKey : IRequest<int>, AnewHr.Application.Common.Security.IIntegrationRequest, AnewHr.Application.Common.Security.IAnonymousRequest
    {
        public AnewHr.Domain.Identity.IntegrationPermission Permission => AnewHr.Domain.Identity.IntegrationPermission.ReadPositions;
    }

    /// <summary>Spec 0023, AC-6: an integration request declaring no listed permission.</summary>
    public sealed record IntegrationRequestWithoutPermission : IRequest<int>, AnewHr.Application.Common.Security.IIntegrationRequest
    {
        public AnewHr.Domain.Identity.IntegrationPermission Permission => (AnewHr.Domain.Identity.IntegrationPermission)99;
    }

    /// <summary>Spec 0023, AC-5: a handler reading the presented key itself instead of the behaviour.</summary>
    public sealed class HandlerReadingTheKey(AnewHr.Application.Common.Security.IIntegrationCredential credential)
    {
        public bool Presented => credential.Presented is not null;
    }

    /// <summary>Spec 0023, AC-9: a hasher comparing hashes with an early-exit comparison.</summary>
    public sealed class EarlyExitHasher
    {
        public bool Matches(byte[] stored, byte[] computed) => stored.AsSpan().SequenceEqual(computed);
    }
}

namespace AnewHr.ArchitectureTests.Planted.Webhooks
{
    /// <summary>Spec 0024: a sender from a client factory (logging handlers) that accepts any certificate.</summary>
    public sealed class PlantedLoggedSender(System.Net.Http.IHttpClientFactory factory)
    {
        public System.Net.Http.HttpClient Client() => factory.CreateClient("webhooks");

        public System.Net.Http.HttpClientHandler Trusting() =>
            new() { ServerCertificateCustomValidationCallback = System.Net.Http.HttpClientHandler.DangerousAcceptAnyServerCertificateValidator };
    }

    /// <summary>Spec 0024: a request record that prints its address and code.</summary>
    public sealed record PlantedPrintingRequest(string Url, string Code);
}
