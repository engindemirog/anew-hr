using System.Net;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>
/// Spec 0005, review round 1, L-1: an invited user has at most one live setup link, even when a link
/// is issued while the user is being deactivated, and reactivating leaves no link behind (AC-3, AC-6).
/// Deterministic: a test transaction holds the organization lock as a deactivation does.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SetupLinkIssueRaceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(AnewHrApiFactory Factory, AuthApi Api, string Admin, User Ivy)> InvitedUserAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        User ivy = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Ivy", "ivy@acme.test", Role.Employee);
        await TestTenants.QueryAsync(factory, c => c.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET status = 'Invited', password_hash = NULL WHERE id = {ivy.Id}", Ct));
        return (factory, api, admin, ivy);
    }

    private static Task<int> LiveLinksAsync(AnewHrApiFactory factory, Guid userId) =>
        TestTenants.QueryAsync(factory, c => c.SetupLinks.IgnoreQueryFilters().CountAsync(l => l.UserId == userId && l.UsedAt == null && l.ReplacedAt == null, Ct));

    [Fact]
    public async Task A_link_issued_while_the_user_is_being_deactivated_waits_and_is_then_refused()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin, User ivy) = await InvitedUserAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Task<ApiResult> issue;

        // Another Administrator deactivates Ivy, holding the organization lock as the API does.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction deactivation = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {ivy.TenantId} FOR UPDATE", Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET status = 'Deactivated' WHERE id = {ivy.Id}", Ct);

            issue = api.IssueSetupLinkAsync(admin, ivy.Id);
            await Task.WhenAny(issue, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            issue.IsCompleted.ShouldBeFalse("issuing a link must wait for the organization lock the deactivation holds");

            await deactivation.CommitAsync(Ct);
        }

        ApiResult answer = await issue.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answer.Status.ShouldBe(HttpStatusCode.Conflict);
        answer.Code.ShouldBe("users.not-invited");
        (await LiveLinksAsync(factory, ivy.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Reactivating_replaces_any_unused_link_left_from_before()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin, User ivy) = await InvitedUserAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        (await api.DeactivateAsync(admin, ivy.Id)).Status.ShouldBe(HttpStatusCode.NoContent);

        // The state an earlier race could leave behind: a live link of a deactivated user.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            context.SetupLinks.Add(new SetupLink(Guid.CreateVersion7(), ivy.TenantId, ivy.Id, $"{Guid.NewGuid():N}", DateTimeOffset.UtcNow));
            await context.SaveChangesAsync(Ct);
        }

        (await api.ReactivateAsync(admin, ivy.Id)).Status.ShouldBe(HttpStatusCode.OK);

        (await LiveLinksAsync(factory, ivy.Id)).ShouldBe(0);
    }
}
