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
            application.Move(AnewHr.Domain.Recruiting.ApplicationStage.Interview, DateTimeOffset.UnixEpoch);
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
        int[] Counts) : AnewHr.Application.Common.Engine.IPromptInput;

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
