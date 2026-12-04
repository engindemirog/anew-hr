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
/// Spec 0005, AC-8: the organization keeps an active Administrator even when two act at once. The
/// deterministic tests hold the organization's lock in a transaction of their own, as the other
/// Administrator's change does, and prove that the API waits for it and then counts afresh (lessons
/// of spec 0004, L-a and F-1). The parallel test adds the real race.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AdministratorGuardTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(AnewHrApiFactory Factory, AuthApi Api, User Ada, User Bo)> TwoAdministratorsAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        User bo = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Bo Admin", "bo@acme.test", Role.Admin);
        User ada = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "ada@acme.test", Ct));
        return (factory, api, ada, bo);
    }

    private static Task<User> ReadAsync(AnewHrApiFactory factory, Guid userId) =>
        TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId, Ct));

    [Theory]
    [InlineData("demote")]
    [InlineData("deactivate")]
    public async Task A_change_waits_for_the_other_administrators_change_then_refuses_to_remove_the_last(string action)
    {
        (AnewHrApiFactory factory, AuthApi api, User ada, User bo) = await TwoAdministratorsAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        string adaToken = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        Task<ApiResult> adasChange;

        // Bo demotes Ada, holding the organization lock as the API does; Ada acts on Bo at that moment.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction bosChange = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {ada.TenantId} FOR UPDATE", Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 'Employee' WHERE id = {ada.Id}", Ct);

            adasChange = action == "demote" ? api.ChangeRoleAsync(adaToken, bo.Id, "Employee") : api.DeactivateAsync(adaToken, bo.Id);
            await Task.WhenAny(adasChange, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            adasChange.IsCompleted.ShouldBeFalse("Ada's change must wait for the organization lock Bo's change holds");

            await bosChange.CommitAsync(Ct);
        }

        ApiResult answer = await adasChange.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        answer.Status.ShouldBe(HttpStatusCode.Conflict);
        answer.Code.ShouldBe("users.last-administrator");
        (await ReadAsync(factory, bo.Id)).IsActiveAdministrator.ShouldBeTrue();
    }

    [Fact]
    public async Task A_change_that_waited_goes_ahead_when_another_administrator_remains()
    {
        (AnewHrApiFactory factory, AuthApi api, User ada, User bo) = await TwoAdministratorsAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User cy = await TestTenants.AddUserAsync(factory, ada.TenantId, "Cy Admin", "cy@acme.test", Role.Admin);
        string adaToken = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        Task<ApiResult> adasChange;

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction cysChange = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM tenants WHERE id = {ada.TenantId} FOR UPDATE", Ct);

            adasChange = api.ChangeRoleAsync(adaToken, bo.Id, "HrManager");
            await Task.WhenAny(adasChange, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            adasChange.IsCompleted.ShouldBeFalse();

            await cysChange.CommitAsync(Ct);
        }

        (await adasChange.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(factory, bo.Id)).Role.ShouldBe(Role.HrManager);
        (await ReadAsync(factory, cy.Id)).IsActiveAdministrator.ShouldBeTrue();
    }

    [Fact]
    public async Task Two_administrators_demoting_each_other_at_once_leave_one_active_administrator()
    {
        // Review round 1, L-2: one round may not overlap at all, so it proves nothing. Several rounds run,
        // each from two active Administrators; at least one must have met the guard itself.
        const int Rounds = 12;
        (AnewHrApiFactory factory, AuthApi api, User ada, User bo) = await TwoAdministratorsAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        string adaToken = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        string boToken = (await api.SignInFullyAsync("bo@acme.test")).AccessToken;
        var refusals = new List<string?>();

        for (int round = 0; round < Rounds; round++)
        {
            // Back to two active Administrators with live sessions: the previous round's winner ended the other's.
            await TestTenants.QueryAsync(factory, async c =>
            {
                await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 'Admin', status = 'Active' WHERE id IN ({ada.Id}, {bo.Id})", Ct);
                return await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE sessions SET ended_at = NULL WHERE user_id IN ({ada.Id}, {bo.Id})", Ct);
            });

            using var start = new Barrier(2);
            ApiResult[] answers = await Task.WhenAll(
                Task.Run(() => { start.SignalAndWait(Ct); return api.ChangeRoleAsync(adaToken, bo.Id, "Employee"); }, Ct),
                Task.Run(() => { start.SignalAndWait(Ct); return api.DeactivateAsync(boToken, ada.Id); }, Ct));

            answers.Count(a => a.Status == HttpStatusCode.NoContent).ShouldBe(1, $"round {round}");
            // The other is refused: by the guard, or because the winner's change already ended its session.
            string? refusal = answers.Single(a => a.Status != HttpStatusCode.NoContent).Code;
            refusal.ShouldBeOneOf("users.last-administrator", "auth.session-ended");
            refusals.Add(refusal);
            int activeAdministrators = (await ReadAsync(factory, ada.Id)).IsActiveAdministrator.CompareTo(false)
                + (await ReadAsync(factory, bo.Id)).IsActiveAdministrator.CompareTo(false);
            activeAdministrators.ShouldBe(1, $"round {round}");
        }

        refusals.ShouldContain("users.last-administrator", "no round overlapped: the race was never met");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(", ", refusals));
    }
}
