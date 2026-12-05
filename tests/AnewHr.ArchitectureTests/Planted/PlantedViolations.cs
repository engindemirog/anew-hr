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
