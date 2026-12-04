using System.Net;
using System.Text;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>
/// Spec 0005, review round 1, H-1: a sign-in in flight while an Administrator deactivates the user or
/// changes their role must not leave a live session (AC-6, AC-7). Deterministic: a gated password
/// hasher holds the sign-in between its password check and its session; a test transaction holds
/// the user row as a sign-in does.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SignInRaceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly GatedPasswordHasher _hasher = new();
    private readonly GatedSessionTokenFactory _tokens = new();

    private async Task<(AnewHrApiFactory Factory, AuthApi Api, string Admin, User Tom)> InstallAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, replaceServices: services =>
        {
            services.RemoveAll<IPasswordHasher>();
            services.AddSingleton<IPasswordHasher>(_hasher);
            services.RemoveAll<ISessionTokenFactory>();
            services.AddSingleton<ISessionTokenFactory>(_tokens);
        });
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        string admin = (await api.SignInFullyAsync("ada@acme.test")).AccessToken;
        User tom = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Tom", "tom@acme.test", Role.Employee);
        return (factory, api, admin, tom);
    }

    private static Task<int> LiveSessionsAsync(AnewHrApiFactory factory, Guid userId) =>
        TestTenants.QueryAsync(factory, c => c.Sessions.IgnoreQueryFilters().CountAsync(s => s.UserId == userId && s.EndedAt == null, Ct));

    private static string ClaimsOf(string accessToken)
    {
        string payload = accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
        return Encoding.UTF8.GetString(Convert.FromBase64String(payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=')));
    }

    /// <summary>Starts Tom's sign-in and holds it after the password check.</summary>
    private async Task<Task<ApiResult>> HeldSignInAsync(AuthApi api)
    {
        _hasher.Arm();
        Task<ApiResult> signIn = api.SignInAsync("tom@acme.test");
        await _hasher.Reached.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        return signIn;
    }

    [Fact]
    public async Task A_sign_in_in_flight_while_the_user_is_deactivated_starts_no_session()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin, User tom) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;

        Task<ApiResult> signIn = await HeldSignInAsync(api);
        (await api.DeactivateAsync(admin, tom.Id)).Status.ShouldBe(HttpStatusCode.NoContent);
        _hasher.Release();
        ApiResult answer = await signIn.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        answer.Status.ShouldBe(HttpStatusCode.Unauthorized);
        answer.Code.ShouldBe("auth.invalid-credentials");
        answer.SessionCookie.ShouldBeNull();
        (await LiveSessionsAsync(factory, tom.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task A_sign_in_in_flight_during_a_role_change_carries_the_new_role()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin, User tom) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;

        Task<ApiResult> signIn = await HeldSignInAsync(api);
        (await api.ChangeRoleAsync(admin, tom.Id, "HiringManager")).Status.ShouldBe(HttpStatusCode.NoContent);
        _hasher.Release();
        ApiResult answer = await signIn.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        answer.Status.ShouldBe(HttpStatusCode.OK);
        ClaimsOf(answer.AccessToken).ShouldContain("\"HiringManager\"");
        ApiResult continued = await api.ContinueAsync(answer.SessionCookie);
        ClaimsOf(continued.AccessToken).ShouldContain("\"HiringManager\"");
    }

    [Fact]
    public async Task A_deactivation_waits_for_a_sign_in_that_read_the_user_and_then_ends_its_session()
    {
        // Review round 2, L-1: the production sign-in, held after its read of the user and before its
        // session is stored, keeps the deactivation waiting (its FOR SHARE against the FOR UPDATE).
        (AnewHrApiFactory factory, AuthApi api, string admin, User tom) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;

        _tokens.Arm();
        Task<ApiResult> signIn = api.SignInAsync("tom@acme.test");
        await _tokens.Reached.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Task<ApiResult> deactivation = api.DeactivateAsync(admin, tom.Id);
        await Task.WhenAny(deactivation, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
        deactivation.IsCompleted.ShouldBeFalse("the deactivation must wait for the sign-in that read the user");

        _tokens.Release();
        (await signIn.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.OK);
        (await deactivation.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await LiveSessionsAsync(factory, tom.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task A_deactivation_waits_for_a_sign_in_holding_the_user_and_then_ends_its_new_session()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin, User tom) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        Task<ApiResult> deactivation;

        // A sign-in that already read Tom under its shared lock and is about to store his session.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction signIn = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM users WHERE id = {tom.Id} FOR SHARE", Ct);

            deactivation = api.DeactivateAsync(admin, tom.Id);
            await Task.WhenAny(deactivation, Task.Delay(TimeSpan.FromMilliseconds(750), Ct));
            deactivation.IsCompleted.ShouldBeFalse("the deactivation must wait for the sign-in that holds the user");

            context.Sessions.Add(new Session(Guid.CreateVersion7(), tom.TenantId, tom.Id, "race-session-hash", DateTimeOffset.UtcNow));
            await context.SaveChangesAsync(Ct);
            await signIn.CommitAsync(Ct);
        }

        (await deactivation.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Status.ShouldBe(HttpStatusCode.NoContent);
        (await LiveSessionsAsync(factory, tom.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Continuing_a_session_of_a_user_who_can_no_longer_sign_in_is_refused_and_ends_it()
    {
        (AnewHrApiFactory factory, AuthApi api, _, User tom) = await InstallAsync();
        await using AnewHrApiFactory owned = factory;
        ApiResult session = await api.SignInAsync("tom@acme.test");

        // The state a race could leave behind: deactivated, with a session that was not ended.
        await TestTenants.QueryAsync(factory, c => c.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET status = 'Deactivated' WHERE id = {tom.Id}", Ct));
        ApiResult refused = await api.ContinueAsync(session.SessionCookie);

        refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
        refused.Code.ShouldBe("auth.session-ended");
        (await LiveSessionsAsync(factory, tom.Id)).ShouldBe(0);
    }
}
