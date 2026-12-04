using AnewHr.Application.Common.Security;
using AnewHr.Domain.Common;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;

namespace AnewHr.ArchitectureTests;

/// <summary>A7 / BR-09 in the EF model itself: every tenant-owned entity carries the named tenant filter (review round 1, I-3).</summary>
public sealed class TenantFilterModelTests
{
    // The model only; no database is reached.
    private static readonly IModel Model = new AnewHrDbContext(
        new DbContextOptionsBuilder<AnewHrDbContext>().UseNpgsql("Host=model-only").UseSnakeCaseNamingConvention().Options,
        new NobodySignedIn()).Model;

    [Fact]
    public void Every_tenant_owned_entity_carries_the_named_tenant_filter()
    {
        IEntityType[] tenantOwned = Model.GetEntityTypes().Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType)).ToArray();

        tenantOwned.ShouldNotBeEmpty();
        tenantOwned
            .Where(e => e.FindDeclaredQueryFilter(AnewHrDbContext.TenantFilterName) is null)
            .Select(e => e.ClrType.Name)
            .ShouldBeEmpty();
    }

    private sealed class NobodySignedIn : ICurrentUser
    {
        public bool IsAuthenticated => false;

        public Guid? UserId => null;

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => null;
    }
}
