using System.Net;
using System.Text;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Users;

/// <summary>Spec 0005 through the API: AC-1, AC-2, AC-3, AC-5, AC-6, AC-7, AC-8 (self), AC-9, AC-10.</summary>
[Trait("Category", "Integration")]
public sealed class UserLifecycleEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(AnewHrApiFactory Factory, AuthApi Api, string Admin)> InstallAsync(string connectionString)
    {
        var factory = new AnewHrApiFactory(connectionString, migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        return (factory, api, (await api.SignInFullyAsync("ada@acme.test")).AccessToken);
    }

    private static Guid IdOf(ApiResult result) => result.Json.GetProperty("userId").GetGuid();

    private static string StatusIn(ApiResult list, string email) =>
        list.Json.GetProperty("users").EnumerateArray().Single(u => u.GetProperty("email").GetString() == email).GetProperty("status").GetString()!;

    private static string RoleClaimOf(string accessToken)
    {
        string payload = accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
        return Encoding.UTF8.GetString(Convert.FromBase64String(payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=')));
    }

    [Fact]
    public async Task An_added_user_is_invited_sets_a_password_once_and_then_signs_in()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;

        ApiResult added = await api.AddUserAsync(admin, "Rita Recruiter", "rita@acme.test", "HrSpecialist");

        added.Status.ShouldBe(HttpStatusCode.OK);
        added.CacheControl.ShouldBe("no-store");
        string token = added.Json.GetProperty("token").GetString()!;
        token.Length.ShouldBeGreaterThanOrEqualTo(43);
        StatusIn(await api.UsersAsync(admin), "rita@acme.test").ShouldBe("Invited");
        ApiResult details = await api.UserAsync(admin, IdOf(added));
        (details.Json.GetProperty("role").GetString(), details.Json.GetProperty("status").GetString()).ShouldBe(("HrSpecialist", "Invited"));

        ApiResult beforePassword = await api.SignInAsync("rita@acme.test", AuthApi.StrongPassword);
        beforePassword.Status.ShouldBe(HttpStatusCode.Unauthorized);
        beforePassword.Code.ShouldBe("auth.invalid-credentials");

        (await api.SetPasswordAsync(token)).Status.ShouldBe(HttpStatusCode.NoContent);
        StatusIn(await api.UsersAsync(admin), "rita@acme.test").ShouldBe("Active");
        (await api.SignInAsync("rita@acme.test")).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult again = await api.SetPasswordAsync(token, "a different password");
        again.Status.ShouldBe(HttpStatusCode.Conflict);
        again.Code.ShouldBe("setup-link.invalid");
        (await api.SignInAsync("rita@acme.test", "a different password")).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Adding_is_refused_at_its_field_and_creates_nothing()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Tenant globex = await TestTenants.AddTenantAsync(factory, "Globex");
        await TestTenants.AddUserAsync(factory, globex.Id, "Gus Globex", "gus@globex.test", Role.Admin);

        ApiResult empty = await api.AddUserAsync(admin, "", "rita@acme.test");
        ApiResult tooLong = await api.AddUserAsync(admin, new string('x', 101), "rita@acme.test");
        ApiResult badEmail = await api.AddUserAsync(admin, "Rita", "rita.acme.test");
        ApiResult takenHere = await api.AddUserAsync(admin, "Ada Two", "  ADA@Acme.test ");
        ApiResult takenElsewhere = await api.AddUserAsync(admin, "Gus Two", "GUS@globex.test");

        foreach ((ApiResult result, string field) in new[] { (empty, "fullName"), (tooLong, "fullName"), (badEmail, "email") })
        {
            result.Status.ShouldBe(HttpStatusCode.BadRequest);
            result.Json.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue();
        }

        takenHere.Code.ShouldBe("users.email-taken");
        takenElsewhere.Code.ShouldBe("users.email-taken");
        takenElsewhere.Status.ShouldBe(HttpStatusCode.Conflict);
        (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(2);
        (await TestTenants.QueryAsync(factory, c => c.SetupLinks.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(0);
        (await TestTenants.QueryAsync(factory, c => c.UserChangeRecords.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task A_role_change_ends_every_session_and_the_next_sign_in_carries_the_new_role()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User tom = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Tom", "tom@acme.test", Role.Employee);
        ApiResult phone = await api.SignInAsync("tom@acme.test");
        ApiResult laptop = await api.SignInAsync("tom@acme.test");

        (await api.ChangeRoleAsync(admin, tom.Id, "HiringManager")).Status.ShouldBe(HttpStatusCode.NoContent);

        foreach (ApiResult session in new[] { phone, laptop })
        {
            ApiResult refused = await api.MeAsync(session.AccessToken);
            refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
            refused.Code.ShouldBe("auth.session-ended");
            (await api.ContinueAsync(session.SessionCookie)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        }

        ApiResult next = await api.SignInAsync("tom@acme.test");
        RoleClaimOf(next.AccessToken).ShouldContain("\"HiringManager\"");
        (await api.MeAsync(next.AccessToken)).Json.GetProperty("role").GetString().ShouldBe("HiringManager");
        (await api.MeAsync(admin)).Status.ShouldBe(HttpStatusCode.OK); // the Administrator's own session goes on
    }

    [Fact]
    public async Task Deactivation_ends_sessions_and_refuses_sign_in_and_reactivation_restores_it()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        User tom = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Tom", "tom@acme.test", Role.Employee);
        ApiResult session = await api.SignInAsync("tom@acme.test");

        (await api.DeactivateAsync(admin, tom.Id)).Status.ShouldBe(HttpStatusCode.NoContent);

        (await api.MeAsync(session.AccessToken)).Code.ShouldBe("auth.session-ended");
        ApiResult refused = await api.SignInAsync("tom@acme.test");
        refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
        refused.Code.ShouldBe("auth.invalid-credentials");
        StatusIn(await api.UsersAsync(admin), "tom@acme.test").ShouldBe("Deactivated");
        (await api.ChangeRoleAsync(admin, tom.Id, "HrManager")).Code.ShouldBe("users.deactivated");

        ApiResult reactivated = await api.ReactivateAsync(admin, tom.Id);
        reactivated.Json.GetProperty("status").GetString().ShouldBe("Active");
        (await api.SignInAsync("tom@acme.test")).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("invited")]
    [InlineData("deactivated")]
    public async Task Sign_in_of_an_invited_or_deactivated_user_counts_toward_the_lock_like_a_wrong_password(string kind)
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        if (kind == "invited")
        {
            await api.AddUserAsync(admin, "Rita", "rita@acme.test");
        }
        else
        {
            User rita = await TestTenants.AddUserAsync(factory, await TestTenants.SetupTenantIdAsync(factory), "Rita", "rita@acme.test", Role.Employee);
            await api.DeactivateAsync(admin, rita.Id);
        }

        for (int attempt = 1; attempt <= 5; attempt++)
        {
            ApiResult refused = await api.SignInAsync("rita@acme.test"); // the right password, for the deactivated one
            refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
            refused.Code.ShouldBe("auth.invalid-credentials");
        }

        ApiResult locked = await api.SignInAsync("rita@acme.test");
        locked.Status.ShouldBe(HttpStatusCode.Locked);
        locked.Code.ShouldBe("auth.locked");
    }

    [Fact]
    public async Task A_deactivated_invited_users_link_stops_working_and_reactivation_returns_them_to_invited()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        ApiResult added = await api.AddUserAsync(admin, "Rita", "rita@acme.test");

        await api.DeactivateAsync(admin, IdOf(added));
        ApiResult refused = await api.SetPasswordAsync(added.Json.GetProperty("token").GetString()!);
        ApiResult reactivated = await api.ReactivateAsync(admin, IdOf(added));

        refused.Code.ShouldBe("setup-link.invalid");
        reactivated.Json.GetProperty("status").GetString().ShouldBe("Invited");
        ApiResult fresh = await api.IssueSetupLinkAsync(admin, IdOf(added));
        fresh.CacheControl.ShouldBe("no-store");
        (await api.SetPasswordAsync(fresh.Json.GetProperty("token").GetString()!)).Status.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task An_administrator_cannot_change_their_own_role_or_deactivate_themselves()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Guid self = (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(Ct))).Id;

        (await api.ChangeRoleAsync(admin, self, "Employee")).Code.ShouldBe("users.self-change");
        (await api.DeactivateAsync(admin, self)).Code.ShouldBe("users.self-change");
        (await api.UserAsync(admin, self)).Json.GetProperty("isSelf").GetBoolean().ShouldBeTrue();
        (await api.MeAsync(admin)).Json.GetProperty("role").GetString().ShouldBe("Admin");
    }

    [Theory]
    [InlineData(Role.HrManager)]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HiringManager)]
    [InlineData(Role.Employee)]
    public async Task Every_other_role_is_refused_every_action(Role role)
    {
        (AnewHrApiFactory factory, AuthApi api, string _) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Guid acme = await TestTenants.SetupTenantIdAsync(factory);
        User target = await TestTenants.AddUserAsync(factory, acme, "Tom", "tom@acme.test", Role.Employee);
        await TestTenants.AddUserAsync(factory, acme, "Sam Staff", "sam@acme.test", role);
        string sam = (await api.SignInFullyAsync("sam@acme.test")).AccessToken;

        ApiResult[] refused =
        [
            await api.UserAsync(sam, target.Id),
            await api.AddUserAsync(sam, "Rita", "rita@acme.test"),
            await api.IssueSetupLinkAsync(sam, target.Id),
            await api.ChangeRoleAsync(sam, target.Id, "Admin"),
            await api.DeactivateAsync(sam, target.Id),
            await api.ReactivateAsync(sam, target.Id),
        ];

        refused.ShouldAllBe(r => r.Status == HttpStatusCode.Forbidden && r.Code == "auth.forbidden");
        (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(3);
        (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == target.Id, Ct))).Role.ShouldBe(Role.Employee);
    }

    [Fact]
    public async Task A_user_of_another_organization_is_not_found_by_any_action()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Tenant globex = await TestTenants.AddTenantAsync(factory, "Globex");
        User gus = await TestTenants.AddUserAsync(factory, globex.Id, "Gus Globex", "gus@globex.test", Role.Employee);

        ApiResult[] answers =
        [
            await api.UserAsync(admin, gus.Id),
            await api.IssueSetupLinkAsync(admin, gus.Id),
            await api.ChangeRoleAsync(admin, gus.Id, "HrManager"),
            await api.DeactivateAsync(admin, gus.Id),
            await api.ReactivateAsync(admin, gus.Id),
            await api.UserAsync(admin, Guid.NewGuid()),
        ];

        answers.ShouldAllBe(r => r.Status == HttpStatusCode.NotFound && r.Code == "not-found");
        answers.ShouldAllBe(r => !r.Body.Contains("gus", StringComparison.OrdinalIgnoreCase));
        User unchanged = await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == gus.Id, Ct));
        (unchanged.Role, unchanged.Status).ShouldBe((Role.Employee, UserStatus.Active));
    }

    [Fact]
    public async Task Each_change_writes_one_record_with_actor_time_user_and_change()
    {
        (AnewHrApiFactory factory, AuthApi api, string admin) = await InstallAsync(postgres.NewInstallation());
        await using AnewHrApiFactory owned = factory;
        Guid adminId = (await TestTenants.QueryAsync(factory, c => c.Users.IgnoreQueryFilters().SingleAsync(Ct))).Id;

        ApiResult added = await api.AddUserAsync(admin, "Rita", "rita@acme.test", "HrSpecialist");
        Guid rita = IdOf(added);
        ApiResult reissued = await api.IssueSetupLinkAsync(admin, rita);
        await api.SetPasswordAsync(reissued.Json.GetProperty("token").GetString()!);
        await api.ChangeRoleAsync(admin, rita, "HrManager");
        await api.DeactivateAsync(admin, rita);
        await api.ReactivateAsync(admin, rita);

        List<UserChangeRecord> records = await TestTenants.QueryAsync(factory, c => c.UserChangeRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.Id).ToListAsync(Ct));
        // Adding writes two records in the same instant, so their order between themselves is not fixed.
        records.Take(2).Select(r => r.Kind).ShouldBe([UserChangeKind.UserAdded, UserChangeKind.SetupLinkIssued], ignoreOrder: true);
        records.Skip(2).Select(r => r.Kind).ShouldBe(
        [
            UserChangeKind.SetupLinkIssued, UserChangeKind.PasswordSet, UserChangeKind.RoleChanged, UserChangeKind.Deactivated, UserChangeKind.Reactivated,
        ]);
        records.ShouldAllBe(r => r.UserId == rita && r.At > DateTimeOffset.UtcNow.AddMinutes(-5));
        records.Where(r => r.Kind != UserChangeKind.PasswordSet).ShouldAllBe(r => r.ActorUserId == adminId);
        records.Single(r => r.Kind == UserChangeKind.PasswordSet).ActorUserId.ShouldBe(rita);
        UserChangeRecord roleChange = records.Single(r => r.Kind == UserChangeKind.RoleChanged);
        (roleChange.OldRole, roleChange.NewRole).ShouldBe((Role.HrSpecialist, Role.HrManager));
        string stored = JsonSerializer.Serialize(records);
        stored.ShouldNotContain(added.Json.GetProperty("token").GetString()!);
        stored.ShouldNotContain(AuthApi.StrongPassword);
    }
}
