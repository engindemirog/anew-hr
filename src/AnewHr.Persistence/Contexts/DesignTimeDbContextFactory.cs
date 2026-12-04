using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AnewHr.Persistence.Contexts;

/// <summary>Used only by <c>dotnet ef migrations add</c>; it never connects to a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AnewHrDbContext>
{
    public AnewHrDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AnewHrDbContext>().UseNpgsql("Host=design-time-only").UseSnakeCaseNamingConvention().Options, new NobodySignedIn());

    private sealed class NobodySignedIn : ICurrentUser
    {
        public bool IsAuthenticated => false;

        public Guid? UserId => null;

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => null;
    }
}
