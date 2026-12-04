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
/// Spec 0005, review round 2, M-1: every path that writes a user's link rows and the user row takes
/// them in one order (organization, link rows, user), so a deactivation and a password set through a
/// link never deadlock. Deterministic: a test transaction does what setting a password does — uses
/// the link, then updates the user — around a deactivation.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LockOrderTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deactivation_while_a_password_is_set_through_a_link_waits_and_never_deadlocks()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        User ivy = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Ivy", "ivy@acme.test", Role.Employee);
        var link = new SetupLink(Guid.CreateVersion7(), ivy.TenantId, ivy.Id, $"{Guid.NewGuid():N}", DateTimeOffset.UtcNow);
        await TestTenants.QueryAsync(factory, async c =>
        {
            await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET status = 'Invited', password_hash = NULL WHERE id = {ivy.Id}", Ct);
            c.SetupLinks.Add(link);
            return await c.SaveChangesAsync(Ct);
        });
        Task<ApiResult> deactivation;

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction setPassword = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE setup_links SET used_at = now() WHERE id = {link.Id}", Ct);

            deactivation = api.DeactivateAsync(admin, ivy.Id);
            await Task.WhenAny(deactivation, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            deactivation.IsCompleted.ShouldBeFalse("the deactivation must wait for the link the password set holds");

            // Setting the password goes on to the user row: with one lock order it is free.
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET status = 'Active', password_hash = 'hash' WHERE id = {ivy.Id}", Ct);
            await setPassword.CommitAsync(Ct);
        }

        ApiResult answer = await deactivation.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answer.Status.ShouldBe(HttpStatusCode.NoContent);
        User stored = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == ivy.Id, Ct));
        stored.Status.ShouldBe(UserStatus.Deactivated);
    }
}
